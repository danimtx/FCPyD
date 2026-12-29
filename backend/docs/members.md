# Documentación de Endpoints — Módulo 1: Padrón de Socios, Afiliaciones y Pausas (`/api/v1/members`)

> **IDs:** `memberId`, `userId`, `affiliationId` y `pauseId` son `Guid` (`UUID`).  
> **Paginación:** basada en cursor opaco `pageToken` (Base64URL) + `pageSize`.  
> **Montos:** `decimal` redondeado a 2 decimales (Bs.).

---

## 1. `GET /api/v1/members`

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Query Params:**
  - `q` *(opcional)*: búsqueda parcial insensible a mayúsculas, minúsculas y acentos sobre `ci`, `complement`, `firstName` y `lastName`.
  - `status` *(opcional)*: `ACTIVA`, `RETIRADA_RECUPERABLE`, `CERRADA_DEFINITIVAMENTE`.
  - `pageSize` *(opcional, default `25`, máx. `100`)*.
  - `pageToken` *(opcional, Base64URL opaco)*.
- **Devuelve (`200 OK`):** `{ items: [...], pageSize, nextPageToken, hasMore }`.
- **Errores posibles:** `400 VALIDACION_FALLIDA` (`status`, `pageSize` o `pageToken` inválido), `401 NO_AUTENTICADO`, `403 SIN_PERMISOS`.

---

## 2. `GET /api/v1/members/{id}`

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Path Params:** `id` (`Guid`).
- **Devuelve (`200 OK`):** ficha del socio con `id` (`Guid`), `userId` (`Guid`), `ci`, `complement`, `firstName`, `lastName`, `email`, `emailVerified`, `phone` (`null` si no registrado), `isUserActive`, `monthlyFee`, `activeAffiliation` y `currentFiscalYearSummary`.
- **Errores posibles:** `404 SOCIO_NO_ENCONTRADO`, `401 NO_AUTENTICADO`, `403 SIN_PERMISOS`.

---

## 3. `GET /api/v1/members/{id}/affiliations`

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Path Params:** `id` (`Guid`).
- **Devuelve (`200 OK`):** `{ memberId, ci, complement, affiliations: [{ id, affiliationNumber, joinYear, joinMonth, status, finalWithdrawalAmount, finalWithdrawalDate, currentBalance, isRecoverable }] }`.
- **Errores posibles:** `404 SOCIO_NO_ENCONTRADO`, `401 NO_AUTENTICADO`, `403 SIN_PERMISOS`.

---

## 4. `POST /api/v1/members`

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Recibe (`application/json`):** `{ ci, complement, firstName, lastName, email, phone, monthlyFee, initialDepositAmount, joinYear, joinMonth }` (`email` obligatorio, `phone` opcional cifrado, `initialDepositAmount` defecto `150.00`).
- **Devuelve (`201 Created`):** `{ id (Guid), userId (Guid), affiliationId (Guid), ci, complement, fullName, email, phone, monthlyFee, currentBalance }`.
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `409 SOCIO_CI_DUPLICADO`, `409 EMAIL_EN_USO`, `409 GESTION_ACTIVA_NO_ENCONTRADA`.

---

## 5. `PUT /api/v1/members/{id}`

- **Permisos:** `ADMINISTRADOR`, `OPERADOR` *(cambio de `ci`, `complement` o `email` restringido a `ADMINISTRADOR`)*.
- **Path Params:** `id` (`Guid`).
- **Recibe (`application/json`):** `{ ci, complement, firstName, lastName, email, phone }`. Nunca modifica `monthlyFee` ni saldos.
- **Devuelve (`200 OK`):** `{ id, ci, complement, firstName, lastName, email, phone, emailVerified }`.
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `403 SIN_PERMISOS`, `404 SOCIO_NO_ENCONTRADO`, `409 SOCIO_CI_DUPLICADO`, `409 EMAIL_EN_USO`.

---

## 6. `POST /api/v1/members/{id}/rejoin`

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Path Params:** `id` (`Guid`).
- **Recibe (`application/json`):** `{ mode ("RECOVERY" | "NEW_AFFILIATION"), initialDepositAmount, monthlyFee, rejoinYear, rejoinMonth }`.
- **Devuelve (`200 OK`):** `{ memberId, affiliationId, affiliationNumber, mode, status, currentBalance, gracePeriodCompleted, message }`.
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `400 REINGRESO_MONTO_INSUFICIENTE`, `404 SOCIO_NO_ENCONTRADO`, `409 SOCIO_YA_ACTIVO`, `409 AFILIACION_NO_RECUPERABLE`, `409 GESTION_ACTIVA_NO_ENCONTRADA`.

---

## 7. Pausas de Aportes Automáticos (`/api/v1/members/{id}/contribution-pauses`)

- `GET /api/v1/members/{id}/contribution-pauses` (`ADMINISTRADOR`, `OPERADOR`): lista pausas activas e inactivas del socio.
- `POST /api/v1/members/{id}/contribution-pauses` (`ADMINISTRADOR`): crea pausa `FROM_DATE_INDEFINITE` (`startYear`, `startMonth`) o `SPECIFIC_PERIODS` (`periods: [{ year, month }]`) con `reason` obligatoria. Exige afiliación `ACTIVA` (`409 SOCIO_SIN_AFILIACION_ACTIVA`). Nunca desactiva cuenta ni frena intereses.
- `DELETE /api/v1/members/{id}/contribution-pauses/{pauseId}` (`ADMINISTRADOR`): desactiva la pausa (`isActive = false`). Devuelve `404 PAUSA_NO_ENCONTRADA` si no existe.
