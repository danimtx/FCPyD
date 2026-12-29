# Especificación de Endpoints — Módulo 4 (Portal del Socio, Cambio de Cuota, Catálogo de Firmas, PDFs y Auditoría de Reseteos)

> **Convenciones generales:**
> - **Prefijo base:** `/api/v1`
> - **Identificadores (IDs):** `Guid` (`UUID`) para `memberId`, `affiliationId`, `requestId`, `signerId`; `long` (`BIGINT`) para `fiscalYearId`, `movementId`, `auditId`.
> - **Paginación por Token (Cursor):** todo listado paginado recibe `pageSize` y `pageToken` (Base64URL opaco) y devuelve `items`, `pageSize`, `nextPageToken` (`null` en última página) y `hasMore`.
> - **Firmas digitales del socio:** enviadas como `signatureBase64` (PNG transparente en Base64, máx. 500 KB), **obligatorias** al generar Carta de Cambio de Cuota, Comprobante de Liquidación y Certificados de gestiones con `certificado_requiere_firma_socio = true`. **No se guardan en BD**; solo se incrustan en el PDF generado.
> - **Errores:** siempre `ErrorCatalog` + `DomainException` en formato estándar `{ statusCode, code, message, errors, traceId }`.

---

## SECCIÓN A — Portal del Socio (`/api/v1/portal`, rol `SOCIO`)

*Todos los endpoints de `/portal` derivan el socio exclusivamente del `userId` (`sub`) del JWT y operan únicamente sobre su **afiliación activa** (nunca exponen afiliaciones cerradas previas).*

### 1. `GET /api/v1/portal/me`
Devuelve el perfil del socio autenticado, teléfono (si tiene), cuota vigente, afiliación activa y resumen financiero de la gestión actual.

- **Permisos:** `SOCIO`.
- **Response `200 OK`:**
  ```json
  {
    "memberId": "a1b2c3d4-5e6f-47a8-9b0c-1d2e3f4a5b6c",
    "ci": "5806475",
    "complement": null,
    "firstName": "EDUARDO MANUEL",
    "lastName": "TERRAZAS",
    "email": "eduardo@uajms.edu.bo",
    "phone": "72912345",
    "monthlyFee": 300.00,
    "activeAffiliation": {
      "id": "b2c3d4e5-6f7a-48b9-8c0d-2e3f4a5b6c7d",
      "affiliationNumber": 1,
      "joinYear": 2024,
      "joinMonth": 6,
      "gracePeriodCompleted": true,
      "currentBalance": 5016.17
    },
    "currentFiscalYearSummary": {
      "fiscalYearId": 3,
      "fiscalYearCode": "2026-2027",
      "netSavings": 4860.59,
      "interestEarned": 155.58,
      "surplusEarned": 0.00,
      "accumulatedBalance": 5016.17
    }
  }
  ```

---

### 2. `GET /api/v1/portal/fiscal-years`
Lista todas las gestiones en las que participa la **afiliación activa** del socio (ej. si lleva 3 gestiones, devuelve las 3) indicando si cada certificado requiere firma del socio.

- **Permisos:** `SOCIO`.
- **Response `200 OK`:**
  ```json
  {
    "items": [
      {
        "fiscalYearId": 1,
        "code": "2024-2025",
        "startDate": "2024-06-01",
        "endDate": "2025-05-31",
        "isClosed": true,
        "requiresMemberSignatureOnCertificate": false
      },
      {
        "fiscalYearId": 2,
        "code": "2025-2026",
        "startDate": "2025-06-01",
        "endDate": "2026-05-31",
        "isClosed": true,
        "requiresMemberSignatureOnCertificate": false
      }
    ]
  }
  ```

---

### 3. `GET /api/v1/portal/kardex`
Historial inmutable de movimientos del socio en su afiliación activa, paginado por token.

- **Permisos:** `SOCIO`.
- **Query Params:** `fiscalYearId` *(opcional, long; defecto gestión activa)*, `pageSize` *(default `50`, máx. `100`)*, `pageToken` *(opcional, Base64URL opaco)*.
- **Response `200 OK`:** mismo contrato que `GET /api/v1/members/{memberId}/kardex` (`summary`, `items`, `pageSize`, `nextPageToken`, `hasMore`).
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `404 GESTION_NO_ENCONTRADA`, `409 CERTIFICADO_SIN_MOVIMIENTOS`.

---

### 4. Solicitudes de Cambio de Cuota del Socio (`/api/v1/portal/fee-change-requests`)

