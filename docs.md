# Bitácora de Desarrollo Fase por Fase — Backend FCPyD (`victor`)

> Registro acumulativo de todo lo implementado, verificado y probado por fase según [plan.md](./plan.md).

---

## Fase 0 — Sincronización `develop` y Base Transversal ✅

**Estado:** Completada y verificada (`0 errores`, `0 advertencias`, `22/22` pruebas unitarias en verde).

### Lo realizado
1. **Sincronización Git:** Cambio a rama `develop` alineada con `origin/develop` (`679db0f`), incorporando el esquema actualizado (`01_schema.sql` con IDs híbridos `UUID`/`BIGINT`, `socios.telefono_cifrado`, `solicitudes_cambio_cuota` con vigencia diferida y planes de Módulos 0–4).
2. **Dependencias NuGet (`net10.0`):**
   - `Fcpyd.Infrastructure`: `Npgsql.EntityFrameworkCore.PostgreSQL 10.0.0`, `BCrypt.Net-Next 4.2.0`, `System.IdentityModel.Tokens.Jwt 8.26.0`, `Microsoft.Extensions.Caching.Memory`, `Microsoft.Extensions.Http`, `Microsoft.Extensions.Options.ConfigurationExtensions`.
   - `Fcpyd.Application`: `Microsoft.Extensions.DependencyInjection.Abstractions`.
   - `Fcpyd.Api`: `Microsoft.AspNetCore.Authentication.JwtBearer 10.0.15`.
   - `Fcpyd.Application.Tests`: `Moq` + referencia a `Fcpyd.Infrastructure` para cubrir pruebas unitarias de servicios criptográficos.
3. **Capa `Fcpyd.Domain`:**
   - Catálogo de errores ampliado con comentarios XML en español: `ErrorCatalog.Kardex` (`APORTE_PERIODO_DUPLICADO`, `RETIRO_PARCIAL_EXCEDE_SALDO`), `ErrorCatalog.FiscalYears` (`GESTION_NO_ENCONTRADA`, `GESTION_CERRADA`), `ErrorCatalog.Documents` (`CERTIFICADO_SIN_MOVIMIENTOS`) y `ErrorCatalog.FeeChangeRequests` (5 códigos).
   - Enums de dominio (`DomainEnums.cs`) y Value Objects (`CarnetIdentidad`, `Money`, `PausePeriod`).
   - Entidades de dominio: `User`, `RefreshToken`, `OtpVerificationCode`, `PasswordResetAudit`, `Member`, `Affiliation`, `ContributionPause`, `FiscalYear`, `KardexMovement`, `FeeChangeRequest` y servicio `RejoinValidator`.
4. **Capa `Fcpyd.Application`:**
   - `CursorTokenSerializer` (Base64URL opaco con discriminador `kind` anti-cruce) + `CursorPagedResponse<T>`.
   - Puertos transversales: `IUnitOfWork`, `IDateTimeProvider`, `ICurrentUserService` y `DependencyInjection`.
5. **Capa `Fcpyd.Infrastructure` y `Fcpyd.Api`:**
   - `FcpydDbContext` + Fluent API (`EntityConfigurations.cs`) con mapeo exacto `snake_case`, `UUID` generado en dominio (`Guid.CreateVersion7`), `NUMERIC(18,2)`/`(8,4)`/`(12,8)` y `JSONB` `camelCase` para `pausas_aportes.periodos`.
   - `UnitOfWork` con transacciones ACID y traducción de `PostgresException 23505` a `409 SOCIO_CI_DUPLICADO`/`EMAIL_EN_USO`.
   - `SystemDateTimeProvider` (`America/La_Paz` con fallback multiplataforma).
   - `Program.cs` blindado: `UseForwardedHeaders`, `InvalidModelStateResponseFactory` (`400 VALIDACION_FALLIDA`), `JwtBearerEvents` (`401`/`403` JSON), `RateLimiterOptions` (`429` JSON con 4 políticas por IP) y `MustChangePasswordMiddleware`.

