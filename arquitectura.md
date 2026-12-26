# Arquitectura del Proyecto — Sistema de Gestión FCPyD

Este documento define la estructura de carpetas del repositorio: **Backend API** (`.NET` Hexagonal), **Worker independiente** (`.NET` Hexagonal a la altura de `backend/`), **Frontend** (`React + TypeScript + Vite + Tailwind CSS` con arquitectura por *features* + **Atomic Design**), **scripts de base de datos** (`PostgreSQL`) e infraestructura (`Docker Compose`).

---

## 1. Estructura General del Repositorio

```text
FCPyD/
├── contexto/                          # Documentación de negocio, Excels históricos y plantillas PDF oficiales
│   ├── context.md
│   ├── plantillas-pdf/                # Formatos oficiales FCPyD (Certificado de Aportación y Cambio de Cuota)
│   └── excels-migracion/              # Los 2 Excels históricos (3 años) para migración inicial
│
├── backend/                           # Solución .NET independiente para la Web API (Arquitectura Hexagonal)
│   ├── Fcpyd.Api.slnx
│   ├── src/
│   │   ├── Fcpyd.Domain/              # Entidades, Value Objects, reglas de negocio puras
│   │   ├── Fcpyd.Application/         # Casos de uso, DTOs y Puertos (interfaces)
│   │   ├── Fcpyd.Infrastructure/      # EF Core/Dapper, PostgreSQL, Brevo, JWT y PDFs
│   │   └── Fcpyd.Api/                 # Controladores REST, Middlewares, Auth, OpenAPI, Dockerfile
│   └── tests/
│       ├── Fcpyd.Domain.Tests/
│       └── Fcpyd.Application.Tests/
│
├── worker/                            # Solución .NET independiente para procesos automáticos (Arquitectura Hexagonal)
│   ├── Fcpyd.Worker.sln
│   ├── src/
│   │   ├── Fcpyd.Worker.Domain/       # Reglas puras de aportes automáticos, interés trimestral y cierre anual
│   │   ├── Fcpyd.Worker.Application/  # Casos de uso batch y Puertos de persistencia
│   │   ├── Fcpyd.Worker.Infrastructure/ # EF Core/Dapper, PostgreSQL y control de idempotencia
│   │   └── Fcpyd.Worker.Host/         # BackgroundService / Quartz, Jobs programados, Dockerfile
│   └── tests/
│       └── Fcpyd.Worker.Domain.Tests/ # Pruebas unitarias de interés, carencia y cierre anual
│
├── frontend/                          # SPA React + TypeScript + Vite + Tailwind (Feature-based + Atomic Design)
│   ├── index.html
│   ├── package.json
│   ├── vite.config.ts
│   ├── tsconfig.json
│   ├── Dockerfile
│   └── src/
│
├── database/                          # Scripts SQL de creación de BD, triggers, semillas y migración de Excels
│   ├── init/                          # Scripts ejecutados al inicializar PostgreSQL desde cero
│   │   ├── 01_schema.sql              # Tablas, restricciones CHECK, claves foráneas e índices
│   │   ├── 02_triggers.sql            # Trigger de inmutabilidad estricta en kardex_movimientos
│   │   └── 03_seed_inicial.sql        # Usuario Admin inicial y gestión/configuración base
│   └── migration/                     # Migración única de los 2 Excels históricos (3 años)
│       ├── README.md                  # Reglas de limpieza (C.I., años Ene-May, carencia que cruza gestión)
│       └── migrate_excels.py          # Script idempotente de carga histórica
│
├── deploy/                            # Configuración de producción en VPS Ubuntu
│   ├── nginx/
│   │   └── fcpyd.conf                 # Proxy inverso HTTPS (Let's Encrypt) hacia frontend y API
│   └── scripts/
│       └── backup_postgres.sh         # Script Cron diario de pg_dump con rotación local
│
├── docker-compose.yml                 # Orquestación: postgres, api, worker, nginx
├── .env.example                       # Variables de entorno (DB, JWT, Brevo API Key, TZ=America/La_Paz)
└── arquitectura.md                    # Este documento
```

