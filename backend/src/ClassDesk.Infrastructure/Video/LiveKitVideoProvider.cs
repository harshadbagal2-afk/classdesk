using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClassDesk.Infrastructure.Video;

/// <summary>Server settings for live video (section "Video").</summary>
public sealed class VideoOptions
{
    public const string SectionName = "Video";

    /// <summary>"LiveKit" turns live video on. Anything else (the default, "None") keeps it off.</summary>
    public string Provider { get; set; } = "None";

    /// <summary>The address the website and app connect to, e.g. <c>wss://yourproject.livekit.cloud</c> or <c>ws://localhost:7880</c>.</summary>
    public string LiveKitUrl { get; set; } = string.Empty;

    /// <summary>The address this server uses to manage calls. Defaults to <see cref="LiveKitUrl"/> with http(s).</summary>
    public string? ApiUrl { get; set; }

    public string ApiKey { get; set; } = string.Empty;
    public string ApiSecret { get; set; } = string.Empty;
}

/// <summary>
/// LiveKit (LiveKit Cloud or a self-hosted LiveKit server). Join passes are LiveKit access tokens (HS256 JWTs
/// signed with the API secret); calls are managed through LiveKit's RoomService API; webhooks carry a JWT whose
/// <c>sha256</c> claim is the hash of the body.
/// </summary>
public sealed class LiveKitVideoProvider : IVideoProvider, IDisposable
{
    private const string UnavailableMessage = "Couldn't reach the video service. Please try again in a minute.";

