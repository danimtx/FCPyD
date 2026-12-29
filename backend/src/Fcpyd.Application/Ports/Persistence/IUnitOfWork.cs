namespace Fcpyd.Application.Ports.Persistence;

/// <summary>
/// Puerto de Unidad de Trabajo para ejecutar operaciones compuestas dentro de transacciones ACID.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Guarda los cambios pendientes en el contexto actual.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Ejecuta una acción asíncrona dentro de una transacción ACID con rollback automático ante errores.</summary>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);

    /// <summary>Ejecuta una función con resultado dentro de una transacción ACID con rollback automático ante errores.</summary>
    Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default);
}