#### 4.1 `GET /api/v1/portal/fee-change-requests`
Historial de solicitudes del socio paginado por token (`pageSize`, `pageToken`).
- **Permisos:** `SOCIO`.
- **Response `200 OK`:**
  ```json
  {
    "items": [
      {
        "id": "d4e5f6a7-8b9c-40d1-8e2f-4a5b6c7d8e9f",
        "changeType": "INCREMENTO",
        "previousFee": 100.00,
        "requestedFee": 300.00,
        "effectiveYear": 2026,
        "effectiveMonth": 8,
        "status": "PENDIENTE",
        "applied": false,
        "adminObservation": null,
        "createdAt": "2026-07-10T15:00:00Z"
      }
    ],
    "pageSize": 25,
    "nextPageToken": null,
    "hasMore": false
  }
  ```

#### 4.2 `POST /api/v1/portal/fee-change-requests`
Crea una solicitud en estado `PENDIENTE`. Infiere automáticamente `INCREMENTO` o `DISMINUCION`. Si el socio no tenía teléfono registrado, lo guarda cifrado en `socios.telefono_cifrado`.
- **Permisos:** `SOCIO`.
- **Request Body:**
  ```json
  {
    "requestedFee": 300.00,
    "effectiveYear": 2026,
    "effectiveMonth": 8,
    "phone": "72912345"
  }
  ```
  *(`phone` es opcional si ya está guardado en `socios`, obligatorio si aún es `null`; si se envía uno nuevo, actualiza `socios.telefono_cifrado`.)*
- **Response `201 Created`:** devuelve la solicitud creada con `changeType` (`INCREMENTO` | `DISMINUCION`) y `status: "PENDIENTE"`.
- **Errores posibles:**
  - `400 VALIDACION_FALLIDA` (`requestedFee < 100.00` o mes fuera de `1..12`).
  - `400 CUOTA_SOLICITADA_IGUAL_ACTUAL`.
  - `400 TELEFONO_REQUERIDO`.
  - `409 SOLICITUD_CUOTA_PENDIENTE_EXISTENTE` — Ya tiene una solicitud en estado `PENDIENTE`.

#### 4.3 `DELETE /api/v1/portal/fee-change-requests/{requestId}`
Cancela la propia solicitud del socio (cambia estado a `CANCELADA`) solo si sigue `PENDIENTE`.
- **Permisos:** `SOCIO`.
- **Response `200 OK`:** `{ "message": "Solicitud de cambio de cuota cancelada correctamente." }`
- **Errores posibles:** `404 SOLICITUD_CUOTA_NO_ENCONTRADA`, `409 SOLICITUD_CUOTA_YA_PROCESADA`.

#### 4.4 `POST /api/v1/portal/fee-change-requests/{requestId}/pdf`
Genera y descarga el PDF oficial de la carta de **Incremento** o **Disminución** de aportes (replicando el formato del Art. 19° del FCPyD). **Exige `signatureBase64` obligatoria** (PNG transparente dibujado en pantalla; no se guarda en BD).
- **Permisos:** `SOCIO`.
- **Request Body:**
  ```json
  {
    "signatureBase64": "iVBORw0KGgoAAAANSUhEUgAA..."
  }
  ```
- **Response `200 OK`:** `application/pdf` (`Content-Disposition: attachment; filename="solicitud_cuota_2026_08.pdf"`).
- **Errores posibles:** `400 FIRMA_SOCIO_REQUERIDA`, `400 FIRMA_BASE64_INVALIDA`, `404 SOLICITUD_CUOTA_NO_ENCONTRADA`.

---

### 5. `POST /api/v1/portal/certificates/{fiscalYearId}/pdf`
Genera y descarga el **Certificado de Aportación Individual** del socio para cualquiera de las gestiones de su afiliación activa.
- **Permisos:** `SOCIO`.
- **Request Body:**
  ```json
  {
    "memberSignatureBase64": "iVBORw0KGgoAAAANSUhEUgAA..."
  }
  ```
  *(`memberSignatureBase64` es **obligatoria** si `gestiones.certificado_requiere_firma_socio == true`; opcional/ignorable si es `false`.)*
- **Response `200 OK`:** `application/pdf` (`Content-Disposition: attachment; filename="certificado_2025-2026_5806475.pdf"`).
- **Errores posibles:** `400 FIRMA_SOCIO_REQUERIDA`, `400 FIRMA_BASE64_INVALIDA`, `404 GESTION_NO_ENCONTRADA`, `409 CERTIFICADO_SIN_MOVIMIENTOS`.

---

## SECCIÓN B — Administración de Solicitudes, Firmas, PDFs y Auditoría (`/api/v1`)

