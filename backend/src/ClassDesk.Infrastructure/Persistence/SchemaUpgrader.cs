using System.Data;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClassDesk.Infrastructure.Persistence;

/// <summary>
/// Small, idempotent schema upgrades for databases created with <c>EnsureCreated</c> (no EF migrations yet).
/// <c>EnsureCreated</c> never alters an existing database, so columns added to the model after the
/// database file was first created are added here. Every step checks before it changes anything,
/// so running it on every startup is safe.
/// </summary>
public static class SchemaUpgrader
{
    public static async Task UpgradeAsync(AppDbContext db, ILogger logger, CancellationToken ct = default)
    {
        if (!db.Database.IsSqlite()) return;

        // Whole tables added later (e.g. LiveSessions for video meetings and online classes).
        await CreateMissingTablesAsync(db, logger, ct);

        await AddColumnIfMissingAsync(db, logger, "Tenants", "InstituteType", "TEXT NOT NULL DEFAULT 'School'", async () =>
        {
            // The bundled demo coaching institute should read as a coaching class straight away.
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE \"Tenants\" SET \"InstituteType\" = 'Coaching' WHERE \"Code\" = 'BRIGHT' AND \"Name\" = 'Bright Minds Coaching'", ct);
        }, ct);

        // Study material: teachers choose whether students may download (existing items stay downloadable).
        await AddColumnIfMissingAsync(db, logger, "StudyMaterials", "AllowDownload", "INTEGER NOT NULL DEFAULT 1", null, ct);

        // Features the platform owner switched on/off per institute (empty = every feature in its default state).
        await AddColumnIfMissingAsync(db, logger, "Tenants", "ModuleSettings", "TEXT NULL", null, ct);
    }

    private static async Task AddColumnIfMissingAsync(
        AppDbContext db, ILogger logger, string table, string column, string definition,
        Func<Task>? afterAdd, CancellationToken ct)
    {
        if (await ColumnExistsAsync(db, table, column, ct)) return;

        // Table/column names are compile-time constants above, never user input.
#pragma warning disable EF1002
        await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {definition}", ct);
#pragma warning restore EF1002
        logger.LogInformation("Schema upgrade: added {Table}.{Column}", table, column);
        if (afterAdd is not null) await afterAdd();
    }

    /// <summary>
    /// Creates the tables of the model that the database doesn't have yet, with their indexes, using the same
    /// SQL that <c>EnsureCreated</c> uses for a new database. Tables that already exist are never touched.
    /// </summary>
    private static async Task CreateMissingTablesAsync(AppDbContext db, ILogger logger, CancellationToken ct)
    {
        var existing = await ExistingTablesAsync(db, ct);
        var missing = db.Model.GetEntityTypes()
            .Select(e => e.GetTableName())
            .OfType<string>()
            .Where(t => !existing.Contains(t))
            .Distinct()
            .ToList();
        if (missing.Count == 0) return;

        var statements = Regex.Split(db.Database.GenerateCreateScript(), @";\s*(?:\r?\n|$)")
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();

        var conn = db.Database.GetDbConnection();
        var wasClosed = conn.State != ConnectionState.Open;
        if (wasClosed) await conn.OpenAsync(ct);
        try
        {
            foreach (var table in missing)
            {
                var quoted = $"\"{table}\"";
                var create = statements.Where(s => s.StartsWith($"CREATE TABLE {quoted} (", StringComparison.Ordinal)).ToList();
                if (create.Count != 1)
                {
                    logger.LogWarning("Schema upgrade: no CREATE TABLE statement found for {Table}", table);
                    continue;
                }
                var indexes = statements.Where(s =>
                    Regex.IsMatch(s, $"^CREATE (UNIQUE )?INDEX \"[^\"]+\" ON {Regex.Escape(quoted)} ")).ToList();

                await using var tx = await conn.BeginTransactionAsync(ct);
                foreach (var sql in create.Concat(indexes))
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.Transaction = tx;
                    cmd.CommandText = sql;
                    await cmd.ExecuteNonQueryAsync(ct);
                }
                await tx.CommitAsync(ct);
                logger.LogInformation("Schema upgrade: created table {Table} ({IndexCount} indexes)", table, indexes.Count);
            }
        }
        finally
        {
            if (wasClosed) await conn.CloseAsync();
        }
    }

    private static async Task<HashSet<string>> ExistingTablesAsync(AppDbContext db, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        var wasClosed = conn.State != ConnectionState.Open;
        if (wasClosed) await conn.OpenAsync(ct);
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (await reader.ReadAsync(ct)) names.Add(reader.GetString(0));
            return names;
        }
        finally
        {
            if (wasClosed) await conn.CloseAsync();
        }
    }

    private static async Task<bool> ColumnExistsAsync(AppDbContext db, string table, string column, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        var wasClosed = conn.State != ConnectionState.Open;
        if (wasClosed) await conn.OpenAsync(ct);
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
            var result = await cmd.ExecuteScalarAsync(ct);
            return Convert.ToInt64(result) > 0;
        }
        finally
        {
            if (wasClosed) await conn.CloseAsync();
        }
    }
}