---

## 2. Backend API (`backend/`) — Arquitectura Hexagonal

### Regla de Dependencias
```text
Fcpyd.Api ──▶ Fcpyd.Application ──▶ Fcpyd.Domain
          └──▶ Fcpyd.Infrastructure ──▶ Fcpyd.Application & Fcpyd.Domain
```

### 2.1 `Fcpyd.Domain`
```text
Fcpyd.Domain/
├── Entities/
│   ├── Usuario.cs                     # Credenciales, rol, email verificado, flag debe_cambiar_clave
│   ├── Socio.cs                       # Datos personales, C.I. normalizado, cuota vigente
│   ├── Afiliacion.cs                  # Ciclo de afiliación (1ª, 2ª...), estado, carencia, monto retirado
│   ├── Gestion.cs                     # Periodo Junio–Mayo, tasa r, factor excedente, fechas escalonadas
│   ├── KardexMovimiento.cs            # Asiento contable inmutable
│   ├── SolicitudCambioCuota.cs        # Pendiente / Aprobada / Rechazada
│   ├── DescuentoCierreAnual.cs        # Lista parametrizable por gestión (Cena, Mantenimiento, etc.)
│   ├── CodigoVerificacionOtp.cs       # Códigos OTP (verificación de correo / reset password)
│   └── AuditoriaReseteoPassword.cs    # Registro de usuarios que usaron recuperación por correo
├── Enums/
│   ├── RolUsuario.cs                  # Administrador, Operador, Socio
│   ├── EstadoAfiliacion.cs            # Activa, RetiradaRecuperable, CerradaDefinitivamente
│   ├── TipoMovimientoKardex.cs        # AporteInicial, AporteMensual, AporteRecuperacion, InteresTrimestral,
│   │                                  # ExcedenteAnual, DescuentoAnual, RetiroParcial, RetiroDefinitivo,
│   │                                  # ExtornoAporte, ExtornoInteres, AjusteManual
│   └── EstadoSolicitudCuota.cs        # Pendiente, Aprobada, Rechazada
├── Services/
│   ├── CalculadoraInteresTrimestral.cs # Usada al recalcular interés por extorno tardío (< 1 mes)
│   └── ValidadorReingreso.cs          # Regla >= 50% para recuperación vs nueva afiliación (Bs. 150)
├── ValueObjects/
│   ├── CarnetIdentidad.cs             # Normalización de C.I. (trim, sin saltos de línea, mayúsculas)
│   └── Dinero.cs                      # Envoltorio decimal con redondeo estándar a 2 decimales
└── Exceptions/
    └── DomainException.cs
```

### 2.2 `Fcpyd.Application`
```text
Fcpyd.Application/
├── Ports/
│   ├── Persistence/                   # ISocioRepository, IAfiliacionRepository, IKardexRepository,
│   │                                  # IGestionRepository, ISolicitudCuotaRepository, IUnitOfWork
│   └── Services/                      # IEmailService (Brevo), IPdfGeneratorService, IPasswordHasher, IJwtTokenGenerator
├── UseCases/
│   ├── Auth/                          # Login, PrimerIngresoVerificarEmailOtp, SolicitarResetOtp, ConfirmarReset
│   ├── Socios/                        # CrearSocio, EditarSocio, BuscarSocios, ReingresarSocio
│   ├── Kardex/                        # ConsultarKardex, RegistrarAporteInicial, RegistrarRetiroParcial,
│   │                                  # RegistrarRetiroDefinitivo, RegistrarExtornoConRecalculoInteres
│   ├── SolicitudesCuota/              # CrearSolicitud, AprobarSolicitud, RechazarSolicitud
│   ├── Configuracion/                 # ActualizarGestionYFechas, GestionarDescuentosAnuales, ListarAuditoriaReseteos
│   └── Documentos/                    # GenerarCertificadoAportacionPdf, GenerarFormularioCambioCuotaPdf
└── DTOs/
```