### 6. Bandeja y Aprobación de Solicitudes de Cambio de Cuota (`/api/v1/fee-change-requests`)

#### 6.1 `GET /api/v1/fee-change-requests`
Listado paginado por token de todas las solicitudes de cambio de cuota.
- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Query Params:** `status` *(opcional: `PENDIENTE`, `APROBADA`, `RECHAZADA`, `CANCELADA`)*, `pageSize` *(default `25`, máx. `100`)*, `pageToken` *(opcional, Base64URL opaco)*.
- **Response `200 OK`:** `{ items: [{ id, memberId, memberCi, memberComplement, memberFullName, changeType, previousFee, requestedFee, effectiveYear, effectiveMonth, status, applied, adminObservation, reviewedAt, createdAt }], pageSize, nextPageToken, hasMore }`.

#### 6.2 `POST /api/v1/fee-change-requests/{requestId}/approve`
Aprueba una solicitud `PENDIENTE`. La nueva cuota será aplicada automáticamente por el **Worker** al llegar `(effectiveYear, effectiveMonth)`.
- **Permisos:** `ADMINISTRADOR`.
- **Request Body:** `{ "adminObservation": "Formulario físico recibido y verificado." }` *(opcional)*.
- **Response `200 OK`:** devuelve la solicitud en estado `APROBADA`.
- **Errores posibles:** `404 SOLICITUD_CUOTA_NO_ENCONTRADA`, `409 SOLICITUD_CUOTA_YA_PROCESADA`.

#### 6.3 `POST /api/v1/fee-change-requests/{requestId}/reject`
Rechaza una solicitud `PENDIENTE` exigiendo motivo obligatorio.
- **Permisos:** `ADMINISTRADOR`.
- **Request Body:** `{ "adminObservation": "No entregó el formulario firmado en plazo." }` *(obligatoria)*.
- **Response `200 OK`:** devuelve la solicitud en estado `RECHAZADA`.
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `404 SOLICITUD_CUOTA_NO_ENCONTRADA`, `409 SOLICITUD_CUOTA_YA_PROCESADA`.

---

### 7. Catálogo de Firmantes y Asignación por Gestión (`/api/v1/signers` y `/api/v1/fiscal-years/{id}/certificate-signers`)

#### 7.1 `GET /api/v1/signers`
Lista el catálogo de directivos firmantes (`activo` opcional).
- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Response `200 OK`:** lista de `{ id, fullName, ci, defaultRole, institution, signatureBase64, isActive }`.

#### 7.2 `POST /api/v1/signers`
Registra un nuevo directivo en el catálogo con su firma PNG transparente en Base64.
- **Permisos:** `ADMINISTRADOR`.
- **Request Body:**
  ```json
  {
    "fullName": "Lic. Hugo Orlando Misericordia M.",
    "ci": "1234567",
    "defaultRole": "SECRETARIO DE FINANZAS",
    "institution": "FCPyD",
    "signatureBase64": "iVBORw0KGgoAAAANSUhEUgAA..."
  }
  ```
- **Response `201 Created`:** devuelve el firmante creado con su `id` (`Guid`).
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `400 FIRMA_BASE64_INVALIDA`.

#### 7.3 `PUT /api/v1/signers/{signerId}` y `DELETE /api/v1/signers/{signerId}`
- **Permisos:** `ADMINISTRADOR`.
- `PUT` actualiza nombre, C.I., cargo defecto, institución, firma Base64 o estado `isActive`.
- `DELETE` desactiva (`isActive = false`) para no romper certificados de gestiones pasadas que lo referencian.
- **Errores posibles:** `404 FIRMANTE_NO_ENCONTRADO`, `400 FIRMA_BASE64_INVALIDA`.

#### 7.4 `GET /api/v1/fiscal-years/{fiscalYearId}/certificate-signers` y `PUT /api/v1/fiscal-years/{fiscalYearId}/certificate-signers`
Consulta o define qué firmantes del catálogo aparecen en los certificados de esa gestión (2, 3, 4 o más), su orden, su cargo específico en esa gestión y si el certificado requiere firma obligatoria del socio.
- **Permisos:** `GET` (`ADMINISTRADOR`, `OPERADOR`); `PUT` (`ADMINISTRADOR`). *(Permitido incluso en gestiones pasadas cerradas para poder configurar/reemitir certificados históricos).*
- **Request Body (`PUT`):**
  ```json
  {
    "requiresMemberSignature": false,
    "signers": [
      {
        "signerId": "11111111-2222-4333-8444-555555555555",
        "order": 1,
        "roleInFiscalYear": "GESTION FINANCIERA",
        "label": null
      },
      {
        "signerId": "22222222-3333-4444-8555-666666666666",
        "order": 2,
        "roleInFiscalYear": "GESTION DE CARTERA",
        "label": null
      }
    ]
  }
  ```
