using System.Security.Cryptography;
using System.Text;
using ClassDesk.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace ClassDesk.Infrastructure.Auth;

/// <summary>
/// HMAC-SHA256 signed media links: <c>/media/{attachmentId}?exp={unix}&amp;mode=i|d&amp;sig={base64url}</c>.
/// The key is derived from the JWT signing key (separate purpose string), so no extra secret is needed
/// and rotating the JWT key also invalidates outstanding media links.
/// </summary>
public sealed class MediaUrlSigner : IMediaUrlSigner
{
    private readonly byte[] _key;

    public MediaUrlSigner(IOptions<JwtOptions> options)
    {
        _key = SHA256.HashData(Encoding.UTF8.GetBytes("classdesk-media-link-v1:" + options.Value.SigningKey));
    }

    public string CreatePath(Guid attachmentId, bool download, DateTime expiresAtUtc)
    {
        var mode = download ? "d" : "i";
        var exp = new DateTimeOffset(DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc)).ToUnixTimeSeconds();
        return $"/media/{attachmentId:D}?exp={exp}&mode={mode}&sig={Sign(attachmentId, mode, exp)}";
    }

    public bool IsValid(Guid attachmentId, string? mode, long exp, string? sig, DateTime nowUtc)
    {
        if (mode is not ("i" or "d") || string.IsNullOrEmpty(sig)) return false;
        if (DateTimeOffset.FromUnixTimeSeconds(Math.Max(0, exp)).UtcDateTime <= nowUtc) return false;

        var expected = Encoding.ASCII.GetBytes(Sign(attachmentId, mode, exp));
        var given = Encoding.ASCII.GetBytes(sig);
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    private string Sign(Guid attachmentId, string mode, long exp)
    {
        var payload = Encoding.UTF8.GetBytes($"{attachmentId:N}|{mode}|{exp}");
        var mac = HMACSHA256.HashData(_key, payload);
        return Convert.ToBase64String(mac).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
