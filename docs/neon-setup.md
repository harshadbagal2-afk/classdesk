# Connecting ClassDesk to Free Neon PostgreSQL (3-Minute Setup)

ClassDesk's `.NET 11` backend now natively supports **Neon Serverless PostgreSQL** with:
- Direct copy-paste support for Neon's `postgresql://...` URI (no manual conversion needed)
- Automatic cold-start retry (`EnableRetryOnFailure` — handles Neon's ~1s wake-up cleanly)
- Idle-aware background jobs (`OnlySweepWhenActive = true`) so Neon sleeps after 5 minutes of inactivity and stays well inside the **100 free compute-hours/month** limit

---

## Step 1 — Create Your Free Neon Database
1. Go to [https://console.neon.tech](https://console.neon.tech) and sign up free (Google / GitHub — no credit card required).
2. Click **New Project**:
   - **Project name:** `classdesk`
   - **Postgres version:** `17` (default)
   - **Region:** **AWS Asia Pacific (Singapore — `ap-southeast-1`)** *(closest Neon region to India)*
3. Click **Create project**.
4. In the **Connection Details** popup, keep **Pooled connection** checked (`-pooler` in hostname) and copy the connection string. It looks like:
   ```text
   postgresql://neondb_owner:YOUR_PASSWORD@ep-xxxx-pooler.ap-southeast-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require
   ```

---

## Step 2 — Connect ClassDesk Backend to Neon

Pick **either** option below:

### Option A — Quick PowerShell Run (Keeps Secrets Out of Git)
```powershell
cd "c:\harshad\harshad new project\class-management\backend"
$env:Database__Provider = "PostgreSql"
$env:ConnectionStrings__DefaultConnection = "postgresql://neondb_owner:YOUR_PASSWORD@ep-xxxx-pooler.ap-southeast-1.aws.neon.tech/neondb?sslmode=require"
dotnet run --project src/ClassDesk.Api --urls http://localhost:5000
```

### Option B — Save Locally with `.NET User Secrets` (Best for Local Dev)
```powershell
cd "c:\harshad\harshad new project\class-management\backend\src\ClassDesk.Api"
dotnet user-secrets init
dotnet user-secrets set "Database:Provider" "PostgreSql"
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "postgresql://neondb_owner:YOUR_PASSWORD@ep-xxxx-pooler.ap-southeast-1.aws.neon.tech/neondb?sslmode=require"
```
Then simply run `dotnet run --project src/ClassDesk.Api --urls http://localhost:5000` anytime — ClassDesk will automatically use your Neon database without storing your password in `appsettings.json`!

---

## Step 3 — First Startup (Automatic Tables & Demo Data)
On the first start against an empty Neon database, ClassDesk automatically:
1. Creates all tables, composite multi-tenant unique indexes, and `ON DELETE RESTRICT` foreign keys.
2. Seeds the Platform Super Admin (`superadmin@classdesk.school`) and both demo institutes (`ClassDesk Public School` + `Bright Minds Coaching`), password `Password@123`.
3. Logs: `ClassDesk multi-tenant demo seed completed successfully`.

You can open **Neon Console → Tables** to inspect every live table immediately!
