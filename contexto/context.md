# Contexto del Proyecto — Sistema de Gestión FCPyD (Etapa 1 / MVP)

## 1. Visión General
Sistema web integral para la administración del **Fondo Común de Protección y Desarrollo (FCPyD)** de ~200 a 250 trabajadores de la UAJMS (Tarija, Bolivia). El objetivo de la **Etapa 1 (MVP)** es reemplazar el control manual en planillas Excel por una plataforma web segura con kardex contable inmutable, registro automático mensual de aportes (descontados por planilla RRHH), capitalización automática de intereses trimestrales, cierre anual con distribución de excedentes y descuentos parametrizables, Portal del Socio y emisión individual de documentos oficiales en PDF.

- **Ciclo de gestión:** Anual, de **Junio a Mayo** (ej. Junio 2025 – Mayo 2026).
- **Moneda:** Bolivianos (Bs.).
- **Volumen:** ~250 socios activos (~4.000 movimientos/año), datos planos estructurados (sin multimedia pesada).
- **Plazo estimado Etapa 1:** ~5–6 semanas.

---

## 2. Stack Tecnológico y Arquitectura
Todo el sistema corre en contenedores **Docker Compose** dentro de un **único servidor VPS (Ubuntu Linux)**.

- **Backend API:** `.NET / C#` siguiendo **Arquitectura Hexagonal pragmática** (`Domain`, `Application`, `Infrastructure`, `Api`). Autenticación con **JWT**.
- **Worker Automático (servicio separado):** Proyecto independiente en `.NET` (`worker/`) con su propia **Arquitectura Hexagonal** en contenedor propio. Ejecuta los procesos programados mensuales, trimestrales y de cierre anual con control de idempotencia.
- **Frontend Web:** `React + TypeScript + Vite + Tailwind CSS` (SPA responsive para PC y celular, arquitectura basada en features + Atomic Design, con `Axios` y `TanStack Query`). Incluye Panel Administrativo y Portal del Socio.
- **Base de Datos:** `PostgreSQL` en Docker. **Sin Stored Procedures** — consultas en C# (EF Core / Dapper) optimizadas con índices adecuados en PostgreSQL.
- **Servicio de Correo:** **Brevo** (API/SMTP) para envío de códigos OTP de verificación de correo en el primer ingreso y recuperación de contraseña.
- **Generación de PDFs:** Encapsulada detrás de una interfaz/puerto en el Backend (compatible con `QuestPDF`, `PDFFlow`, `PDFsharp` o `iText 7`), replicando las **plantillas oficiales del FCPyD** (Certificado de Aportación y Formulario de Cambio de Cuota).
- **Infraestructura:** Nginx (proxy inverso + SSL gratuito Let's Encrypt), Firewall UFW y respaldos diarios automáticos de PostgreSQL (`pg_dump` por Cron) guardados en el mismo servidor VPS.

---

## 3. Alcance Funcional Incluido (Etapa 1 — Módulos 0 al 4)

### Módulo 0 — Seguridad, Primer Acceso y Roles
- Login seguro con contraseñas hasheadas y tokens **JWT**.
- **Identificador único del Socio:** su `C.I.` normalizado (`VARCHAR`, soportando extensiones como `1892666-1D`).
- **Primer ingreso del Socio:**
  - Contraseña inicial por defecto = su `C.I.`.
  - Al iniciar sesión por primera vez, el sistema obliga a:
    1. Registrar su correo electrónico y validarlo mediante un **código OTP enviado por Brevo**.
    2. Definir una nueva contraseña personal.
- **Recuperación de contraseña (autoservicio):**
  - El socio solicita restablecer su clave mediante código OTP enviado a su correo verificado (sin requerir aprobación previa del Administrador).
  - Cada uso de recuperación queda registrado en una **tabla de auditoría de reseteos** visible para el Administrador (para control interno o eventual cobro administrativo).
  - Reseteo manual disponible para el Administrador en caso de socios que aún no hayan registrado correo.
- **Roles iniciales (ajustables durante el desarrollo):**
  - `Administrador`: aprobación/rechazo de solicitudes de cambio de cuota, registro de extornos y retiros (parciales y definitivos), configuración de tasas/fechas de corte/excedentes/descuentos anuales, cierre anual, auditoría de reseteos de clave y control total.
  - `Operador`: alta y edición de socios, registro de cuota inicial (`Bs. 150`) y reingresos, consultas y emisión de certificados PDF.
  - `Socio`: acceso independiente al Portal en modo solo lectura + envío de solicitud de cambio de cuota + descarga de PDFs.

### Módulo 1 — Padrón de Socios, Afiliaciones y Migración Inicial
- CRUD de socios y control de estado (`Activo` / `Inactivo` / `Bloqueado por Retiro`).
- Ficha del socio: Nombres, Apellidos, C.I. (normalizado), correo electrónico (verificado), cuota mensual vigente, año/mes de ingreso al fondo y ciclo de afiliación activo.
- Buscador instantáneo por C.I. o nombre y vista resumen (total ahorros netos de la gestión, intereses ganados, saldo acumulado).
- **Retiros y Reingresos (ciclos de afiliación por C.I.):**
  - **Retiro Parcial:** el socio retira cualquier monto `<= saldo actual`; entra como movimiento negativo en el Kardex (reduciendo automáticamente el capital base del trimestre).
  - **Retiro Definitivo:** liquida el saldo actual exacto (sin interés proporcional del trimestre incompleto), bloquea la cuenta y guarda el monto liquidado.
  - **Reingreso — Modo Recuperación de Cuenta:** depósito inicial de **al menos el 50% del monto retirado** al salir. Reactiva la cuenta conservando antigüedad, historial completo y beneficios (no vuelve a pasar carencia de 3 meses).
  - **Reingreso — Modo Nuevo (Nueva Afiliación, ej. `2ª Afiliación`):** paga cuota inicial de `Bs. 150` y **reinicia la carencia de 3 meses**. En el Portal del Socio ve únicamente desde su nueva afiliación en adelante; el Administrador puede consultar todas las afiliaciones históricas del C.I., pero una vez elegido el reingreso como nuevo, **la afiliación anterior ya no puede recuperarse jamás**.
- **Migración inicial (3 años de historial):**
  - Scripts de migración desde **2 planillas Excel históricas** (3 años de movimientos mes a mes).
  - Limpieza y normalización de C.I. con extensiones y saltos de línea (ej. `1892666-1D`, `3956409-1S`).
  - Corrección de años de ingreso en meses Enero–Mayo (en el Excel histórico figuran con el año de inicio de gestión en vez del año calendario real).
  - Importación de los valores históricos exactos para cuadrar al centavo con las planillas oficiales y preservación del estado de carencia de los socios nuevos que cruzan de gestión (Marzo–Mayo).

### Módulo 2 — Aportes, Extornos y Kardex Contable Inmutable
- Los aportes mensuales se descuentan automáticamente del salario vía RRHH UAJMS y son insertados cada mes por el **Worker** según la cuota vigente de cada socio activo:
  - Primer aporte (cuota inicial): siempre **`Bs. 150`**.
  - Cuota mensual ordinaria: elegida por el socio, **mínimo `Bs. 100`**, sin máximo.
- **Kardex 100% Inmutable:** cada operación inserta un registro con fecha, afiliación, gestión, tipo de movimiento, monto, saldo anterior, saldo resultante y metadatos internos (`created_by`, `created_at`).
- **Prohibido borrar (`DELETE`) o editar (`UPDATE`) movimientos confirmados** (reforzado incluso con trigger en PostgreSQL). Toda corrección se registra mediante **asientos de ajuste / extorno compensatorio**.
- **Extorno tardío tras capitalización de intereses (< 1 mes):** si RRHH informa que un socio no recibió salario (o fue despedido) y el Worker ya calculó el interés del trimestre hace menos de 1 mes, el backend ejecuta en **una sola transacción atómica**:
  1. Asiento de extorno del aporte mensual (`-cuota`).
  2. Asiento de extorno del interés recién capitalizado (`-interés_anterior`).
  3. Nuevo asiento de interés recalculado sobre el capital corregido (`+interés_correcto`).

### Módulo 3 — Worker Automático, Intereses y Cierre Anual
- Configuración parametrizable por el Administrador:
  - **Fechas escalonadas de ejecución** por periodo (ej. día 25 aportes mensuales, día 28–30 intereses trimestrales, cierre anual de Mayo en fecha aparte o con confirmación) para dar margen a extornos antes de capitalizar.
  - **Tasa de interés anual** (por defecto `4%`, modificable a cualquier valor como `7%`, `5.5%`, etc.).
  - **Factor de Excedente** anual (ej. `1.1`, parametrizable por gestión).
  - **Lista configurable de descuentos anuales** por gestión (ej. `Costo de Cena Bs. 8`, `Mantenimiento de Sistema Bs. 1–2`, etc.).
- **Procesos del Worker:**
  1. **Mensual:** inserta el aporte ordinario de todos los socios activos según su cuota aprobada vigente.
  2. **Trimestral (Ago, Nov, Feb, May):** calcula y capitaliza intereses insertando los asientos en el Kardex.
  3. **Cierre Anual (Mayo):** aplica el Factor de Excedente como asiento positivo (`+Saldo × (Factor - 1)`) a los socios elegibles y registra cada descuento parametrizado como asiento negativo; el saldo resultante se traslada como saldo inicial de Junio.

### Módulo 4 — Portal del Socio, Cambio de Cuota y Certificados PDF
- **Portal del Socio (responsive):** vista solo lectura para consultar historial de aportes, intereses capitalizados, excedentes/descuentos y saldo acumulado desde PC o celular.
- **Flujo de Solicitud de Cambio de Cuota Mensual:**
  1. El socio registra en el Portal su solicitud indicando el nuevo monto deseado (`>= Bs. 100`) y descarga el **Formulario oficial en PDF**.
  2. El socio imprime, firma y entrega físicamente el formulario a la directiva como respaldo.
  3. El Administrador revisa la solicitud pendiente y la **Aprueba** o **Rechaza**. Solo al aprobarse se actualiza la cuota mensual vigente para los siguientes meses.
- **Certificado de Aportación Individual en PDF:** descarga **individual** (por socio) replicando el formato oficial del FCPyD (desglose Junio–Mayo, intereses, excedentes, descuentos y bloque de 4 firmas).

---

## 4. Reglas de Negocio Financieras (Críticas)
1. **Fórmula de Interés Trimestral (Interés Simple Comercial — 360 días):**
   $$I = \frac{C \times 90 \times r}{36000}$$
   - $C$: Capital base (saldo acumulado actual al momento del corte, incluyendo aportes del trimestre y descontando retiros parciales registrados).
   - $90$: Días comerciales por trimestre ($3 \times 30$).
   - $r$: Tasa anual vigente expresada como número (ej. `4` para 4%, `7` para 7%).
2. **Redondeo Contable Estricto:** Cada asiento de interés o excedente se **redondea a 2 decimales (centavos de Bs.)** al insertarse en el Kardex, para que la suma visible siempre cuadre exacto al centavo en el Portal y en los PDFs.
3. **Cortes de Capitalización Compuesta:** 4 cortes por gestión (**Agosto, Noviembre, Febrero y Mayo**). El interés capitalizado en un trimestre se suma al saldo y genera interés en el siguiente trimestre.
4. **Inmutabilidad de Tasas Históricas:** Si el Administrador cambia la tasa anual `r`, aplica **únicamente a los trimestres futuros**. Los trimestres ya cerrados nunca se recalculan y cada asiento de interés almacena la tasa con la que fue calculado.
5. **Regla de Carencia para Socios Nuevos (y Reingresos como Nuevo):**
   - Los primeros **3 aportes efectivos** no generan interés.
   - El primer cálculo de interés aplica en el primer corte trimestral donde el socio tenga **`>= 4` aportes efectivos**, descontando del capital base la **suma exacta de sus primeros 3 aportes** (ej. `150+100+100 = 350`, `150+200+200 = 550`, `150+300+300 = 750`, `150+500+500 = 1150`).
   - A partir del segundo cálculo de interés en adelante, el cálculo es normal sobre todo el saldo acumulado sin aplicar ninguna resta.
6. **Cierre Anual (Excedentes y Descuentos):**
   - El `Factor de Excedente` (ej. `1.1`) se aplica a los socios que ya cumplieron su carencia.
   - Los descuentos anuales configurados (ej. `Costo de Cena`, `Mantenimiento de Sistema`) se descuentan a todos los socios activos (incluso a socios nuevos sobre su saldo disponible).

---

## 5. Exclusiones Expresas (NO Implementar — Reservado para Fase 2)
No diseñar ni construir pantallas o lógica para lo siguiente (solo dejar la arquitectura desacoplada para poder agregarlo en el futuro):
- Módulo de Adelantos sobre Aportes, planes de reposición en cuotas y control de cartera/morosidad.
- Otros beneficios futuros ligados a antigüedad de la cuenta (dejar la estructura de `afiliaciones` y fechas de antigüedad preparada).
- Pantallas visuales de Bitácora de Auditoría general y panel visual de Logs del Worker *(sí guardar `created_by`, `created_at` y tabla de ejecuciones a nivel de BD; sí incluir vista para el Admin del log de reseteos de contraseña)*.
- Matriz granular de 4 roles directivos.
- Emisión masiva en lote (ZIP/bloque) de los 250 certificados PDF.
- Exportaciones administrativas consolidadas a Excel (`.xlsx`) o PDF de caja, socios y cartera.
- App móvil nativa, notificaciones WhatsApp/SMS, pasarelas QR bancarias o backups hacia nube externa.

---

## 6. Estándares de Ingeniería y Reglas para el Agente
- **Precisión monetaria estricta:** Usar siempre `decimal` en C# y `NUMERIC(18,2)` para montos/saldos y `NUMERIC(8,4)` para tasas/factores en PostgreSQL. Nunca usar `float` o `double`.
- **Transaccionalidad ACID:** Todo registro de aporte, retiro, extorno (incluyendo recálculo de interés) o capitalización trimestral debe ejecutarse dentro de transacciones atómicas con control de concurrencia para evitar descuadres de saldo.
- **Separación de capas:** Mantener las reglas financieras (fórmulas de interés, regla de carencia, retiros, reingresos, cierre anual) en la capa de `Domain`, cubiertas con pruebas unitarias, sin dependencias de infraestructura, base de datos ni librería de PDF.
- **Idempotencia del Worker:** Registrar cada corrida en `ejecuciones_worker` con clave única `(tipo_proceso, periodo_clave)` para impedir duplicación de aportes, intereses o cierres anuales ante reinicios del contenedor.

---

## 7. Preguntas Pendientes de Confirmación con el Cliente / Encargado de Excel
Antes de cerrar la configuración definitiva de producción, confirmar estos puntos en la reunión con el encargado de Excel (mientras tanto se implementa con los supuestos documentados):
1. **Carencia con mes faltante:** Si un socio nuevo tiene un extorno (no aporta) durante sus primeros 3 meses, ¿la carencia cuenta **3 aportes efectivos** (supuesto inicial) o **3 meses calendario** desde su ingreso?
2. **Interés en Retiro Definitivo a mitad de trimestre:** Cuando un socio solicita retiro definitivo antes de un cierre trimestral (como el caso de la fila 93 del Excel en Mayo), ¿se liquida exactamente el **saldo actual sin interés proporcional** (supuesto inicial) o en algún caso se calcula interés proporcional por los meses/días transcurridos?
3. **Descuentos anuales sobre socios nuevos:** Confirmar si **todos** los descuentos parametrizables del cierre anual (Cena, Mantenimiento de Sistema, etc.) aplican a socios nuevos recién ingresados en Mayo o si alguno (como Mantenimiento) se descuenta únicamente del monto de excedente.
4. **Permisos finos de `Operador` vs `Administrador`:** Validar con la directiva la lista definitiva de acciones permitidas para cada rol una vez que vean el primer avance funcional.