### 2.3 `Fcpyd.Infrastructure`
```text
Fcpyd.Infrastructure/
├── Persistence/
│   ├── FcpydDbContext.cs              # EF Core + Npgsql (sin Stored Procedures)
│   ├── Configurations/                # Fluent API (NUMERIC(18,2), NUMERIC(8,4), índices)
│   ├── Repositories/
│   └── UnitOfWork.cs
├── Email/
│   └── BrevoEmailService.cs           # Envío OTP vía Brevo
├── Pdf/
│   ├── PdfGeneratorService.cs         # Adaptador QuestPDF / PDFsharp / iText 7
│   └── Templates/                     # CertificadoAportacionTemplate, FormularioCambioCuotaTemplate
├── Security/
│   ├── BcryptPasswordHasher.cs
│   └── JwtTokenGenerator.cs
└── DependencyInjection.cs
```

### 2.4 `Fcpyd.Api`
```text
Fcpyd.Api/
├── Controllers/                       # Auth, Socios, Kardex, SolicitudesCuota, Configuracion, Documentos
├── Middlewares/                       # ExceptionHandlingMiddleware
├── Program.cs
├── appsettings.json
└── Dockerfile
```

---

## 3. Worker Automático (`worker/`) — Arquitectura Hexagonal Independiente

Al vivir en su propia carpeta `worker/` a la altura de `backend/`, puede compilarse, probarse y desplegarse de forma totalmente desacoplada en su propio contenedor Docker.

### Regla de Dependencias
```text
Fcpyd.Worker.Host ──▶ Fcpyd.Worker.Application ──▶ Fcpyd.Worker.Domain
                  └──▶ Fcpyd.Worker.Infrastructure ──▶ Fcpyd.Worker.Application & Fcpyd.Worker.Domain
```

### Estructura de Capas del Worker
```text
worker/src/
├── Fcpyd.Worker.Domain/
│   ├── Entities/                      # AfiliacionActiva, GestionActiva, MovimientoKardex, DescuentoAnual, EjecucionWorker
│   ├── Services/
│   │   ├── CalculadoraInteresTrimestral.cs # Fórmula I = (C * 90 * r) / 36000 + carencia 3 aportes + redondeo 2 dec.
│   │   └── CalculadoraCierreAnual.cs       # Factor de excedente (elegibles) + descuentos parametrizados
│   └── ValueObjects/                  # Dinero (decimal redondeado a 2 decimales)
│
├── Fcpyd.Worker.Application/
│   ├── Ports/
│   │   └── Persistence/               # IGestionBatchRepository, IKardexBatchRepository, IEjecucionWorkerRepository, IUnitOfWork
│   └── UseCases/
│       ├── ProcesarAportesMensualesUseCase.cs        # Inserta aportes ordinarios de todos los socios activos
│       ├── ProcesarCapitalizacionTrimestralUseCase.cs # Capitaliza intereses (Ago, Nov, Feb, May)
│       └── ProcesarCierreAnualUseCase.cs             # Aplica excedente + descuentos y abre nueva gestión
│
├── Fcpyd.Worker.Infrastructure/
│   ├── Persistence/
│   │   ├── WorkerDbContext.cs         # EF Core / Dapper apuntando al mismo PostgreSQL
│   │   ├── Repositories/
│   │   └── UnitOfWork.cs              # Transacción atómica por lote + verificación en ejecuciones_worker
│   └── DependencyInjection.cs
│
└── Fcpyd.Worker.Host/
    ├── Jobs/
    │   ├── AportesMensualesJob.cs
    │   ├── CapitalizacionTrimestralJob.cs
    │   └── CierreAnualJob.cs
    ├── Scheduling/
    │   └── DynamicSchedulerService.cs # Lee fechas escalonadas desde la tabla gestiones (TZ=America/La_Paz)
    ├── Program.cs
    ├── appsettings.json
    └── Dockerfile
```

