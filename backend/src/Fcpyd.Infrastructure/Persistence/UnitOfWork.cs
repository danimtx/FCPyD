using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fcpyd.Infrastructure.Persistence;

/// <summary>
/// Implementación de IUnitOfWork sobre EF Core con transacciones ACID y traducción
/// de violaciones de unicidad PostgreSQL (SQLSTATE 23505) a DomainException estandarizadas.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly FcpydDbContext _dbContext;

    public UnitOfWork(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw MapUniqueViolation(pg);
        }
    }

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        if (_dbContext.Database.CurrentTransaction is not null)
        {
            await action(cancellationToken);
            return;
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await action(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw MapUniqueViolation(pg);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default)
    {
        if (_dbContext.Database.CurrentTransaction is not null)
        {
            return await action(cancellationToken);
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await action(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw MapUniqueViolation(pg);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static DomainException MapUniqueViolation(PostgresException pg)
    {
        var constraint = pg.ConstraintName ?? string.Empty;
        if (constraint.Contains("ci_hash", StringComparison.OrdinalIgnoreCase))
        {
            return new DomainException(ErrorCatalog.Members.DuplicateCi);
        }

        if (constraint.Contains("email_hash", StringComparison.OrdinalIgnoreCase))
        {
            return new DomainException(ErrorCatalog.Auth.EmailInUse);
        }

        return new DomainException(ErrorCatalog.Common.InternalError);
    }
}
