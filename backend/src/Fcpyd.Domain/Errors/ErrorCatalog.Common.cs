namespace Fcpyd.Domain.Errors;

/// <summary>
/// Catálogo centralizado de errores del sistema.
/// Si necesitas un nuevo error, agrégalo en la clase parcial del módulo correspondiente
/// y documéntalo siempre con un comentario XML en español.
/// </summary>
public static partial class ErrorCatalog
{
    /// <summary>
    /// Errores transversales aplicables a cualquier módulo de la API.
    /// </summary>
    public static class Common
    {
        /// <summary>Uno o más campos de entrada fallaron la validación de formato o reglas básicas.</summary>
        public static readonly ErrorDefinition ValidationFailed =
            new(400, "VALIDACION_FALLIDA", "Uno o más campos enviados no son válidos.");

        /// <summary>El cliente no envió un token JWT válido o el token ya expiró.</summary>
        public static readonly ErrorDefinition Unauthorized =
            new(401, "NO_AUTENTICADO", "Debes iniciar sesión para acceder a este recurso.");

        /// <summary>El usuario autenticado no posee el rol requerido para ejecutar la acción.</summary>
        public static readonly ErrorDefinition Forbidden =
            new(403, "SIN_PERMISOS", "No tienes permisos para realizar esta acción.");

        /// <summary>Se superó el límite de peticiones permitidas por IP (Rate Limiting).</summary>
        public static readonly ErrorDefinition TooManyRequests =
            new(429, "DEMASIADAS_PETICIONES", "Demasiadas peticiones. Intenta nuevamente en unos minutos.");

        /// <summary>Error inesperado no controlado en el servidor (nunca expone detalles internos).</summary>
        public static readonly ErrorDefinition InternalError =
            new(500, "ERROR_INTERNO", "Ocurrió un error interno inesperado. Intenta nuevamente más tarde.");
    }
}
