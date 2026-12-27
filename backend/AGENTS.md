# AGENTS.md — Reglas de Ingeniería del Backend (`FCPyD`)

Este archivo define las reglas obligatorias para cualquier desarrollador o agente que trabaje en `backend/` (`.NET 10` / `Fcpyd.Api.slnx`).

---

## 1. Organización de Documentación, Planes y Base de Datos

- **`backend/plans/` (Planes por módulo):**
  - Organizado por carpetas por módulo (ej. `backend/plans/modulo_0-1/` con su plan y su `endpoints.md`).
  - Antes de implementar cualquier endpoint o regla nueva, leer primero el plan y el contrato de endpoints del módulo correspondiente.
- **`backend/docs/` (Documentación obligatoria de endpoints):**
  - Cada módulo o grupo de endpoints **programado** debe documentarse en `backend/docs/` (ej. `auth.md`, `socios.md`, `kardex.md`) y mantenerse sincronizado con el código.
  - Cada endpoint documentado debe incluir obligatoriamente:
    1. **Método HTTP y ruta** (ej. `POST /api/v1/socios`).
    2. **Permisos / Roles requeridos** (`Público`, `ADMINISTRADOR`, `OPERADOR`, `SOCIO`) y políticas de Rate Limit / Cooldown si es público.
    3. **Qué recibe:** headers, query params, path params y cuerpo JSON con sus validaciones.
    4. **Qué devuelve:** código HTTP exitoso (`200`, `201`, `204`) y ejemplo del JSON de respuesta.
    5. **Errores posibles:** tabla con código HTTP, `code` de negocio y `message`.
- **`../database/` (Base de Datos — raíz del repositorio):**
  - Todo lo relacionado con la creación del esquema, triggers, índices, semillas (`database/init/`) y scripts de migración histórica (`database/migration/`) **debe vivir en `database/` en la raíz del proyecto**, nunca suelto dentro de `backend/`.
  - **Sin Stored Procedures:** Todas las consultas se implementan en C# (EF Core / Dapper) apoyándose en índices de PostgreSQL.
- **Paginación basada en Token / Cursor (Obligatoria):** Todos los endpoints paginados del backend usan paginación por cursor (`pageToken` y `pageSize` en query params; nunca `page` numérico / `OFFSET`). La respuesta incluye `items`, `pageSize`, `nextPageToken` (`string` opaco Base64URL o `null` si no hay más páginas) y `hasMore` (`bool`). Un `pageToken` inválido o corrupto devuelve `400 VALIDACION_FALLIDA`.
- **Estrategia de IDs (Híbrida):**
  - **`Guid` (`UUID` en PostgreSQL):** entidades de negocio expuestas en URLs/APIs (`usuarios`, `socios`, `afiliaciones`, `pausas_aportes`, `solicitudes_cambio_cuota`) para evitar enumeración.
  - **`long` (`BIGINT IDENTITY` en PostgreSQL):** `kardex_movimientos` (garantiza orden secuencial estricto sin empates en transacciones multi-asiento y cursor compacto), `gestiones`, `descuentos_cierre_anual` y tablas técnicas internas (`refresh_tokens`, `ejecuciones_worker`, `codigos_verificacion_otp`, `auditoria_reseteo_password`).

---

## 2. Arquitectura Hexagonal (`.NET 10`) e Idioma

### Convención de Idioma (Obligatoria)
- **Código en inglés:** Clases, métodos, propiedades, variables, DTOs, rutas REST (`/api/v1/auth/*`, `/api/v1/members/*`), nombres de archivos y tests.
- **Comentarios en español:** Comentarios de código, resúmenes XML y documentación en `plans/` y `docs/`.
- **Mensajes de error (`message`) en español:** Claros y aptos para mostrar directamente en el frontend.

### Proyectos en `backend/Fcpyd.Api.slnx`
- `Fcpyd.Domain`: Entidades, Enums, Value Objects, Servicios de Dominio, `Errors/` (`ErrorCatalog`, `ErrorDefinition`) y Excepciones (`DomainException`). **Cero dependencias externas** (sin EF Core, sin Npgsql, sin paquetes HTTP/PDF). **Aquí viven las validaciones de reglas de negocio e invariantes** (ej. `CarnetIdentidad`, `Money`, cuota mínima `>= 100`, reingreso `>= 50%`).
- `Fcpyd.Application`: Casos de uso, DTOs, `Validators/` (validación de formato de entrada HTTP agrupando errores por campo con `ErrorCatalog.Common.ValidationFailed`) y Puertos (`Ports/Persistence`, `Ports/Services`). Solo referencia a `Fcpyd.Domain`.
- `Fcpyd.Infrastructure`: Implementaciones de EF Core/Npgsql, Brevo, criptografía, JWT y PDFs. Referencia a `Fcpyd.Application` y `Fcpyd.Domain`.
- `Fcpyd.Api`: Controladores delgados, Middlewares, configuración de DI, Auth JWT y Rate Limiting. **Nunca poner lógica de negocio ni acceso directo a DbContext en controladores.**
- `Fcpyd.Domain.Tests` / `Fcpyd.Application.Tests`: Pruebas unitarias con `xUnit`.

