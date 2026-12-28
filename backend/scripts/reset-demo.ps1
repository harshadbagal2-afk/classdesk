# Rebuilds the local ClassDesk database with fresh demo data (Windows PowerShell).
#
# Run it from the backend folder, with the backend stopped:
#   powershell -ExecutionPolicy Bypass -File .\scripts\reset-demo.ps1
#
# What it does:
#   1. Checks that the backend is stopped (it keeps the database file open while it runs).
#   2. Moves the current database and uploaded files to .\backups\before-demo-reset\
#      (this replaces the copy that an earlier reset left there).
#   3. Starts the backend with --Database:DemoData=Full. On a new, empty database this adds both demo
#      institutes (ClassDesk Public School and Bright Minds Coaching) with a full year of activity.
#      Dates are counted back from today, so run it on the day of a demo. When the console shows
#      "Now listening on", the demo is ready. Leave the window open; press Ctrl+C to stop the backend.
#
# Afterwards everyone has to sign in again. Every demo account uses the password Password@123.
param(
    [string]$ApiDir = ".\src\ClassDesk.Api",
    [string]$BackupDir = ".\backups\before-demo-reset",
    [string]$Urls = "http://localhost:5000"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path (Join-Path $ApiDir "ClassDesk.Api.csproj"))) {
    throw "Could not find $ApiDir\ClassDesk.Api.csproj. Run this script from the backend folder."
}

$db = Join-Path $ApiDir "classdesk_dev.db"
$uploads = Join-Path $ApiDir "uploads"

# A running backend holds the database open, so opening it on its own fails.
if (Test-Path $db) {
    try {
        $stream = [System.IO.File]::Open((Resolve-Path $db).Path, "Open", "ReadWrite", "None")
        $stream.Close()
    }
    catch {
        throw "The database is in use. Stop the backend first, then run this script again."
    }
}

# Keep one copy of what is there now, in case someone added their own entries.
if (Test-Path $BackupDir) { Remove-Item $BackupDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
Get-ChildItem $ApiDir -Filter "classdesk_dev.db*" | Move-Item -Destination $BackupDir
if (Test-Path $uploads) { Move-Item $uploads (Join-Path $BackupDir "uploads") }
Write-Host "The previous database and uploaded files were moved to $BackupDir"

Write-Host "Starting the backend with fresh demo data. It is ready when you see 'Now listening on'."
# dotnet prints some normal start-up messages on the error stream; they must not stop the script.
$ErrorActionPreference = "Continue"
dotnet run --project $ApiDir --urls $Urls -- --Database:DemoData=Full
