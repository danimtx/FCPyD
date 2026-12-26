namespace Fcpyd.Domain.Errors;

/// <summary>
/// Definición inmutable de un error estandarizado del sistema.
/// </summary>
/// <param name="StatusCode">Código HTTP asociado (ej. 400, 401, 403, 404, 409, 423, 429, 500).</param>
/// <param name="Code">Código único de error en UPPER_SNAKE_CASE para el frontend.</param>
/// <param name="DefaultMessage">Mensaje predeterminado en español seguro para mostrar al usuario.</param>
public sealed record ErrorDefinition(int StatusCode, string Code, string DefaultMessage);