### Verificación
- `dotnet build backend/Fcpyd.Api.slnx`: **0 errores, 0 advertencias**.
- `dotnet test backend/Fcpyd.Api.slnx`: **13/13** en `Fcpyd.Domain.Tests` y **9/9** en `Fcpyd.Application.Tests`.

---

## Fase 1 (`FCPYD-1`) — Módulo 0: Autenticación JWT, Refresh Token, Logout y Cifrado PII ✅

**HU Aloja Kanban:** `FCPYD-1` → movida a **En revisión (`in-review`)**.  
**Estado:** Completada y verificada (`0 errores`, `0 advertencias`, `31/31` pruebas unitarias en verde).

### Lo realizado
- **Servicios criptográficos (`Fcpyd.Infrastructure/Security/SecurityServices.cs`):**
  - `BcryptPasswordHasher` (Work Factor 12).
  - `AesGcmPiiEncryptionService` (AES-256-GCM con nonce aleatorio 12B + tag 16B en Base64).
  - `HmacBlindIndexService` (`HMAC-SHA256` hex 64 chars sobre `"{ci}|{complement_upper}"` y `email_lower`).
  - `Sha256TokenHashService` (`SHA-256` + `CryptographicOperations.FixedTimeEquals`).
  - `JwtTokenGenerator` (`HS256`, 15 min, claim `sub` = `Guid`, `role`, `mustChangePassword`, `hasVerifiedEmail` + Refresh Token opaco de 64B con validez 7 días).
- **Casos de uso y endpoints (`AuthController` + `AuthUseCases.cs`):**
  - `POST /api/v1/auth/login` (`10 req/min` IP, lockout 15 min tras 5 fallos, reset de contador al vencer bloqueo).
  - `POST /api/v1/auth/refresh` (`20 req/min` IP, rotación atómica con `TryRevokeAtomicallyAsync`, rechazo de cuentas inactivas `403`).
  - `POST /api/v1/auth/logout` (revocación idempotente de Refresh Token).
- **Documentación y pruebas:**
  - Creado [backend/docs/auth.md](./backend/docs/auth.md).
  - Pruebas unitarias en `CryptoServicesTests.cs` y `AuthUseCasesTests.cs` (**13/13** Domain, **18/18** Application).

---

## Fase 2 (`FCPYD-2`) — Módulo 0: Primer Ingreso Condicional y Recuperación de Contraseña con OTP (Brevo) ✅

**HU Aloja Kanban:** `FCPYD-2` → movida a **En revisión (`in-review`)**.  
**Estado:** Completada y verificada (`0 errores`, `0 advertencias`, `35/35` pruebas unitarias en verde).

### Lo realizado
- **Motor OTP y Brevo (`OtpService.cs`, `BrevoEmailService.cs`, `OtpRepositories.cs`):**
  - UPSERT atómico en fila única por `(usuario_id, proposito)` en `codigos_verificacion_otp`.
  - Reglas: validez 2 min, cooldown 2 min (`429 OTP_COOLDOWN_ACTIVO`), tope 3/hora (`429 OTP_LIMITE_HORA_EXCEDIDO`), máx. 5 intentos (`429 OTP_MAX_INTENTOS`), uso único (`usado = true`) y validación estricta de coincidencia del correo destino en `first-login/complete`.
  - Envío HTTP a Brevo fuera de transacciones abiertas y cero PII en logs.
- **Endpoints agregados a `AuthController`:**
  - `POST /api/v1/auth/first-login/send-otp` (autenticado, solo si `hasVerifiedEmail == false`).
  - `POST /api/v1/auth/first-login/complete` (autenticado, condicional con o sin OTP, revoca tokens previos y emite nuevos).
  - `POST /api/v1/auth/password-reset/send-otp` (público `5 req/15 min` IP, anti-enumeración, auditoría solo si usuario existe y está verificado).
  - `POST /api/v1/auth/password-reset/confirm` (público `10 req/15 min` IP, revoca todos los `refresh_tokens` y marca `completado = true` en auditoría).
