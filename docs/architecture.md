# ClassDesk — Architecture Notes

- **Institution**: K-12 School (single campus, up to 2,000 students).
- **Backend**: `.NET 11` ASP.NET Core Web API with Clean Architecture (`Domain`, `Application`, `Infrastructure`, `Api`).
- **ORM / Database**: EF Core `11.0.1`, provider-agnostic via `Database:Provider` (`Sqlite` for Phase 1 dev; `PostgreSql`, `SqlServer`, or `MySql` pluggable once chosen).
- **Money & Time**: All currency stored as `long` integer minor units (INR paise); all timestamps stored in UTC.
- **Enums & Soft Delete**: Enums stored as readable strings; soft-delete query filters globally applied; cascade delete restricted by default.
- **Security**: BCrypt hashing, short-lived JWT access tokens + rotating SHA-256-hashed refresh tokens with reuse-attack detection, forced first-login password change middleware, rate limiting on auth/payment routes, RBAC policies, correlation IDs, security headers, and audit logging.
- **Enhancements baked into the model**:
  - `TimetableSubstitution` for covering teachers on approved leave.
  - Maker-Checker approval fields on `Discount` and `Refund`.
  - SignalR hub (`/hubs/classdesk`) for real-time exam monitoring and QR attendance feeds.
  - Dual attendance mode (`DAILY`, `PERIOD_WISE`, or `BOTH`) via `attendance.mode` setting.
