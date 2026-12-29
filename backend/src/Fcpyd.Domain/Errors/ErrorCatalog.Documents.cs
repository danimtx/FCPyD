namespace Fcpyd.Domain.Errors;

public static partial class ErrorCatalog
{
    /// <summary>
    /// Errores del Módulo 4: certificados y documentos oficiales del FCPyD.
    /// </summary>
    public static class Documents
    {
        /// <summary>La afiliación activa no registra movimientos ni participación en la gestión consultada.</summary>
        public static readonly ErrorDefinition CertificateWithoutMovements =
            new(409, "CERTIFICADO_SIN_MOVIMIENTOS", "La afiliación no registra participación en la gestión solicitada.");
    }
}
