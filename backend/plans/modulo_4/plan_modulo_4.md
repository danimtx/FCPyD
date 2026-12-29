# Plan Técnico — Módulo 4 (Portal del Socio, Solicitudes de Cambio de Cuota, Catálogo de Firmas, PDFs Oficiales y Auditoría de Reseteos)

> **Estado:** Aprobado (cierre del Backend Etapa 1 / MVP).  
> **Especificación de contratos REST:** Ver [endpoints.md](./endpoints.md).  
> **Reglas de ingeniería obligatorias:** Ver [AGENTS.md](../../AGENTS.md) (código en inglés, comentarios y mensajes de error en español, `decimal` siempre a 2 decimales, paginación por token `pageToken`/`nextPageToken`, IDs híbridos `Guid`/`long`, `ErrorCatalog` + `DomainException`, pruebas unitarias obligatorias).

---

## 1. Alcance del Módulo 4

1. **Portal del Socio (`/api/v1/portal/*`, rol `SOCIO`):**
   - Consulta de perfil personal, gestiones disponibles dentro de su **afiliación activa** (si lleva 3 gestiones, puede ver y descargar certificados de las 3; nunca ve afiliaciones cerradas anteriores tras un reingreso como nuevo) y Kardex paginado por token.
2. **Flujo Completo de Solicitud de Cambio de Cuota (Incremento y Disminución):**
   - El socio crea la solicitud (`cuota_solicitada >= 100.00`, distinta a `cuota_anterior`, con `effectiveYear` y `effectiveMonth`). El backend infiere automáticamente `tipo_cambio` (`INCREMENTO` o `DISMINUCION`).
   - **Teléfono precargado:** si `socios.telefono_cifrado` ya tiene valor, se precarga; si no tiene, el socio lo ingresa al crear la solicitud y el backend lo guarda cifrado (`AES-256-GCM`) en `socios.telefono_cifrado`.
   - **Máximo 1 solicitud `PENDIENTE` por socio a la vez.** El socio puede cancelar su solicitud mientras esté `PENDIENTE` (`DELETE`) y crear otra si se equivocó.
   - **Descarga de Carta Oficial en PDF (Incremento o Disminución):** replica las 2 cartas oficiales del FCPyD (Artículo 19°, monto, mes efectivo, nombre completo, C.I. con complemento y teléfono). Exige **firma digital obligatoria del socio** (`signatureBase64` en PNG transparente dibujado en pantalla) al generar el PDF; la imagen **NO se persiste en BD** (solo se incrusta en el documento generado para impresión y respaldo físico).
   - **Revisión por Administrador:** bandeja paginada por token (`GET /api/v1/fee-change-requests`), aprobación (`POST /approve`) o rechazo con motivo obligatorio (`POST /reject`).
   - **Vigencia diferida por Worker:** al aprobar, **no** se cambia `socios.cuota_mensual` de inmediato si `effectiveYear/effectiveMonth` es futuro; el **Worker** en su proceso `APORTE_MENSUAL` aplica automáticamente toda solicitud `APROBADA` con `aplicada = FALSE` y `(anio_efectivo, mes_efectivo) <= (anio_actual, mes_actual)`.
3. **Catálogo Dinámico de Firmas de la Directiva y Asignación por Gestión:**
   - `firmantes_catalogo`: CRUD de directivos (`nombre_completo`, `ci_cifrado`, `cargo_defecto`, `institucion`, `firma_base64` en PNG transparente dibujado en pantalla, `activo`).
   - `gestion_firmantes`: permite al Admin asignar **2, 3, 4 o más firmantes** por gestión en un orden específico, con `cargo_en_gestion` propio de esa gestión (ej. mismo directivo como `GESTION FINANCIERA` en `2024-2025` y `SECRETARIO DE FINANZAS` en `2025-2026` sin duplicar firma).
   - `gestiones.certificado_requiere_firma_socio`: flag configurable por gestión; si es `TRUE`, exige firma digital obligatoria del socio al generar el Certificado Anual.
