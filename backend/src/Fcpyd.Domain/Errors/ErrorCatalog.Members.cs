namespace Fcpyd.Domain.Errors;

public static partial class ErrorCatalog
{
    /// <summary>
    /// Errores del Módulo 1: padrón de socios, afiliaciones, reingresos y pausas de aportes.
    /// </summary>
    public static class Members
    {
        /// <summary>No se encontró ningún socio con el identificador solicitado.</summary>
        public static readonly ErrorDefinition NotFound =
            new(404, "SOCIO_NO_ENCONTRADO", "No se encontró el socio solicitado.");

        /// <summary>Ya existe un socio registrado con la misma combinación de C.I. y complemento.</summary>
        public static readonly ErrorDefinition DuplicateCi =
            new(409, "SOCIO_CI_DUPLICADO", "Ya existe un socio registrado con el C.I. y complemento proporcionados.");

        /// <summary>Se intentó registrar un reingreso para un socio que ya posee una afiliación activa.</summary>
        public static readonly ErrorDefinition AlreadyActive =
            new(409, "SOCIO_YA_ACTIVO", "El socio ya cuenta con una afiliación activa.");

        /// <summary>El socio no tiene una afiliación activa para ejecutar la operación solicitada.</summary>
        public static readonly ErrorDefinition NoActiveAffiliation =
            new(409, "SOCIO_SIN_AFILIACION_ACTIVA", "El socio no tiene una afiliación activa.");

        /// <summary>Se solicitó reingreso por recuperación pero la afiliación previa fue cerrada definitivamente.</summary>
        public static readonly ErrorDefinition AffiliationNotRecoverable =
            new(409, "AFILIACION_NO_RECUPERABLE", "La afiliación anterior fue cerrada definitivamente y ya no puede recuperarse.");

        /// <summary>En reingreso por recuperación, el depósito inicial es menor al 50% del monto retirado.</summary>
        public static readonly ErrorDefinition InsufficientRejoinAmount =
            new(400, "REINGRESO_MONTO_INSUFICIENTE", "El depósito inicial debe ser al menos el 50% del monto retirado en el retiro definitivo.");

        /// <summary>No se encontró la pausa de aportes automáticos solicitada para ese socio.</summary>
        public static readonly ErrorDefinition ContributionPauseNotFound =
            new(404, "PAUSA_NO_ENCONTRADA", "No se encontró la pausa de aportes solicitada.");
    }
}
