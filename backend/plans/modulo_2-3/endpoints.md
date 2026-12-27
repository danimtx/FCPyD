# Especificación de Endpoints — Módulo 2 (Aportes, Retiros, Extornos y Kardex) y Módulo 3 (Gestión y Cierre Anual)

> **Convenciones generales:**
> - **Prefijo base:** `/api/v1`
> - **Rutas limpias:** `/kardex` es exclusivamente de **lectura (`GET`)**; las operaciones de negocio (`POST`) registran los asientos en el Kardex automáticamente dentro de transacciones ACID.
> - **Código y propiedades JSON en inglés (`camelCase`); mensajes de error en español.**
> - **Montos monetarios:** `decimal` redondeado siempre a **2 decimales** (Bolivianos).
> - **Identificadores (IDs):** `Guid` (`UUID`) para `memberId` y `affiliationId`; `long` (`BIGINT`) para `movementId`, `fiscalYearId` y `discountId`.
> - **Paginación por Token (Cursor):** todo endpoint listado/paginado recibe `pageSize` y `pageToken` (opcional, Base64URL opaco) y devuelve `items`, `pageSize`, `nextPageToken` (`null` en la última página) y `hasMore`.
> - **Errores:** Usar siempre `ErrorCatalog` + `DomainException` con el formato estándar `{ statusCode, code, message, errors, traceId }`.

---

## MÓDULO 2 — Consultas de Kardex y Operaciones Financieras

### 1. `GET /api/v1/members/{memberId}/kardex`
Consulta el historial cronológico inmutable de movimientos de un socio y el resumen financiero de la gestión consultada.

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Path Params:** `memberId` *(Guid / UUID)*.
- **Query Params:**
  - `fiscalYearId` *(opcional, long; defecto gestión activa)*
  - `affiliationId` *(opcional, Guid / UUID; defecto afiliación activa/última; `ADMINISTRADOR` puede consultar históricas)*
  - `type` *(opcional, string; filtro por `tipo_movimiento`)*
  - `pageSize` *(opcional, int, default `50`, máx. `100`)* y `pageToken` *(opcional, string opaco Base64URL de la página anterior; omitir para la primera página)*
- **Response `200 OK`:**
  ```json
  {
    "memberId": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
    "affiliationId": "b2c3d4e5-6f7a-48b9-8c0d-2e3f4a5b6c7d",
    "fiscalYearCode": "2026-2027",
    "summary": {
      "openingBalance": 2300.27,
      "totalContributions": 1200.00,
      "totalInterest": 98.45,
      "totalSurplus": 0.00,
      "totalDiscounts": 0.00,
      "totalWithdrawals": 0.00,
      "currentBalance": 3598.72
    },
    "items": [
      {
        "id": 1054,
        "movementDate": "2026-06-25",
        "periodYear": 2026,
        "periodMonth": 6,
        "movementType": "APORTE_MENSUAL",
        "amount": 100.00,
        "previousBalance": 2300.27,
        "resultingBalance": 2400.27,
        "appliedRate": null,
        "originMovementId": null,
        "observation": "Aporte mensual automático - Planilla 2026-06",
        "createdBy": null,
        "createdAt": "2026-06-25T06:00:05Z"
      }
    ],
    "pageSize": 50,
    "nextPageToken": "eyJsYXN0TW92ZW1lbnRJZCI6MTA1NH0",
    "hasMore": true
  }
  ```
- **Errores posibles:** `400 VALIDACION_FALLIDA` (`pageSize` fuera de rango o `pageToken` inválido), `404 SOCIO_NO_ENCONTRADO`, `404 GESTION_NO_ENCONTRADA`.

---

### 2. `GET /api/v1/kardex/monthly-summary`
Resumen mensual consolidado del fondo para conciliación contra las planillas de RRHH.

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Query Params:**
  - `fiscalYearId` *(opcional, long; defecto gestión activa)*
  - `year` *(opcional, int)*, `month` *(opcional, int `1..12`)* — si se omiten, devuelve el desglose de todos los meses de la gestión.
