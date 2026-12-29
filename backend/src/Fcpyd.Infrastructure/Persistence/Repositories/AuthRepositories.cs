using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fcpyd.Infrastructure.Persistence.Repositories;

/// <summary>Repositorio EF Core para usuarios.</summary>
public sealed class UserRepository : IUserRepository
{
    private readonly FcpydDbContext _dbContext;

    public UserRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> GetByCiHashAsync(string ciHash, CancellationToken cancellationToken = default) =>
        _dbContext.Users.FirstOrDefaultAsync(u => u.CiHash == ciHash, cancellationToken);

    public Task<bool> ExistsByCiHashAsync(string ciHash, Guid? excludeUserId = null, CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Users.AsNoTracking().Where(u => u.CiHash == ciHash);
        if (excludeUserId.HasValue)
            query = query.Where(u => u.Id != excludeUserId.Value);

        return query.AnyAsync(cancellationToken);
    }

    public Task<bool> ExistsByEmailHashAsync(string emailHash, Guid? excludeUserId = null, CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Users.AsNoTracking().Where(u => u.EmailHash == emailHash);
        if (excludeUserId.HasValue)
            query = query.Where(u => u.Id != excludeUserId.Value);

        return query.AnyAsync(cancellationToken);
    }

    public Task AddAsync(User user, CancellationToken cancellationToken = default) =>
        _dbContext.Users.AddAsync(user, cancellationToken).AsTask();
}

/// <summary>Repositorio EF Core para Refresh Tokens con revocación atómica.</summary>
public sealed class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly FcpydDbContext _dbContext;

    public RefreshTokenRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<RefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        _dbContext.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public Task AddAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default) =>
        _dbContext.RefreshTokens.AddAsync(refreshToken, cancellationToken).AsTask();

    public async Task<bool> TryRevokeAtomicallyAsync(long refreshTokenId, CancellationToken cancellationToken = default)
    {
        var affected = await _dbContext.RefreshTokens
            .Where(t => t.Id == refreshTokenId && !t.Revoked)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Revoked, true), cancellationToken);

        return affected == 1;
    }

    public Task RevokeAllByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _dbContext.RefreshTokens
            .Where(t => t.UserId == userId && !t.Revoked)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Revoked, true), cancellationToken);
}
