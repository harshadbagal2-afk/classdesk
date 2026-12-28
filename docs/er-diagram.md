# ClassDesk — ER Diagrams & Data Model Notes

See the detailed blueprint artifact for the full visual ER diagrams, or open this file in any Mermaid-capable viewer.

Key design invariants:
- All entities inherit `Id` (`Guid`, v7), `CreatedAtUtc`, and `UpdatedAtUtc` (stored as UTC).
- Soft delete (`IsDeleted`, `DeletedAtUtc`) applies via global EF Core query filters where history must be retained. Financial records are never hard-deleted.
- All currency values use `long` integer minor units (INR paise).
- All enums are stored as portable strings (no DB-specific enum types).
- All foreign keys default to `DeleteBehavior.Restrict`.
- Yearly student placement lives in `StudentEnrollment` (not directly on `Student`) to preserve history and support year-end promotion.
- Partial/advance/multi-invoice payments allocate through `PaymentAllocation`; gateway retries deduplicate via `WebhookEvent`.
- Maker-Checker approval fields live on `Discount` and `Refund`.
- `TimetableSubstitution` tracks teacher cover when staff are on approved leave.
