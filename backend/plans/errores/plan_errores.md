# Plan de Implementación — Catálogo Centralizado de Errores (`ErrorCatalog`)

## 1. Objetivo
Construir un módulo centralizado y reutilizable de errores dentro de `Fcpyd.Domain` + un middleware global en `Fcpyd.Api` para que **cualquier desarrollador** del equipo pueda lanzar errores de negocio o validación con una sola línea de código, garantizando:
- Respuestas JSON **100% homogéneas** en toda la API (`statusCode`, `code`, `message`, `errors`, `traceId`).
- Códigos de error únicos y estables (`UPPER_SNAKE_CASE`).
- Mensajes siempre en **español** y aptos para mostrar en el frontend.
- Cero respuestas de error armadas a mano en controladores y cero filtración de stack traces en producción.

---

## 2. Contrato JSON Estandarizado

### Error de negocio / dominio
```json
{
  "statusCode": 409,
  "code": "SOCIO_CI_DUPLICADO",
  "message": "Ya existe un socio registrado con el C.I. proporcionado.",
  "errors": null,
  "traceId": "0HN1234567890"
}
```

### Error de validación por campo (`400 Bad Request`)
```json
{
  "statusCode": 400,
  "code": "VALIDACION_FALLIDA",
  "message": "Uno o más campos enviados no son válidos.",
  "errors": {
    "monthlyFee": ["La cuota mensual mínima permitida es Bs. 100.00."],
    "ci": ["El C.I. es obligatorio."]
  },
  "traceId": "0HN1234567890"
}
```

---

## 3. Estructura de Archivos a Crear

```text
backend/
├── src/
│   ├── Fcpyd.Domain/
│   │   ├── Errors/
│   │   │   ├── ErrorDefinition.cs          # Record inmutable (StatusCode, Code, DefaultMessage)
│   │   │   ├── ErrorCatalog.Common.cs      # Errores transversales (400, 401, 403, 404, 429, 500)
│   │   │   ├── ErrorCatalog.Auth.cs        # Errores de Módulo 0 (login, OTP, lockout, refresh token)
│   │   │   ├── ErrorCatalog.Members.cs     # Errores de Módulo 1 (socios, C.I., afiliaciones, reingreso)
│   │   │   └── ErrorCatalog.Kardex.cs      # Errores base de Módulo 2/3 (saldo, inmutabilidad, gestión)
│   │   └── Exceptions/
│   │       └── DomainException.cs          # Excepción única de dominio que envuelve ErrorDefinition
│   └── Fcpyd.Api/
│       └── Middlewares/
│           └── ExceptionHandlingMiddleware.cs # Captura DomainException y Exception -> JSON estándar
└── tests/
    └── Fcpyd.Domain.Tests/
        └── Errors/
            └── ErrorCatalogTests.cs        # Verifica unicidad de códigos, HTTP status válidos y mensajes no vacíos
```

---

## 4. Diseño de las Clases (Código en Inglés, Comentarios y Mensajes en Español)

### 4.1 `ErrorDefinition.cs`
```csharp
namespace Fcpyd.Domain.Errors;

/// <summary>
/// Definición inmutable de un error estandarizado del sistema.
/// </summary>
/// <param name="StatusCode">Código HTTP asociado (ej. 400, 401, 403, 404, 409, 423, 429, 500).</param>
/// <param name="Code">Código único de error en UPPER_SNAKE_CASE para el frontend.</param>
/// <param name="DefaultMessage">Mensaje predeterminado en español seguro para el usuario.</param>
public sealed record ErrorDefinition(int StatusCode, string Code, string DefaultMessage);
```

### 4.2 `DomainException.cs`
```csharp
using Fcpyd.Domain.Errors;

namespace Fcpyd.Domain.Exceptions;

/// <summary>
/// Excepción de dominio capturada globalmente por ExceptionHandlingMiddleware.
/// </summary>
public sealed class DomainException : Exception
{
    public ErrorDefinition Error { get; }
    public IReadOnlyDictionary<string, string[]>? ValidationErrors { get; }

    public DomainException(
        ErrorDefinition error,
        string? customMessage = null,
        IReadOnlyDictionary<string, string[]>? validationErrors = null)
        : base(customMessage ?? error.DefaultMessage)
    {
        Error = error;
        ValidationErrors = validationErrors;
    }
}
```