- **Documentación y pruebas:**
  - Actualizado [backend/docs/auth.md](./backend/docs/auth.md) con los 4 endpoints.
  - Pruebas en `OtpAndPasswordUseCasesTests.cs` (**13/13** Domain, **22/22** Application).

---

## Fase 3 (`FCPYD-3`) — Módulo 1: Padrón de Socios, Buscador Instantáneo, Ficha Resumen y Afiliaciones ✅

**HU Aloja Kanban:** `FCPYD-3` → movida a **En revisión (`in-review`)**.  
**Estado:** Completada y verificada (`0 errores`, `0 advertencias`, `37/37` pruebas unitarias en verde).

### Lo realizado
- **Buscador instantáneo con caché solo de PII (`MemberSearchCacheService.cs` + `SearchTextNormalizer.cs`):**
  - Cachea únicamente PII descifrada (TTL 10 min + invalidación explícita), leyendo siempre frescos desde PostgreSQL los saldos, estados de afiliación y pausas activas.
  - Filtrado insensible a mayúsculas, minúsculas y acentos (Unicode `FormD`) sobre `ci`, `complement`, `firstName` y `lastName`.
- **Endpoints en `MembersController`:**
  - `GET /api/v1/members` (paginación por token Base64URL `pageToken`/`pageSize` máx. 100, filtro `status`, búsqueda `q`).
  - `GET /api/v1/members/{id}` (`Guid`, retorna `userId` UUID, `phone` descifrado opcional, afiliación activa y resumen financiero de la gestión actual a 2 decimales).
  - `GET /api/v1/members/{id}/affiliations` (historial de ciclos con `isRecoverable`).
- **Documentación y pruebas:**
  - Creado [backend/docs/members.md](./backend/docs/members.md).
  - Pruebas en `MemberQueryUseCasesTests.cs` (**13/13** Domain, **24/24** Application).

---

## Fase 4 (`FCPYD-4`) — Módulo 1: Alta de Socio Nuevo, Edición de Ficha y Reingreso ✅

**HU Aloja Kanban:** `FCPYD-4` → movida a **En revisión (`in-review`)**.  
**Estado:** Completada y verificada (`0 errores`, `0 advertencias`, `44/44` pruebas unitarias en verde).

### Lo realizado
- **Servicio de dominio (`RejoinValidator.cs`) y Casos de uso (`MemberCommandUseCases.cs`):**
  - `POST /api/v1/members`: transacción ACID que crea `User` (clave inicial = dígitos C.I., `email_verificado = true`, `debe_cambiar_clave = true`), `Member` cifrado con `phone` opcional, `Affiliation #1` y asiento `APORTE_INICIAL` (defecto `150.00`) en `kardex_movimientos` con carencia `1/3`, e invalida caché PII.
  - `PUT /api/v1/members/{id}`: actualiza nombres/apellidos/`phone`; restringe cambios de `ci`, `complement` o `email` solo a `ADMINISTRADOR` (`403 SIN_PERMISOS` para `OPERADOR`), re-cifrando y recalculando blind indexes en `socios` y `usuarios`, sin alterar `monthlyFee` ni saldos.
  - `POST /api/v1/members/{id}/rejoin`: modo `RECOVERY` (`>= 50%` de `monto_retiro_definitivo`, rechaza `CERRADA_DEFINITIVAMENTE`, inserta `APORTE_RECUPERACION`) y modo `NEW_AFFILIATION` (cierra anterior definitivamente, reinicia carencia `1/3` e inserta `APORTE_INICIAL`).
- **Documentación y pruebas:**
  - Actualizado [backend/docs/members.md](./backend/docs/members.md).
  - Pruebas en `RejoinValidatorTests.cs` y `MemberCommandUseCasesTests.cs` (**17/17** Domain, **27/27** Application).

---

## Fase 5 (`FCPYD-5`) — Módulo 1: Gestión de Pausas de Aportes Automáticos ✅

**HU Aloja Kanban:** `FCPYD-5` → movida a **En revisión (`in-review`)**.  
**Estado:** Completada y verificada (`0 errores`, `0 advertencias`, `48/48` pruebas unitarias en verde).