- **Response `200 OK`:** devuelve la configuración de firmantes guardada para la gestión.
- **Errores posibles:** `400 VALIDACION_FALLIDA`, `404 GESTION_NO_ENCONTRADA`, `404 FIRMANTE_NO_ENCONTRADO`.

---

### 8. Emisión Administrativa de PDFs (Certificado Anual y Comprobante de Liquidación)

#### 8.1 `POST /api/v1/members/{memberId}/certificates/{fiscalYearId}/pdf`
Emite el **Certificado de Aportación Individual** de un socio para una gestión dada (con `affiliationId` opcional en query/body para que el `ADMINISTRADOR` pueda emitir de afiliaciones históricas).
- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Request Body:**
  ```json
  {
    "affiliationId": null,
    "memberSignatureBase64": null
  }
  ```
  *(`memberSignatureBase64` es **obligatoria** si `gestiones.certificado_requiere_firma_socio == true`.)*
- **Response `200 OK`:** `application/pdf`.
- **Errores posibles:** `400 FIRMA_SOCIO_REQUERIDA`, `400 FIRMA_BASE64_INVALIDA`, `404 SOCIO_NO_ENCONTRADO`, `404 GESTION_NO_ENCONTRADA`, `409 CERTIFICADO_SIN_MOVIMIENTOS`.

#### 8.2 `POST /api/v1/members/{memberId}/withdrawals/final/pdf`
Genera el **Comprobante Consolidado de Liquidación / Retiro Definitivo** (*"DETALLE DE AHORROS, INTERESES Y EXCEDENTES DEL ASOCIADO — LIQUIDO A SER TRANSFERIDO"*), con tabla multi-gestión (Año 1, 2, 3... + retiros parciales), totales, **firma digital obligatoria del socio/beneficiario (`Recibe conforme`)** y firma del directivo (`Entrega conforme`).
- **Permisos:** `ADMINISTRADOR`, `OPERADOR`.
- **Request Body:**
  ```json
  {
    "affiliationId": null,
    "deliverySignerId": "11111111-2222-4333-8444-555555555555",
    "directivePeriodLabel": "DIRECTIVA 2025 - 2027",
    "bankAccountNumber": "10000018412150",
    "bankName": "BANCO UNIÓN",
    "memberSignatureBase64": "iVBORw0KGgoAAAANSUhEUgAA..."
  }
  ```
  *(`memberSignatureBase64` es **obligatoria**; `deliverySignerId` referencia un firmante del catálogo para "Entrega conforme"; `bankAccountNumber` y `bankName` opcionales para imprimir al pie).*
- **Response `200 OK`:** `application/pdf` (`Content-Disposition: attachment; filename="liquidacion_5806475.pdf"`).
- **Errores posibles:** `400 FIRMA_SOCIO_REQUERIDA`, `400 FIRMA_BASE64_INVALIDA`, `404 SOCIO_NO_ENCONTRADO`, `404 FIRMANTE_NO_ENCONTRADO`, `409 RETIRO_DEFINITIVO_NO_ENCONTRADO`.

---

### 9. Auditoría de Recuperación de Contraseña (`/api/v1/audit/password-resets`)

#### 9.1 `GET /api/v1/audit/password-resets`
Consulta paginada por token del historial de solicitudes de recuperación de contraseña (solo lectura; el Admin no resetea contraseñas manualmente).
- **Permisos:** `ADMINISTRADOR`.
- **Query Params:**
  - `from` / `to` *(opcional, ISO date)*
  - `completed` *(opcional, bool)*
  - `pageSize` *(default `25`, máx. `100`)*, `pageToken` *(opcional, Base64URL opaco)*
- **Response `200 OK`:**
  ```json
  {
    "items": [
      {
        "id": 42,
        "userId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "ci": "5806475",
        "complement": null,
        "fullName": "EDUARDO MANUEL TERRAZAS",
        "emailUsed": "eduardo@uajms.edu.bo",
        "originIp": "190.181.20.14",
        "completed": true,
        "requestedAt": "2026-07-12T14:20:00Z",
        "completedAt": "2026-07-12T14:21:15Z"
      }
    ],
    "pageSize": 25,
    "nextPageToken": null,
    "hasMore": false
  }
  ```
- **Errores posibles:** `400 VALIDACION_FALLIDA` (`pageToken` inválido o rango de fechas inválido).
