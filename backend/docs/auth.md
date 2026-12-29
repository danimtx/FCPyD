# Documentación de Endpoints — Módulo 0: Autenticación (`/api/v1/auth`)

> Todas las respuestas de error siguen el formato estándar `{ statusCode, code, message, errors, traceId }`.  
> Los identificadores de usuario (`id` / claim `sub` del JWT) son `Guid` (`UUID`).

---

## 1. `POST /api/v1/auth/login`

- **Permisos:** Público.
- **Protección:** Rate limit `10 req/min` por IP + bloqueo temporal de `15 min` tras `5` intentos fallidos consecutivos por `ci_hash`.
- **Recibe (`application/json`):**
  ```json
  {
    "ci": "1892666",
    "complement": "1d",
    "password": "MiPasswordSeguro123"
  }
  ```
  - `ci`: obligatorio, 5–12 dígitos numéricos.
  - `complement`: opcional (`null` o 1–3 alfanuméricos, normalizado con `.Trim().ToUpperInvariant()`).
  - `password`: obligatorio.
- **Devuelve (`200 OK`):**
  ```json
  {
    "accessToken": "eyJhbGciOiJIUzI1NiIs...",
    "expiresInSeconds": 900,
    "refreshToken": "base64_64_bytes_token...",
    "user": {
      "id": "0195f64a-5717-7562-b3fc-2c963f66afa6",
      "ci": "1892666",
      "complement": "1D",
      "role": "SOCIO",
      "mustChangePassword": true,
      "hasVerifiedEmail": false
    }
  }
  ```
- **Errores posibles:**

| HTTP | `code` | `message` |
| :-: | :--- | :--- |
| 400 | `VALIDACION_FALLIDA` | Uno o más campos enviados no son válidos. |
| 401 | `CREDENCIALES_INVALIDAS` | El C.I. o la contraseña son incorrectos. |
| 403 | `CUENTA_INACTIVA` | Tu cuenta se encuentra inactiva. Comunícate con la administración del FCPyD. |
| 423 | `CUENTA_BLOQUEADA_TEMPORALMENTE` | Cuenta bloqueada temporalmente por múltiples intentos fallidos. Intenta nuevamente en 15 minutos. |
| 429 | `DEMASIADAS_PETICIONES` | Demasiadas peticiones. Intenta nuevamente en unos minutos. |

---

## 2. `POST /api/v1/auth/refresh`

- **Permisos:** Público (requiere `refreshToken` válido).
- **Protección:** Rate limit `20 req/min` por IP + rotación atómica de token.
- **Recibe (`application/json`):**
  ```json
  {
    "refreshToken": "base64_64_bytes_token..."
  }
  ```
- **Devuelve (`200 OK`):**
  ```json
  {
    "accessToken": "eyJhbGciOiJIUzI1NiIs...",
    "expiresInSeconds": 900,
    "refreshToken": "nuevo_base64_64_bytes_token..."
  }
  ```
- **Errores posibles:**

| HTTP | `code` | `message` |
| :-: | :--- | :--- |
| 400 | `VALIDACION_FALLIDA` | Uno o más campos enviados no son válidos. |
| 401 | `REFRESH_TOKEN_INVALIDO` | La sesión expiró o no es válida. Inicia sesión nuevamente. |
| 403 | `CUENTA_INACTIVA` | Tu cuenta se encuentra inactiva. Comunícate con la administración del FCPyD. |
| 429 | `DEMASIADAS_PETICIONES` | Demasiadas peticiones. Intenta nuevamente en unos minutos. |

---

## 3. `POST /api/v1/auth/logout`

- **Permisos:** Público / Autenticado (enviando `refreshToken`).
- **Recibe (`application/json`):**
  ```json
  {
    "refreshToken": "base64_64_bytes_token..."
  }
  ```
- **Devuelve (`200 OK`):**
  ```json
  {
    "message": "Sesión cerrada correctamente."
  }
  ```
