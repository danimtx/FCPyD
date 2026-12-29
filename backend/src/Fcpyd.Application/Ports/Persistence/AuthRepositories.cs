using Fcpyd.Domain.Entities;

namespace Fcpyd.Application.Ports.Persistence;

/// <summary>Repositorio de persistencia para la entidad User.</summary>
public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<User?> GetByCiHashAsync(string ciHash, CancellationToken cancellationToken = default);
    Task<bool> ExistsByCiHashAsync(string ciHash, Guid? excludeUserId = null, CancellationToken cancellationToken = default);
    Task<bool> ExistsByEmailHashAsync(string emailHash, Guid? excludeUserId = null, CancellationToken cancellationToken = default);
    Task AddAsync(User user, CancellationToken cancellationToken = default);
}

/// <summary>Repositorio de persistencia para Refresh Tokens rotativos.</summary>
public interface IRefreshTokenRepository
{
    Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);
    Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default);
    /// <summary>Revoca atómicamente el token solo si aún no está revocado (evita doble rotación concurrente).</summary>
    Task<bool> TryRevokeAtomicallyAsync(long refreshTokenId, CancellationToken cancellationToken = default);
    /// <summary>Revoca todos los refresh tokens activos de un usuario (reset password / retiro definitivo).</summary>
    Task RevokeAllByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
}
