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
    }
}
