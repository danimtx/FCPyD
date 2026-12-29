namespace Fcpyd.Domain.Enums;

/// <summary>
/// Roles de acceso permitidos en el sistema FCPyD.
/// </summary>
public enum UserRole
{
    ADMINISTRADOR,
    OPERADOR,
    SOCIO
}

/// <summary>
/// Estados del ciclo de vida de una afiliación de socio.
/// </summary>
public enum AffiliationStatus
{
    ACTIVA,
    RETIRADA_RECUPERABLE,
    CERRADA_DEFINITIVAMENTE
}

/// <summary>
/// Tipos de movimiento permitidos en el Kardex contable inmutable.
/// </summary>
public enum KardexMovementType
{
    APORTE_INICIAL,
    APORTE_MENSUAL,
    APORTE_RECUPERACION,
    INTERES_TRIMESTRAL,
    EXCEDENTE_ANUAL,
    DESCUENTO_ANUAL,
    RETIRO_PARCIAL,
    RETIRO_DEFINITIVO,
    EXTORNO_APORTE,
    EXTORNO_INTERES,
    AJUSTE_MANUAL
}

/// <summary>
/// Modalidad de pausa de aportes mensuales automáticos para el Worker.
/// </summary>
public enum ContributionPauseType
{
    FROM_DATE_INDEFINITE,
    SPECIFIC_PERIODS
}

/// <summary>
/// Propósito del código OTP almacenado en fila única por usuario.
/// </summary>
public enum OtpPurpose
{
    VERIFICAR_EMAIL,
    RESET_PASSWORD
}

/// <summary>
/// Tipo de cambio de cuota inferido automáticamente según cuota anterior vs solicitada.
/// </summary>
public enum FeeChangeType
{
    INCREMENTO,
    DISMINUCION
}

/// <summary>
/// Estados del flujo de aprobación de una solicitud de cambio de cuota.
/// </summary>
public enum FeeChangeRequestStatus
{
    PENDIENTE,
    APROBADA,
    RECHAZADA,
    CANCELADA
}

/// <summary>
/// Modalidades de reingreso de un socio retirado.
/// </summary>
public enum RejoinMode
{
    RECOVERY,
    NEW_AFFILIATION
}
