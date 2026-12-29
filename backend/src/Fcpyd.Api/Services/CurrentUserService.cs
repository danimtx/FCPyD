using System.Security.Claims;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;

namespace Fcpyd.Api.Services;

/// <summary>
/// Adaptador HTTP que extrae identidad, rol, flags del JWT e IP de origen del HttpContext actual.
/// </summary>
public sealed class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    private ClaimsPrincipal? Principal => _httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId
    {
        get
        {
            var raw = Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? Principal?.FindFirstValue("sub");

            if (string.IsNullOrWhiteSpace(raw) || !Guid.TryParse(raw, out var id))
            {
                throw new DomainException(ErrorCatalog.Common.Unauthorized);
            }

            return id;
        }
    }

    public UserRole Role
    {
        get
        {
            var raw = Principal?.FindFirstValue(ClaimTypes.Role)
                      ?? Principal?.FindFirstValue("role");

            if (string.IsNullOrWhiteSpace(raw) || !Enum.TryParse<UserRole>(raw, ignoreCase: true, out var role))
            {
                throw new DomainException(ErrorCatalog.Common.Unauthorized);
            }

            return role;
        }
    }

    public bool MustChangePassword =>
        string.Equals(Principal?.FindFirstValue("mustChangePassword"), "true", StringComparison.OrdinalIgnoreCase);

    public bool HasVerifiedEmail =>
        string.Equals(Principal?.FindFirstValue("hasVerifiedEmail"), "true", StringComparison.OrdinalIgnoreCase);

    public string? ClientIpAddress =>
        _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