4. **Generación de PDFs Oficiales (detrás de puerto `IPdfDocumentGenerator` en `Fcpyd.Application/Ports/Services/`):**
   - **Carta de Incremento / Disminución de Cuota** (2 plantillas según `tipo_cambio`, firma digital del socio obligatoria).
   - **Certificado de Aportación Individual por Gestión** (replica formatos 2024–2025, 2025–2026 y 2026–2027: fila de saldo arrastrado `AÑO N-1`, desglose mensual Junio–Mayo con filas propias para retiros parciales, tasa dinámica en encabezado de columna `Interés X% Anual`, bloque de `Distribución de Excedentes` con factor exacto hasta 8 decimales y descuentos anuales, resumen final `Total Acumulado a Favor del Socio` y bloque dinámico de 2/3/4 firmas).
   - **Comprobante Consolidado de Liquidación / Retiro Definitivo** (tabla multi-gestión `AÑOS DEL FCPyD: 1, 2, 3...` + retiros parciales, `TOTALES`, `DETALLE A FAVOR DEL ASOCIADO`, `LIQUIDO A SER TRANSFERIDO`, **firma digital obligatoria del socio/beneficiario** `Recibe conforme` + firma del directivo `Entrega conforme`).
5. **Auditoría de Reseteos de Contraseña (`GET /api/v1/audit/password-resets`):**
   - Vista de solo lectura paginada por token para el `ADMINISTRADOR` sobre `auditoria_reseteo_password` (descifrando nombre, C.I. y correo usado). *(Sin reseteo manual por el Admin).*

---

## 2. Nuevos Errores a Agregar en `ErrorCatalog`

Crear `Fcpyd.Domain/Errors/ErrorCatalog.FeeChangeRequests.cs` y `ErrorCatalog.Documents.cs` con comentarios XML en español:

- **`ErrorCatalog.FeeChangeRequests`:**
  - `404 SOLICITUD_CUOTA_NO_ENCONTRADA` — La solicitud de cambio de cuota no existe.
  - `409 SOLICITUD_CUOTA_PENDIENTE_EXISTENTE` — Ya tienes una solicitud de cambio de cuota pendiente; cancélala antes de crear una nueva.
  - `400 CUOTA_SOLICITADA_IGUAL_ACTUAL` — La cuota solicitada debe ser diferente a tu cuota mensual actual.
  - `409 SOLICITUD_CUOTA_YA_PROCESADA` — La solicitud ya fue aprobada, rechazada o cancelada y no puede modificarse.
  - `400 TELEFONO_REQUERIDO` — Debes registrar tu número de teléfono o celular para emitir la solicitud.
- **`ErrorCatalog.Documents`:**
  - `400 FIRMA_SOCIO_REQUERIDA` — La firma digital del socio es obligatoria para generar este documento PDF.
  - `400 FIRMA_BASE64_INVALIDA` — La imagen de firma enviada no es un PNG válido en Base64 o excede el tamaño permitido (máx. 500 KB).
  - `404 FIRMANTE_NO_ENCONTRADO` — El firmante solicitado no existe en el catálogo.
  - `409 CERTIFICADO_SIN_MOVIMIENTOS` — La afiliación no registra participación en la gestión solicitada.
  - `409 RETIRO_DEFINITIVO_NO_ENCONTRADO` — El socio no cuenta con un retiro definitivo registrado para emitir el comprobante de liquidación.

---

## 3. Pruebas Unitarias Obligatorias

- **`Fcpyd.Domain.Tests`:**
  - Inferencia automática de `INCREMENTO` vs `DISMINUCION` y rechazo cuando `cuota_solicitada == cuota_anterior` o `< 100.00`.
  - Validación de formato y tamaño máximo de `signatureBase64` (PNG válido, máx. 500 KB).
  - Cálculo de filas del Certificado Anual (saldo arrastrado `AÑO N-1`, retiros parciales intercalados, subtotales y `Total Acumulado a Favor del Socio` a 2 decimales) y del Comprobante Consolidado de Liquidación multi-gestión.
- **`Fcpyd.Application.Tests`:**
  - Regla de máximo 1 solicitud `PENDIENTE` por socio, cancelación por el propio socio, aprobación/rechazo con observación obligatoria en rechazo.
  - Aislamiento del Portal del Socio (no permite acceder a afiliaciones cerradas anteriores ni a gestiones fuera de su afiliación activa).
  - Validación de firma obligatoria en PDF de Carta de Cuota, PDF de Liquidación y Certificado cuando `certificado_requiere_firma_socio == true`.
  - CRUD de catálogo de firmantes y asignación flexible de 2, 3 o 4 firmantes por gestión.
  - Paginación por token (`pageToken` / `nextPageToken` / `hasMore` / token inválido) en Portal Kardex, Bandeja de Solicitudes y Auditoría de Reseteos.
