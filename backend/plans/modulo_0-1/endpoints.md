# Especificación de Endpoints — Módulo 0 (Auth) y Módulo 1 (Members / Padrón de Socios)

> **Convenciones generales:**
> - **Prefijo base:** `/api/v1`
> - **Código y propiedades JSON en inglés** (`camelCase`).
> - **Mensajes de error (`message`) en español.**
> - **C.I. y Complemento separados:** `ci` (obligatorio, 5–12 dígitos) y `complement` (opcional, `null` o 1–3 alfanuméricos). El backend siempre normaliza `complement` con `.Trim().ToUpperInvariant()` sin importar si llega en minúsculas o mayúsculas, y las búsquedas son insensibles a mayúsculas/minúsculas y acentos.
> - **Formato estándar de error en TODOS los endpoints:**
>   ```json
>   {
>     "statusCode": 400,
>     "code": "ERROR_CODE",
>     "message": "Mensaje descriptivo en español.",
>     "errors": null,
>     "traceId": "0HN..."
>   }
>   ```
> - **Montos monetarios:** siempre `decimal` redondeado a **2 decimales** (Bolivianos).
> - **Identificadores (IDs):** `Guid` (`UUID`) para `userId`, `memberId` (`id` de socio), `affiliationId` y `pauseId`.
> - **Paginación por Token (Cursor):** todo endpoint listado/paginado recibe `pageSize` y `pageToken` (opcional, Base64URL opaco) y devuelve `items`, `pageSize`, `nextPageToken` (`null` en la última página) y `hasMore`.

---

## MÓDULO 0 — Autenticación (`/api/v1/auth`)

### 1. `POST /api/v1/auth/login`
Autentica a un usuario (`ADMINISTRADOR`, `OPERADOR` o `SOCIO`) por `ci` + `complement` (opcional) y `password`.

- **Permisos:** Público.
- **Protección:** Rate limit `10 req/min` por IP + bloqueo temporal de `15 min` tras `5` fallos consecutivos por `ci_hash`.
- **Request Body:**
  ```json
  {
    "ci": "1892666",
    "complement": "1d",
    "password": "MiPasswordSeguro123"
  }
  ```
  *(Si el usuario no tiene complemento, enviar `"complement": null` o cadena vacía; el backend normaliza `"1d"` → `"1D"`).*
