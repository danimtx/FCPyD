# Plan de Trabajo Blindado Fase por Fase — Backend FCPyD (HUs de `victor`)

> **Alcance:** Exclusivamente las **9 Historias de Usuario (HUs)** asignadas a **`victor` (`Victor3070`)** en el proyecto **FCPYD** de Aloja Kanban (**29 endpoints REST** distribuidos en los Módulos 0, 1, 2 y 4).  
> **Fuera de alcance:** Las 6 HUs asignadas a `danimtx` (`FCPYD-7`, `FCPYD-8`, `FCPYD-9`, `FCPYD-10`, `FCPYD-14`, `FCPYD-15`).  
> **Registro de avance:** Al concluir cada fase se documenta lo realizado, archivos creados/modificados y resultados de `dotnet test` en `D:\scripts-csharp\FCPyD\docs.md`.

---

## 1. Blindajes de Ingeniería Incorporados (12 Puntos Críticos)

1. **Bloqueo estricto de `mustChangePassword` (`FCPYD-1`/`2`):** Middleware/política global que, si el claim `mustChangePassword == "true"`, permite únicamente `/api/v1/auth/first-login/*`, `/api/v1/auth/refresh` y `/api/v1/auth/logout`. A la inversa, `/auth/first-login/*` rechaza usuarios con `mustChangePassword == false`.
2. **Coincidencia exacta de correo en `first-login/complete` (`FCPYD-2`):** Validar que el `email` enviado coincida exactamente con `codigos_verificacion_otp.email_destino_cifrado` (normalizado) y re-verificar unicidad de `email_hash` dentro de la transacción ACID antes de guardar.
3. **Anti-enumeración + FK segura en `password-reset/send-otp` (`FCPYD-2`):** Insertar en `auditoria_reseteo_password` únicamente cuando el usuario existe, está activo, tiene correo verificado y coincide `email_hash`; en cualquier otro caso devolver `200 OK` genérico sin error FK. Jamás ejecutar llamadas HTTP a Brevo dentro de una transacción de BD abierta.
4. **Reset de `intentos_fallidos` al vencer lockout (`FCPYD-1`):** Si `bloqueado_hasta <= nowUtc`, limpiar `intentos_fallidos = 0` y `bloqueado_hasta = null` antes de evaluar el nuevo intento.
5. **Rate Limiting real detrás de Nginx (`Fase 0`):** Configurar `UseForwardedHeaders` (`X-Forwarded-For`, `X-Forwarded-Proto`) antes de `UseRateLimiter()` para que el límite por IP no agrupe a todos los socios bajo `127.0.0.1`.
6. **Caché de buscador solo de PII (`FCPYD-3`):** Cachear en memoria únicamente el índice de PII descifrada (`MemberId -> ci, complement, firstName, lastName, normalizedSearchText`) con TTL corto + invalidación en `POST`/`PUT /members`. Leer **siempre fresco de PostgreSQL** `monthlyFee`, `affiliationStatus`, `currentBalance` y `hasActiveContributionPause` para nunca quedar desactualizado frente al Worker o `danimtx`.
7. **Rotación atómica de `refreshToken` (`FCPYD-1`):** Actualizar con condición atómica `WHERE id = @id AND revocado = FALSE` (o `FOR UPDATE`) y verificar hash con `CryptographicOperations.FixedTimeEquals`.
8. **Bloqueo pesimista en solicitudes de cuota (`FCPYD-13`):** `SELECT ... FOR UPDATE` sobre `socios` al crear solicitud (impide doble `PENDIENTE` por doble clic) y sobre `solicitudes_cambio_cuota` al cancelar/aprobar/rechazar (impide carrera entre Socio y Admin).
9. **Traducción de `PostgresException 23505` (`Fase 0`):** Interceptar violaciones de unicidad en BD (`ci_hash`, `email_hash`) y mapearlas a `409 SOCIO_CI_DUPLICADO` / `409 EMAIL_EN_USO` en lugar de `500 ERROR_INTERNO`.
10. **Edge cases financieros y fórmulas exactas (`FCPYD-3`, `4`, `6`, `11`, `12`, `13`):**
    - `POST /contributions`: `amount` opcional con fallback a `socios.cuota_mensual` (mín. `100.00`) y validación de que `(periodYear, periodMonth)` pertenezca a la gestión abierta.
    - `POST /withdrawals/final`: rechazar con `400 SALDO_INSUFICIENTE` si `saldo_actual <= 0.00`.
    - `POST /rejoin`: inspeccionar siempre la última afiliación (`ORDER BY numero_afiliacion DESC LIMIT 1`).
    - `GET /members/{memberId}/kardex`: `OPERADOR` no puede consultar afiliaciones históricas no activas (`403 SIN_PERMISOS`); verificar que `affiliationId` pertenezca al `memberId` (`404`).
    - Resúmenes financieros:
      - `FCPYD-3` (`GET /members/{id}`): `netSavingsThisYear` = aportes + retiros + extornos de aporte de la gestión actual; `interestEarnedThisYear` = intereses + extornos de interés de la gestión actual; `accumulatedBalance` = `afiliacion.saldo_actual`.
      - `FCPYD-11` (`GET /members/{id}/kardex`): `openingBalance` = `saldo_anterior` del primer asiento de esa gestión (o `saldo_resultante` del último asiento de gestiones previas, o `0.00`); `totalContributions`, `totalInterest`, `totalSurplus`, `totalDiscounts`, `totalWithdrawals` y `currentBalance` del cierre/estado de la gestión.
      - `FCPYD-12` (`GET /portal/me`): `interestEarned`, `surplusEarned`, `accumulatedBalance` y `netSavings = accumulatedBalance - interestEarned - surplusEarned` (cuadra exacto al centavo).
    - `POST /portal/fee-change-requests`: validar que `(effectiveYear, effectiveMonth)` sea mes actual o futuro en `America/La_Paz` y validar formato de `phone` (7–15 dígitos/caracteres telefónicos válidos).