> **Nota técnica importante:** Tanto `Fcpyd.Api.Domain` (recálculo de interés por extorno tardío) como `Fcpyd.Worker.Domain` (capitalización trimestral) implementan la misma fórmula financiera (`I = C * 90 * r / 36000`, regla de carencia de 3 aportes y redondeo a 2 decimales). Mantén la misma batería de pruebas unitarias en ambos proyectos para garantizar que nunca diverjan (o, si lo prefieres más adelante, extrae solo esa calculadora a un pequeño proyecto compartido).

---

## 4. Frontend (`frontend/`) — Feature-Based + Atomic Design (`React + Vite`)

```text
frontend/src/
├── app/                               # Router, providers globales (QueryClient, Auth), punto de entrada
│   ├── App.tsx
│   ├── providers.tsx                  # QueryClientProvider, AuthProvider, Toaster
│   └── router.tsx                     # Rutas protegidas por rol (ADMINISTRADOR, OPERADOR, SOCIO)
│
├── components/                        # UI genérica y reutilizable (Atomic Design)
│   ├── atoms/                         # Button, Input, MoneyInput (Bs.), Badge, Spinner, Icon
│   ├── molecules/                     # FormField, SearchBar, StatCard, ConfirmDialog, OtpInput
│   ├── organisms/                     # DataTable, Sidebar, Topbar, Modal, Pagination
│   └── templates/                     # AdminLayout, PortalSocioLayout, AuthLayout
│
├── features/                          # Módulos autocontenidos por dominio
│   ├── auth/                          # Login, primer ingreso + OTP Brevo, recuperar contraseña
│   │   ├── api/                       # authApi.ts
│   │   ├── components/                # LoginForm, VerifyEmailOtpForm, ResetPasswordForm
│   │   ├── hooks/                     # useLogin, useVerifyOtp, useResetPassword
│   │   ├── stores/                    # authStore.ts (Zustand / Context JWT)
│   │   └── types/                     # auth.types.ts
│   │
│   ├── socios/                        # Padrón, alta/edición, retiros y reingresos (Nuevo / Recuperación)
│   │   ├── api/
│   │   ├── components/                # SocioTable, SocioFormModal, ReingresoModal
│   │   ├── hooks/                     # useSocios, useCreateSocio, useReingreso
│   │   ├── stores/
│   │   └── types/
│   │
│   ├── kardex/                        # Historial inmutable, extornos con recálculo y retiros parciales/definitivos
│   │   ├── api/
│   │   ├── components/                # KardexTable, RetiroModal, ExtornoModal
│   │   ├── hooks/
│   │   ├── stores/
│   │   └── types/
│   │
│   ├── solicitudes-cuota/             # Solicitud del socio + descarga PDF + aprobación/rechazo del Admin
│   │   ├── api/
│   │   ├── components/                # SolicitudCuotaForm, SolicitudesPendientesTable
│   │   ├── hooks/
│   │   ├── stores/
│   │   └── types/
│   │
│   ├── configuracion/                 # Tasas, fechas escalonadas, factor excedente, descuentos anuales, auditoría resets
│   │   ├── api/
│   │   ├── components/
│   │   ├── hooks/
│   │   ├── stores/
│   │   └── types/
│   │
│   └── portal-socio/                  # Vista responsive solo lectura del socio + descarga de certificados PDF
│       ├── api/
│       ├── components/                # ResumenAhorrosCard, MiKardexList, DescargarCertificadoButton
│       ├── hooks/
│       ├── stores/
│       └── types/
│
├── hooks/                             # Hooks verdaderamente globales (useDebounce, useMediaQuery, useDisclosure)
├── lib/                               # Instancias configuradas y utilidades transversales
│   ├── axios.ts                       # Instancia Axios + interceptores JWT y manejo de 401
│   ├── queryClient.ts                 # Instancia TanStack Query (staleTime, retries)
│   └── formatters.ts                  # Formato de moneda Bs. (2 decimales) y fechas Bolivia
└── main.tsx
```