### 4.3 Ejemplo de `ErrorCatalog` (Clases parciales por módulo)
Cada entrada **debe llevar su comentario XML en español** explicando exactamente cuándo se usa:

```csharp
namespace Fcpyd.Domain.Errors;

public static partial class ErrorCatalog
{
    public static class Common
    {
        /// <summary>Error genérico cuando uno o más campos de entrada fallan la validación.</summary>
        public static readonly ErrorDefinition ValidationFailed =
            new(400, "VALIDACION_FALLIDA", "Uno o más campos enviados no son válidos.");

        /// <summary>El cliente no envió un token JWT válido o está expirado.</summary>
        public static readonly ErrorDefinition Unauthorized =
            new(401, "NO_AUTENTICADO", "Debes iniciar sesión para acceder a este recurso.");

        /// <summary>El usuario autenticado no tiene el rol requerido para la operación.</summary>
        public static readonly ErrorDefinition Forbidden =
            new(403, "SIN_PERMISOS", "No tienes permisos para realizar esta acción.");

        /// <summary>Se excedió el límite de peticiones por IP (Rate Limiting).</summary>
        public static readonly ErrorDefinition TooManyRequests =
            new(429, "DEMASIADAS_PETICIONES", "Demasiadas peticiones. Intenta nuevamente en unos minutos.");

        /// <summary>Error inesperado no controlado en el servidor (nunca expone detalles internos).</summary>
        public static readonly ErrorDefinition InternalError =
            new(500, "ERROR_INTERNO", "Ocurrió un error interno inesperado. Intenta nuevamente más tarde.");
    }
}
```

---

## 5. Catálogo Inicial de Códigos por Módulo

