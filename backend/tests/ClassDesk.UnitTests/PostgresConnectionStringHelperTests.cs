using ClassDesk.Infrastructure.Persistence;
using FluentAssertions;
using Npgsql;

namespace ClassDesk.UnitTests;

public sealed class PostgresConnectionStringHelperTests
{
    [Fact]
    public void Normalize_ConvertsNeonUri_WithSslAndServerlessPoolDefaults()
    {
        const string neonUri =
            "postgresql://neondb_owner:p%40ss%23word@ep-cool-hill-123456-pooler.ap-southeast-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require";

        PostgresConnectionStringHelper.IsPostgresUri(neonUri).Should().BeTrue();

        var normalized = PostgresConnectionStringHelper.Normalize(neonUri);
        var parsed = new NpgsqlConnectionStringBuilder(normalized);

        parsed.Host.Should().Be("ep-cool-hill-123456-pooler.ap-southeast-1.aws.neon.tech");
        parsed.Port.Should().Be(5432);
        parsed.Database.Should().Be("neondb");
        parsed.Username.Should().Be("neondb_owner");
        parsed.Password.Should().Be("p@ss#word");
        parsed.SslMode.Should().Be(SslMode.Require);
        parsed.ChannelBinding.Should().Be(ChannelBinding.Require);
        parsed.ConnectionIdleLifetime.Should().Be(60);
        parsed.MaxPoolSize.Should().BeLessThanOrEqualTo(20);
    }

    [Fact]
    public void Normalize_PreservesStandardKeyValueConnectionString_AndEnforcesTlsOnNeonHost()
    {
        const string kv = "Host=ep-test.ap-southeast-1.aws.neon.tech;Database=neondb;Username=owner;Password=secret";

        PostgresConnectionStringHelper.IsPostgresUri(kv).Should().BeFalse();

        var normalized = PostgresConnectionStringHelper.Normalize(kv);
        var parsed = new NpgsqlConnectionStringBuilder(normalized);

        parsed.Host.Should().Be("ep-test.ap-southeast-1.aws.neon.tech");
        parsed.Database.Should().Be("neondb");
        parsed.SslMode.Should().Be(SslMode.Require);
    }
}
