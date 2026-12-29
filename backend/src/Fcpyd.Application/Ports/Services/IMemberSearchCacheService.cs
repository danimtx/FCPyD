namespace Fcpyd.Application.Ports.Services;

/// <summary>
/// Entrada cacheada en memoria con únicamente la PII descifrada del socio (nunca saldos ni estados).
/// </summary>
public sealed record CachedMemberPii(
    Guid MemberId,
    string Ci,
    string? Complement,
    string FirstName,
    string LastName,
    string NormalizedSearchKey);

/// <summary>
/// Servicio de caché en memoria para el buscador instantáneo de socios (~250 registros).
/// Cachea únicamente PII descifrada; los saldos, estados y pausas siempre se leen frescos de BD.
/// </summary>
public interface IMemberSearchCacheService
{
    Task<IReadOnlyList<CachedMemberPii>> GetAllDecryptedPiiAsync(CancellationToken cancellationToken = default);
    void Invalidate();
}