11. **Trampas técnicas de `Npgsql` / `EF Core` / Cursor (`Fase 0`):**
    - `pausas_aportes.periodos` (`JSONB`): serialización estricta `camelCase` (`{"year":2026,"month":7}`) con `ValueConverter` + `ValueComparer`.
    - `TIMESTAMPTZ`: solo `DateTime` con `DateTimeKind.Utc` estricto.
    - `Guid.CreateVersion7()` generado en Dominio con `.ValueGeneratedNever()` en EF Core.
    - `CursorTokenSerializer` con discriminador `kind` (`"members"`, `"kardex"`, `"audit_reset"`, `"fee_requests"`) para rechazar tokens cruzados entre endpoints con `400 VALIDACION_FALLIDA`.
    - Zona horaria `America/La_Paz` con fallback seguro a `"SA Western Standard Time"` en Windows.
12. **Tests unitarios de criptografía (`FCPYD-1`):** Referenciar `Fcpyd.Infrastructure` desde `Fcpyd.Application.Tests` para probar directamente `BcryptPasswordHasher`, `AesGcmPiiEncryptionService`, `HmacBlindIndexService` y `Sha256TokenHashService` con `dotnet test` 100% en verde.

---

## 2. Resumen de Fases y HUs Asignadas

| Fase | HU | Módulo | Prioridad | Endpoints | Documentación (`backend/docs/`) |
| :---: | :--- | :---: | :---: | :---: | :--- |
| **Fase 0** | Preparación, Sync `develop` y Base Transversal | Base | Crítica | — | — |
| **Fase 1** | **FCPYD-1** — Auth JWT, Refresh, Logout y Cifrado PII | M0 | `high` | 3 | `auth.md` |
| **Fase 2** | **FCPYD-2** — Primer Ingreso Condicional y Reset OTP (Brevo) | M0 | `high` | 4 | `auth.md` |
| **Fase 3** | **FCPYD-3** — Padrón, Buscador PII, Ficha y Afiliaciones | M1 | `high` | 3 | `members.md` |
| **Fase 4** | **FCPYD-4** — Alta de Socio, Edición y Reingreso | M1 | `high` | 3 | `members.md` |
| **Fase 5** | **FCPYD-5** — Pausas de Aportes Automáticos | M1 | `medium` | 3 | `members.md` |
| **Fase 6** | **FCPYD-6** — Aporte Manual, Retiro Parcial y Retiro Definitivo | M2 | `high` | 3 | `kardex.md` |
| **Fase 7** | **FCPYD-11** — Consultas Kardex por Token y Resumen Mensual RRHH | M2 | `high` | 2 | `kardex.md` |
| **Fase 8** | **FCPYD-12** — Portal del Socio y Auditoría de Reseteos | M4 | `high` | 4 | `portal.md`, `audit.md` |
| **Fase 9** | **FCPYD-13** — Solicitudes de Cambio de Cuota (Socio y Admin) | M4 | `high` | 6 | `fee-change-requests.md` |