- **Response `200 OK`:**
  ```json
  {
    "fiscalYearId": 1,
    "fiscalYearCode": "2026-2027",
    "months": [
      {
        "year": 2026,
        "month": 6,
        "contributingMembersCount": 204,
        "pausedMembersCount": 3,
        "totalContributionsAmount": 28450.00,
        "reversalsCount": 1,
        "totalReversalsAmount": -100.00,
        "totalWithdrawalsAmount": -500.00,
        "totalInterestAmount": 0.00
      }
    ]
  }
  ```
- **Errores posibles:** `404 GESTION_NO_ENCONTRADA`.

---

### 3. `POST /api/v1/members/{memberId}/contributions`
Registro manual excepcional de un aporte mensual (cuando un socio no fue procesado por el Worker, ej. pausa puntual o regularización en caja). Inserta automáticamente el asiento `APORTE_MENSUAL` en el Kardex.

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Path Params:** `memberId` *(Guid / UUID)*.
- **Request Body:**
  ```json
  {
    "periodYear": 2026,
    "periodMonth": 7,
    "amount": 100.00,
    "movementDate": "2026-07-26",
    "observation": "Depósito directo en caja - socio con licencia puntual"
  }
  ```
  *(`movementDate` opcional, defecto fecha actual en `America/La_Paz`.)*