- **Response `200 OK`:**
  ```json
  {
    "accessToken": "eyJhbGciOiJIUzI1NiIs...",
    "expiresInSeconds": 900,
    "refreshToken": "base64_64_bytes_token...",
    "user": {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "ci": "1892666",
      "complement": "1D",
      "role": "SOCIO",
      "mustChangePassword": true,
      "hasVerifiedEmail": false
    }
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `ci` inválido o campos vacíos.
  - `401 CREDENCIALES_INVALIDAS` — C.I., complemento o contraseña incorrectos.
  - `403 CUENTA_INACTIVA` — Usuario desactivado por retiro definitivo.
  - `423 CUENTA_BLOQUEADA_TEMPORALMENTE` — Excedió 5 intentos fallidos (15 min de espera).
  - `429 DEMASIADAS_PETICIONES` — Rate limit por IP excedido.

---

### 2. `POST /api/v1/auth/refresh`
Renueva el `accessToken` expirado aplicando rotación de `refreshToken`.

- **Permisos:** Público (requiere `refreshToken` válido).
- **Protección:** Rate limit `20 req/min` por IP.
- **Request Body:**
  ```json
  {
    "refreshToken": "base64_64_bytes_token..."
  }
  ```
- **Response `200 OK`:**
  ```json
  {
    "accessToken": "eyJhbGciOiJIUzI1NiIs...",
    "expiresInSeconds": 900,
    "refreshToken": "nuevo_base64_64_bytes_token..."
  }
  ```
- **Errores posibles:**
  - `401 REFRESH_TOKEN_INVALIDO` — Token inexistente, revocado o expirado.
  - `403 CUENTA_INACTIVA` — La cuenta fue desactivada mientras el token seguía vigente.

---

### 3. `POST /api/v1/auth/logout`
Cierra la sesión revocando/eliminando el `refreshToken` en la base de datos.

- **Permisos:** Autenticado (o enviando `refreshToken`).
- **Request Body:**
  ```json
  {
    "refreshToken": "base64_64_bytes_token..."
  }
  ```
- **Response `200 OK`:**
  ```json
  {
    "message": "Sesión cerrada correctamente."
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `refreshToken` vacío.

---

### 4. `POST /api/v1/auth/first-login/send-otp`
Envía un código OTP (validez **2 minutos**) vía Brevo al correo que un socio migrado desea registrar en su primer ingreso. **Solo se llama cuando `hasVerifiedEmail == false`.**

- **Permisos:** Autenticado (`Bearer JWT`) con `mustChangePassword == true` y `hasVerifiedEmail == false`.
- **Protección:** Cooldown de `2 min` + máx. `3 OTP/hora` por usuario (UPSERT en fila única de `codigos_verificacion_otp`).
- **Request Body:**
  ```json
  {
    "email": "socio@uajms.edu.bo"
  }
  ```
- **Response `200 OK`:**
  ```json
  {
    "message": "Se envió un código de verificación a tu correo electrónico.",
    "expiresInSeconds": 120
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — Correo con formato inválido.
  - `409 EMAIL_YA_VERIFICADO` — El usuario ya tiene un correo verificado (no necesita este paso).
  - `409 EMAIL_EN_USO` — El correo ya está registrado por otro usuario.
  - `429 OTP_COOLDOWN_ACTIVO` — Debe esperar 2 minutos antes de solicitar otro código.
  - `429 OTP_LIMITE_HORA_EXCEDIDO` — Superó el máximo de 3 códigos en la última hora.

---

### 5. `POST /api/v1/auth/first-login/complete`
Completa el primer ingreso actualizando la contraseña (y verificando/guardando el correo solo si aún no tenía uno).

- **Permisos:** Autenticado (`Bearer JWT`) con `mustChangePassword == true`.
- **Request Body (Caso A — Socio nuevo o con correo ya verificado, sin OTP):**
  ```json
  {
    "newPassword": "MiNuevaPassword2026!"
  }
  ```
- **Request Body (Caso B — Socio migrado sin correo verificado, con OTP):**
  ```json
  {
    "email": "socio@uajms.edu.bo",
    "otpCode": "482910",
    "newPassword": "MiNuevaPassword2026!"
  }
  ```
- **Response `200 OK`:**
  ```json
  {
    "message": "Cuenta activada y contraseña actualizada correctamente.",
    "accessToken": "nuevo_jwt_actualizado...",
    "expiresInSeconds": 900,
    "refreshToken": "nuevo_refresh_token..."
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — Contraseña débil o faltan `email`/`otpCode` cuando `hasVerifiedEmail == false`.
  - `400 OTP_EXPIRADO` — Pasaron más de 2 minutos.
  - `400 OTP_INVALIDO` — Código incorrecto o ya usado (`usado = true`).
  - `429 OTP_MAX_INTENTOS` — Superó 5 intentos fallidos sobre el código actual.

---

### 6. `POST /api/v1/auth/password-reset/send-otp`
Solicita un código OTP (validez **2 minutos**) al correo verificado del socio para restablecer su contraseña y registra el intento en `auditoria_reseteo_password`.

- **Permisos:** Público.
- **Protección:** Rate limit `5 req/15 min` por IP + cooldown `2 min` + máx. `3 OTP/hora` por `ci_hash` + respuesta anti-enumeración.
- **Request Body:**
  ```json
  {
    "ci": "1892666",
    "complement": "1D",
    "email": "socio@uajms.edu.bo"
  }
  ```
  *(`complement` puede ser `null` y se normaliza automáticamente a mayúsculas).*
- **Response `200 OK` (siempre genérica para no revelar si los datos existen):**
  ```json
  {
    "message": "Si los datos coinciden con una cuenta verificada, enviamos un código de recuperación a tu correo.",
    "expiresInSeconds": 120
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — Formato de C.I., complemento o correo inválido.
  - `429 DEMASIADAS_PETICIONES` — Rate limit por IP excedido.
  - `429 OTP_COOLDOWN_ACTIVO` — Cooldown de 2 min activo para ese C.I.

---

### 7. `POST /api/v1/auth/password-reset/confirm`
Valida el código OTP, actualiza la contraseña, marca `usado = true`, revoca todos los `refresh_tokens` previos del usuario y marca `completado = true` en `auditoria_reseteo_password`.

- **Permisos:** Público.
- **Protección:** Rate limit `10 req/15 min` por IP + máx. `5` intentos por OTP.
- **Request Body:**
  ```json
  {
    "ci": "1892666",
    "complement": "1D",
    "otpCode": "482910",
    "newPassword": "NuevaPasswordSegura2026!"
  }
  ```
- **Response `200 OK`:**
  ```json
  {
    "message": "Contraseña restablecida correctamente. Ya puedes iniciar sesión."
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — Contraseña no cumple requisitos mínimos o formato de C.I. inválido.
  - `400 OTP_EXPIRADO` — El código venció (más de 2 min).
  - `400 OTP_INVALIDO` — Código incorrecto o ya utilizado.
  - `429 OTP_MAX_INTENTOS` — Superó los 5 intentos fallidos sobre el código.

---

## MÓDULO 1 — Padrón de Socios, Afiliaciones y Pausas (`/api/v1/members`)

### 8. `GET /api/v1/members`
Listado paginado del padrón + buscador instantáneo por C.I., complemento, nombres o apellidos (descifrado en memoria C# en <2 ms, insensible a mayúsculas/minúsculas y acentos).

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Query Params:**
  - `q` *(opcional, string)*: filtro parcial insensible a mayúsculas/minúsculas y acentos sobre `ci`, `complement`, `firstName`, `lastName`.
  - `status` *(opcional, enum)*: `ACTIVA`, `RETIRADA_RECUPERABLE`, `CERRADA_DEFINITIVAMENTE`.
  - `pageSize` *(opcional, int, default `25`, máx. `100`)* y `pageToken` *(opcional, string opaco Base64URL devuelto por la página anterior; omitir para la primera página)*.
- **Response `200 OK`:**
  ```json
  {
    "items": [
      {
        "id": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
        "ci": "1892666",
        "complement": "1D",
        "firstName": "ROSMERY",
        "lastName": "ALBA DURAN",
        "monthlyFee": 100.00,
        "joinYear": 2024,
        "joinMonth": 9,
        "affiliationStatus": "ACTIVA",
        "hasActiveContributionPause": false,
        "currentBalance": 2300.27
      }
    ],
    "pageSize": 25,
    "nextPageToken": "eyJsYXN0SWQiOjI1fQ",
    "hasMore": true
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `pageSize` fuera de rango (`1..100`) o `pageToken` inválido/corrupto.
  - `401 NO_AUTENTICADO` / `403 SIN_PERMISOS`.

---

### 9. `GET /api/v1/members/{id}`
Ficha completa del socio + vista resumen financiera de la gestión activa.

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Path Params:** `id` *(Guid / UUID del socio)*.
- **Response `200 OK`:**
  ```json
  {
    "id": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
    "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "ci": "1892666",
    "complement": "1D",
    "firstName": "ROSMERY",
    "lastName": "ALBA DURAN",
    "email": "rosmery@uajms.edu.bo",
    "emailVerified": true,
    "phone": "72912345",
    "isUserActive": true,
    "monthlyFee": 100.00,
    "activeAffiliation": {
      "id": "b2c3d4e5-6f7a-48b9-8c0d-2e3f4a5b6c7d",
      "affiliationNumber": 1,
      "joinYear": 2024,
      "joinMonth": 9,
      "status": "ACTIVA",
      "gracePeriodCompleted": true,
      "graceContributionsCount": 3,
      "graceContributionsAmount": 350.00
    },
    "currentFiscalYearSummary": {
      "fiscalYearCode": "2025-2026",
      "netSavingsThisYear": 1200.00,
      "interestEarnedThisYear": 72.05,
      "accumulatedBalance": 2300.27
    }
  }
  ```
- **Errores posibles:**
  - `404 SOCIO_NO_ENCONTRADO`.

---

### 10. `GET /api/v1/members/{id}/affiliations`
Historial completo de ciclos de afiliación del socio (1ª, 2ª afiliación, retiros definitivos y elegibilidad de recuperación).

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Path Params:** `id` *(Guid / UUID del socio)*.
- **Response `200 OK`:**
  ```json
  {
    "memberId": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
    "ci": "4120747",
    "complement": null,
    "affiliations": [
      {
        "id": "11111111-2222-4333-8444-555555555555",
        "affiliationNumber": 1,
        "joinYear": 2023,
        "joinMonth": 6,
        "status": "CERRADA_DEFINITIVAMENTE",
        "finalWithdrawalAmount": 1200.00,
        "finalWithdrawalDate": "2024-02-15T14:30:00Z",
        "currentBalance": 0.00,
        "isRecoverable": false
      },
      {
        "id": "66666666-7777-4888-8999-aaaaaaaaaaaa",
        "affiliationNumber": 2,
        "joinYear": 2025,
        "joinMonth": 4,
        "status": "ACTIVA",
        "finalWithdrawalAmount": null,
        "finalWithdrawalDate": null,
        "currentBalance": 1486.85,
        "isRecoverable": false
      }
    ]
  }
  ```
- **Errores posibles:**
  - `404 SOCIO_NO_ENCONTRADO`.

---

### 11. `POST /api/v1/members`
Alta atómica de un socio nuevo.
- **Correo obligatorio** (`email` no puede ser `null`; nace con `email_verificado = true`).
- Crea `Usuario` (clave inicial = solo dígitos `ci`, `debe_cambiar_clave = true`), `Socio` cifrado, `Afiliacion #1` e inserta de inmediato el asiento `APORTE_INICIAL` (`initialDepositAmount`, por defecto `150.00`) en `kardex_movimientos` para `(joinYear, joinMonth)` (el Worker omite automáticamente ese mes).

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Request Body:**
  ```json
  {
    "ci": "7179895",
    "complement": null,
    "firstName": "ABIGAIL SOLEDAD",
    "lastName": "ABAN PIZARRO",
    "email": "abigail@uajms.edu.bo",
    "phone": null,
    "monthlyFee": 100.00,
    "initialDepositAmount": 150.00,
    "joinYear": 2026,
    "joinMonth": 6
  }
  ```
- **Response `201 Created`:**
  ```json
  {
    "id": "c3d4e5f6-7a8b-49c0-8d1e-3f4a5b6c7d8e",
    "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "affiliationId": "d4e5f6a7-8b9c-40d1-8e2f-4a5b6c7d8e9f",
    "ci": "7179895",
    "complement": null,
    "fullName": "ABIGAIL SOLEDAD ABAN PIZARRO",
    "email": "abigail@uajms.edu.bo",
    "phone": null,
    "monthlyFee": 100.00,
    "currentBalance": 150.00
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `email` faltante/inválido, `ci` no numérico, `monthlyFee < 100.00`, `initialDepositAmount <= 0` o mes fuera de `1..12`.
  - `409 SOCIO_CI_DUPLICADO` — Ya existe un socio con el mismo par `(ci, complement)`.
  - `409 EMAIL_EN_USO` — Correo ya registrado por otro usuario.
  - `409 GESTION_ACTIVA_NO_ENCONTRADA` — No hay gestión abierta para registrar el aporte inicial.

---

### 12. `PUT /api/v1/members/{id}`
Actualiza datos personales de la ficha del socio (re-cifrando PII y recalculando blind indexes). **No modifica `monthlyFee` ni saldos.**

- **Permisos:** `ADMINISTRADOR`, `OPERADOR` *(corrección de `ci`, `complement` o `email` restringida solo a `ADMINISTRADOR`)*.
- **Path Params:** `id` *(Guid / UUID)*.
- **Request Body:**
  ```json
  {
    "ci": "7179895",
    "complement": "1D",
    "firstName": "ABIGAIL SOLEDAD",
    "lastName": "ABAN PIZARRO",
    "email": "abigail@uajms.edu.bo",
    "phone": "72912345"
  }
  ```
- **Response `200 OK`:**
  ```json
  {
    "id": "c3d4e5f6-7a8b-49c0-8d1e-3f4a5b6c7d8e",
    "ci": "7179895",
    "complement": "1D",
    "firstName": "ABIGAIL SOLEDAD",
    "lastName": "ABAN PIZARRO",
    "email": "abigail@uajms.edu.bo",
    "phone": "72912345",
    "emailVerified": true
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA`.
  - `403 SIN_PERMISOS` — Si un `OPERADOR` intenta modificar `ci`, `complement` o `email`.
  - `404 SOCIO_NO_ENCONTRADO`.
  - `409 SOCIO_CI_DUPLICADO` / `409 EMAIL_EN_USO`.

---

### 13. `POST /api/v1/members/{id}/rejoin`
Procesa el reingreso de un socio retirado sobre su mismo `(ci, complement)` en modo `RECOVERY` o `NEW_AFFILIATION`, registrando de inmediato el depósito inicial en `kardex_movimientos` para `(rejoinYear, rejoinMonth)` (el Worker omite automáticamente ese mes).

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Path Params:** `id` *(Guid / UUID)*.
- **Request Body (Modo `RECOVERY` — recuperación con `>= 50%` del retiro definitivo):**
  ```json
  {
    "mode": "RECOVERY",
    "initialDepositAmount": 1250.00,
    "monthlyFee": 100.00,
    "rejoinYear": 2026,
    "rejoinMonth": 6
  }
  ```
- **Request Body (Modo `NEW_AFFILIATION` — nueva afiliación con defecto `150.00`, cierra permanentemente la anterior):**
  ```json
  {
    "mode": "NEW_AFFILIATION",
    "initialDepositAmount": 150.00,
    "monthlyFee": 100.00,
    "rejoinYear": 2026,
    "rejoinMonth": 6
  }
  ```
- **Response `200 OK`:**
  ```json
  {
    "memberId": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
    "affiliationId": "e5f6a7b8-9c0d-41e2-8f3a-5b6c7d8e9f0a",
    "affiliationNumber": 2,
    "mode": "NEW_AFFILIATION",
    "status": "ACTIVA",
    "currentBalance": 150.00,
    "gracePeriodCompleted": false,
    "message": "Reingreso registrado correctamente."
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `mode` inválido, `monthlyFee < 100.00` o `initialDepositAmount <= 0`.
  - `400 REINGRESO_MONTO_INSUFICIENTE` — En `RECOVERY`, `initialDepositAmount` es menor al 50% de `monto_retiro_definitivo`.
  - `404 SOCIO_NO_ENCONTRADO`.
  - `409 SOCIO_YA_ACTIVO` — El socio ya tiene una afiliación en estado `ACTIVA`.
  - `409 AFILIACION_NO_RECUPERABLE` — Se solicitó `RECOVERY` pero la afiliación previa está en `CERRADA_DEFINITIVAMENTE`.

---

### 14. Pausas de Aportes Automáticos (`/api/v1/members/{id}/contribution-pauses`)
Permite que el **Worker** omita el abono mensual de un socio en meses seleccionados o desde un mes en adelante (ej. licencia sin goce de haberes o despido pendiente de retiro), **sin desactivar su cuenta y manteniendo el cálculo de intereses trimestrales sobre su saldo**.

#### 14.1 `GET /api/v1/members/{id}/contribution-pauses`
- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Response `200 OK`:**
  ```json
  {
    "memberId": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
    "pauses": [
      {
        "id": "f6a7b8c9-0d1e-42f3-8a4b-6c7d8e9f0a1b",
        "type": "FROM_DATE_INDEFINITE",
        "startYear": 2026,
        "startMonth": 7,
        "periods": null,
        "reason": "Licencia sin goce de haberes",
        "isActive": true,
        "createdAt": "2026-06-20T15:00:00Z"
      }
    ]
  }
  ```

#### 14.2 `POST /api/v1/members/{id}/contribution-pauses`
- **Permisos:** `ADMINISTRADOR`.
- **Request Body (Opción A — Desde un mes/año en adelante):**
  ```json
  {
    "type": "FROM_DATE_INDEFINITE",
    "startYear": 2026,
    "startMonth": 7,
    "reason": "Despido indirecto pendiente de retiro definitivo"
  }
  ```
- **Request Body (Opción B — Meses/años específicos):**
  ```json
  {
    "type": "SPECIFIC_PERIODS",
    "periods": [
      { "year": 2026, "month": 7 },
      { "year": 2026, "month": 8 }
    ],
    "reason": "Licencia sin goce de haberes por 2 meses"
  }
  ```
- **Response `201 Created`:** devuelve la pausa registrada con su `id`.
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — Tipo inválido o lista de periodos vacía.
  - `404 SOCIO_NO_ENCONTRADO`.
  - `409 SOCIO_SIN_AFILIACION_ACTIVA` — No tiene afiliación activa sobre la cual pausar aportes.

#### 14.3 `DELETE /api/v1/members/{id}/contribution-pauses/{pauseId}`
- **Permisos:** `ADMINISTRADOR`.
- **Descripción:** Cancela/desactiva una pausa (`isActive = false`) para que el Worker vuelva a abonar las cuotas mensuales desde el siguiente periodo.
- **Response `200 OK`:**
  ```json
  {
    "message": "Pausa de aportes cancelada correctamente."
  }
  ```
- **Errores posibles:**
  - `404 PAUSA_NO_ENCONTRADA`.