---

## 5. Base de Datos (`PostgreSQL`) — Scripts de Creación (`database/init/`)

Los scripts en `database/init/` se montan en `/docker-entrypoint-initdb.d` de PostgreSQL para inicializar automáticamente el esquema al levantar el entorno desde cero.

### 5.1 `database/init/01_schema.sql`

```sql
-- ============================================================================
-- FCPyD — Esquema Inicial PostgreSQL (Etapa 1 / MVP)
-- Sin Stored Procedures; integridad reforzada con constraints e índices.
-- ============================================================================

CREATE TABLE usuarios (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    ci                  VARCHAR(20)  NOT NULL UNIQUE,       -- Login único normalizado (ej. 1892666-1D)
    email               VARCHAR(150) UNIQUE,                -- Obligatorio al completar primer ingreso
    email_verificado    BOOLEAN      NOT NULL DEFAULT FALSE,
    password_hash       TEXT         NOT NULL,
    debe_cambiar_clave  BOOLEAN      NOT NULL DEFAULT TRUE, -- TRUE en cuentas migradas/nuevas
    rol                 VARCHAR(20)  NOT NULL CHECK (rol IN ('ADMINISTRADOR', 'OPERADOR', 'SOCIO')),
    activo              BOOLEAN      NOT NULL DEFAULT TRUE,
    created_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

CREATE TABLE socios (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    usuario_id          BIGINT       NOT NULL UNIQUE REFERENCES usuarios(id),
    ci                  VARCHAR(20)  NOT NULL UNIQUE,
    nombres             VARCHAR(120) NOT NULL,
    apellidos           VARCHAR(120) NOT NULL,
    cuota_mensual       NUMERIC(18,2) NOT NULL CHECK (cuota_mensual >= 100.00),
    created_by          BIGINT       REFERENCES usuarios(id),
    created_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

-- Permite múltiples ciclos por mismo C.I. (1ª afiliación, 2ª afiliación o recuperación)
CREATE TABLE afiliaciones (
    id                          BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    socio_id                    BIGINT        NOT NULL REFERENCES socios(id),
    numero_afiliacion           INT           NOT NULL DEFAULT 1,
    fecha_ingreso_anio          INT           NOT NULL,
    fecha_ingreso_mes           INT           NOT NULL CHECK (fecha_ingreso_mes BETWEEN 1 AND 12),
    estado                      VARCHAR(30)   NOT NULL CHECK (
                                    estado IN ('ACTIVA', 'RETIRADA_RECUPERABLE', 'CERRADA_DEFINITIVAMENTE')
                                ),
    -- Control de carencia (primeros 3 aportes efectivos)
    carencia_cumplida           BOOLEAN       NOT NULL DEFAULT FALSE,
    aportes_carencia_conteo     INT           NOT NULL DEFAULT 0,
    aportes_carencia_monto      NUMERIC(18,2) NOT NULL DEFAULT 0.00,
    -- Control de retiro definitivo y regla >= 50% de recuperación
    monto_retiro_definitivo     NUMERIC(18,2),
    fecha_retiro_definitivo     TIMESTAMPTZ,
    saldo_actual                NUMERIC(18,2) NOT NULL DEFAULT 0.00,
    created_by                  BIGINT        REFERENCES usuarios(id),
    created_at                  TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    UNIQUE (socio_id, numero_afiliacion)
);

CREATE TABLE gestiones (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    codigo              VARCHAR(15)   NOT NULL UNIQUE,      -- Ej. '2025-2026'
    fecha_inicio        DATE          NOT NULL,             -- Ej. 2025-06-01
    fecha_fin           DATE          NOT NULL,             -- Ej. 2026-05-31
    tasa_interes_anual  NUMERIC(8,4)  NOT NULL DEFAULT 4.0000 CHECK (tasa_interes_anual >= 0),
    factor_excedente    NUMERIC(8,4)  NOT NULL DEFAULT 1.1000 CHECK (factor_excedente >= 1.0000),
    dia_aporte_mensual  INT           NOT NULL DEFAULT 25 CHECK (dia_aporte_mensual BETWEEN 1 AND 28),
    dia_interes_corte   INT           NOT NULL DEFAULT 28 CHECK (dia_interes_corte BETWEEN 1 AND 31),
    cerrada             BOOLEAN       NOT NULL DEFAULT FALSE,
    created_at          TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);

-- Lista configurable de descuentos del cierre anual (Cena, Mantenimiento de Sistema, etc.)
CREATE TABLE descuentos_cierre_anual (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    gestion_id          BIGINT        NOT NULL REFERENCES gestiones(id),
    concepto            VARCHAR(100)  NOT NULL,             -- Ej. 'Costo de Cena', 'Mantenimiento de Sistema'
    monto               NUMERIC(18,2) NOT NULL CHECK (monto > 0),
    activo              BOOLEAN       NOT NULL DEFAULT TRUE,
    created_by          BIGINT        REFERENCES usuarios(id),
    created_at          TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);

-- KARDEX CONTABLE 100% INMUTABLE (INSERT-ONLY)
CREATE TABLE kardex_movimientos (
    id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    afiliacion_id           BIGINT        NOT NULL REFERENCES afiliaciones(id),
    gestion_id              BIGINT        NOT NULL REFERENCES gestiones(id),
    fecha_movimiento        DATE          NOT NULL,
    anio_periodo            INT           NOT NULL,
    mes_periodo             INT           NOT NULL CHECK (mes_periodo BETWEEN 1 AND 12),
    tipo_movimiento         VARCHAR(35)   NOT NULL CHECK (
                                tipo_movimiento IN (
                                    'APORTE_INICIAL', 'APORTE_MENSUAL', 'APORTE_RECUPERACION',
                                    'INTERES_TRIMESTRAL', 'EXCEDENTE_ANUAL', 'DESCUENTO_ANUAL',
                                    'RETIRO_PARCIAL', 'RETIRO_DEFINITIVO',
                                    'EXTORNO_APORTE', 'EXTORNO_INTERES', 'AJUSTE_MANUAL'
                                )
                            ),
    monto                   NUMERIC(18,2) NOT NULL,         -- Positivo (ingreso) o negativo (egreso/extorno)
    saldo_anterior          NUMERIC(18,2) NOT NULL,
    saldo_resultante        NUMERIC(18,2) NOT NULL,
    tasa_aplicada           NUMERIC(8,4),                   -- Obligatoria en INTERES_TRIMESTRAL / EXCEDENTE_ANUAL
    movimiento_origen_id    BIGINT        REFERENCES kardex_movimientos(id), -- Referencia para extornos
    observacion             VARCHAR(300),
    created_by              BIGINT        REFERENCES usuarios(id),           -- NULL si fue generado por Worker
    created_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);

CREATE TABLE solicitudes_cambio_cuota (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    socio_id            BIGINT        NOT NULL REFERENCES socios(id),
    cuota_anterior      NUMERIC(18,2) NOT NULL,
    cuota_solicitada    NUMERIC(18,2) NOT NULL CHECK (cuota_solicitada >= 100.00),
    estado              VARCHAR(20)   NOT NULL DEFAULT 'PENDIENTE'
                        CHECK (estado IN ('PENDIENTE', 'APROBADA', 'RECHAZADA')),
    observacion_admin   VARCHAR(300),
    revisado_por        BIGINT        REFERENCES usuarios(id),
    revisado_at         TIMESTAMPTZ,
    created_at          TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);

-- Control de idempotencia del Worker
CREATE TABLE ejecuciones_worker (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    tipo_proceso        VARCHAR(30)   NOT NULL CHECK (
                            tipo_proceso IN ('APORTE_MENSUAL', 'CAPITALIZACION_TRIMESTRAL', 'CIERRE_ANUAL')
                        ),
    periodo_clave       VARCHAR(20)   NOT NULL,             -- Ej. '2026-06', '2026-Q1', '2025-2026'
    registros_afectados INT           NOT NULL DEFAULT 0,
    estado              VARCHAR(20)   NOT NULL CHECK (estado IN ('COMPLETADO', 'FALLIDO')),
    detalle_error       TEXT,
    ejecutado_at        TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    UNIQUE (tipo_proceso, periodo_clave)
);

-- Códigos OTP enviados por Brevo (verificación de correo y recuperación de contraseña)
CREATE TABLE codigos_verificacion_otp (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    usuario_id          BIGINT       NOT NULL REFERENCES usuarios(id),
    email_destino       VARCHAR(150) NOT NULL,
    proposito           VARCHAR(30)  NOT NULL CHECK (proposito IN ('VERIFICAR_EMAIL', 'RESET_PASSWORD')),
    codigo_hash         TEXT         NOT NULL,
    expira_at           TIMESTAMPTZ  NOT NULL,
    usado               BOOLEAN      NOT NULL DEFAULT FALSE,
    created_at          TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

-- Auditoría visible para el Admin de quiénes usaron recuperación de contraseña por correo
CREATE TABLE auditoria_reseteo_password (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    usuario_id          BIGINT       NOT NULL REFERENCES usuarios(id),
    email_usado         VARCHAR(150) NOT NULL,
    ip_origen           VARCHAR(45),
    completado          BOOLEAN      NOT NULL DEFAULT FALSE,
    solicitado_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    completado_at       TIMESTAMPTZ
);

-- ============================================================================
-- ÍNDICES PRINCIPALES (reemplazan la necesidad de Stored Procedures)
-- ============================================================================
CREATE INDEX idx_socios_nombres_apellidos  ON socios (apellidos, nombres);
CREATE INDEX idx_afiliaciones_socio_estado ON afiliaciones (socio_id, estado);
CREATE INDEX idx_kardex_afil_gestion_fecha ON kardex_movimientos (afiliacion_id, gestion_id, fecha_movimiento, id);
CREATE INDEX idx_kardex_gestion_periodo    ON kardex_movimientos (gestion_id, anio_periodo, mes_periodo);
CREATE INDEX idx_solicitudes_estado_fecha  ON solicitudes_cambio_cuota (estado, created_at DESC);
CREATE INDEX idx_otp_usuario_proposito     ON codigos_verificacion_otp (usuario_id, proposito, usado);
CREATE INDEX idx_auditoria_reset_fecha     ON auditoria_reseteo_password (solicitado_at DESC);
```

