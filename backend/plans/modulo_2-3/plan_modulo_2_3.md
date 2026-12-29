# Plan Técnico — Módulo 2 (Aportes, Retiros, Extornos y Kardex) y Módulo 3 (Configuración de Gestión y Worker Automático)

> **Estado:** En refinamiento (v1.0).  
> **Especificación de contratos REST:** Ver [endpoints.md](./endpoints.md).  
> **Reglas de ingeniería obligatorias:** Ver [AGENTS.md](../../AGENTS.md) (código en inglés, comentarios y mensajes de error en español, `decimal` siempre a 2 decimales, uso obligatorio de `ErrorCatalog` y `DomainException`, pruebas unitarias).

---

## 1. Principios de Diseño

1. **Separación de responsabilidades en rutas REST:**
   - El **Kardex** (`kardex_movimientos`) es un libro mayor **100% inmutable (`INSERT`-only)** blindado por trigger en PostgreSQL (`trg_kardex_inmutable`).
   - Las rutas `/kardex` son exclusivamente de **lectura (`GET`)**.
   - Las acciones de negocio (`POST` de aportes manuales, retiros parciales, retiros definitivos y extornos) viven en sus propios recursos (`/members/{memberId}/contributions`, `/withdrawals/partial`, `/withdrawals/final`, `/movements/{movementId}/reverse`) y **registran automáticamente** los asientos correspondientes en el Kardex.
   - **No se expone endpoint de `AJUSTE_MANUAL` libre** en Etapa 1: toda corrección se realiza mediante extorno compensatorio (y, si corresponde, nuevo registro correcto) para preservar la trazabilidad contable estricta.
2. **Transaccionalidad ACID y concurrencia:**
   - Toda operación que modifique `afiliaciones.saldo_actual` o inserte en `kardex_movimientos` debe ejecutarse dentro de una transacción con bloqueo pesimista (`SELECT ... FOR UPDATE` sobre `afiliaciones`) para evitar condiciones de carrera entre el Backend y el Worker.
3. **Precisión financiera estricta:**
   - Montos y saldos: `decimal` (`NUMERIC(18,2)`), redondeo `MidpointRounding.AwayFromZero` antes de persistir cada asiento.
   - Tasas y factores: `decimal` (`NUMERIC(8,4)`).
   - Zona horaria de negocio: **`America/La_Paz` (UTC-4)** para determinación de fecha actual, periodos y calendario del Worker.
4. **Paginación basada en Token (Cursor):**
   - Todo endpoint paginado (ej. `GET /api/v1/members/{memberId}/kardex`) utiliza `pageToken` (cursor Base64URL opaco) + `pageSize` en la petición y devuelve `nextPageToken` (`null` en la última página) + `hasMore`. Si `pageToken` es inválido, responde `400 VALIDACION_FALLIDA`.
5. **Estrategia de IDs (Híbrida):**
   - `Guid` (`UUID`) para `memberId`, `affiliationId` y `userId`.
   - `long` (`BIGINT`) para `movementId` (`kardex_movimientos.id`), `fiscalYearId` (`gestiones.id`), `discountId` (`descuentos_cierre_anual.id`) y `ejecuciones_worker.id`.

---

## 2. Reglas de Negocio — Módulo 2 (Operaciones Financieras y Kardex)

### 2.1 Registro Manual Excepcional de Aporte (`POST /api/v1/members/{memberId}/contributions`)
- Pensado solo para excepciones (ej. socio pausado que depositó en caja o regularización puntual), ya que el aporte ordinario mensual lo registra automáticamente el **Worker**.
- Validaciones:
  - Afiliación en estado `ACTIVA` y gestión abierta (`cerrada = false`).
  - No debe existir ya un asiento de tipo `APORTE_INICIAL`, `APORTE_MENSUAL` o `APORTE_RECUPERACION` **no extornado** para `(afiliacion_id, year, month)`.
  - El monto debe ser `>= 100.00` (o usar `socios.cuota_mensual` si no se sobrescribe).
