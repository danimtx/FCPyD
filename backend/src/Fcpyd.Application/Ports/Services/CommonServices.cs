using Fcpyd.Domain.Enums;

namespace Fcpyd.Application.Ports.Services;

/// <summary>
/// Proveedor de fecha/hora centralizado (UTC para auditoría y America/La_Paz UTC-4 para reglas de negocio).
/// </summary>
public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
    DateTime LaPazNow { get; }
    DateOnly LaPazToday { get; }
}

/// <summary>
/// Servicio que expone la identidad del usuario autenticado desde los claims del JWT.
/// </summary>
public interface ICurrentUserService
{
    Guid UserId { get; }
    UserRole Role { get; }
    bool IsAuthenticated { get; }
    bool MustChangePassword { get; }
    bool HasVerifiedEmail { get; }
    string? ClientIpAddress { get; }
}