- **Response `201 Created`:**
  ```json
  {
    "movementId": 1205,
    "memberId": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
    "affiliationId": "b2c3d4e5-6f7a-48b9-8c0d-2e3f4a5b6c7d",
    "movementType": "APORTE_MENSUAL",
    "amount": 100.00,
    "previousBalance": 2400.27,
    "resultingBalance": 2500.27,
    "createdAt": "2026-07-26T14:10:00Z"
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `amount < 100.00` o periodo inválido.
  - `404 SOCIO_NO_ENCONTRADO`.
  - `409 SOCIO_SIN_AFILIACION_ACTIVA`.
  - `409 GESTION_ACTIVA_NO_ENCONTRADA` / `409 GESTION_CERRADA`.
  - `409 APORTE_PERIODO_DUPLICADO` — Ya existe un aporte vigente para `(periodYear, periodMonth)`.

---

### 4. `POST /api/v1/members/{memberId}/withdrawals/partial`
Registra un retiro parcial de ahorros (`amount < saldo_actual`) e inserta automáticamente `RETIRO_PARCIAL` (monto negativo) en el Kardex.

- **Permisos:** `ADMINISTRADOR`.
- **Path Params:** `memberId` *(Guid / UUID)*.
- **Request Body:**
  ```json
  {
    "amount": 500.00,
    "movementDate": "2026-08-10",
    "observation": "Retiro parcial autorizado - Comprobante #045"
  }
  ```
- **Response `201 Created`:**
  ```json
  {
    "movementId": 1250,
    "memberId": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
    "affiliationId": "b2c3d4e5-6f7a-48b9-8c0d-2e3f4a5b6c7d",
    "movementType": "RETIRO_PARCIAL",
    "amount": -500.00,
    "previousBalance": 2500.27,
    "resultingBalance": 2000.27,
    "createdAt": "2026-08-10T15:00:00Z"
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `amount <= 0` u `observation` vacía.
  - `400 RETIRO_PARCIAL_EXCEDE_SALDO` — `amount >= saldo_actual` (para liquidar el 100%, usar retiro definitivo).
  - `404 SOCIO_NO_ENCONTRADO`.
  - `409 SOCIO_SIN_AFILIACION_ACTIVA` / `409 GESTION_ACTIVA_NO_ENCONTRADA`.

---

### 5. `POST /api/v1/members/{memberId}/withdrawals/final`
Ejecuta el retiro definitivo (liquidación del 100% del saldo sin interés proporcional), inserta `RETIRO_DEFINITIVO` en el Kardex, pasa la afiliación a `RETIRADA_RECUPERABLE`, desactiva al usuario, revoca sus `refresh_tokens` y cancela sus pausas activas.

- **Permisos:** `ADMINISTRADOR`.
- **Path Params:** `memberId` *(Guid / UUID)*.
- **Request Body:**
  ```json
  {
    "movementDate": "2026-09-05",
    "observation": "Retiro definitivo por jubilación - Comprobante #089"
  }
  ```
- **Response `200 OK`:**
  ```json
  {
    "movementId": 1310,
    "memberId": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
    "affiliationId": "b2c3d4e5-6f7a-48b9-8c0d-2e3f4a5b6c7d",
    "affiliationStatus": "RETIRADA_RECUPERABLE",
    "liquidatedAmount": 2000.27,
    "minimumRecoveryAmount": 1000.14,
    "resultingBalance": 0.00,
    "message": "Retiro definitivo procesado y cuenta desactivada correctamente."
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `observation` vacía.
  - `404 SOCIO_NO_ENCONTRADO`.
  - `409 SOCIO_SIN_AFILIACION_ACTIVA` / `409 GESTION_ACTIVA_NO_ENCONTRADA`.

---

### 6. `POST /api/v1/movements/{movementId}/reverse`
Registra un extorno compensatorio sobre un movimiento del Kardex. Si hubo capitalización trimestral posterior hace **`< 30 días`**, ejecuta en 1 transacción ACID el extorno del aporte + extorno del interés previo + nuevo asiento de interés recalculado.

- **Permisos:** `ADMINISTRADOR`.
- **Path Params:** `movementId` *(long)*.
- **Request Body:**
  ```json
  {
    "reason": "RRHH informó que el socio tuvo licencia sin goce de haberes en planilla 2026-08"
  }
  ```
- **Response `201 Created`:**
  ```json
  {
    "originMovementId": 1290,
    "interestRecalculated": true,
    "generatedMovements": [
      {
        "id": 1350,
        "movementType": "EXTORNO_APORTE",
        "amount": -100.00,
        "resultingBalance": 2400.27
      },
      {
        "id": 1351,
        "movementType": "EXTORNO_INTERES",
        "amount": -25.00,
        "resultingBalance": 2375.27
      },
      {
        "id": 1352,
        "movementType": "INTERES_TRIMESTRAL",
        "amount": 24.00,
        "appliedRate": 4.0000,
        "resultingBalance": 2399.27
      }
    ],
    "newBalance": 2399.27
  }
  ```
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `reason` vacía.
  - `400 SALDO_INSUFICIENTE` — El extorno dejaría el saldo en negativo.
  - `404 MOVIMIENTO_NO_ENCONTRADO`.
  - `409 MOVIMIENTO_NO_EXTORNABLE` / `409 MOVIMIENTO_YA_EXTORNADO`.
  - `409 GESTION_CERRADA` / `409 PERIODO_EXTORNO_VENCIDO`.

---

## MÓDULO 3 — Configuración de Gestión, Descuentos y Cierre Anual (`/api/v1/fiscal-years`)

### 7. `GET /api/v1/fiscal-years`
Lista todas las gestiones registradas (históricas cerradas y la activa).

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Response `200 OK`:** lista de gestiones con sus parámetros y estado `isClosed`.

---

### 8. `GET /api/v1/fiscal-years/active`
Devuelve la gestión activa completa, incluyendo tasas, programación del Worker, modo de cierre anual y lista de descuentos anuales configurados.

- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Response `200 OK`:**
  ```json
  {
    "id": 1,
    "code": "2026-2027",
    "startDate": "2026-06-01",
    "endDate": "2027-05-31",
    "annualInterestRate": 4.0000,
    "surplusFactor": 1.1000,
    "monthlyContributionDay": 25,
    "quarterlyInterestDay": 28,
    "isAnnualCloseAutomatic": false,
    "annualCloseDay": null,
    "annualCloseStatus": "NOT_REQUESTED",
    "annualCloseRequestedAt": null,
    "isClosed": false,
    "annualDiscounts": [
      {
        "id": 1,
        "concept": "Costo de Cena Anual",
        "amount": 8.00,
        "isActive": true
      },
      {
        "id": 2,
        "concept": "Mantenimiento de Sistema",
        "amount": 2.00,
        "isActive": true
      }
    ]
  }
  ```
- **Errores posibles:** `409 GESTION_ACTIVA_NO_ENCONTRADA`.

---

### 9. `PUT /api/v1/fiscal-years/{id}/settings`
Actualiza los parámetros de la gestión abierta: tasa de interés anual (solo para trimestres futuros), factor de excedente, días de ejecución del Worker y modo de cierre anual (automático con día configurado o manual).

- **Permisos:** `ADMINISTRADOR`.
- **Path Params:** `id` *(long)*.
- **Request Body:**
  ```json
  {
    "annualInterestRate": 5.5000,
    "surplusFactor": 1.1000,
    "monthlyContributionDay": 25,
    "quarterlyInterestDay": 28,
    "isAnnualCloseAutomatic": true,
    "annualCloseDay": 31
  }
  ```
  *(Si `isAnnualCloseAutomatic` es `false`, `annualCloseDay` puede ser `null`.)*
- **Response `200 OK`:** devuelve la gestión actualizada.
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` — `annualInterestRate < 0`, `surplusFactor < 1.0000`, días fuera de rango o falta `annualCloseDay` cuando `isAnnualCloseAutomatic == true`.
  - `400 CONFIGURACION_FECHAS_INVALIDA` — `quarterlyInterestDay <= monthlyContributionDay`, o `annualCloseDay < quarterlyInterestDay`.
  - `404 GESTION_NO_ENCONTRADA`.
  - `409 GESTION_CERRADA`.

---

### 10. Descuentos de Cierre Anual (`/api/v1/fiscal-years/{id}/annual-discounts`)

#### 10.1 `POST /api/v1/fiscal-years/{id}/annual-discounts`
- **Permisos:** `ADMINISTRADOR`.
- **Request Body:**
  ```json
  {
    "concept": "Costo de Cena Anual",
    "amount": 8.00
  }
  ```
- **Response `201 Created`:** devuelve el descuento creado con su `id`.
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `404 GESTION_NO_ENCONTRADA`, `409 GESTION_CERRADA`.

#### 10.2 `PUT /api/v1/fiscal-years/{id}/annual-discounts/{discountId}`
- **Permisos:** `ADMINISTRADOR`.
- **Request Body:**
  ```json
  {
    "concept": "Costo de Cena Anual",
    "amount": 10.00,
    "isActive": true
  }
  ```
- **Response `200 OK`:** devuelve el descuento actualizado.
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `404 DESCUENTO_ANUAL_NO_ENCONTRADO`, `409 GESTION_CERRADA`.

#### 10.3 `DELETE /api/v1/fiscal-years/{id}/annual-discounts/{discountId}`
- **Permisos:** `ADMINISTRADOR`.
- **Descripción:** Desactiva el descuento (`isActive = false`) para que no se aplique en el cierre anual.
- **Response `200 OK`:** `{ "message": "Descuento anual desactivado correctamente." }`
- **Errores posibles:** `404 DESCUENTO_ANUAL_NO_ENCONTRADO`, `409 GESTION_CERRADA`.

---

### 11. `POST /api/v1/fiscal-years/{id}/close`
Solicita/encola el **Cierre Anual** para que sea ejecutado por el **Worker** (el Backend **no realiza cálculos financieros** en este endpoint). Valida precondiciones y marca `cierre_solicitado_por` y `cierre_solicitado_at` en `gestiones`. El Worker detecta la señal (en menos de 1 minuto), aplica excedentes y descuentos, cierra la gestión y abre automáticamente la siguiente.

- **Permisos:** `ADMINISTRADOR`.
- **Path Params:** `id` *(long)*.
- **Request Body:** *(vacío o `{}`)*
- **Response `202 Accepted`:**
  ```json
  {
    "fiscalYearId": 1,
    "fiscalYearCode": "2026-2027",
    "annualCloseStatus": "PENDING",
    "requestedAt": "2027-05-31T15:20:00Z",
    "message": "Cierre anual solicitado. El Worker procesará el cierre en breve."
  }
  ```
- **Errores posibles:**
  - `404 GESTION_NO_ENCONTRADA`.
  - `409 GESTION_CERRADA` / `409 CIERRE_ANUAL_YA_EJECUTADO`.
  - `409 CIERRE_ANUAL_YA_SOLICITADO` — Ya existe una solicitud pendiente en proceso por el Worker.
  - `409 CIERRE_ANUAL_PRECONDICION_PENDIENTE` — Aún no se ha ejecutado `CAPITALIZACION_TRIMESTRAL` de Mayo (T4).
