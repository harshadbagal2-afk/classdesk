using System.Security.Cryptography;
using System.Text;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Entities.System;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClassDesk.Infrastructure.Services;

public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}

public sealed class FileStorageOptions
{
    public const string SectionName = "Storage";
    /// <summary>"Auto" (uses S3 when AWS_ENDPOINT_URL_S3 + credentials are configured, else Local), "S3", or "Local".</summary>
    public string Provider { get; set; } = "Auto";
    public string LocalBasePath { get; set; } = "uploads";
    public string S3Bucket { get; set; } = "classdesk-uploads";
    public string? S3Endpoint { get; set; }
    public string S3Region { get; set; } = "ap-southeast-1";
    public string? S3AccessKeyId { get; set; }
    public string? S3SecretAccessKey { get; set; }
    public bool S3ForcePathStyle { get; set; } = true;

    public bool ShouldUseS3()
    {
        var hasCreds = !string.IsNullOrWhiteSpace(S3Endpoint) &&
                       !string.IsNullOrWhiteSpace(S3AccessKeyId) &&
                       !string.IsNullOrWhiteSpace(S3SecretAccessKey);
        return Provider.Trim().ToLowerInvariant() switch
        {
            "s3" or "neon" or "r2" => true,
            "local" => false,
            _ => hasCreds
        };
    }
}

public sealed class LocalFileStorageService(IOptions<FileStorageOptions> options) : IFileStorageService
{
    private readonly string _basePath = Path.GetFullPath(options.Value.LocalBasePath);

    public async Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_basePath);
        var ext = Path.GetExtension(fileName);
        var safeExt = ext.Length <= 12 ? ext : string.Empty;
        var key = $"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{safeExt}".Replace('\\', '/');
        var fullPath = ResolveSafePath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using var file = File.Create(fullPath);
        await content.CopyToAsync(file, ct);
        return key;
    }

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("Stored file not found.", storageKey);
        Stream stream = File.OpenRead(fullPath);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = ResolveSafePath(storageKey);
        if (File.Exists(fullPath))
            File.Delete(fullPath);
        return Task.CompletedTask;
    }

    private string ResolveSafePath(string storageKey)
    {
        var normalized = storageKey.Replace('/', Path.DirectorySeparatorChar);
        var combined = Path.GetFullPath(Path.Combine(_basePath, normalized));
        if (!combined.StartsWith(_basePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !combined.Equals(_basePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Invalid storage path.");
        }
        return combined;
    }
}

public sealed class PaymentGatewayOptions
{
    public const string SectionName = "Payments";
    public string Provider { get; set; } = "Mock";
    public string RazorpayKeyId { get; set; } = "rzp_test_placeholder";
    public string RazorpayKeySecret { get; set; } = "mock_secret_change_me";
    public string WebhookSecret { get; set; } = "mock_webhook_secret_change_me";
}

/// <summary>
/// Test/mock implementation matching Razorpay's HMAC-SHA256 verification protocol.
/// Replaced/extended with live Razorpay Test Mode HTTP client in Phase 7.
/// </summary>
public sealed class MockPaymentGatewayService(IOptions<PaymentGatewayOptions> options) : IPaymentGatewayService
{
    private readonly PaymentGatewayOptions _options = options.Value;

    public string ProviderName => _options.Provider;

    public Task<PaymentOrderResult> CreateOrderAsync(PaymentOrderRequest request, CancellationToken ct = default)
    {
        var orderId = $"order_mock_{Guid.NewGuid():N}"[..24];
        return Task.FromResult(new PaymentOrderResult(orderId, _options.RazorpayKeyId, request.AmountMinor, request.CurrencyCode));
    }

    public bool VerifyPaymentSignature(PaymentVerificationRequest request)
    {
        // Allow the Flutter mobile Cashfree Sandbox Test Pay sheet to complete end-to-end ONLY in explicit Mock mode
        // for server-issued mock orders (random/forged signatures are still rejected with 400 INVALID_SIGNATURE).
        if (_options.Provider.Equals("Mock", StringComparison.OrdinalIgnoreCase) &&
            (request.GatewayOrderId?.StartsWith("order_mock_", StringComparison.Ordinal) ?? false) &&
            string.Equals(request.Signature, "SANDBOX_SIMULATED_SIGNATURE", StringComparison.Ordinal))
        {
            return true;
        }

        var payload = $"{request.GatewayOrderId}|{request.GatewayPaymentId}";
        var expected = ComputeHmacSha256(payload, _options.RazorpayKeySecret);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(request.Signature ?? string.Empty));
    }

    public bool VerifyWebhookSignature(string rawPayload, string signatureHeader)
    {
        var expected = ComputeHmacSha256(rawPayload, _options.WebhookSecret);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(signatureHeader ?? string.Empty));
    }

    private static string ComputeHmacSha256(string message, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(message));
        return Convert.ToHexStringLower(hash);
    }
}

public sealed class LoggingNotificationSender(
    AppDbContext db,
    IDateTimeProvider clock,
    ILogger<LoggingNotificationSender> logger) : INotificationSender
{
    public Task SendAsync(
        Guid userId,
        NotificationChannel channel,
        string title,
        string body,
        string? dedupKey = null,
        CancellationToken ct = default)
    {
        db.NotificationLogs.Add(new NotificationLog
        {
            UserId = userId,
            Channel = channel,
            Title = title,
            Body = body,
            Status = NotificationStatus.Sent,
            DedupKey = dedupKey,
            SentAtUtc = clock.UtcNow
        });

        logger.LogInformation("Notification [{Channel}] queued for user {UserId}: {Title}", channel, userId, title);
        return Task.CompletedTask;
    }
}
