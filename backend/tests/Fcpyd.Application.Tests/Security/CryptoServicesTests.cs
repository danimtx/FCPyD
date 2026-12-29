using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Infrastructure.Options;
using Fcpyd.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace Fcpyd.Application.Tests.Security;

/// <summary>
/// Pruebas unitarias de servicios criptográficos: BCrypt, AES-256-GCM, HMAC-SHA256, SHA-256 y JWT.
/// </summary>
public sealed class CryptoServicesTests
{
    private static readonly string TestEncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private static readonly string TestBlindIndexKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void BcryptPasswordHasher_ShouldHashWithWorkFactor12AndVerify()
    {
        var hasher = new BcryptPasswordHasher();
        var hash = hasher.Hash("MiClaveSegura2026!");

        Assert.Contains("$12$", hash);
        Assert.True(hasher.Verify("MiClaveSegura2026!", hash));
        Assert.False(hasher.Verify("ClaveIncorrecta", hash));
    }

    [Fact]
    public void AesGcmPiiEncryptionService_ShouldEncryptDecryptWithUniqueNoncesAndDetectTampering()
    {
        var opts = Microsoft.Extensions.Options.Options.Create(new SecurityOptions
        {
            EncryptionMasterKey = TestEncryptionKey,
            BlindIndexKey = TestBlindIndexKey
        });
        var service = new AesGcmPiiEncryptionService(opts);

        var cipher1 = service.Encrypt("1892666");
        var cipher2 = service.Encrypt("1892666");

        Assert.NotEqual(cipher1, cipher2);
        Assert.Equal("1892666", service.Decrypt(cipher1));
        Assert.Equal("1892666", service.Decrypt(cipher2));

        // Alterar un byte del ciphertext debe fallar la autenticación GCM
        var raw = Convert.FromBase64String(cipher1);
        raw[^1] ^= 0xFF;
        Assert.ThrowsAny<CryptographicException>(() => service.Decrypt(Convert.ToBase64String(raw)));
    }

    [Fact]
    public void HmacBlindIndexService_ShouldBeDeterministicAndDistinguishCiWithComplement()
    {
        var opts = Microsoft.Extensions.Options.Options.Create(new SecurityOptions
        {
            EncryptionMasterKey = TestEncryptionKey,
            BlindIndexKey = TestBlindIndexKey
        });
        var service = new HmacBlindIndexService(opts);

        var hashPlain = service.ComputeHash("1892666|");
        var hashWithComp = service.ComputeHash("1892666|1D");

        Assert.Equal(64, hashPlain.Length);
        Assert.Equal(hashPlain, service.ComputeHash("1892666|"));
        Assert.NotEqual(hashPlain, hashWithComp);
    }

    [Fact]
    public void Sha256TokenHashService_ShouldCompareInFixedTime()
    {
        var service = new Sha256TokenHashService();
        var hash1 = service.ComputeSha256Hex("token-opaco-1");
        var hash2 = service.ComputeSha256Hex("token-opaco-1");
        var hash3 = service.ComputeSha256Hex("token-opaco-2");

        Assert.Equal(64, hash1.Length);
        Assert.True(service.FixedTimeEqualsHex(hash1, hash2));
        Assert.False(service.FixedTimeEqualsHex(hash1, hash3));
    }

    [Fact]
    public void JwtTokenGenerator_ShouldEmitSubAsGuidAndExpectedClaims()
    {
        var opts = Microsoft.Extensions.Options.Options.Create(new JwtOptions
        {
            Secret = "ClaveDePruebasUnitariasMuySeguraDeAlMenos32Bytes!",
            Issuer = "Fcpyd.Api",
            Audience = "Fcpyd.Web",
            AccessTokenMinutes = 15,
            RefreshTokenDays = 7
        });
        var generator = new JwtTokenGenerator(opts);
        var user = User.Create("enc", null, "hash", null, null, false, "pw", true, UserRole.SOCIO, DateTime.UtcNow);

        var (accessToken, expiresIn) = generator.GenerateAccessToken(user);
        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);

        Assert.Equal(900, expiresIn);
        Assert.Equal(user.Id.ToString(), parsed.Subject);
        Assert.Equal("SOCIO", parsed.Claims.First(c => c.Type == "role").Value);
        Assert.Equal("true", parsed.Claims.First(c => c.Type == "mustChangePassword").Value);
        Assert.Equal("false", parsed.Claims.First(c => c.Type == "hasVerifiedEmail").Value);
    }
}
