namespace Fcpyd.Domain.Errors;

public static partial class ErrorCatalog
{
    /// <summary>
    /// Errores del Módulo 4: solicitudes de cambio de cuota mensual (incremento o disminución).
    /// </summary>
    public static class FeeChangeRequests
    {
        /// <summary>No se encontró la solicitud de cambio de cuota especificada.</summary>
        public static readonly ErrorDefinition NotFound =
            new(404, "SOLICITUD_CUOTA_NO_ENCONTRADA", "No se encontró la solicitud de cambio de cuota solicitada.");

        /// <summary>El socio ya cuenta con una solicitud de cambio de cuota en estado pendiente.</summary>
        public static readonly ErrorDefinition PendingRequestExists =
            new(409, "SOLICITUD_CUOTA_PENDIENTE_EXISTENTE", "Ya tienes una solicitud de cambio de cuota pendiente. Cancélala antes de crear una nueva.");

        /// <summary>La cuota mensual solicitada es igual a la cuota mensual actual del socio.</summary>
        public static readonly ErrorDefinition RequestedFeeEqualsCurrent =
            new(400, "CUOTA_SOLICITADA_IGUAL_ACTUAL", "La cuota solicitada debe ser diferente a tu cuota mensual actual.");

        /// <summary>La solicitud ya fue aprobada, rechazada o cancelada y no puede modificarse.</summary>
        public static readonly ErrorDefinition AlreadyProcessed =
            new(409, "SOLICITUD_CUOTA_YA_PROCESADA", "La solicitud ya fue procesada anteriormente y no puede modificarse.");

        /// <summary>El socio aún no tiene teléfono registrado y es obligatorio enviarlo para crear la solicitud.</summary>
        public static readonly ErrorDefinition PhoneRequired =
            new(400, "TELEFONO_REQUERIDO", "Debes registrar tu número de teléfono o celular para emitir la solicitud.");
    }
}