### Lo realizado
- **Casos de uso (`ContributionPauseUseCases.cs`) y Controlador (`ContributionPausesController.cs`):**
  - `GET /api/v1/members/{id}/contribution-pauses` (`ADMINISTRADOR`, `OPERADOR`).
  - `POST /api/v1/members/{id}/contribution-pauses` (`ADMINISTRADOR`): soporta `FROM_DATE_INDEFINITE` y `SPECIFIC_PERIODS` (serializado en `JSONB` `camelCase`), exige afiliación `ACTIVA` (`409 SOCIO_SIN_AFILIACION_ACTIVA`), nunca desactiva cuenta ni frena intereses.
  - `DELETE /api/v1/members/{id}/contribution-pauses/{pauseId}` (`ADMINISTRADOR`): desactiva la pausa (`isActive = false`, `404 PAUSA_NO_ENCONTRADA`).
- **Documentación y pruebas:**
  - Actualizado [backend/docs/members.md](./backend/docs/members.md).
  - Pruebas en `ContributionPauseTests.cs` y `ContributionPauseUseCasesTests.cs` (**19/19** Domain, **29/29** Application).

---

## Fases 6 y 7 (`FCPYD-6` y `FCPYD-11`) — Módulo 2: Operaciones Financieras, Kardex por Token y Resumen Mensual RRHH ✅

**HUs Aloja Kanban:** `FCPYD-6` y `FCPYD-11` → movidas a **En revisión (`in-review`)**.  
**Estado:** Completadas y verificadas (`0 errores`, `0 advertencias`, `55/55` pruebas unitarias en verde).

### Lo realizado
- **Operaciones financieras (`FCPYD-6` — `KardexCommandUseCases.cs`):**
  - `POST /api/v1/members/{memberId}/contributions`: bloqueo `FOR UPDATE` en `afiliaciones`, valida gestión abierta y rango de periodo, verifica no duplicidad ignorando aportes extornados (`409 APORTE_PERIODO_DUPLICADO`), fallback a `socios.cuota_mensual`, actualiza carencia (sumando monto solo en aportes 1..3).
  - `POST /api/v1/members/{memberId}/withdrawals/partial`: solo `ADMINISTRADOR`, exige `amount > 0` y `< saldo_actual` (`400 RETIRO_PARCIAL_EXCEDE_SALDO`), `observation` obligatoria, asiento negativo manteniendo afiliación `ACTIVA`.
  - `POST /api/v1/members/{memberId}/withdrawals/final`: solo `ADMINISTRADOR`, liquida 100% sin interés proporcional en 1 transacción ACID (`RETIRADA_RECUPERABLE`, `usuarios.activo = false`, revoca todos los `refresh_tokens`, cancela todas las pausas activas).
- **Consultas de Kardex y RRHH (`FCPYD-11` — `KardexQueryUseCases.cs`):**
  - `GET /api/v1/members/{memberId}/kardex`: paginación por cursor `(fecha_movimiento, id)` en Base64URL (`pageSize` default 50, máx. 100), resumen financiero completo de la gestión a 2 decimales y restricción de afiliaciones históricas solo a `ADMINISTRADOR`.
  - `GET /api/v1/kardex/monthly-summary`: desglose mensual consolidado (aportantes, pausados, total aportado, extornos, retiros e intereses a 2 decimales).
- **Documentación y pruebas:**
  - Creado [backend/docs/kardex.md](./backend/docs/kardex.md).
  - Pruebas en `AffiliationFinancialTests.cs` y `KardexUseCasesTests.cs` (**22/22** Domain, **33/33** Application).

---

## Fases 8 y 9 (`FCPYD-12` y `FCPYD-13`) — Módulo 4: Portal del Socio, Auditoría de Reseteos y Solicitudes de Cambio de Cuota ✅

**HUs Aloja Kanban:** `FCPYD-12` y `FCPYD-13` → movidas a **En revisión (`in-review`)**.  
**Estado:** Completadas y verificadas (`0 errores`, `0 advertencias`, `61/61` pruebas unitarias en verde).