- Efectos en BD (1 transacción ACID):
  - Inserta `APORTE_MENSUAL` en `kardex_movimientos` con `created_by = currentUserId`.
  - Actualiza `afiliaciones.saldo_actual += amount`.
  - Actualiza contadores de carencia si `carencia_cumplida == false`:
    - `aportes_carencia_conteo += 1`
    - Solo si `aportes_carencia_conteo <= 3`: `aportes_carencia_monto += amount` *(del 4º aporte en adelante el monto de los 3 primeros queda congelado)*.

### 2.2 Retiro Parcial (`POST /api/v1/members/{memberId}/withdrawals/partial`)
- Validaciones:
  - Solo `ADMINISTRADOR`.
  - Afiliación `ACTIVA` y gestión abierta.
  - `amount > 0.00` y estrictamente `amount < afiliacion.saldo_actual` *(si se desea retirar el 100%, debe usarse Retiro Definitivo)*.
  - `observation` obligatoria (motivo / referencia de comprobante).
- Efectos en BD (1 transacción ACID):
  - Inserta `RETIRO_PARCIAL` con `monto = -amount`.
  - Actualiza `afiliaciones.saldo_actual -= amount`.
  - La afiliación permanece `ACTIVA`; el Worker seguirá abonando cuotas e intereses sobre el saldo reducido.

### 2.3 Retiro Definitivo (`POST /api/v1/members/{memberId}/withdrawals/final`)
- Validaciones:
  - Solo `ADMINISTRADOR`.
  - Afiliación `ACTIVA` y gestión abierta.
  - `observation` obligatoria (ej. renuncia, jubilación, despido + comprobante).
- Efectos en BD (1 transacción ACID):
  - Liquida exactamente el `100%` del `saldo_actual` **sin interés proporcional** del trimestre en curso.
  - Inserta `RETIRO_DEFINITIVO` con `monto = -saldo_actual`, `saldo_resultante = 0.00`.
  - Actualiza `afiliaciones`:
    - `estado = 'RETIRADA_RECUPERABLE'`
    - `monto_retiro_definitivo = saldo_liquidado`
    - `fecha_retiro_definitivo = NOW()`
    - `saldo_actual = 0.00`
  - Actualiza `usuarios`: `activo = false` y revoca todos los `refresh_tokens` activos del usuario.
  - Cancela cualquier pausa activa en `pausas_aportes` de esa afiliación (`activo = false`, `cancelado_por = adminId`, `cancelado_at = NOW()`).

### 2.4 Extorno Compensatorio (`POST /api/v1/movements/{movementId}/reverse`)
- Validaciones:
  - Solo `ADMINISTRADOR`.
  - El movimiento origen debe existir, pertenecer a una gestión abierta (`cerrada = false`), no haber sido extornado previamente (no existe `EXTORNO_*` con `movimiento_origen_id = movementId`) y ser extornable (`APORTE_MENSUAL`, `APORTE_INICIAL`, `RETIRO_PARCIAL`).
  - `reason` obligatoria.
  - Si el extorno restaría saldo, verificar que `saldo_actual` resultante no quede negativo.
- **Caso A — Sin capitalización trimestral posterior:**
  - Inserta 1 asiento `EXTORNO_APORTE` (con `-monto_origen` y `movimiento_origen_id = movementId`).
  - Actualiza `afiliaciones.saldo_actual`.
  - Si el movimiento era un aporte y `carencia_cumplida == false`, decrementa `aportes_carencia_conteo` y, si correspondía a uno de los 3 primeros aportes, resta su monto de `aportes_carencia_monto`.
- **Caso B — Extorno tardío tras capitalización de intereses (`< 30 días`):**
  - Si existe un `INTERES_TRIMESTRAL` posterior al movimiento origen en la misma gestión:
    - Si pasaron **`>= 30 días`** desde `fecha_movimiento` del interés → rechazar con `409 PERIODO_EXTORNO_VENCIDO`.
    - Si pasaron **`< 30 días`** → ejecutar **en 1 sola transacción ACID**:
      1. Insertar `EXTORNO_APORTE` (`-monto_aporte`, `movimiento_origen_id = movementId`).
      2. Insertar `EXTORNO_INTERES` (`-monto_interes_anterior`, `movimiento_origen_id = interesId`).
      3. Recalcular el interés con la **misma `tasa_aplicada`** del asiento original sobre el capital base corregido (`Round((capitalCorregido * 90 * tasaOriginal) / 36000, 2, AwayFromZero)`). Si el nuevo interés es `> 0.00`, insertar el nuevo asiento `INTERES_TRIMESTRAL` (`movimiento_origen_id = interesId`, `tasa_aplicada = tasaOriginal`).
      4. Actualizar `afiliaciones.saldo_actual` al saldo final exacto.

