# ClassDesk API Conventions (`/api/v1`)

## Response Envelope
Every endpoint returns `ApiResponse<T>`:
```json
{
  "success": true,
  "data": { ... },
  "message": "Optional user-facing summary",
  "errors": null,
  "correlationId": "32-char-hex"
}
```
Errors return `success: false` with `errors: [{ "code": "...", "message": "...", "field": "..." }]`.

## Pagination
List endpoints accept `page` (1-based) and `pageSize` (clamped 1..100) and return `PagedResult<T>`: `items`, `page`, `pageSize`, `totalCount`, `totalPages`.

## Auth Headers
- Send `Authorization: Bearer <accessToken>` on protected endpoints.
- Access tokens expire in **15 minutes**; rotate refresh tokens via `POST /api/v1/auth/refresh`.
- Users created by Admin start with `mustChangePassword: true` and receive `403 AUTH_PASSWORD_CHANGE_REQUIRED` on all non-auth routes until they call `POST /api/v1/auth/change-password`.
