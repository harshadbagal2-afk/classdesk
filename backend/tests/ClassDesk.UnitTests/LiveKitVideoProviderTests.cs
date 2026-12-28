using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Exceptions;
using ClassDesk.Infrastructure.Video;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClassDesk.UnitTests;

/// <summary>Join passes and webhooks follow LiveKit's token rules (HS256 JWTs signed with the API secret).</summary>
public sealed class LiveKitVideoProviderTests
{
    private const string Key = "test-key";
    private const string Secret = "test-secret-that-is-long-enough-0123456789";
    private static readonly DateTime Now = new(2026, 12, 26, 10, 0, 0, DateTimeKind.Utc);

    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTime UtcNow => Now;
    }

    private static LiveKitVideoProvider Provider(string provider = "LiveKit", string secret = Secret) =>
        new(Options.Create(new VideoOptions { Provider = provider, LiveKitUrl = "wss://video.example", ApiKey = Key, ApiSecret = secret }),
            new FixedClock(), NullLogger<LiveKitVideoProvider>.Instance);

    [Fact]
    public void Join_Pass_Is_A_Signed_LiveKit_Token_For_One_Room()
    {
        var token = Provider().CreateJoinToken("cd-room", "user-1", "Priya Sharma", "{\"role\":\"STUDENT\"}",
            new VideoJoinGrant(Camera: true, Microphone: true, ScreenShare: false, Chat: true), TimeSpan.FromHours(2));

        var parts = token.Split('.');
        parts.Should().HaveCount(3);
        var expectedSignature = Base64Url(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}")));
        parts[2].Should().Be(expectedSignature);

        using var header = JsonDocument.Parse(FromBase64Url(parts[0]));
        header.RootElement.GetProperty("alg").GetString().Should().Be("HS256");

        using var payload = JsonDocument.Parse(FromBase64Url(parts[1]));
        var claims = payload.RootElement;
        claims.GetProperty("iss").GetString().Should().Be(Key);
        claims.GetProperty("sub").GetString().Should().Be("user-1");
        claims.GetProperty("name").GetString().Should().Be("Priya Sharma");
        claims.GetProperty("metadata").GetString().Should().Be("{\"role\":\"STUDENT\"}");
        (claims.GetProperty("exp").GetInt64() - new DateTimeOffset(Now).ToUnixTimeSeconds()).Should().Be(7200);

        var video = claims.GetProperty("video");
        video.GetProperty("room").GetString().Should().Be("cd-room");
        video.GetProperty("roomJoin").GetBoolean().Should().BeTrue();
        video.GetProperty("canPublishData").GetBoolean().Should().BeTrue();
        video.GetProperty("canPublishSources").EnumerateArray().Select(s => s.GetString())
            .Should().BeEquivalentTo(["camera", "microphone"], "students can't share their screen");
        video.TryGetProperty("roomAdmin", out _).Should().BeFalse("join passes never carry admin rights");
    }

    [Fact]
    public void Webhook_Is_Read_Only_With_A_Matching_Signature_And_Body()
    {
        const string body = """{"event":"participant_joined","room":{"name":"cd-room"},"participant":{"identity":"user-1"},"id":"EV_1","createdAt":"1798279200"}""";
        var provider = Provider();

        var ev = provider.ReadWebhook(body, WebhookToken(body, Secret, Key));
        ev.Should().NotBeNull();
        ev!.Type.Should().Be("participant_joined");
        ev.RoomName.Should().Be("cd-room");
        ev.Identity.Should().Be("user-1");
        ev.EventId.Should().Be("EV_1");
        ev.OccurredAtUtc.Should().Be(DateTimeOffset.FromUnixTimeSeconds(1798279200).UtcDateTime);

        provider.ReadWebhook(body.Replace("user-1", "user-2"), WebhookToken(body, Secret, Key)).Should().BeNull("the body was changed");
        provider.ReadWebhook(body, WebhookToken(body, "some-other-secret-0123456789abcdef", Key)).Should().BeNull("wrong secret");
        provider.ReadWebhook(body, WebhookToken(body, Secret, "other-key")).Should().BeNull("wrong key");
        provider.ReadWebhook(body, null).Should().BeNull();
        provider.ReadWebhook(body, "not-a-token").Should().BeNull();
    }

    [Fact]
    public void Video_Stays_Off_Until_It_Is_Set_Up()
    {
        var off = Provider(provider: "None");
        off.IsConfigured.Should().BeFalse();
        var act = () => off.CreateJoinToken("cd-room", "user-1", "Name", null, new VideoJoinGrant(true, true, true, true), TimeSpan.FromMinutes(5));
        act.Should().Throw<DomainException>().Which.Code.Should().Be("VIDEO_NOT_CONFIGURED");
        off.ReadWebhook("{}", "x.y.z").Should().BeNull();

        Provider().IsConfigured.Should().BeTrue();
        Provider(secret: "").IsConfigured.Should().BeFalse();
    }

    /// <summary>What LiveKit sends: a JWT with the key as issuer and the body's SHA-256 (base64) as the sha256 claim.</summary>
    private static string WebhookToken(string body, string secret, string key)
    {
        var now = new DateTimeOffset(Now).ToUnixTimeSeconds();
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = key,
            nbf = now,
            exp = now + 300,
            sha256 = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(body)))
        }));
        var signature = Base64Url(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.ASCII.GetBytes($"{header}.{payload}")));
        return $"{header}.{payload}.{signature}";
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }
}