---

## 3. Reglas de Negocio — Módulo 3 (Configuración de Gestión, Cierre Anual y Worker)

### 3.1 Configuración Parametrizable de Gestión (`gestiones` y `descuentos_cierre_anual`)
El `ADMINISTRADOR` puede configurar en la gestión abierta:
- `tasa_interes_anual` (ej. `4.0000`, `5.5000`, `7.0000`): aplica únicamente a **trimestres futuros**; jamás recalcula trimestres pasados.
- `factor_excedente` (ej. `1.1000`, mínimo `1.0000`): factor aplicado en el cierre anual de Mayo.
- `dia_aporte_mensual` (`1..28`, defecto `25`): día del mes en que el Worker inserta aportes mensuales.
- `dia_interes_corte` (`1..31`, defecto `28`): día de Ago/Nov/Feb/May en que el Worker capitaliza intereses. Debe ser **`> dia_aporte_mensual`** para dar ventana de conciliación y extornos.
- **Modo de Cierre Anual (Mayo):**
  - `cierre_anual_automatico = true` + `dia_cierre_anual` (`1..31`, debe ser **`>= dia_interes_corte`**): el Worker ejecuta automáticamente el cierre en Mayo al alcanzar ese día.
  - `cierre_anual_automatico = false` (por defecto): el Worker **omite** el cierre automático; cuando el `ADMINISTRADOR` llama a `POST /api/v1/fiscal-years/{id}/close`, el Backend **no ejecuta cálculos**, solo valida precondiciones y marca `cierre_solicitado_por` / `cierre_solicitado_at` en `gestiones` (`202 Accepted`) para que el **Worker** ejecute el cierre anual de forma asíncrona. Así toda la lógica de cálculo masivo vive en un único lugar (`worker/`).
- **Descuentos anuales (`descuentos_cierre_anual`):** lista CRUD configurable por gestión (ej. `Costo de Cena Bs. 8.00`, `Mantenimiento de Sistema Bs. 2.00`), editables solo mientras `gestiones.cerrada == false`.

### 3.2 Arquitectura y Funcionamiento del Worker (`worker/`)
El Worker es un servicio independiente `.NET 10` con su propia Arquitectura Hexagonal (`Fcpyd.Worker.Domain`, `Fcpyd.Worker.Application`, `Fcpyd.Worker.Infrastructure`, `Fcpyd.Worker.Host`, `Fcpyd.Worker.Domain.Tests`) conectado directamente a PostgreSQL.

#### Motor de Planificación e Idempotencia
- El `BackgroundService` mantiene dos cadencias usando hora local **`America/La_Paz` (UTC-4)**:
  1. **Procesos programados (al arrancar y cada 1 hora):** evalúa `APORTE_MENSUAL`, `CAPITALIZACION_TRIMESTRAL` y `CIERRE_ANUAL` automático con lógica *"pendiente y ya llegó o pasó su fecha"* (`today >= scheduledDate` AND no existe `COMPLETADO` en `ejecuciones_worker`).
  2. **Solicitudes manuales de cierre (cada 1 minuto):** consulta liviana sobre `gestiones WHERE cerrada = FALSE AND cierre_solicitado_at IS NOT NULL`. Apenas el Admin solicita el cierre desde la API, el Worker lo toma y procesa en menos de 1 minuto.
- Ante caídas del VPS o reinicios múltiples, recupera automáticamente procesos atrasados **sin duplicar jamás** gracias a `UNIQUE (tipo_proceso, periodo_clave)`.
- Si un proceso falla por error transitorio de BD, registra `FALLIDO` con `detalle_error` (y limpia `cierre_solicitado_at` si fue manual para permitir reintento limpio sin dejar asientos parciales, ya que cada corrida corre en transacción ACID).

