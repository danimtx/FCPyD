# Plan de Implementación — Módulo 0 (Auth) y Módulo 1 (Padrón de Socios)

## 1. Objetivo
Implementar la base del Backend en **.NET 10 (`net10.0`)** con **Arquitectura Hexagonal** (`backend/Fcpyd.Api.slnx`), conectada a **PostgreSQL** (**Supabase PostgreSQL** en desarrollo y **PostgreSQL en Docker** en producción), cubriendo:
1. **Catálogo centralizado de errores (`ErrorCatalog` + `DomainException` + `ExceptionHandlingMiddleware`)** para estandarizar todas las respuestas de error en español (ver [plan_errores.md](file:///C:/Users/72873/source/repos/FCPyD/backend/plans/errores/plan_errores.md)).
2. **Autenticación propia (JWT + Refresh Token + Logout + OTP Brevo)** independiente de Supabase Auth, con protección contra abuso en endpoints públicos y manejo de **C.I. + Complemento boliviano separados**.
3. **Protección criptográfica de datos personales (PII)** en reposo: `BCrypt` (factor 12) para contraseñas, `AES-256-GCM` reversible para PII (`ci`, `complemento`, `nombres`, `apellidos`, `email`), `HMAC-SHA256` para índices ciegos (`ci_hash`, `email_hash`) y `SHA-256` para OTPs y Refresh Tokens.
4. **Endpoints del Módulo 1** (Padrón de Socios, búsqueda instantánea, ficha resumen, pausas de aportes automáticos y ciclos de afiliación/reingresos).

> El detalle completo de contratos HTTP (request, response y errores) se encuentra en [endpoints.md](file:///C:/Users/72873/source/repos/FCPyD/backend/plans/modulo_0-1/endpoints.md).

---

## 2. Convenciones de Código, Idioma, Errores y Validaciones
- **Código en inglés:** Clases, métodos, propiedades, variables, DTOs, rutas REST (`/api/v1/auth/*`, `/api/v1/members/*`), nombres de archivos y pruebas unitarias.
- **Comentarios en español:** Comentarios técnicos, resúmenes XML y documentación en `plans/` y `docs/`.
- **Mensajes de error (`message`) en español:** Claros y aptos para mostrar en el frontend.
- **Uso obligatorio de `ErrorCatalog` (ya implementado):** Todos los endpoints y casos de uso de este módulo **deben lanzar `DomainException` usando los errores ya programados en `Fcpyd.Domain/Errors/`** (o agregar nuevos errores ahí con su comentario XML en español si surge algún caso no cubierto). Nunca armar respuestas de error manuales en controladores.
- **Dónde van las validaciones:**
  - **Reglas de negocio e invariantes** (`ci` + `complement`, `Money` a 2 decimales, `cuota >= 100`, `reingreso >= 50%`) van dentro de las clases/Value Objects/Servicios de **`Fcpyd.Domain`**.
  - **Validaciones de formato de entrada HTTP / DTOs** (campos obligatorios, formato de email, largo de contraseña, rangos de paginación para devolver `errors` agrupados por campo) van en **`Fcpyd.Application/Validators/`**.
- **C.I. y Complemento boliviano separados (`ci` + `complement`):**
  - `ci`: obligatorio, solo dígitos (`5–12` caracteres, tras `Trim()`).
  - `complement`: opcional (`null` o alfanumérico de `1–3` caracteres). **No importa si llega en minúsculas o mayúsculas:** el backend siempre aplica `.Trim().ToUpperInvariant()` (ej. `"1d"` → `"1D"`) antes de cifrar, calcular `ci_hash` o buscar.
  - **Unicidad real sobre el par `(ci, complement)`:** `ci_hash = HMAC-SHA256("{ci}|{complement_upper_or_empty}")`. Así, `1892666` sin complemento y `1892666` con complemento `1D` son dos personas distintas sin colisión.
  - **Contraseña inicial por defecto:** siempre únicamente los dígitos base de `ci` (sin complemento).
  - **Búsquedas (`GET /api/v1/members?q=...`):** completamente insensibles a mayúsculas, minúsculas y acentos sobre `ci`, `complement`, `firstName` y `lastName`.
- **Paginación por Token (Cursor):** Todo listado paginado (ej. `GET /api/v1/members`) usa `pageToken` (Base64URL opaco) + `pageSize` en entrada y devuelve `nextPageToken` (`null` en la última página) + `hasMore`. Si `pageToken` es inválido, devuelve `400 VALIDACION_FALLIDA`.
- **Estrategia de IDs:** `Guid` (`UUID`) para `usuarios`, `socios`, `afiliaciones` y `pausas_aportes`; `long` (`BIGINT`) para `kardex_movimientos` y tablas técnicas internas (`refresh_tokens`, `codigos_verificacion_otp`, `auditoria_reseteo_password`).

---

## 3. Estándar Criptográfico Definido

| Dato / Uso | Tipo | Algoritmo exacto | Implementación en .NET 10 |
| :--- | :--- | :--- | :--- |
| **Contraseñas (`password_hash`)** | Hash irreversible | **`BCrypt` (Work Factor = 12)** | `BCrypt.Net-Next` (salt único por contraseña, compatible con Linux Alpine). |
| **PII (`ci`, `complemento`, `nombres`, `apellidos`, `email`)** | Cifrado reversible (AEAD) | **`AES-256-GCM`** | `System.Security.Cryptography.AesGcm` nativo. Clave `ENCRYPTION_MASTER_KEY` (256 bits), nonce aleatorio de 12B + tag de 16B en Base64: `[nonce \|\| tag \|\| ciphertext]`. |
| **Blind Index (`ci_hash`, `email_hash`)** | Índice ciego determinístico | **`HMAC-SHA256`** | `HMACSHA256` nativo con clave separada `BLIND_INDEX_KEY` sobre `"{ci}\|{complement_upper}"` y `email.ToLowerInvariant()`. Salida hex de 64 chars para `UNIQUE` y búsqueda $O(1)$. |
| **OTPs y Refresh Tokens en BD** | Hash con comparación constante | **`SHA-256`** | `SHA256.HashData` + `CryptographicOperations.FixedTimeEquals`. |
| **Access Token de sesión** | Firma digital | **JWT (`HS256`)** | Clave `JWT_SECRET` (>= 256 bits), vida de **15 minutos**. |

---

## 4. Diseño de OTP (Fila Única), Sesiones, Pausas y Protección Pública

### 4.1 OTP en fila única (`codigos_verificacion_otp`)
- Restricción **`UNIQUE (usuario_id, proposito)`** (`VERIFICAR_EMAIL` / `RESET_PASSWORD`).
- Al solicitar un nuevo OTP se ejecuta **UPSERT** sobrescribiendo `codigo_hash`, `enviado_at = NOW()`, `expira_at = NOW() + 2 min`, `usado = FALSE`, `intentos_fallidos = 0`.
- Al validar correctamente se marca **`usado = TRUE`** para impedir reutilización dentro de los 2 minutos.
- El motor interno `IOtpService` es **único y reutilizable**, expuesto en **2 endpoints separados** por seguridad:
  1. `POST /api/v1/auth/first-login/send-otp` (**Autenticado**, únicamente para socios migrados históricos que aún no tienen correo).
  2. `POST /api/v1/auth/password-reset/send-otp` (**Público**, solo envía al correo ya verificado en BD).
- **Socios nuevos (`POST /api/v1/members`):** el correo es **obligatorio** y nace con `email_verificado = true`, por lo que en su primer ingreso solo cambian su contraseña (sin OTP).

### 4.2 Sesiones (`Access Token` + `Refresh Token` + `Logout`)
- **Access Token (JWT):** 15 minutos.
- **Refresh Token:** 64 bytes aleatorios (7 días), guardado hasheado (`SHA-256`) en `refresh_tokens`, con **rotación** en `/api/v1/auth/refresh`.
- **Logout (`/api/v1/auth/logout`):** revoca/elimina el refresh token en `refresh_tokens`.

### 4.3 Estado de Cuenta vs. Pausas de Aportes Automáticos
- **No existe desactivación manual arbitraria (`PATCH /status` eliminado):** una cuenta de socio solo se desactiva al registrar un **Retiro Definitivo** (Módulo 2) y se reactiva al hacer **Reingreso** (`POST /api/v1/members/{id}/rejoin`).
- **Pausas de Aportes Automáticos (`pausas_aportes`):** permite al `ADMINISTRADOR` indicar **meses/años específicos** o **"desde un mes/año en adelante"** en los que el Worker **no abonará la cuota mensual** (ej. licencia sin goce de haberes o despido pendiente de retiro), manteniendo la cuenta activa y **siguiendo el cálculo normal de intereses trimestrales** sobre el saldo acumulado.
- **Staff (`ADMINISTRADOR` / `OPERADOR`):** se crean por seed SQL en `database/init/` (sin endpoints de gestión de staff en Módulo 0/1).

### 4.4 Protección contra Abuso / Fuerza Bruta
- **Rate Limiting por IP** (`Microsoft.AspNetCore.RateLimiting`):
  - `POST /api/v1/auth/login`: máx. 10 req/min por IP + bloqueo de 15 min tras 5 fallos consecutivos por `ci_hash`.
  - `POST /api/v1/auth/password-reset/send-otp`: máx. 5 req/15 min por IP + cooldown 2 min + máx. 3 OTPs/hora por `ci_hash` + respuesta genérica anti-enumeración.
  - `POST /api/v1/auth/password-reset/confirm`: máx. 10 req/15 min por IP + máx. 5 intentos por código OTP.

---

## 5. Detalle Exacto de Registros en `kardex_movimientos` (Módulo 1) y Regla Anti-Doble Cobro

Solo **2 endpoints** del Módulo 1 escriben en `kardex_movimientos` (siempre en transacción ACID y montos redondeados a 2 decimales):

1. **`POST /api/v1/members` (Alta de Socio Nuevo con Aporte Inicial inmediato):**
   - `tipo_movimiento = 'APORTE_INICIAL'`, `monto = initialDepositAmount` (por defecto `150.00`), `saldo_anterior = 0.00`, `saldo_resultante = monto`, `anio_periodo = joinYear`, `mes_periodo = joinMonth`, `tasa_aplicada = NULL`, `created_by = operador/admin`.
   - `afiliaciones`: `saldo_actual = monto`, `aportes_carencia_conteo = 1`, `aportes_carencia_monto = monto`, `carencia_cumplida = FALSE`.
2. **`POST /api/v1/members/{id}/rejoin` — `mode = "RECOVERY"`:**
   - `afiliacion_id` = afiliación anterior reactivada, `tipo_movimiento = 'APORTE_RECUPERACION'`, `monto >= 50%` de `monto_retiro_definitivo`, `saldo_anterior = 0.00`, `saldo_resultante = monto`, `anio_periodo = rejoinYear`, `mes_periodo = rejoinMonth`.
   - `afiliaciones`: `estado = 'ACTIVA'`, `saldo_actual = monto`, conserva `carencia_cumplida` y antigüedad originales.
3. **`POST /api/v1/members/{id}/rejoin` — `mode = "NEW_AFFILIATION"`:**
   - Afiliación anterior -> `estado = 'CERRADA_DEFINITIVAMENTE'` (nunca más recuperable).
   - Nueva afiliación (`numero_afiliacion + 1`) -> `tipo_movimiento = 'APORTE_INICIAL'`, `monto = initialDepositAmount` (por defecto `150.00`), `saldo_anterior = 0.00`, `saldo_resultante = monto`, `anio_periodo = rejoinYear`, `mes_periodo = rejoinMonth`, `aportes_carencia_conteo = 1`, `aportes_carencia_monto = monto`, `carencia_cumplida = FALSE`.

> **Regla anti-doble cobro del Worker:** antes de abonar un periodo `(anio, mes)` para una afiliación activa, el Worker verifica si ya existe en `kardex_movimientos` un asiento `APORTE_INICIAL`, `APORTE_MENSUAL` o `APORTE_RECUPERACION` para ese `(afiliacion_id, anio_periodo, mes_periodo)` o si existe una pausa activa en `pausas_aportes`. Si existe cualquiera de los dos, **omite el abono de ese mes automáticamente**.

---

## 6. Verificación
- `dotnet build backend/Fcpyd.Api.slnx` y `dotnet test backend/Fcpyd.Api.slnx`.
- Pruebas unitarias en `Fcpyd.Domain.Tests` y `Fcpyd.Application.Tests`: normalización de `ci` + `complement` (`.ToUpperInvariant()`), unicidad `(ci, complement)`, AES-256-GCM, HMAC-SHA256, BCrypt, OTP cooldown/expiración/uso único, lockout, reingreso `>= 50%` vs nueva afiliación, pausas de aportes y `ErrorCatalog`.
- Verificación manual en Supabase PostgreSQL comprobando que toda PII está cifrada en reposo y los flujos de Auth y Padrón responden según [endpoints.md](file:///C:/Users/72873/source/repos/FCPyD/backend/plans/modulo_0-1/endpoints.md).
