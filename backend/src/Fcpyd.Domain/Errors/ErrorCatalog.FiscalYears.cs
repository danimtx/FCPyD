namespace Fcpyd.Domain.Errors;

public static partial class ErrorCatalog
{
    /// <summary>
    /// Errores del Módulo 3: gestiones anuales (Junio–Mayo).
    /// </summary>
    public static class FiscalYears
    {
        /// <summary>No se encontró la gestión anual solicitada.</summary>
        public static readonly ErrorDefinition NotFound =
            new(404, "GESTION_NO_ENCONTRADA", "No se encontró la gestión anual solicitada.");

        /// <summary>No se permiten operaciones ni cambios sobre una gestión anual ya cerrada.</summary>
        public static readonly ErrorDefinition Closed =
            new(409, "GESTION_CERRADA", "La gestión anual indicada ya se encuentra cerrada.");
    }
}
