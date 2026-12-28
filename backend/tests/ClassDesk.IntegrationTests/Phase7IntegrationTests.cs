using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using ClassDesk.Application.Features.Auth;
using ClassDesk.Application.Features.Fees;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Persistence.Seeding;
using FluentAssertions;

namespace ClassDesk.IntegrationTests;

public sealed class Phase7IntegrationTests(ClassDeskApiFactory factory) : IClassFixture<ClassDeskApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Fees_RazorpayVerify_WebhookIdempotency_MakerChecker_Receipts_And_Reports_Work()
    {
        var admin = await AuthenticatedClientAsync("admin@classdesk.school");
        var accountant = await AuthenticatedClientAsync("accountant@classdesk.school");
        var years = (await admin.GetFromJsonAsync<ApiResponse<List<AcademicYearDto>>>("/api/v1/academics/years", JsonOpts))!.Data!;
        var year = years.Single(y => y.IsActive);

        // 1. Find an overdue unpaid invoice (seeded student3 has i%3==2 -> unpaid!)
        var invoices = (await accountant.GetFromJsonAsync<ApiResponse<List<InvoiceDto>>>($"/api/v1/fees/invoices?academicYearId={year.Id}&overdueOnly=true", JsonOpts))!.Data!;
        var unpaid = invoices.First(i => i.PaidMinor == 0 && i.DueMinor > 0);

        // 2. Create Razorpay order (server calculates amount!)
        var orderRes = await accountant.PostAsJsonAsync("/api/v1/fees/payments/razorpay/order", new CreateRazorpayOrderRequest([unpaid.Id]));
        orderRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var order = (await orderRes.Content.ReadFromJsonAsync<ApiResponse<RazorpayOrderResponse>>(JsonOpts))!.Data!;
        order.AmountMinor.Should().Be(unpaid.DueMinor);

        // Bad signature rejected
        (await accountant.PostAsJsonAsync("/api/v1/fees/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.GatewayOrderId, "pay_test_001", "bad-signature")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Valid HMAC signature succeeds & idempotent repeat returns same receipt
        var validSig = HmacSha256($"{order.GatewayOrderId}|pay_test_001", "dev_mock_razorpay_secret");
        var verifyRes = await accountant.PostAsJsonAsync("/api/v1/fees/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.GatewayOrderId, "pay_test_001", validSig));
        verifyRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var verified = (await verifyRes.Content.ReadFromJsonAsync<ApiResponse<PaymentDto>>(JsonOpts))!.Data!;
        verified.Status.Should().Be(PaymentStatus.Succeeded);
        verified.ReceiptNumber.Should().NotBeNullOrWhiteSpace();

        // Duplicate verify -> idempotent
        var verifyDup = await accountant.PostAsJsonAsync("/api/v1/fees/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.GatewayOrderId, "pay_test_001", validSig));
        verifyDup.StatusCode.Should().Be(HttpStatusCode.OK);

        // Download Receipt PDF (%PDF-)
        var pdfBytes = await accountant.GetByteArrayAsync($"/api/v1/fees/receipts/{verified.Id}/pdf");
        Encoding.ASCII.GetString(pdfBytes.Take(5).ToArray()).Should().Be("%PDF-");

        // 3. Webhook idempotency
        var webhookPayload = JsonSerializer.Serialize(new { @event = "payment.captured", orderId = order.GatewayOrderId, paymentId = "pay_test_001" });
        var whSig = HmacSha256(webhookPayload, "dev_mock_webhook_secret");

        using var whReq1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/fees/webhooks/razorpay") { Content = new StringContent(webhookPayload, Encoding.UTF8, "application/json") };
        whReq1.Headers.Add("X-Razorpay-Signature", whSig);
        whReq1.Headers.Add("X-Razorpay-Event-Id", "evt_unique_123");
        (await factory.CreateClient().SendAsync(whReq1)).StatusCode.Should().Be(HttpStatusCode.OK);

        using var whReq2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/fees/webhooks/razorpay") { Content = new StringContent(webhookPayload, Encoding.UTF8, "application/json") };
        whReq2.Headers.Add("X-Razorpay-Signature", whSig);
        whReq2.Headers.Add("X-Razorpay-Event-Id", "evt_unique_123");
        var wh2Body = await (await factory.CreateClient().SendAsync(whReq2)).Content.ReadFromJsonAsync<JsonElement>();
        wh2Body.GetProperty("deduplicated").GetBoolean().Should().BeTrue();

        // 4. Maker-Checker: Accountant creates large discount (> ₹5,000) -> Pending -> cannot self-approve -> Admin approves!
        var discRes = await accountant.PostAsJsonAsync("/api/v1/fees/discounts", new CreateDiscountRequest(
            year.Id, unpaid.StudentId, null, DiscountKind.Scholarship, DiscountValueType.Fixed, Money.FromMajor(6000), 0, "Merit scholarship"));
        discRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var disc = (await discRes.Content.ReadFromJsonAsync<ApiResponse<DiscountDto>>(JsonOpts))!.Data!;
        disc.ApprovalStatus.Should().Be(ApprovalStatus.Pending);

        (await accountant.PostAsJsonAsync($"/api/v1/fees/discounts/{disc.Id}/review", new ReviewApprovalRequest(true)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var discApprove = await admin.PostAsJsonAsync($"/api/v1/fees/discounts/{disc.Id}/review", new ReviewApprovalRequest(true));
        discApprove.StatusCode.Should().Be(HttpStatusCode.OK);

        // 5. Maker-Checker: Accountant requests Refund -> Admin approves & reverses invoice!
        var refRes = await accountant.PostAsJsonAsync("/api/v1/fees/refunds",
            new CreateRefundRequest(verified.Id, Money.FromMajor(1000), "Partial adjustment"));
        refRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var refund = (await refRes.Content.ReadFromJsonAsync<ApiResponse<RefundDto>>(JsonOpts))!.Data!;
        refund.Status.Should().Be(RefundStatus.PendingApproval);

        (await accountant.PostAsJsonAsync($"/api/v1/fees/refunds/{refund.Id}/review", new ReviewApprovalRequest(true)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.PostAsJsonAsync($"/api/v1/fees/refunds/{refund.Id}/review", new ReviewApprovalRequest(true)))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // 6. Reports & Exports (JSON, Excel, PDF)
        var report = (await accountant.GetFromJsonAsync<ApiResponse<FeeReportDto>>($"/api/v1/fees/reports?academicYearId={year.Id}", JsonOpts))!.Data!;
        report.ExpectedMinor.Should().BeGreaterThan(0);
        (await accountant.GetByteArrayAsync($"/api/v1/fees/reports/export/excel?academicYearId={year.Id}")).Length.Should().BeGreaterThan(2000);
        var repPdf = await accountant.GetByteArrayAsync($"/api/v1/fees/reports/export/pdf?academicYearId={year.Id}");
        Encoding.ASCII.GetString(repPdf.Take(5).ToArray()).Should().Be("%PDF-");
    }

    private static string HmacSha256(string message, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(message)));
    }

    private async Task<HttpClient> AuthenticatedClientAsync(string email)
    {
        var client = factory.CreateClient();
        var loginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, DatabaseSeeder.DemoPassword));
        loginRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var token = (await loginRes.Content.ReadFromJsonAsync<ApiResponse<AuthTokenResponse>>(JsonOpts))!.Data!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