---

## 3. Formato Estandarizado de Errores (Obligatorio)

**Todo error devuelto por la API debe pasar por `ExceptionHandlingMiddleware` y responder SIEMPRE con un objeto JSON estandarizado que incluya código HTTP, código de error de negocio y `message`:**

```json
{
  "statusCode": 409,
  "code": "SOCIO_CI_DUPLICADO",
  "message": "Ya existe un socio registrado con el C.I. proporcionado.",
  "errors": null,
  "traceId": "0HN1234567890"
}
```

Para errores de validación de entrada (`400 Bad Request`), incluir el diccionario `errors` por campo:

```json
{
  "statusCode": 400,
  "code": "VALIDACION_FALLIDA",
  "message": "Uno o más campos enviados no son válidos.",
  "errors": {
    "cuotaMensual": ["La cuota mensual mínima permitida es Bs. 100.00."],
    "ci": ["El C.I. es obligatorio."]
  },
  "traceId": "0HN1234567890"
}
```

### Reglas de manejo de errores (`ErrorCatalog` centralizado):
- El diseño completo está en **`backend/plans/errores/plan_errores.md`**.
- Todos los errores de negocio se definen en **`Fcpyd.Domain/Errors/`** (`ErrorCatalog.<Modulo>.cs`, usando clases parciales: `Common`, `Auth`, `Members`, `Kardex`, etc.) como registros `ErrorDefinition(int StatusCode, string Code, string DefaultMessage)`.
- **Si al programar una funcionalidad hace falta un nuevo error o ajustar uno existente:** se debe agregar o modificar directamente en `Fcpyd.Domain/Errors/` (nunca armar errores ad-hoc en controladores o servicios) y **dejarlo obligatoriamente comentado en español** (`/// <summary>...`) explicando en qué caso se dispara.
- Los casos de uso y entidades lanzan únicamente `throw new DomainException(ErrorCatalog.Members.DuplicateCi)` (opcionalmente pasando un mensaje personalizado en español o un diccionario `validationErrors`).
- `ExceptionHandlingMiddleware` captura `DomainException` (y cualquier `Exception` no controlada -> `500 ERROR_INTERNO`) y construye automáticamente la respuesta JSON estandarizada. Ningún controlador debe armar respuestas de error manualmente.
- Nunca devolver excepciones crudas, stack traces ni respuestas de texto plano en producción.
- Usar códigos `code` en `UPPER_SNAKE_CASE` únicos, claros y estables (verificados por prueba unitaria en `ErrorCatalogTests`).
- El campo `message` siempre debe estar en **español** y ser seguro para el usuario final (sin filtrar información sensible ni enumerar usuarios en endpoints públicos).

---

## 4. Reglas Financieras y Contables (Críticas)

1. **Siempre 2 decimales en dinero:**
   - Usar **siempre `decimal`** en C# (nunca `float` ni `double`).
   - En PostgreSQL usar `NUMERIC(18,2)` para montos/saldos y `NUMERIC(8,4)` para tasas de interés y factores de excedente.
   - Todo cálculo de interés, excedente o monto derivado se redondea a **2 decimales** (`Math.Round(valor, 2, MidpointRounding.AwayFromZero)`) **antes de persistirlo en el Kardex**, garantizando que las sumas visibles siempre cuadren exacto al centavo.
2. **Kardex 100% Inmutable (`INSERT`-only):**
   - Está **terminantemente prohibido** ejecutar `UPDATE` o `DELETE` sobre `kardex_movimientos` (además protegido por trigger en PostgreSQL).
   - Toda corrección (extorno por falta de salario, ajuste, recálculo de interés < 1 mes) se realiza insertando asientos compensatorios dentro de una **única transacción atómica (`IUnitOfWork`)**.
3. **Transaccionalidad ACID:**
   - Toda operación que escriba en `kardex_movimientos` y actualice `afiliaciones.saldo_actual` (alta con aporte inicial, reingreso, retiro, extorno con recálculo) debe ejecutarse en una sola transacción atómica con control de concurrencia.
