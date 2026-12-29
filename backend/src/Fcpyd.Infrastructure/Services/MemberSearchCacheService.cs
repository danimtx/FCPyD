using Fcpyd.Application.Common.Text;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Microsoft.Extensions.Caching.Memory;

namespace Fcpyd.Infrastructure.Services;

/// <summary>
/// Caché en memoria exclusivamente de la PII descifrada de los socios (~250 registros).
/// Nunca cachea saldos, estados de afiliación ni pausas (que se leen frescos de BD).
/// </summary>
public sealed class MemberSearchCacheService : IMemberSearchCacheService
{
    private const string CacheKey = "fcpyd:members:decrypted-pii:v1";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);
    private static readonly SemaphoreSlim SyncLock = new(1, 1);

    private readonly IMemoryCache _memoryCache;
    private readonly IMemberRepository _memberRepository;
    private readonly IPiiEncryptionService _piiEncryption;

    public MemberSearchCacheService(
        IMemoryCache memoryCache,
        IMemberRepository memberRepository,
        IPiiEncryptionService piiEncryption)
    {
        _memoryCache = memoryCache;
        _memberRepository = memberRepository;
        _piiEncryption = piiEncryption;
    }

    public async Task<IReadOnlyList<CachedMemberPii>> GetAllDecryptedPiiAsync(CancellationToken cancellationToken = default)
    {
        if (_memoryCache.TryGetValue(CacheKey, out IReadOnlyList<CachedMemberPii>? cached) && cached is not null)
            return cached;

        await SyncLock.WaitAsync(cancellationToken);
        try
        {
            if (_memoryCache.TryGetValue(CacheKey, out cached) && cached is not null)
                return cached;

            var members = await _memberRepository.GetAllAsync(cancellationToken);
            var list = new List<CachedMemberPii>(members.Count);

            foreach (var m in members)
            {
                var ci = _piiEncryption.Decrypt(m.CiEncrypted);
                var complement = _piiEncryption.DecryptNullable(m.ComplementEncrypted);
                var firstName = _piiEncryption.Decrypt(m.FirstNameEncrypted);
                var lastName = _piiEncryption.Decrypt(m.LastNameEncrypted);

                var searchKey = SearchTextNormalizer.Normalize($"{ci} {complement} {ci}-{complement} {firstName} {lastName}");
                list.Add(new CachedMemberPii(m.Id, ci, complement, firstName, lastName, searchKey));
            }

            _memoryCache.Set(CacheKey, (IReadOnlyList<CachedMemberPii>)list, CacheTtl);
            return list;
        }
        finally
        {
            SyncLock.Release();
        }
    }

    public void Invalidate()
    {
        _memoryCache.Remove(CacheKey);
    }
}
