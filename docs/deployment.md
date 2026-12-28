# ClassDesk — Production Deployment & Database-Switching Guide

## 1. Choosing & Switching the Final Database Engine
ClassDesk uses a **provider-agnostic EF Core 11 model**. Currently `Sqlite` is enabled for zero-setup development.

### To switch to PostgreSQL (Recommended for production)
1. Install the EF Core provider:
   ```powershell
   cd backend
   dotnet add src/ClassDesk.Infrastructure package Npgsql.EntityFrameworkCore.PostgreSQL
   ```
2. Update `Database:Provider` in `appsettings.json` / `.env`:
   ```env
   Database__Provider=PostgreSql
   ConnectionStrings__DefaultConnection=Host=postgres;Port=5432;Database=classdesk;Username=classdesk;Password=STRONG_PASSWORD
   ```
3. In `backend/src/ClassDesk.Infrastructure/DependencyInjection.cs`, replace the `NotSupportedException` inside `case "postgresql":` with:
   ```csharp
   options.UseNpgsql(connectionString, sql => sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName));
   ```
4. Generate initial migrations & apply:
   ```powershell
   dotnet ef migrations add InitialCreate --project src/ClassDesk.Infrastructure --startup-project src/ClassDesk.Api
   dotnet ef database update --project src/ClassDesk.Infrastructure --startup-project src/ClassDesk.Api
   ```
*(The exact same pattern applies to `SqlServer` via `Microsoft.EntityFrameworkCore.SqlServer` or `MySql` via `Pomelo.EntityFrameworkCore.MySql`.)*

## 2. Required Production Environment Variables
Copy `.env.example` to `.env` and set **strong secrets** (never commit `.env`):
- `Jwt__SigningKey`: random 64+ character secret.
- `Cors__AllowedOrigins__0`: your Admin Web HTTPS domain (e.g. `https://admin.yourschool.edu.in`).
- `Payments__Provider`: switch from `Mock` to live Razorpay gateway implementation with `RazorpayKeyId`, `RazorpayKeySecret`, and `WebhookSecret`.
- `Firebase__CredentialsPath`: path to Firebase Admin service-account JSON for live FCM push delivery.
- `Storage__LocalBasePath`: persistent mounted volume (or swap `IFileStorageService` to S3/Azure Blob/Firebase Storage).

## 3. Running with Docker Compose
Uncomment your chosen DB service (`postgres` or `sqlserver`) in `docker-compose.yml`, then run:
```bash
docker compose up -d --build
```
Expose behind Nginx/Caddy/Cloudflare with HTTPS/TLS termination and set `Database__AutoMigrate=false` if running migrations from CI/CD.

## 4. Daily Backups
Schedule the included backup scripts via cron (Linux) or Task Scheduler (Windows):
- Windows: `backend/scripts/backup-db.ps1`
- Linux: `backend/scripts/backup-db.sh`

## 5. Flutter Mobile App Integration Checklist (when Flutter is installed)
All backend APIs are live and documented at `/openapi/v1.json` & `/scalar/v1`:
- **Auth**: `/api/v1/auth/login`, `/refresh`, `/logout`, `/logout-all`, `/change-password`, `/me`
- **Student tabs**: Home (`/dashboard` subset / `/notices/my`), Timetable (`/timetable/my`, `/timetable/today`), Attendance (`/attendance/my-summary`, `/attendance/qr/check-in`), Homework (`/homework`, `/submit`), Exams (`/exams/my`, `/start`, `/answer`, `/sync`, `/violation`, `/submit`), More (`/marks/my-results`, `/fees/my-fees`, `/materials`, `/leaves`)
- **Teacher tabs**: Home, Attendance (`/session`, `/sessions`, `/sessions/{id}/qr`), Homework, Exams (`/questions`, `/exams`, `/attempts`, `/grade`), Notices
- **Parent**: `/api/v1/parent/children`, `/{id}/attendance`, `/{id}/marks`, `/{id}/fees`, and Razorpay order/verify
- **Push & Anti-cheat**: Register FCM token via `POST /api/v1/notifications/device-tokens`; enable Android `FLAG_SECURE` + iOS screenshot-detection listener posting to `/api/v1/exams/attempts/{id}/violation`.
- **SignalR**: Connect to `/hubs/classdesk?access_token=<JWT>` for live QR attendance check-ins and live exam violation alerts.

## 6. Security Checklist Before Go-Live
- [ ] Replace dev `Jwt__SigningKey` and disable `devResetToken` exposure (`ASPNETCORE_ENVIRONMENT=Production`).
- [ ] Configure real SMTP/SMS/FCM provider implementations.
- [ ] Run `dotnet list package --vulnerable` and pin any transitive advisories (e.g. `Microsoft.Bcl.Cryptography`).
- [ ] Enable automated daily DB backups + test restoring from a backup.
- [ ] Restrict public traffic to HTTPS only.
