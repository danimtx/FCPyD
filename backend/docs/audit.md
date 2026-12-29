# Documentación de Endpoints — Módulo 4: Auditoría de Reseteos (`/api/v1/audit`)

## 1. `GET /api/v1/audit/password-resets`

- **Permisos:** Solo `ADMINISTRADOR` (modo solo lectura; sin reseteo manual).
- **Query Params:**
  - `from` / `to` *(opcional, ISO date `YYYY-MM-DD`)*
  - `completed` *(opcional, bool)*
  - `pageSize` *(opcional, default `25`, máx. `100`)*
  - `pageToken` *(opcional, Base64URL opaco)*
- **Devuelve (`200 OK`):** `{ items: [{ id, userId, ci, complement, fullName, emailUsed, originIp, completed, requestedAt, completedAt }], pageSize, nextPageToken, hasMore }`.
- **Errores:** `400 VALIDACION_FALLIDA` (`pageToken`, `pageSize` o rango de fechas inválido), `401 NO_AUTENTICADO`, `403 SIN_PERMISOS`.
