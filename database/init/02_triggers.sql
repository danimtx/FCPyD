-- ============================================================================
-- FCPyD — Triggers de Integridad (Inmutabilidad del Kardex + updated_at)
-- ============================================================================

-- 1. Impide UPDATE o DELETE físico sobre kardex_movimientos incluso ante errores de código
CREATE OR REPLACE FUNCTION impedir_modificacion_kardex()
RETURNS TRIGGER AS $$
BEGIN
    RAISE EXCEPTION 'El Kardex es inmutable: no se permite % sobre kardex_movimientos. Registre un asiento de extorno o ajuste.', TG_OP;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_kardex_inmutable ON kardex_movimientos;
CREATE TRIGGER trg_kardex_inmutable
BEFORE UPDATE OR DELETE ON kardex_movimientos
FOR EACH ROW
EXECUTE FUNCTION impedir_modificacion_kardex();

-- 2. Actualización automática de updated_at en usuarios y socios
CREATE OR REPLACE FUNCTION actualizar_updated_at()
RETURNS TRIGGER AS $$
BEGIN
    NEW.updated_at = NOW();
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_usuarios_updated_at ON usuarios;
CREATE TRIGGER trg_usuarios_updated_at
BEFORE UPDATE ON usuarios
FOR EACH ROW
EXECUTE FUNCTION actualizar_updated_at();

DROP TRIGGER IF EXISTS trg_socios_updated_at ON socios;
CREATE TRIGGER trg_socios_updated_at
BEFORE UPDATE ON socios
FOR EACH ROW
EXECUTE FUNCTION actualizar_updated_at();