### 5.2 `database/init/02_triggers.sql` (Blindaje de Inmutabilidad del Kardex)

```sql
-- Impide UPDATE o DELETE físico sobre kardex_movimientos incluso ante errores de código
CREATE OR REPLACE FUNCTION impedir_modificacion_kardex()
RETURNS TRIGGER AS $$
BEGIN
    RAISE EXCEPTION 'El Kardex es inmutable: no se permite % sobre kardex_movimientos. Registre un asiento de extorno o ajuste.', TG_OP;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER trg_kardex_inmutable
BEFORE UPDATE OR DELETE ON kardex_movimientos
FOR EACH ROW
EXECUTE FUNCTION impedir_modificacion_kardex();
```

---

## 6. Despliegue en Docker Compose (`docker-compose.yml`)

Servicios previstos en el VPS Ubuntu:
1. **`postgres`:** `postgres:16-alpine` con volumen persistente, zona horaria `America/La_Paz` y montaje de `./database/init` en `/docker-entrypoint-initdb.d`.
2. **`api`:** Construido desde `./backend`, expone HTTP interno hacia Nginx.
3. **`worker`:** Construido desde `./worker`, conectado a `postgres` con `TZ=America/La_Paz` (sin puertos expuestos al exterior).
4. **`nginx`:** Sirve el build estático de `./frontend` (`React + Vite`), hace proxy inverso `/api/*` hacia `api`, y gestiona SSL con Let's Encrypt.
