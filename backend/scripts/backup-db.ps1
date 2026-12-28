# Daily database backup script for ClassDesk (Windows PowerShell)
param(
    [string]$Provider = "Sqlite",
    [string]$BackupDir = ".\backups",
    [string]$SqlitePath = ".\src\ClassDesk.Api\classdesk_dev.db",
    [string]$PostgresUrl = $env:DATABASE_URL
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
$timestamp = Get-Date -Format "yyyyMMdd_HHmmss"

switch ($Provider.ToLower()) {
    "sqlite" {
        if (-not (Test-Path $SqlitePath)) { throw "SQLite DB not found at $SqlitePath" }
        $dest = Join-Path $BackupDir "classdesk_$timestamp.db"
        Copy-Item $SqlitePath $dest
        Write-Host "SQLite backup saved to $dest"
    }
    "postgresql" {
        if (-not $PostgresUrl) { throw "Set -PostgresUrl or DATABASE_URL env var." }
        $dest = Join-Path $BackupDir "classdesk_$timestamp.sql"
        pg_dump "$PostgresUrl" -f "$dest"
        Write-Host "PostgreSQL backup saved to $dest"
    }
    default {
        throw "Unsupported provider '$Provider'. Use Sqlite or PostgreSql."
    }
}