4. **Reglas de negocio clave:**
   - Aporte inicial fijo: `Bs. 150.00`. Cuota mensual ordinaria mínima: `Bs. 100.00` (sin máximo).
   - Cambio de cuota solo se hace efectivo tras aprobación del `ADMINISTRADOR` sobre una solicitud (no editar `cuota_mensual` arbitrariamente en `PUT /socios/{id}`).
   - Carencia: primeros 3 aportes efectivos no generan interés; el primer cálculo descuenta la suma exacta de esos 3 aportes.
   - Reingreso: `RECUPERACION` requiere `>= 50%` del monto retirado definitivamente; `NUEVA_AFILIACION` cierra la anterior como `CERRADA_DEFINITIVAMENTE` (irreversible) y reinicia carencia con `Bs. 150.00`.
5. **Zona horaria:**
   - Las fechas contables y de negocio se calculan en **`America/La_Paz` (UTC-4)**.
   - Los timestamps de auditoría (`created_at`, `expira_at`, etc.) se guardan en `TIMESTAMPTZ` (UTC).

---

## 5. Reglas de Seguridad, PII y Autenticación

1. **Independencia de Supabase Auth:**
   - En desarrollo se usa PostgreSQL de Supabase y en producción PostgreSQL en Docker; **nunca usar Supabase Auth ni depender de RLS/`auth.uid()`**. Toda la autenticación es propia en `.NET 10` con JWT + Refresh Tokens.
2. **Estándar criptográfico obligatorio:**
   - **Contraseñas (`password_hash`):** `BCrypt` (Work Factor = 12), irreversible.
   - **Datos personales PII (`ci`, `nombres`, `apellidos`, `email`):** `AES-256-GCM` reversible (clave `ENCRYPTION_MASTER_KEY`, nonce aleatorio de 12B + tag de 16B, guardado en Base64).
   - **Blind Index (`ci_hash`, `email_hash`):** `HMAC-SHA256` (clave separada `BLIND_INDEX_KEY`) sobre el dato normalizado para `UNIQUE` y búsquedas exactas $O(1)$.
   - **OTPs y Refresh Tokens:** Hasheados con `SHA-256` y comparados con `CryptographicOperations.FixedTimeEquals`.
3. **Cero PII en logs y respuestas inseguras:**
   - Nunca imprimir en logs `C.I.`, nombres, correos, contraseñas, códigos OTP ni tokens JWT/Refresh.
4. **OTP y Sesiones:**
   - `codigos_verificacion_otp` mantiene **1 sola fila por `(usuario_id, proposito)`** mediante UPSERT, con validez de **2 minutos** y `usado = TRUE` al consumirse.
   - `Access Token` JWT de **15 minutos** + `Refresh Token` rotativo de **7 días** en `refresh_tokens` + `POST /api/v1/auth/logout` para revocar sesión.
   - Todos los endpoints públicos (`/auth/login`, `/auth/recuperar-password/*`) deben llevar **Rate Limiting por IP**, **lockout/cooldown por `ci_hash`** y respuestas genéricas anti-enumeración.
5. **Secretos y archivos `appsettings`:**
   - **Nunca commitear** `appsettings.Development.json`, `appsettings.Local.json`, `.env`, claves de Brevo, cadenas de conexión de Supabase ni llaves de cifrado (protegidos por `.gitignore` en la raíz).
   - **`appsettings.Development.json`** se usa **únicamente en local para desarrollo** con las credenciales reales (compartir solo por canal privado con otros devs, nunca por Git).
   - **`appsettings.json`** y **`appsettings.Development.example.json`** sí se suben a Git y deben contener **solo estructura vacía o placeholders de ejemplo**, jamás credenciales reales.
   - Si se agrega una nueva clave de configuración al proyecto, actualizar siempre la estructura en `appsettings.json` y el placeholder correspondiente en `appsettings.Development.example.json`.

---

## 6. Calidad y Verificación antes de Entregar Cambios

- Toda regla financiera, criptográfica o de validación crítica debe tener pruebas unitarias en `Fcpyd.Domain.Tests` / `Fcpyd.Application.Tests`.
- Antes de cerrar cualquier tarea en `backend/`, verificar que compila sin errores (`dotnet build backend/Fcpyd.Api.slnx`) y que las pruebas pasan (`dotnet test backend/Fcpyd.Api.slnx`), además de actualizar el archivo correspondiente en `backend/docs/`.
