using ClassDesk.Application.Features.Auth;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Entities.Identity;
using ClassDesk.Domain.Enums;
using ClassDesk.Infrastructure.Auth;
using ClassDesk.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace ClassDesk.UnitTests;

public sealed class MoneyTests
{
    [Fact]
    public void FromMajor_And_ToMajor_ConvertWithoutFloatingDrift()
    {
        var minor = Money.FromMajor(12345.67m);
        minor.Should().Be(1234567L);
        Money.ToMajor(minor).Should().Be(12345.67m);
    }

    [Fact]
    public void ApplyPercentDiscount_RoundsAwayFromZero_AndCapsAt100()
    {
        Money.ApplyPercentDiscount(10000L, 12.5m).Should().Be(1250L);
        Money.ApplyPercentDiscount(10000L, 150m).Should().Be(10000L);
        Money.ApplyPercentDiscount(10000L, -5m).Should().Be(0L);
    }

    [Fact]
    public void Format_InrUsesRupeeSymbol()
    {
        Money.Format(1200000L, "INR").Should().Be("₹12,000.00");
    }
}

public sealed class AuthUnitTests
{
    [Fact]
    public void FileStorageOptions_AutoSelectsS3OnlyWhenEndpointAndCredentialsExist()
    {
        var empty = new ClassDesk.Infrastructure.Services.FileStorageOptions();
        empty.ShouldUseS3().Should().BeFalse();

        var configured = new ClassDesk.Infrastructure.Services.FileStorageOptions
        {
            S3Endpoint = "https://example.storage.neon.tech",
            S3AccessKeyId = "key_123",
            S3SecretAccessKey = "secret_456"
        };
        configured.ShouldUseS3().Should().BeTrue();

        configured.Provider = "Local";
        configured.ShouldUseS3().Should().BeFalse();
    }

    [Fact]
    public void BcryptPasswordHasher_HashesAndVerifiesCorrectly()
    {
        var hasher = new BcryptPasswordHasher();
        var hash = hasher.Hash("StrongPass@123");

        hash.Should().NotBe("StrongPass@123");
        hash.Should().StartWith("pbkdf2$sha256$100000$");
        hasher.Verify("StrongPass@123", hash).Should().BeTrue();
        hasher.Verify("WrongPass@123", hash).Should().BeFalse();
        hasher.NeedsRehash(hash).Should().BeFalse();

        // Legacy BCrypt hashes still verify cleanly and flag for transparent upgrade on login.
        var legacyHash = BCrypt.Net.BCrypt.HashPassword("StrongPass@123", workFactor: 6);
        hasher.Verify("StrongPass@123", legacyHash).Should().BeTrue();
        hasher.Verify("WrongPass@123", legacyHash).Should().BeFalse();
        hasher.NeedsRehash(legacyHash).Should().BeTrue();
    }

    [Fact]
    public void JwtTokenService_GeneratesDeterministicHashAndValidAccessToken()
    {
        var opts = Options.Create(new JwtOptions
        {
            Issuer = "TestIssuer",
            Audience = "TestAudience",
            SigningKey = "UNIT-TEST-SUPER-SECRET-SIGNING-KEY-AT-LEAST-32-BYTES!",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        });
        var service = new JwtTokenService(opts, new SystemDateTimeProvider());

        var user = new User { FullName = "Test Admin", Email = "admin@test.local", MustChangePassword = false };
        var access = service.CreateAccessToken(user, [RoleCodes.Admin]);

        access.Token.Split('.').Should().HaveCount(3);
        access.ExpiresAtUtc.Should().BeAfter(DateTime.UtcNow.AddMinutes(10));

        var raw = service.GenerateSecureToken();
        service.HashToken(raw).Should().Be(service.HashToken(raw));
        service.HashToken(raw).Should().NotBe(raw);
    }

    [Theory]
    [InlineData(new[] { RoleCodes.SuperAdmin }, "/super-admin")]
    [InlineData(new[] { RoleCodes.Admin }, "/dashboard")]
    [InlineData(new[] { RoleCodes.Accountant }, "/fees")]
    [InlineData(new[] { RoleCodes.Teacher }, "/teacher/home")]
    [InlineData(new[] { RoleCodes.Student }, "/student/home")]
    [InlineData(new[] { RoleCodes.Parent }, "/parent/home")]
    public void AuthRedirectHelper_MapsRolesToExpectedLandingRoutes(string[] roles, string expected)
    {
        AuthRedirectHelper.GetLandingPath(roles).Should().Be(expected);
    }
}
