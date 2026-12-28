# ClassDesk — Smart Class Management System (v1.0)

Complete K-12 School Management System built with a **`.NET 11` Clean Architecture API** (database-agnostic EF Core, SQLite dev default), **React + Vite + TypeScript Admin Web** (Light & Dark premium theme), and mobile-ready REST + SignalR APIs for Android/iOS Flutter clients.

## Monorepo Layout
- `/backend` — `.NET 11` ASP.NET Core Web API (`Domain`, `Application`, `Infrastructure`, `Api`, `UnitTests`, `IntegrationTests`, `scripts/`)
- `/admin-web` — React 18 + Vite 6 + TypeScript + Tailwind v4 + TanStack Query + Recharts admin & accountant panel
- `/mobile-app` — Placeholder README ready for Flutter once installed on `PATH`
- `/docs` — [architecture.md](docs/architecture.md), [er-diagram.md](docs/er-diagram.md), [api-conventions.md](docs/api-conventions.md), [deployment.md](docs/deployment.md)

## Quick Start

### 1. Run Backend API (`http://localhost:5000`)
```powershell
cd backend
dotnet run --project src/ClassDesk.Api --urls http://localhost:5000
```
- Interactive API docs (Scalar): `http://localhost:5000/scalar/v1`
- OpenAPI JSON: `http://localhost:5000/openapi/v1.json`

### 2. Run Admin Web (`http://localhost:5173`)
```powershell
cd admin-web
npm install
npm run dev -- --port 5173
```

### 3. Run Automated Tests & Builds
```powershell
cd backend
dotnet test

cd ../admin-web
npm run build
```

## Demo Seed Accounts (Password: `Password@123`)
| Role | Email | Phone |
| --- | --- | --- |
| Super Admin / Admin | `admin@classdesk.school` | `+919800000001` |
| Accountant | `accountant@classdesk.school` | `+919800000002` |
| Teachers (3) | `teacher1@classdesk.school` .. `teacher3@classdesk.school` | `+919800000101` .. `103` |
| Students (30) | `student1@classdesk.school` .. `student30@classdesk.school` | `+919810000001` .. `030` |
| Parents (2, `parent1` has 2 siblings) | `parent1@classdesk.school`, `parent2@classdesk.school` | `+919830000001` .. `002` |

## Completed Phases (1–9)
- **Phase 1**: Monorepo, `.NET 11` Clean Architecture, DB-agnostic EF Core schema, JWT + refresh rotation + reuse detection, forced first-login password change, RBAC, SignalR, seed data.
- **Phase 2**: Premium Admin Web shell, light/dark mode, academic-year switcher, academic setup, promotion, students/teachers CRUD, photo upload, Excel/CSV bulk import with dry-run report & export.
- **Phase 3**: Weekly timetable (teacher/section/room clash blocking + **leave substitutions**), dual-mode attendance (Daily & Period-Wise), lock window, low-attendance alerts, and **60s rotating QR attendance** over SignalR.
- **Phase 4**: Homework (file upload, late detection, grading), targeted Notices with read receipts, Academic Calendar, Study Material, and Leave Requests (approval auto-marks `Leave`).
- **Phase 5**: Exam Types, configurable Grade Scale, bulk marks entry, competition ranks, progress charts, and **`QuestPDF` Report Cards** (single & whole-class PDF).
- **Phase 6**: Online Exams (Question Bank, immutable snapshots, Admin approval, **server-controlled timer**, deterministic shuffle, offline sync, anti-cheat violations + auto-submit, auto-submit sweep job, manual grading, analytics, auto-sync to Marks).
- **Phase 7**: Fees & Payments (integer paise, fee heads/structures, idempotent invoices, Razorpay test mode + HMAC verify + idempotent webhook, offline entries, **Maker-Checker discounts & refunds**, `QuestPDF` receipts, defaulters, reminders, Excel/PDF reports).
- **Phase 8**: Executive Analytics Dashboard (date-range presets, SQL `GroupBy` aggregations across every module), live **`Ctrl+K` / `⌘K` Global Search**, Reports Hub, Audit Log Viewer, Settings & JSON backup export, daily backup scripts, lazy route code-splitting.
- **Phase 9**: Device-token push API & live Notification Bell, scheduled deduplicated homework/fee reminder sweep job, multi-child **Parent Portal** APIs with ownership enforcement, and [docs/deployment.md](docs/deployment.md).