#### Secuencia Estricta de los 3 Procesos

1. **`APORTE_MENSUAL`** (`periodo_clave`: `'YYYY-MM'`, ej. `'2026-06'`)
   - Dispara cuando `today.Day >= gestion.dia_aporte_mensual` dentro del rango `[fecha_inicio, fecha_fin]` de la gestión abierta.
   - **Paso previo (vigencia de cambios de cuota aprobados):** busca solicitudes en `solicitudes_cambio_cuota` con `estado = 'APROBADA'`, `aplicada = FALSE` y `(anio_efectivo, mes_efectivo) <= (anio_actual, mes_actual)`. Para cada una actualiza `socios.cuota_mensual = cuota_solicitada` y marca `aplicada = TRUE`, `aplicada_at = NOW()`. *(Si el Admin aprobó después del corte de ese mes, aplicará a partir del siguiente corte sin recalcular retroactivamente).*
   - Selecciona todas las `afiliaciones` con `estado = 'ACTIVA'`.
   - **Omite** la afiliación si:
     - Ya posee `APORTE_INICIAL`, `APORTE_MENSUAL` o `APORTE_RECUPERACION` (no extornado) en `(anio, mes)`.
     - Posee una pausa activa en `pausas_aportes` que cubra `(anio, mes)` (`FROM_DATE_INDEFINITE` o `SPECIFIC_PERIODS`).
   - Inserta `APORTE_MENSUAL` (`monto = socio.cuota_mensual`, `created_by = NULL`), suma a `saldo_actual` y actualiza contadores de carencia.

2. **`CAPITALIZACION_TRIMESTRAL`** (`periodo_clave`: `'{gestion.codigo}-T1..T4'`, meses **08, 11, 02, 05**)
   - **Precondición:** `APORTE_MENSUAL` del mes actual debe estar `COMPLETADO` en `ejecuciones_worker`.
   - Dispara cuando el mes es `{8, 11, 2, 5}` y `today.Day >= Math.Min(gestion.dia_interes_corte, DateTime.DaysInMonth(year, month))` *(maneja Febrero de 28/29 días automáticamente)*.
   - Selecciona **todas** las `afiliaciones` con `estado = 'ACTIVA'` *(incluyendo pausadas, ya que la pausa de aportes no detiene intereses)*.
   - Regla de carencia:
     - `!carencia_cumplida && aportes_carencia_conteo < 4` → no genera interés.
     - `!carencia_cumplida && aportes_carencia_conteo >= 4` → $C = \max(0, \text{saldo\_actual} - \text{aportes\_carencia\_monto})$, calcula $I = \text{Round}((C \times 90 \times r) / 36000, 2)$, inserta `INTERES_TRIMESTRAL` (`tasa_aplicada = r`) y marca `carencia_cumplida = true`.
     - `carencia_cumplida == true` → $C = \text{saldo\_actual}$, calcula e inserta `INTERES_TRIMESTRAL`.
   - Si $I \le 0.00$, no inserta asiento.

3. **`CIERRE_ANUAL`** (`periodo_clave`: `gestion.codigo`, ej. `'2026-2027'`) — **Ejecutado exclusivamente por el Worker**
   - **Disparo automático:** corre en Mayo cuando `gestion.cierre_anual_automatico == true` y `today.Day >= gestion.dia_cierre_anual`.
   - **Disparo manual (señalado desde API):** corre cuando `gestion.cierre_solicitado_at IS NOT NULL` y `gestion.cerrada == false` (sin importar el día, siempre que T4 ya esté completado).
   - **Precondición obligatoria (en ambos modos):** `CAPITALIZACION_TRIMESTRAL` de `T4` (Mayo) debe estar `COMPLETADO`.
   - Para cada afiliación `ACTIVA`:
     1. Si `carencia_cumplida == true`, `factor_excedente > 1.0000` y `saldo_actual > 0`: calcula $\text{Excedente} = \text{Round}(\text{saldo\_actual} \times (\text{factor\_excedente} - 1), 2)$ e inserta `EXCEDENTE_ANUAL` (`tasa_aplicada = factor_excedente`).
     2. Para cada descuento activo en `descuentos_cierre_anual`: si `saldo_actual >= descuento.monto`, inserta `DESCUENTO_ANUAL` negativo (`-descuento.monto`, `observacion = descuento.concepto`) y resta de `saldo_actual`.
   - Marca `gestiones.cerrada = true`, inserta `ejecuciones_worker` como `COMPLETADO` y crea automáticamente la **siguiente gestión** (ej. `'2027-2028'`, del `01/06` al `31/05`, heredando tasa, días de corte y configuración de cierre).