### Lo realizado
- **Portal del Socio y Auditoría (`FCPYD-12` — `PortalAndAuditUseCases.cs`, `PortalController`, `AuditController`):**
  - `GET /api/v1/portal/me` (`SOCIO`): identidad derivada únicamente del `sub` (`Guid`) del JWT, aislado a afiliación activa, devuelve `phone` descifrado y resumen financiero a 2 decimales.
  - `GET /api/v1/portal/fiscal-years` (`SOCIO`): lista todas las gestiones en las que participa la afiliación activa indicando `requiresMemberSignatureOnCertificate`.
  - `GET /api/v1/portal/kardex` (`SOCIO`): reutiliza el motor de Kardex por token aislado a la afiliación activa.
  - `GET /api/v1/audit/password-resets` (`ADMINISTRADOR`): solo lectura paginada por token (`from`, `to`, `completed`), descifrando C.I., nombre y correo usado.
- **Solicitudes de Cambio de Cuota (`FCPYD-13` — `FeeChangeRequestUseCases.cs`, `PortalController`, `FeeChangeRequestsController`):**
  - `GET /api/v1/portal/fee-change-requests` (`SOCIO`): historial paginado por token.
  - `POST /api/v1/portal/fee-change-requests` (`SOCIO`): bloqueo `FOR UPDATE` en `socios`, infiere `INCREMENTO`/`DISMINUCION`, valida `requestedFee >= 100.00` y distinta a cuota actual (`400 CUOTA_SOLICITADA_IGUAL_ACTUAL`), exige máx. 1 `PENDIENTE` (`409 SOLICITUD_CUOTA_PENDIENTE_EXISTENTE`), exige/guarda `phone` cifrado en `socios.telefono_cifrado` si faltaba (`400 TELEFONO_REQUERIDO`).
  - `DELETE /api/v1/portal/fee-change-requests/{requestId}` (`SOCIO`): cancela a `CANCELADA` solo si sigue `PENDIENTE` (`409 SOLICITUD_CUOTA_YA_PROCESADA`).
  - `GET /api/v1/fee-change-requests` (`ADMINISTRADOR`, `OPERADOR`): bandeja paginada por token con filtro `status`.
  - `POST /api/v1/fee-change-requests/{requestId}/approve` (`ADMINISTRADOR`): aprueba manteniendo `aplicada = false` (el Worker aplica la cuota al llegar `(effectiveYear, effectiveMonth)`).
  - `POST /api/v1/fee-change-requests/{requestId}/reject` (`ADMINISTRADOR`): rechaza exigiendo `adminObservation` obligatoria.
- **Documentación y pruebas:**
  - Creados [backend/docs/portal.md](./backend/docs/portal.md), [backend/docs/audit.md](./backend/docs/audit.md) y [backend/docs/fee-change-requests.md](./backend/docs/fee-change-requests.md).
  - Pruebas en `FeeChangeRequestTests.cs` y `PortalAuditAndFeeRequestsTests.cs` (**24/24** Domain, **37/37** Application).

---

## Resumen Final de Entrega (`victor`)

| Métrica | Resultado |
| :--- | :--- |
| **HUs completadas y movidas a `in-review`** | **9 / 9** (`FCPYD-1`, `2`, `3`, `4`, `5`, `6`, `11`, `12`, `13`) |
| **HUs de `danimtx` tocadas** | **0** (intactas) |
| **Endpoints REST implementados y documentados** | **29 endpoints** en 6 documentos bajo `backend/docs/` |
| **Compilación (`dotnet build backend/Fcpyd.Api.slnx`)** | **0 errores, 0 advertencias** |
| **Pruebas unitarias (`dotnet test backend/Fcpyd.Api.slnx`)** | **61 / 61 en verde** (`24` Domain + `37` Application) |
| **Configuración pendiente solo en entorno local** | Completar `backend/src/Fcpyd.Api/appsettings.Development.json` (gitignored) con conexión a Supabase, claves `Jwt`/`Security` y `Brevo:ApiKey` para pruebas de ejecución en vivo. |
