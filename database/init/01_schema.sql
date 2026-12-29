-- ============================================================================
-- FCPyD — Esquema Inicial PostgreSQL (Etapa 1 / MVP)
-- Compatible con Supabase PostgreSQL (Dev) y PostgreSQL 16+ en Docker (Prod).
-- Sin Stored Procedures; integridad reforzada con constraints e índices.
-- ============================================================================

-- 1. USUARIOS (Autenticación propia JWT + Refresh Token + PII cifrada AES-256-GCM)
CREATE TABLE IF NOT EXISTS usuarios (
    id                      UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    ci_cifrado              TEXT         NOT NULL,
    complemento_cifrado     TEXT,                                   -- NULL si no tiene complemento
    ci_hash                 VARCHAR(64)  NOT NULL UNIQUE,           -- HMAC-SHA256("{ci}|{complemento_upper}")
    email_cifrado           TEXT,                                   -- Obligatorio en nuevos; NULL en migrados hasta primer ingreso
    email_hash              VARCHAR(64)  UNIQUE,                    -- HMAC-SHA256(email_lower)
    email_verificado        BOOLEAN      NOT NULL DEFAULT FALSE,
    password_hash           TEXT         NOT NULL,                  -- BCrypt (work factor 12)
    debe_cambiar_clave      BOOLEAN      NOT NULL DEFAULT TRUE,
    rol                     VARCHAR(20)  NOT NULL CHECK (rol IN ('ADMINISTRADOR', 'OPERADOR', 'SOCIO')),
    activo                  BOOLEAN      NOT NULL DEFAULT TRUE,
    intentos_fallidos       INT          NOT NULL DEFAULT 0 CHECK (intentos_fallidos >= 0),
    bloqueado_hasta         TIMESTAMPTZ,                            -- Lockout de 15 min tras 5 fallos consecutivos
    created_at              TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at              TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

-- 2. REFRESH TOKENS (Sesiones rotativas de 7 días + Logout)
CREATE TABLE IF NOT EXISTS refresh_tokens (
    id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    usuario_id              UUID         NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
    token_hash              VARCHAR(64)  NOT NULL UNIQUE,           -- SHA-256 del token opaco de 64 bytes
    expira_at               TIMESTAMPTZ  NOT NULL,
    revocado                BOOLEAN      NOT NULL DEFAULT FALSE,
    created_at              TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

-- 3. SOCIOS (Ficha personal cifrada + cuota mensual vigente)
CREATE TABLE IF NOT EXISTS socios (
    id                      UUID          PRIMARY KEY DEFAULT gen_random_uuid(),
    usuario_id              UUID          NOT NULL UNIQUE REFERENCES usuarios(id),
    ci_cifrado              TEXT          NOT NULL,
    complemento_cifrado     TEXT,
    ci_hash                 VARCHAR(64)   NOT NULL UNIQUE,
    nombres_cifrado         TEXT          NOT NULL,
    apellidos_cifrado       TEXT          NOT NULL,
    telefono_cifrado        TEXT,                                   -- Opcional; precargado/guardado desde solicitud de cambio de cuota
    cuota_mensual           NUMERIC(18,2) NOT NULL CHECK (cuota_mensual >= 100.00),
    created_by              UUID          REFERENCES usuarios(id),
    created_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    updated_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);

-- 4. AFILIACIONES (Múltiples ciclos por mismo C.I.: 1ª, 2ª afiliación o recuperación)
CREATE TABLE IF NOT EXISTS afiliaciones (
    id                          UUID          PRIMARY KEY DEFAULT gen_random_uuid(),
    socio_id                    UUID          NOT NULL REFERENCES socios(id),
    numero_afiliacion           INT           NOT NULL DEFAULT 1 CHECK (numero_afiliacion >= 1),
    fecha_ingreso_anio          INT           NOT NULL,
    fecha_ingreso_mes           INT           NOT NULL CHECK (fecha_ingreso_mes BETWEEN 1 AND 12),
    estado                      VARCHAR(30)   NOT NULL CHECK (
                                    estado IN ('ACTIVA', 'RETIRADA_RECUPERABLE', 'CERRADA_DEFINITIVAMENTE')
                                ),
    -- Control de carencia (primeros 3 aportes efectivos)
    carencia_cumplida           BOOLEAN       NOT NULL DEFAULT FALSE,
    aportes_carencia_conteo     INT           NOT NULL DEFAULT 0 CHECK (aportes_carencia_conteo >= 0),
    aportes_carencia_monto      NUMERIC(18,2) NOT NULL DEFAULT 0.00 CHECK (aportes_carencia_monto >= 0.00),
    -- Control de retiro definitivo y regla >= 50% de recuperación
    monto_retiro_definitivo     NUMERIC(18,2) CHECK (monto_retiro_definitivo IS NULL OR monto_retiro_definitivo >= 0.00),
    fecha_retiro_definitivo     TIMESTAMPTZ,
    saldo_actual                NUMERIC(18,2) NOT NULL DEFAULT 0.00 CHECK (saldo_actual >= 0.00),
    created_by                  UUID          REFERENCES usuarios(id),
    created_at                  TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    UNIQUE (socio_id, numero_afiliacion)
);

-- 5. PAUSAS DE APORTES AUTOMÁTICOS (El Worker omite abonos sin desactivar cuenta ni frenar intereses)
CREATE TABLE IF NOT EXISTS pausas_aportes (
    id                      UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    afiliacion_id           UUID         NOT NULL REFERENCES afiliaciones(id),
    tipo                    VARCHAR(30)  NOT NULL CHECK (tipo IN ('FROM_DATE_INDEFINITE', 'SPECIFIC_PERIODS')),
    anio_inicio             INT,
    mes_inicio              INT          CHECK (mes_inicio IS NULL OR mes_inicio BETWEEN 1 AND 12),
    periodos                JSONB,                                  -- Ej. [{"year":2026,"month":7},{"year":2026,"month":8}]
    motivo                  VARCHAR(300) NOT NULL,
    activo                  BOOLEAN      NOT NULL DEFAULT TRUE,
    created_by              UUID         NOT NULL REFERENCES usuarios(id),
    created_at              TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    cancelado_por           UUID         REFERENCES usuarios(id),
    cancelado_at            TIMESTAMPTZ,
    CHECK (
        (tipo = 'FROM_DATE_INDEFINITE' AND anio_inicio IS NOT NULL AND mes_inicio IS NOT NULL)
        OR
        (tipo = 'SPECIFIC_PERIODS' AND periodos IS NOT NULL)
    )
);

-- 6. GESTIONES ANUALES (Ciclo Junio–Mayo, tasas y fechas escalonadas del Worker)
CREATE TABLE IF NOT EXISTS gestiones (
    id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    codigo                  VARCHAR(15)   NOT NULL UNIQUE,          -- Ej. '2026-2027'
    fecha_inicio            DATE          NOT NULL,                 -- Ej. 2026-06-01
    fecha_fin               DATE          NOT NULL,                 -- Ej. 2027-05-31
    tasa_interes_anual      NUMERIC(8,4)  NOT NULL DEFAULT 4.0000 CHECK (tasa_interes_anual >= 0),
    factor_excedente        NUMERIC(12,8) NOT NULL DEFAULT 1.10000000 CHECK (factor_excedente >= 1.00000000),
    dia_aporte_mensual      INT           NOT NULL DEFAULT 25 CHECK (dia_aporte_mensual BETWEEN 1 AND 28),
    dia_interes_corte       INT           NOT NULL DEFAULT 28 CHECK (dia_interes_corte BETWEEN 1 AND 31),
    cierre_anual_automatico BOOLEAN       NOT NULL DEFAULT FALSE,
    dia_cierre_anual        INT           CHECK (dia_cierre_anual IS NULL OR dia_cierre_anual BETWEEN 1 AND 31),
    cierre_solicitado_por   UUID          REFERENCES usuarios(id),  -- Señal para que el Worker ejecute el cierre manual
    cierre_solicitado_at    TIMESTAMPTZ,
    certificado_requiere_firma_socio BOOLEAN NOT NULL DEFAULT FALSE, -- Si TRUE, exige firma digital del socio en el certificado anual
    cerrada                 BOOLEAN       NOT NULL DEFAULT FALSE,
    created_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    CHECK (fecha_fin > fecha_inicio),
    CHECK (cierre_anual_automatico = FALSE OR dia_cierre_anual IS NOT NULL)
);

-- 7. DESCUENTOS CONFIGURABLES DE CIERRE ANUAL (Cena, Mantenimiento de Sistema, etc.)
CREATE TABLE IF NOT EXISTS descuentos_cierre_anual (
    id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    gestion_id              BIGINT        NOT NULL REFERENCES gestiones(id),
    concepto                VARCHAR(100)  NOT NULL,
    monto                   NUMERIC(18,2) NOT NULL CHECK (monto > 0.00),
    activo                  BOOLEAN       NOT NULL DEFAULT TRUE,
    created_by              UUID          REFERENCES usuarios(id),
    created_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);

-- 8. KARDEX CONTABLE 100% INMUTABLE (INSERT-ONLY; blindado por trigger en 02_triggers.sql)
CREATE TABLE IF NOT EXISTS kardex_movimientos (
    id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    afiliacion_id           UUID          NOT NULL REFERENCES afiliaciones(id),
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
    monto                   NUMERIC(18,2) NOT NULL,                 -- Siempre redondeado a 2 decimales
    saldo_anterior          NUMERIC(18,2) NOT NULL,
    saldo_resultante        NUMERIC(18,2) NOT NULL,
    tasa_aplicada           NUMERIC(12,8),                          -- Obligatoria en INTERES_TRIMESTRAL / EXCEDENTE_ANUAL (soporta factores de hasta 8 decimales)
    movimiento_origen_id    BIGINT        REFERENCES kardex_movimientos(id),
    observacion             VARCHAR(300),
    created_by              UUID          REFERENCES usuarios(id),  -- NULL si fue generado por el Worker
    created_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW()
);

-- 9. SOLICITUDES DE CAMBIO DE CUOTA (Cartas Incremento/Disminución + aprobación del Admin + vigencia por mes)
CREATE TABLE IF NOT EXISTS solicitudes_cambio_cuota (
    id                      UUID          PRIMARY KEY DEFAULT gen_random_uuid(),
    socio_id                UUID          NOT NULL REFERENCES socios(id),
    tipo_cambio             VARCHAR(20)   NOT NULL CHECK (tipo_cambio IN ('INCREMENTO', 'DISMINUCION')),
    cuota_anterior          NUMERIC(18,2) NOT NULL,
    cuota_solicitada        NUMERIC(18,2) NOT NULL CHECK (cuota_solicitada >= 100.00),
    anio_efectivo           INT           NOT NULL,
    mes_efectivo            INT           NOT NULL CHECK (mes_efectivo BETWEEN 1 AND 12),
    estado                  VARCHAR(20)   NOT NULL DEFAULT 'PENDIENTE'
                            CHECK (estado IN ('PENDIENTE', 'APROBADA', 'RECHAZADA', 'CANCELADA')),
    aplicada                BOOLEAN       NOT NULL DEFAULT FALSE,   -- TRUE cuando el Worker ya actualizó socios.cuota_mensual
    aplicada_at             TIMESTAMPTZ,
    observacion_admin       VARCHAR(300),
    revisado_por            UUID          REFERENCES usuarios(id),
    revisado_at             TIMESTAMPTZ,
    created_at              TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    CHECK (cuota_solicitada <> cuota_anterior)
);

-- 10. EJECUCIONES DEL WORKER (Control estricto de idempotencia)
CREATE TABLE IF NOT EXISTS ejecuciones_worker (
    id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    tipo_proceso            VARCHAR(30)   NOT NULL CHECK (
                                tipo_proceso IN ('APORTE_MENSUAL', 'CAPITALIZACION_TRIMESTRAL', 'CIERRE_ANUAL')
                            ),
    periodo_clave           VARCHAR(20)   NOT NULL,                 -- Ej. '2026-06', '2026-Q1', '2026-2027'
    registros_afectados     INT           NOT NULL DEFAULT 0,
    estado                  VARCHAR(20)   NOT NULL CHECK (estado IN ('COMPLETADO', 'FALLIDO')),
    detalle_error           TEXT,
    ejecutado_at            TIMESTAMPTZ   NOT NULL DEFAULT NOW(),
    UNIQUE (tipo_proceso, periodo_clave)
);

-- 11. CÓDIGOS OTP EN FILA ÚNICA POR (usuario_id, proposito) CON UPSERT (Validez 2 min)
CREATE TABLE IF NOT EXISTS codigos_verificacion_otp (
    id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    usuario_id              UUID         NOT NULL REFERENCES usuarios(id) ON DELETE CASCADE,
    proposito               VARCHAR(30)  NOT NULL CHECK (proposito IN ('VERIFICAR_EMAIL', 'RESET_PASSWORD')),
    email_destino_cifrado   TEXT         NOT NULL,
    codigo_hash             VARCHAR(64)  NOT NULL,                  -- SHA-256 del código de 6 dígitos
    enviado_at              TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    expira_at               TIMESTAMPTZ  NOT NULL,                  -- enviado_at + 2 minutos
    usado                   BOOLEAN      NOT NULL DEFAULT FALSE,
    intentos_fallidos       INT          NOT NULL DEFAULT 0 CHECK (intentos_fallidos >= 0),
    envios_ultima_hora      INT          NOT NULL DEFAULT 1 CHECK (envios_ultima_hora >= 1),
    ventana_hora_inicio     TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    UNIQUE (usuario_id, proposito)
);

-- 12. AUDITORÍA DE RECUPERACIÓN DE CONTRASEÑA (Visible para el Admin)
CREATE TABLE IF NOT EXISTS auditoria_reseteo_password (
    id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    usuario_id              UUID         NOT NULL REFERENCES usuarios(id),
    email_usado_cifrado     TEXT         NOT NULL,
    ip_origen               VARCHAR(45),
    completado              BOOLEAN      NOT NULL DEFAULT FALSE,
    solicitado_at           TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    completado_at           TIMESTAMPTZ
);

-- 13. CATÁLOGO DE FIRMANTES DIRECTIVOS (Reutilizable entre gestiones, firmas PNG transparentes en Base64)
CREATE TABLE IF NOT EXISTS firmantes_catalogo (
    id                      UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    nombre_completo         VARCHAR(150) NOT NULL,
    ci_cifrado              TEXT,                                   -- Opcional, cifrado AES-256-GCM
    cargo_defecto           VARCHAR(100) NOT NULL,                  -- Ej. 'PRESIDENTE', 'SECRETARIO DE FINANZAS'
    institucion             VARCHAR(100) NOT NULL DEFAULT 'FCPyD',
    firma_base64            TEXT         NOT NULL,                  -- PNG transparente dibujado en pantalla
    activo                  BOOLEAN      NOT NULL DEFAULT TRUE,
    created_by              UUID         REFERENCES usuarios(id),
    created_at              TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_at              TIMESTAMPTZ  NOT NULL DEFAULT NOW()
);

-- 14. ASIGNACIÓN DE FIRMANTES POR GESTIÓN (Permite 2, 3, 4 o más firmas según cada gestión y cargo específico)
CREATE TABLE IF NOT EXISTS gestion_firmantes (
    id                      BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    gestion_id              BIGINT       NOT NULL REFERENCES gestiones(id) ON DELETE CASCADE,
    firmante_id             UUID         NOT NULL REFERENCES firmantes_catalogo(id),
    orden                   INT          NOT NULL CHECK (orden >= 1),
    cargo_en_gestion        VARCHAR(100) NOT NULL,                  -- Ej. 'GESTION FINANCIERA' en 24-25, 'SECRETARIO DE FINANZAS' en 25-26
    etiqueta                VARCHAR(80),                            -- Opcional, ej. 'Entrega conforme'
    UNIQUE (gestion_id, orden),
    UNIQUE (gestion_id, firmante_id)
);

-- ============================================================================
-- ÍNDICES PRINCIPALES (consultas rápidas desde EF Core / Dapper sin SPs)
-- ============================================================================
CREATE INDEX IF NOT EXISTS idx_refresh_tokens_usuario     ON refresh_tokens (usuario_id, revocado);
CREATE INDEX IF NOT EXISTS idx_afiliaciones_socio_estado  ON afiliaciones (socio_id, estado);
CREATE INDEX IF NOT EXISTS idx_pausas_afil_activo         ON pausas_aportes (afiliacion_id, activo);
CREATE INDEX IF NOT EXISTS idx_kardex_afil_gestion_fecha  ON kardex_movimientos (afiliacion_id, gestion_id, fecha_movimiento, id);
CREATE INDEX IF NOT EXISTS idx_kardex_afil_periodo_tipo   ON kardex_movimientos (afiliacion_id, anio_periodo, mes_periodo, tipo_movimiento);
CREATE INDEX IF NOT EXISTS idx_kardex_gestion_periodo     ON kardex_movimientos (gestion_id, anio_periodo, mes_periodo);
CREATE INDEX IF NOT EXISTS idx_solicitudes_estado_fecha   ON solicitudes_cambio_cuota (estado, created_at DESC);
CREATE INDEX IF NOT EXISTS idx_solicitudes_socio_estado   ON solicitudes_cambio_cuota (socio_id, estado);
CREATE INDEX IF NOT EXISTS idx_solicitudes_aprobadas_pend ON solicitudes_cambio_cuota (estado, aplicada, anio_efectivo, mes_efectivo);
CREATE INDEX IF NOT EXISTS idx_auditoria_reset_fecha      ON auditoria_reseteo_password (solicitado_at DESC);
CREATE INDEX IF NOT EXISTS idx_gestion_firmantes_gestion  ON gestion_firmantes (gestion_id, orden);
