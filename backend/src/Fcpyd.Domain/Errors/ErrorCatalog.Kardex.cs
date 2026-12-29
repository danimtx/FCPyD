namespace Fcpyd.Domain.Errors;

public static partial class ErrorCatalog
{
    /// <summary>
    /// Errores base del Módulo 2 y 3: gestiones activas, saldos y movimientos del Kardex inmutable.
    /// </summary>
    public static class Kardex
    {
        /// <summary>No existe una gestión (Junio–Mayo) abierta actualmente para registrar movimientos.</summary>
        public static readonly ErrorDefinition ActiveFiscalYearNotFound =
            new(409, "GESTION_ACTIVA_NO_ENCONTRADA", "No existe una gestión activa configurada para registrar movimientos.");

        /// <summary>El monto del retiro solicitado supera el saldo disponible de la afiliación.</summary>
        public static readonly ErrorDefinition InsufficientBalance =
            new(400, "SALDO_INSUFICIENTE", "El monto solicitado supera el saldo disponible del socio.");

        /// <summary>Ya existe un aporte vigente (no extornado) para la afiliación en el periodo indicado.</summary>
        public static readonly ErrorDefinition DuplicatePeriodContribution =
            new(409, "APORTE_PERIODO_DUPLICADO", "Ya existe un aporte vigente registrado para este socio en el periodo indicado.");

        /// <summary>El monto del retiro parcial es igual o superior al saldo actual; debe usarse retiro definitivo para liquidar el 100%.</summary>
        public static readonly ErrorDefinition PartialWithdrawalExceedsBalance =
            new(400, "RETIRO_PARCIAL_EXCEDE_SALDO", "El retiro parcial debe ser estrictamente menor al saldo actual. Para retirar el total, utiliza el retiro definitivo.");
    }
}