---

## 4. Nuevos Errores a Agregar en `ErrorCatalog`

Todos deben registrarse en `Fcpyd.Domain/Errors/` (`ErrorCatalog.Kardex.cs` y nuevo `ErrorCatalog.FiscalYears.cs`) con comentario XML en español:

- **`ErrorCatalog.Kardex`:**
  - `409 APORTE_PERIODO_DUPLICADO` — Ya existe un aporte vigente para ese socio en el periodo indicado.
  - `400 RETIRO_PARCIAL_EXCEDE_SALDO` — El retiro parcial debe ser estrictamente menor al saldo actual (para retirar el total use retiro definitivo).
  - `404 MOVIMIENTO_NO_ENCONTRADO` — El movimiento indicado no existe en el Kardex.
  - `409 MOVIMIENTO_NO_EXTORNABLE` — Este tipo de movimiento no puede ser extornado.
  - `409 MOVIMIENTO_YA_EXTORNADO` — El movimiento ya cuenta con un extorno registrado.
  - `409 PERIODO_EXTORNO_VENCIDO` — No es posible extornar porque pasaron 30 días o más desde la capitalización trimestral posterior.
- **`ErrorCatalog.FiscalYears`:**
  - `404 GESTION_NO_ENCONTRADA` — La gestión solicitada no existe.
  - `409 GESTION_CERRADA` — No se pueden modificar parámetros ni registrar movimientos sobre una gestión ya cerrada.
  - `400 CONFIGURACION_FECHAS_INVALIDA` — El día de capitalización trimestral debe ser posterior al día de aporte mensual (y el día de cierre anual >= día de capitalización).
  - `409 CIERRE_ANUAL_PRECONDICION_PENDIENTE` — No se puede ejecutar el cierre anual hasta que finalice la capitalización trimestral de Mayo (T4).
  - `409 CIERRE_ANUAL_YA_SOLICITADO` — El cierre anual ya fue solicitado y está en cola para ser procesado por el Worker.
  - `409 CIERRE_ANUAL_YA_EJECUTADO` — El cierre anual de esta gestión ya fue completado.
  - `404 DESCUENTO_ANUAL_NO_ENCONTRADO` — El descuento anual especificado no existe en esta gestión.

---

## 5. Cobertura Obligatoria de Pruebas Unitarias

- **Dominio Financiero (`Fcpyd.Domain.Tests` y `Fcpyd.Worker.Domain.Tests`):**
  - Cálculo exacto de interés trimestral `I = (C * 90 * r) / 36000` con redondeo `AwayFromZero` a 2 decimales (incluyendo cambios de tasa `4%`, `5.5%`, `7%`).
  - Regla de carencia: `< 4` aportes (interés `0`), primer corte con `>= 4` aportes (resta exacta de suma de los 3 primeros aportes: `350`, `750`, `1150`) y cortes posteriores sin resta.
  - Extorno tardío `< 30 días` con recálculo atómico de interés vs. rechazo `>= 30 días`.
  - Retiro parcial (`< saldo` vs `>= saldo` rechazado) y Retiro definitivo (liquidación 100%, sin interés proporcional).
  - Cierre anual: excedente solo a socios fuera de carencia + descuentos parametrizables + apertura de nueva gestión.
- **Aplicación (`Fcpyd.Application.Tests`):**
  - Casos de uso con repositorios mockeados: idempotencia de aportes, validaciones de pausas, revocación de tokens en retiro definitivo, validación de configuración de fechas de gestión y disparo manual de cierre anual.
