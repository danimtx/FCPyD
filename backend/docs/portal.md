# Documentación de Endpoints — Módulo 4: Portal del Socio (`/api/v1/portal`)

> **Permisos:** Exclusivamente rol `SOCIO`. La identidad se deriva únicamente del claim `sub` (`Guid`) del JWT y opera siempre sobre la **afiliación activa** (nunca expone afiliaciones cerradas anteriores).

---

## 1. `GET /api/v1/portal/me`
- **Devuelve (`200 OK`):** perfil descifrado (`memberId`, `ci`, `complement`, `firstName`, `lastName`, `email`, `phone` opcional), `monthlyFee`, `activeAffiliation` y `currentFiscalYearSummary` a 2 decimales.
- **Errores:** `401 NO_AUTENTICADO`, `403 SIN_PERMISOS`, `404 SOCIO_NO_ENCONTRADO`, `409 SOCIO_SIN_AFILIACION_ACTIVA`.

## 2. `GET /api/v1/portal/fiscal-years`
- **Devuelve (`200 OK`):** `{ items: [{ fiscalYearId, code, startDate, endDate, isClosed, requiresMemberSignatureOnCertificate }] }`.
- **Errores:** `401 NO_AUTENTICADO`, `403 SIN_PERMISOS`, `409 SOCIO_SIN_AFILIACION_ACTIVA`.

## 3. `GET /api/v1/portal/kardex`
- **Query Params:** `fiscalYearId` (long opcional, defecto gestión activa), `pageSize` (default `50`, máx. `100`), `pageToken` (Base64URL opaco).
- **Devuelve (`200 OK`):** `{ memberId, affiliationId, fiscalYearCode, summary, items, pageSize, nextPageToken, hasMore }`.
- **Errores:** `400 VALIDACION_FALLIDA`, `404 GESTION_NO_ENCONTRADA`, `409 CERTIFICADO_SIN_MOVIMIENTOS`.

> Ver también solicitudes de cambio de cuota del socio en [fee-change-requests.md](./fee-change-requests.md).
