-- ============================================================================
-- FCPyD — Semilla Inicial (Idempotente)
-- Nota: El usuario ADMINISTRADOR inicial se creará desde un seeder del backend
-- para que su C.I., correo y contraseña queden cifrados con las claves reales
-- de appsettings.Development.json / variables de entorno.
-- ============================================================================

INSERT INTO gestiones (
    codigo,
    fecha_inicio,
    fecha_fin,
    tasa_interes_anual,
    factor_excedente,
    dia_aporte_mensual,
    dia_interes_corte,
    cerrada
)
VALUES (
    '2026-2027',
    '2026-06-01',
    '2027-05-31',
    4.0000,
    1.1000,
    25,
    28,
    FALSE
)
ON CONFLICT (codigo) DO NOTHING;
