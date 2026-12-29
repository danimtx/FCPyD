# Documentación de Endpoints — Módulo 2: Kardex Inmutable y Operaciones Financieras (`/api/v1`)

> **IDs híbridos:** `memberId` y `affiliationId` son `Guid` (`UUID`); `movementId` y `fiscalYearId` son `long` (`BIGINT`).  
> **Inmutabilidad:** `kardex_movimientos` es estrictamente `INSERT`-only; todas las escrituras usan transacciones ACID con bloqueo `FOR UPDATE` sobre `afiliaciones`.

---

## 1. `GET /api/v1/members/{memberId}/kardex`

- **Permisos:** `ADMINISTRADOR`, `OPERADOR` *(afiliaciones históricas solo `ADMINISTRADOR`)*.
- **Query Params:** `fiscalYearId` (long, defecto gestión activa), `affiliationId` (Guid opcional), `type` (opcional), `pageSize` (default `50`, máx. `100`), `pageToken` (Base64URL opaco).
- **Devuelve (`200 OK`):** `{ memberId, affiliationId, fiscalYearCode, summary, items, pageSize, nextPageToken, hasMore }`.
- **Errores:** `400 VALIDACION_FALLIDA`, `403 SIN_PERMISOS`, `404 SOCIO_NO_ENCONTRADO`, `404 GESTION_NO_ENCONTRADA`.

---

## 2. `GET /api/v1/kardex/monthly-summary`

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Query Params:** `fiscalYearId` (long opcional), `year` (int opcional), `month` (int `1..12` opcional).
- **Devuelve (`200 OK`):** `{ fiscalYearId, fiscalYearCode, months: [{ year, month, contributingMembersCount, pausedMembersCount, totalContributionsAmount, reversalsCount, totalReversalsAmount, totalWithdrawalsAmount, totalInterestAmount }] }`.
- **Errores:** `400 VALIDACION_FALLIDA`, `404 GESTION_NO_ENCONTRADA`, `409 GESTION_ACTIVA_NO_ENCONTRADA`.

---

## 3. `POST /api/v1/members/{memberId}/contributions`

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Recibe (`application/json`):** `{ periodYear, periodMonth, amount (opcional, defecto cuota del socio >= 100.00), movementDate (opcional), observation (opcional) }`.
- **Devuelve (`201 Created`):** `{ movementId (long), memberId (Guid), affiliationId (Guid), movementType, amount, previousBalance, resultingBalance, createdAt }`.
- **Errores:** `400 VALIDACION_FALLIDA`, `404 SOCIO_NO_ENCONTRADO`, `409 SOCIO_SIN_AFILIACION_ACTIVA`, `409 GESTION_ACTIVA_NO_ENCONTRADA`, `409 GESTION_CERRADA`, `409 APORTE_PERIODO_DUPLICADO`.

---

## 4. `POST /api/v1/members/{memberId}/withdrawals/partial`

- **Permisos:** `ADMINISTRADOR`.
- **Recibe (`application/json`):** `{ amount (> 0 y < saldo_actual), movementDate (opcional), observation (obligatoria) }`.
- **Devuelve (`201 Created`):** asiento `RETIRO_PARCIAL` con monto negativo y saldo resultante.
- **Errores:** `400 VALIDACION_FALLIDA`, `400 RETIRO_PARCIAL_EXCEDE_SALDO`, `404 SOCIO_NO_ENCONTRADO`, `409 SOCIO_SIN_AFILIACION_ACTIVA`, `409 GESTION_ACTIVA_NO_ENCONTRADA`.

---

## 5. `POST /api/v1/members/{memberId}/withdrawals/final`

- **Permisos:** `ADMINISTRADOR`.
- **Recibe (`application/json`):** `{ movementDate (opcional), observation (obligatoria) }`.
- **Devuelve (`200 OK`):** `{ movementId, memberId, affiliationId, affiliationStatus: "RETIRADA_RECUPERABLE", liquidatedAmount, minimumRecoveryAmount, resultingBalance: 0.00, message }`.
- **Errores:** `400 VALIDACION_FALLIDA`, `400 SALDO_INSUFICIENTE`, `404 SOCIO_NO_ENCONTRADO`, `409 SOCIO_SIN_AFILIACION_ACTIVA`, `409 GESTION_ACTIVA_NO_ENCONTRADA`.