---

## 3. Desarrollo Detallado Fase por Fase

### Fase 0 — Sincronización `develop` y Base Transversal
- Checkout de rama `develop` sincronizada con `origin/develop`.
- Paquetes NuGet:
  - `Fcpyd.Infrastructure`: `Npgsql.EntityFrameworkCore.PostgreSQL`, `BCrypt.Net-Next`, `System.IdentityModel.Tokens.Jwt`, `Microsoft.Extensions.Caching.Memory`, `Microsoft.Extensions.Http`, `Microsoft.Extensions.Options`.
  - `Fcpyd.Api`: `Microsoft.AspNetCore.Authentication.JwtBearer`.
  - `Fcpyd.Application.Tests`: referencia a `Fcpyd.Infrastructure` + `Moq`.
- `Fcpyd.Domain`:
  - Value Objects: `CarnetIdentidad`, `Money`, `PausePeriod`.
  - Enums: `UserRole`, `AffiliationStatus`, `KardexMovementType`, `ContributionPauseType`, `OtpPurpose`, `FeeChangeType`, `FeeChangeRequestStatus`.
  - Entidades mapeadas exactamente a `01_schema.sql`: `User`, `RefreshToken`, `OtpVerificationCode`, `PasswordResetAudit`, `Member`, `Affiliation`, `ContributionPause`, `FiscalYear`, `KardexMovement`, `FeeChangeRequest`.
  - Nuevos errores de catálogo requeridos por tus HUs:
    - `ErrorCatalog.Kardex`: `DuplicatePeriodContribution`, `PartialWithdrawalExceedsBalance`.
    - `ErrorCatalog.FiscalYears`: `NotFound`, `Closed`.
    - `ErrorCatalog.Documents`: `CertificateWithoutMovements`.
    - `ErrorCatalog.FeeChangeRequests`: `NotFound`, `PendingRequestExists`, `RequestedFeeEqualsCurrent`, `AlreadyProcessed`, `PhoneRequired`.
- `Fcpyd.Application`:
  - `CursorTokenSerializer` (Base64URL opaco con discriminador `kind`) + `CursorPagedResponse<T>`.
  - Puertos transversales: `IUnitOfWork`, `IDateTimeProvider`, `ICurrentUserService`.
- `Fcpyd.Infrastructure`:
  - `FcpydDbContext` + configuraciones Fluent API (`snake_case`, `UUID`, `NUMERIC(18,2)`, `NUMERIC(8,4)`, `NUMERIC(12,8)`, `JSONB` `camelCase`, `ValueGeneratedNever` en `Guid`), `UnitOfWork` (con traducción de `PostgresException 23505`), `SystemDateTimeProvider` (`America/La_Paz` con fallback), `DependencyInjection.cs`, `AdminSeeder`.