| Módulo | Propiedad en `ErrorCatalog` | HTTP | `code` | Cuándo se lanza |
| :--- | :--- | :-: | :--- | :--- |
| **Common** | `Common.ValidationFailed` | 400 | `VALIDACION_FALLIDA` | Validación de entrada fallida (incluye `errors` por campo). |
| **Common** | `Common.Unauthorized` | 401 | `NO_AUTENTICADO` | Falta JWT o JWT inválido/expirado. |
| **Common** | `Common.Forbidden` | 403 | `SIN_PERMISOS` | Rol insuficiente (ej. Operador intentando editar C.I./email). |
| **Common** | `Common.TooManyRequests` | 429 | `DEMASIADAS_PETICIONES` | Rate limit por IP excedido. |
| **Common** | `Common.InternalError` | 500 | `ERROR_INTERNO` | Excepción no controlada. |
| **Auth** | `Auth.InvalidCredentials` | 401 | `CREDENCIALES_INVALIDAS` | C.I. o contraseña incorrectos en login. |
| **Auth** | `Auth.AccountInactive` | 403 | `CUENTA_INACTIVA` | Usuario desactivado o bloqueado por retiro definitivo. |
| **Auth** | `Auth.AccountLocked` | 423 | `CUENTA_BLOQUEADA_TEMPORALMENTE` | 5 intentos fallidos consecutivos (bloqueo 15 min). |
| **Auth** | `Auth.InvalidRefreshToken` | 401 | `REFRESH_TOKEN_INVALIDO` | Refresh token inexistente, revocado o expirado. |
| **Auth** | `Auth.EmailAlreadyVerified` | 409 | `EMAIL_YA_VERIFICADO` | Socio pide OTP de primer ingreso teniendo correo verificado. |
| **Auth** | `Auth.EmailInUse` | 409 | `EMAIL_EN_USO` | Correo ya asignado a otro usuario (`email_hash` duplicado). |
| **Auth** | `Auth.OtpCooldownActive` | 429 | `OTP_COOLDOWN_ACTIVO` | Solicitud de OTP antes de cumplir los 2 min de espera. |
| **Auth** | `Auth.OtpHourlyLimitExceeded` | 429 | `OTP_LIMITE_HORA_EXCEDIDO` | Más de 3 códigos OTP solicitados en la última hora. |
| **Auth** | `Auth.OtpExpired` | 400 | `OTP_EXPIRADO` | Código OTP vencido (más de 2 minutos). |
| **Auth** | `Auth.OtpInvalid` | 400 | `OTP_INVALIDO` | Código OTP incorrecto o ya marcado como `usado = true`. |
| **Auth** | `Auth.OtpMaxAttempts` | 429 | `OTP_MAX_INTENTOS` | Superó 5 intentos fallidos sobre el OTP actual. |
| **Members** | `Members.NotFound` | 404 | `SOCIO_NO_ENCONTRADO` | ID de socio inexistente. |
| **Members** | `Members.DuplicateCi` | 409 | `SOCIO_CI_DUPLICADO` | Ya existe un socio con ese `ci_hash`. |
| **Members** | `Members.AlreadyActive` | 409 | `SOCIO_YA_ACTIVO` | Intento de reingreso cuando ya tiene afiliación `ACTIVA`. |
| **Members** | `Members.AffiliationNotRecoverable` | 409 | `AFILIACION_NO_RECUPERABLE` | Intento de `RECOVERY` sobre afiliación `CERRADA_DEFINITIVAMENTE`. |
| **Members** | `Members.InsufficientRejoinAmount` | 400 | `REINGRESO_MONTO_INSUFICIENTE` | Monto de recuperación `< 50%` del retiro definitivo. |
| **Kardex** | `Kardex.ActiveFiscalYearNotFound` | 409 | `GESTION_ACTIVA_NO_ENCONTRADA` | No existe gestión abierta para registrar movimientos. |
| **Kardex** | `Kardex.InsufficientBalance` | 400 | `SALDO_INSUFICIENTE` | Retiro supera el saldo disponible de la afiliación. |

---

## 6. Guía de Uso para Desarrolladores

1. **Lanzar un error con su mensaje predeterminado:**
   ```csharp
   throw new DomainException(ErrorCatalog.Members.DuplicateCi);
   ```
2. **Lanzar un error con mensaje personalizado en español (manteniendo `statusCode` y `code`):**
   ```csharp
   throw new DomainException(
       ErrorCatalog.Members.InsufficientRejoinAmount,
       $"El monto mínimo para recuperar la cuenta es Bs. {minimumRequired:F2}.");
   ```
3. **Lanzar un error de validación con detalle por campo:**
   ```csharp
   throw new DomainException(
       ErrorCatalog.Common.ValidationFailed,
       validationErrors: new Dictionary<string, string[]>
       {
           ["monthlyFee"] = ["La cuota mensual mínima permitida es Bs. 100.00."]
       });
   ```
4. **Si falta un error nuevo al desarrollar otro módulo:**
   - Agregar la nueva entrada `ErrorDefinition` en el archivo `ErrorCatalog.<Modulo>.cs` correspondiente dentro de `Fcpyd.Domain/Errors/`.
   - **Obligatorio:** incluir comentario XML (`/// <summary>...</summary>`) en español explicando cuándo se dispara y verificar que el `Code` no esté repetido ejecutando `ErrorCatalogTests`.

---

## 7. Plan de Verificación
- `dotnet test backend/tests/Fcpyd.Domain.Tests`:
  - Validar por reflexión que **no existen códigos `Code` duplicados** en todo `ErrorCatalog`.
  - Validar que todos los `StatusCode` están en el rango `400..599`.
  - Validar que todos los `DefaultMessage` no están vacíos y terminan con puntuación clara.
- Probar `ExceptionHandlingMiddleware` verificando que `DomainException` y `Exception` genérica devuelven el JSON estándar exacto con `traceId`.