- **Errores posibles:**

| HTTP | `code` | `message` |
| :-: | :--- | :--- |
| 400 | `VALIDACION_FALLIDA` | Uno o más campos enviados no son válidos. |

---

## 4. `POST /api/v1/auth/first-login/send-otp`

- **Permisos:** Autenticado (`Bearer JWT`) con `mustChangePassword == true` y `hasVerifiedEmail == false`.
- **Protección:** Cooldown `2 min` + tope `3 OTP/hora` (UPSERT en fila única por `(usuario_id, proposito)`).
- **Recibe (`application/json`):** `{ "email": "socio@uajms.edu.bo" }`
- **Devuelve (`200 OK`):** `{ "message": "Se envió un código de verificación a tu correo electrónico.", "expiresInSeconds": 120 }`
- **Errores posibles:**

| HTTP | `code` | `message` |
| :-: | :--- | :--- |
| 400 | `VALIDACION_FALLIDA` | Correo con formato inválido. |
| 401 | `NO_AUTENTICADO` | Token faltante o expirado. |
| 409 | `EMAIL_YA_VERIFICADO` | Tu correo electrónico ya se encuentra verificado. |
| 409 | `EMAIL_EN_USO` | El correo electrónico ya está registrado por otro usuario. |
| 429 | `OTP_COOLDOWN_ACTIVO` | Debes esperar 2 minutos antes de solicitar un nuevo código. |
| 429 | `OTP_LIMITE_HORA_EXCEDIDO` | Alcanzaste el límite de solicitudes de código por hora. |

---

## 5. `POST /api/v1/auth/first-login/complete`

- **Permisos:** Autenticado (`Bearer JWT`) con `mustChangePassword == true`.
- **Recibe (`application/json`):**
  - Caso A (`hasVerifiedEmail == true`): `{ "newPassword": "MiNuevaPassword2026!" }`
  - Caso B (`hasVerifiedEmail == false`): `{ "email": "socio@uajms.edu.bo", "otpCode": "482910", "newPassword": "MiNuevaPassword2026!" }`
- **Devuelve (`200 OK`):** `{ "message": "...", "accessToken": "...", "expiresInSeconds": 900, "refreshToken": "..." }`
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `400 OTP_EXPIRADO`, `400 OTP_INVALIDO`, `409 EMAIL_EN_USO`, `429 OTP_MAX_INTENTOS`.

---

## 6. `POST /api/v1/auth/password-reset/send-otp`

- **Permisos:** Público.
- **Protección:** Rate limit `5 req/15 min` por IP + cooldown `2 min` + máx. `3 OTP/hora` + respuesta genérica anti-enumeración.
- **Recibe (`application/json`):** `{ "ci": "1892666", "complement": "1D", "email": "socio@uajms.edu.bo" }`
- **Devuelve (`200 OK`):** `{ "message": "Si los datos coinciden con una cuenta verificada, enviamos un código de recuperación a tu correo.", "expiresInSeconds": 120 }`
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `429 DEMASIADAS_PETICIONES`, `429 OTP_COOLDOWN_ACTIVO`, `429 OTP_LIMITE_HORA_EXCEDIDO`.

---

## 7. `POST /api/v1/auth/password-reset/confirm`

- **Permisos:** Público.
- **Protección:** Rate limit `10 req/15 min` por IP + máx. `5` intentos por OTP + revocación total de `refresh_tokens`.
- **Recibe (`application/json`):** `{ "ci": "1892666", "complement": "1D", "otpCode": "482910", "newPassword": "NuevaPasswordSegura2026!" }`
- **Devuelve (`200 OK`):** `{ "message": "Contraseña restablecida correctamente. Ya puedes iniciar sesión." }`
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `400 OTP_EXPIRADO`, `400 OTP_INVALIDO`, `429 OTP_MAX_INTENTOS`, `429 DEMASIADAS_PETICIONES`.
