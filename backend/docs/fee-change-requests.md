# Documentación de Endpoints — Módulo 4: Solicitudes de Cambio de Cuota

> **IDs:** `requestId` y `memberId` son `Guid` (`UUID`).  
> **Paginación:** por cursor/token Base64URL (`pageSize`, `pageToken`, `nextPageToken`, `hasMore`).

---

## Portal del Socio (`/api/v1/portal/fee-change-requests`, rol `SOCIO`)

### 1. `GET /api/v1/portal/fee-change-requests`
- **Query Params:** `pageSize` (default `25`, máx. `100`), `pageToken`.
- **Devuelve (`200 OK`):** historial paginado por token de las solicitudes del socio.

### 2. `POST /api/v1/portal/fee-change-requests`
- **Recibe (`application/json`):** `{ requestedFee (>= 100.00, distinta a cuota actual), effectiveYear, effectiveMonth, phone (obligatorio si socios.telefono_cifrado es null) }`.
- **Devuelve (`201 Created`):** solicitud en estado `PENDIENTE` con `changeType` inferido (`INCREMENTO` | `DISMINUCION`).
- **Errores:** `400 VALIDACION_FALLIDA`, `400 CUOTA_SOLICITADA_IGUAL_ACTUAL`, `400 TELEFONO_REQUERIDO`, `409 SOLICITUD_CUOTA_PENDIENTE_EXISTENTE`, `409 SOCIO_SIN_AFILIACION_ACTIVA`.

### 3. `DELETE /api/v1/portal/fee-change-requests/{requestId}`
- **Devuelve (`200 OK`):** `{ "message": "Solicitud de cambio de cuota cancelada correctamente." }` (pasa a `CANCELADA`).
- **Errores:** `404 SOLICITUD_CUOTA_NO_ENCONTRADA`, `409 SOLICITUD_CUOTA_YA_PROCESADA`.

---

## Administración (`/api/v1/fee-change-requests`)

### 4. `GET /api/v1/fee-change-requests`
- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Query Params:** `status` (`PENDIENTE` | `APROBADA` | `RECHAZADA` | `CANCELADA`), `pageSize`, `pageToken`.
- **Devuelve (`200 OK`):** bandeja paginada por token con datos descifrados del socio.

### 5. `POST /api/v1/fee-change-requests/{requestId}/approve`
- **Permisos:** `ADMINISTRADOR`.
- **Recibe (`application/json`):** `{ "adminObservation": "..." }` *(opcional)*.
- **Devuelve (`200 OK`):** solicitud en estado `APROBADA` con `applied: false` (aplicada por el Worker en `(effectiveYear, effectiveMonth)`).
- **Errores:** `404 SOLICITUD_CUOTA_NO_ENCONTRADA`, `409 SOLICITUD_CUOTA_YA_PROCESADA`.

### 6. `POST /api/v1/fee-change-requests/{requestId}/reject`
- **Permisos:** `ADMINISTRADOR`.
- **Recibe (`application/json`):** `{ "adminObservation": "..." }` *(obligatoria)*.
- **Devuelve (`200 OK`):** solicitud en estado `RECHAZADA`.
- **Errores:** `400 VALIDACION_FALLIDA`, `404 SOLICITUD_CUOTA_NO_ENCONTRADA`, `409 SOLICITUD_CUOTA_YA_PROCESADA`.