- `Fcpyd.Api`:
  - `Program.cs`: `UseForwardedHeaders`, `ExceptionHandlingMiddleware`, `InvalidModelStateResponseFactory` (`400 VALIDACION_FALLIDA`), `JwtBearerEvents` (`401`/`403` en formato `ErrorResponse`), `RateLimiterOptions.OnRejected` (`429 DEMASIADAS_PETICIONES`), middleware `MustChangePasswordMiddleware`, `CurrentUserService`.

### Fase 1 (`FCPYD-1`) — Módulo 0: Auth JWT, Refresh Token, Logout y Cifrado PII
- Endpoints: `POST /api/v1/auth/login`, `POST /api/v1/auth/refresh`, `POST /api/v1/auth/logout`.
- Cripto: `BcryptPasswordHasher` (WF=12), `AesGcmPiiEncryptionService` (12B nonce + 16B tag), `HmacBlindIndexService` (`HMAC-SHA256`), `Sha256TokenHashService` (`FixedTimeEquals`), `JwtTokenGenerator` (HS256 15 min + Refresh 64B 7 días).
- Lockout 15 min tras 5 fallos (reseteando al vencer), rotación atómica de refresh token, rate limit por IP (10/min login, 20/min refresh).
- Docs: `backend/docs/auth.md` + Tests unitarios completos (cripto + casos de uso).

### Fase 2 (`FCPYD-2`) — Módulo 0: Primer Ingreso Condicional y Recuperación con OTP (Brevo)
- Endpoints: `POST /api/v1/auth/first-login/send-otp`, `POST /api/v1/auth/first-login/complete`, `POST /api/v1/auth/password-reset/send-otp`, `POST /api/v1/auth/password-reset/confirm`.
- `BrevoEmailService` (`HttpClient` hacia API v3 Brevo, fuera de transacción BD) + `OtpService` con UPSERT en fila única `(usuario_id, proposito)`, validez 2 min, cooldown 2 min, máx. 3/hora, máx. 5 intentos, `usado = true`, validación de correo destino en `first-login/complete`, revocación total de `refresh_tokens` en reset/cambio y auditoría en `auditoria_reseteo_password` con respuesta anti-enumeración.
- Docs: actualizar `backend/docs/auth.md` + Tests unitarios completos.

### Fase 3 (`FCPYD-3`) — Módulo 1: Padrón, Buscador PII, Ficha Resumen y Afiliaciones
- Endpoints: `GET /api/v1/members`, `GET /api/v1/members/{id}`, `GET /api/v1/members/{id}/affiliations`.
- `MemberSearchCacheService` (solo PII descifrada + TTL + invalidación; saldos/estados/pausas frescos desde BD), búsqueda insensible a mayúsculas/acentos (`FormD`), paginación por token (`pageToken`/`pageSize` máx 100), `userId`/`memberId`/`affiliationId` como `Guid`, `phone` descifrado opcional, resumen financiero a 2 decimales y ciclos históricos con `isRecoverable`.
- Docs: `backend/docs/members.md` + Tests unitarios completos.

### Fase 4 (`FCPYD-4`) — Módulo 1: Alta de Socio Nuevo, Edición y Reingreso
- Endpoints: `POST /api/v1/members`, `PUT /api/v1/members/{id}`, `POST /api/v1/members/{id}/rejoin`.
- `RejoinValidator` en Dominio (`RECOVERY >= 50%` vs `NEW_AFFILIATION` cerrando anterior definitivamente). Alta ACID con `APORTE_INICIAL` (defecto 150.00), `phone` opcional cifrado, `email_verificado = true`, `debe_cambiar_clave = true`. `PUT` restringe `ci`/`complement`/`email` solo a `ADMINISTRADOR` (`403`), nunca modifica `monthlyFee`/saldos. Invalidación de caché PII tras commit.
- Docs: actualizar `backend/docs/members.md` + Tests unitarios completos.