    private readonly VideoOptions _options;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<LiveKitVideoProvider> _logger;
    private readonly HttpClient _http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    public LiveKitVideoProvider(IOptions<VideoOptions> options, IDateTimeProvider clock, ILogger<LiveKitVideoProvider> logger)
    {
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    public bool IsConfigured =>
        string.Equals(_options.Provider?.Trim(), "LiveKit", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(_options.LiveKitUrl) &&
        !string.IsNullOrWhiteSpace(_options.ApiKey) &&
        !string.IsNullOrWhiteSpace(_options.ApiSecret);

    public string ServerUrl => _options.LiveKitUrl.Trim();

    public string CreateJoinToken(string roomName, string identity, string displayName, string? metadata, VideoJoinGrant grant, TimeSpan validFor)
    {
        EnsureConfigured();
        var sources = new List<string>();
        if (grant.Camera) sources.Add("camera");
        if (grant.Microphone) sources.Add("microphone");
        if (grant.ScreenShare)
        {
            sources.Add("screen_share");
            sources.Add("screen_share_audio");
        }

        var video = new Dictionary<string, object>
        {
            ["room"] = roomName,
            ["roomJoin"] = true,
            ["canSubscribe"] = true,
            ["canPublish"] = sources.Count > 0,
            ["canPublishData"] = grant.Chat,
        };
        if (sources.Count > 0) video["canPublishSources"] = sources;

        var claims = BaseClaims(validFor);
        claims["sub"] = identity;
        claims["name"] = displayName;
        claims["video"] = video;
        if (!string.IsNullOrEmpty(metadata)) claims["metadata"] = metadata;
        return Sign(claims);
    }

    public async Task CreateRoomAsync(string roomName, VideoRoomOptions options, CancellationToken ct = default)
    {
        EnsureConfigured();
        await CallAsync("CreateRoom", new Dictionary<string, object>
        {
            ["name"] = roomName,
            ["empty_timeout"] = options.EmptyTimeoutSeconds,
            ["departure_timeout"] = options.DepartureTimeoutSeconds,
            ["max_participants"] = options.MaxParticipants,
        }, new Dictionary<string, object> { ["roomCreate"] = true }, ct);
    }

    public async Task CloseRoomAsync(string roomName, CancellationToken ct = default)
    {
        if (!IsConfigured) return;
        await CallAsync("DeleteRoom", new Dictionary<string, object> { ["room"] = roomName },
            new Dictionary<string, object> { ["roomCreate"] = true }, ct, ignoreNotFound: true);
    }

    public async Task RemoveParticipantAsync(string roomName, string identity, CancellationToken ct = default)
    {
        EnsureConfigured();
        await CallAsync("RemoveParticipant", new Dictionary<string, object> { ["room"] = roomName, ["identity"] = identity },
            AdminGrant(roomName), ct, ignoreNotFound: true);
    }

    public async Task<int> MuteMicrophonesAsync(string roomName, string? identity, string? exceptIdentity, CancellationToken ct = default)
    {
        EnsureConfigured();
        using var list = await CallAsync("ListParticipants", new Dictionary<string, object> { ["room"] = roomName },
            AdminGrant(roomName), ct, ignoreNotFound: true);
        if (list is null || !list.RootElement.TryGetProperty("participants", out var participants) ||
            participants.ValueKind != JsonValueKind.Array)
            return 0;

        var muted = 0;
        foreach (var p in participants.EnumerateArray())
        {
            var who = p.TryGetProperty("identity", out var id) ? id.GetString() : null;
            if (who is null || (identity is not null && who != identity) || who == exceptIdentity) continue;
            if (!p.TryGetProperty("tracks", out var tracks) || tracks.ValueKind != JsonValueKind.Array) continue;

            foreach (var t in tracks.EnumerateArray())
            {
                if (!IsMicrophone(t) || (t.TryGetProperty("muted", out var m) && m.ValueKind == JsonValueKind.True)) continue;
                var sid = t.TryGetProperty("sid", out var s) ? s.GetString() : null;
                if (string.IsNullOrEmpty(sid)) continue;

                using var _ = await CallAsync("MutePublishedTrack", new Dictionary<string, object>
                {
                    ["room"] = roomName,
                    ["identity"] = who,
                    ["track_sid"] = sid,
                    ["muted"] = true,
                }, AdminGrant(roomName), ct, ignoreNotFound: true);
                muted++;
            }
        }
        return muted;
    }

    public VideoEvent? ReadWebhook(string body, string? authorizationHeader)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(authorizationHeader)) return null;

        var token = authorizationHeader.Trim();
        if (token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) token = token[7..].Trim();
        var parts = token.Split('.');
        if (parts.Length != 3) return null;

        try
        {
            var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(_options.ApiSecret), Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"));
            if (!CryptographicOperations.FixedTimeEquals(expected, Base64UrlDecode(parts[2]))) return null;

            using var claimsDoc = JsonDocument.Parse(Base64UrlDecode(parts[1]));
            var claims = claimsDoc.RootElement;
            if (!claims.TryGetProperty("iss", out var iss) || iss.GetString() != _options.ApiKey) return null;

            var now = new DateTimeOffset(_clock.UtcNow).ToUnixTimeSeconds();
            if (claims.TryGetProperty("exp", out var exp) && ReadInt64(exp) is long e && e + 60 < now) return null;
            if (claims.TryGetProperty("nbf", out var nbf) && ReadInt64(nbf) is long n && n - 60 > now) return null;

            if (!claims.TryGetProperty("sha256", out var sha) || sha.GetString() is not string claimedHash) return null;
            var bodyHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(claimedHash), Encoding.ASCII.GetBytes(bodyHash))) return null;

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var type = root.TryGetProperty("event", out var ev) ? ev.GetString() : null;
            var room = root.TryGetProperty("room", out var r) && r.ValueKind == JsonValueKind.Object && r.TryGetProperty("name", out var rn) ? rn.GetString() : null;
            if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(room)) return null;

            var identity = root.TryGetProperty("participant", out var p) && p.ValueKind == JsonValueKind.Object && p.TryGetProperty("identity", out var pi)
                ? pi.GetString()
                : null;
            var createdAt = (root.TryGetProperty("createdAt", out var ca) || root.TryGetProperty("created_at", out ca)) ? ReadInt64(ca) : null;
            var at = createdAt is > 0 ? DateTimeOffset.FromUnixTimeSeconds(createdAt.Value).UtcDateTime : _clock.UtcNow;
            // A report can't be from the future; the two clocks may differ a little.
            if (at > _clock.UtcNow) at = _clock.UtcNow;
            var eventId = root.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;

            return new VideoEvent(type, room, identity, at, eventId);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Ignored a video webhook that couldn't be read.");
            return null;
        }
    }

    public void Dispose() => _http.Dispose();

    private void EnsureConfigured()
    {
        if (!IsConfigured)
            throw new DomainException("VIDEO_NOT_CONFIGURED", "Video calls are not set up yet. Please ask ClassDesk support to set them up.", 503);
    }

    private Dictionary<string, object> BaseClaims(TimeSpan validFor)
    {
        var now = new DateTimeOffset(_clock.UtcNow).ToUnixTimeSeconds();
        return new Dictionary<string, object>
        {
            ["iss"] = _options.ApiKey,
            ["nbf"] = now - 10,
            ["exp"] = now + (long)validFor.TotalSeconds,
        };
    }

    private static Dictionary<string, object> AdminGrant(string roomName) =>
        new() { ["roomAdmin"] = true, ["room"] = roomName };

    private string Sign(Dictionary<string, object> claims)
    {
        var header = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["alg"] = "HS256", ["typ"] = "JWT" }));
        var payload = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(claims));
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(_options.ApiSecret), Encoding.ASCII.GetBytes($"{header}.{payload}"));
        return $"{header}.{payload}.{Base64UrlEncode(signature)}";
    }

    private async Task<JsonDocument?> CallAsync(
        string method, Dictionary<string, object> body, Dictionary<string, object> grant, CancellationToken ct, bool ignoreNotFound = false)
    {
        var claims = BaseClaims(TimeSpan.FromMinutes(10));
        claims["video"] = grant;

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ApiBase(), $"twirp/livekit.RoomService/{method}"))
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Sign(claims));

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            _logger.LogError(ex, "Video service call {Method} failed.", method);
            throw new DomainException("VIDEO_SERVICE_UNAVAILABLE", UnavailableMessage, 503);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (response.IsSuccessStatusCode)
                return string.IsNullOrWhiteSpace(text) ? null : JsonDocument.Parse(text);

            if (ignoreNotFound && response.StatusCode == HttpStatusCode.NotFound) return null;

            _logger.LogError("Video service call {Method} returned {Status}: {Body}", method, (int)response.StatusCode, text);
            throw new DomainException("VIDEO_SERVICE_UNAVAILABLE", UnavailableMessage, 503);
        }
    }

    private Uri ApiBase()
    {
        var raw = (string.IsNullOrWhiteSpace(_options.ApiUrl) ? _options.LiveKitUrl : _options.ApiUrl!).Trim();
        if (raw.StartsWith("wss://", StringComparison.OrdinalIgnoreCase)) raw = "https://" + raw[6..];
        else if (raw.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)) raw = "http://" + raw[5..];
        return new Uri(raw.TrimEnd('/') + "/");
    }

    /// <summary>
    /// LiveKit leaves out values equal to zero (type AUDIO, source UNKNOWN), and may send names or numbers.
    /// Microphone = source MICROPHONE (2), or an audio track with no source.
    /// </summary>
    private static bool IsMicrophone(JsonElement track)
    {
        var source = track.TryGetProperty("source", out var s) ? s : default;
        if (source.ValueKind == JsonValueKind.String) return source.GetString() == "MICROPHONE";
        if (source.ValueKind == JsonValueKind.Number) return source.GetInt32() == 2;

        if (!track.TryGetProperty("type", out var type)) return true;
        return (type.ValueKind == JsonValueKind.String && type.GetString() == "AUDIO") ||
               (type.ValueKind == JsonValueKind.Number && type.GetInt32() == 0);
    }

    private static long? ReadInt64(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out var n) => n,
        JsonValueKind.String when long.TryParse(value.GetString(), out var s) => s,
        _ => null
    };

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }
}