### Fase 5 (`FCPYD-5`) — Módulo 1: Pausas de Aportes Automáticos
- Endpoints: `GET /api/v1/members/{id}/contribution-pauses`, `POST /api/v1/members/{id}/contribution-pauses`, `DELETE /api/v1/members/{id}/contribution-pauses/{pauseId}`.
- Soporta `FROM_DATE_INDEFINITE` y `SPECIFIC_PERIODS` (JSONB `camelCase`), exige afiliación `ACTIVA` (`409`), nunca desactiva cuenta ni frena intereses, `DELETE` marca `activo = false` (`404 PAUSA_NO_ENCONTRADA`).
- Docs: actualizar `backend/docs/members.md` + Tests unitarios completos.

### Fase 6 (`FCPYD-6`) — Módulo 2: Aporte Manual, Retiro Parcial y Retiro Definitivo
- Endpoints: `POST /api/v1/members/{memberId}/contributions`, `POST /api/v1/members/{memberId}/withdrawals/partial`, `POST /api/v1/members/{memberId}/withdrawals/final`.
- Bloqueo `FOR UPDATE` sobre `afiliaciones`, validación de no duplicidad en `(periodYear, periodMonth)` ignorando aportes extornados (`409 APORTE_PERIODO_DUPLICADO`), carencia 1..3 vs 4+, retiro parcial `< saldo_actual` (`400 RETIRO_PARCIAL_EXCEDE_SALDO`), retiro definitivo 100% (`saldo_actual > 0`, `RETIRADA_RECUPERABLE`, `usuarios.activo = false`, revocación de `refresh_tokens`, cancelación de pausas activas).
- Docs: `backend/docs/kardex.md` + Tests unitarios completos.

### Fase 7 (`FCPYD-11`) — Módulo 2: Consultas de Kardex por Token y Resumen Mensual RRHH
- Endpoints: `GET /api/v1/members/{memberId}/kardex`, `GET /api/v1/kardex/monthly-summary`.
- Keyset cursor por `(fecha_movimiento, id)`, `summary` completo de la gestión a 2 decimales, control de rol `OPERADOR` sobre `affiliationId` histórica (`403`), y conciliación mensual RRHH (aportantes, pausados, aportes, extornos, retiros e intereses).
- Docs: actualizar `backend/docs/kardex.md` + Tests unitarios completos.

### Fase 8 (`FCPYD-12`) — Módulo 4: Portal del Socio y Auditoría de Reseteos
- Endpoints: `GET /api/v1/portal/me`, `GET /api/v1/portal/fiscal-years`, `GET /api/v1/portal/kardex`, `GET /api/v1/audit/password-resets`.
- Aislamiento estricto por `userId` del JWT y solo afiliación `ACTIVA`, `requiresMemberSignatureOnCertificate`, paginación por token en `/portal/kardex` y `/audit/password-resets` (solo lectura, `ADMINISTRADOR`).
- Docs: `backend/docs/portal.md` y `backend/docs/audit.md` + Tests unitarios completos.

### Fase 9 (`FCPYD-13`) — Módulo 4: Solicitudes de Cambio de Cuota
- Endpoints: `GET/POST /api/v1/portal/fee-change-requests`, `DELETE /api/v1/portal/fee-change-requests/{requestId}`, `GET /api/v1/fee-change-requests`, `POST /api/v1/fee-change-requests/{requestId}/approve`, `POST /api/v1/fee-change-requests/{requestId}/reject`.
- Bloqueo `FOR UPDATE`, inferencia automática `INCREMENTO`/`DISMINUCION`, máx. 1 `PENDIENTE` (`409`), `phone` obligatorio si falta (cifrado en `socios.telefono_cifrado`), cancelación solo `PENDIENTE`, aprobación con `aplicada = false` (para el Worker), rechazo con `adminObservation` obligatoria y paginación por token en ambas bandejas.
- Docs: `backend/docs/fee-change-requests.md` + Tests unitarios completos.
