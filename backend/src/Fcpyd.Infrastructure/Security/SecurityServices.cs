using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Entities;
using Fcpyd.Infrastructure.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Fcpyd.Infrastructure.Security;

/// <summary>Hasher de contraseñas con BCrypt (Work Factor 12).</summary>
public sealed class BcryptPasswordHasher : IPasswordHasher
{
    private const int WorkFactor = 12;

    public string Hash(string plainPassword) =>
        BCrypt.Net.BCrypt.HashPassword(plainPassword, workFactor: WorkFactor);

    public bool Verify(string plainPassword, string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(plainPassword) || string.IsNullOrWhiteSpace(passwordHash))
            return false;

        return BCrypt.Net.BCrypt.Verify(plainPassword, passwordHash);
    }
}

/// <summary>
/// Cifrado autenticado AES-256-GCM para PII en reposo.
/// Formato Base64: [nonce (12B) || tag (16B) || ciphertext].
/// </summary>
public sealed class AesGcmPiiEncryptionService : IPiiEncryptionService
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _masterKey;

    public AesGcmPiiEncryptionService(IOptions<SecurityOptions> options)
    {
        var keyBase64 = options.Value.EncryptionMasterKey;
        if (string.IsNullOrWhiteSpace(keyBase64))
        {
            throw new InvalidOperationException("Security:EncryptionMasterKey no está configurada.");
        }

        _masterKey = Convert.FromBase64String(keyBase64);
        if (_masterKey.Length != 32)
        {
            throw new InvalidOperationException("Security:EncryptionMasterKey debe tener exactamente 32 bytes (256 bits) en Base64.");
        }
    }

    public string Encrypt(string plainText)
    {
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var tag = new byte[TagSize];
        var cipherBytes = new byte[plainBytes.Length];

        using var aes = new AesGcm(_masterKey, TagSize);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var combined = new byte[NonceSize + TagSize + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, combined, NonceSize, TagSize);
        Buffer.BlockCopy(cipherBytes, 0, combined, NonceSize + TagSize, cipherBytes.Length);

        return Convert.ToBase64String(combined);
    }

    public string Decrypt(string cipherTextBase64)
    {
        var combined = Convert.FromBase64String(cipherTextBase64);
        if (combined.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Datos cifrados inválidos o truncados.");
        }

        var nonce = combined.AsSpan(0, NonceSize);
        var tag = combined.AsSpan(NonceSize, TagSize);
        var cipherBytes = combined.AsSpan(NonceSize + TagSize);
        var plainBytes = new byte[cipherBytes.Length];

        using var aes = new AesGcm(_masterKey, TagSize);
        aes.Decrypt(nonce, cipherBytes, tag, plainBytes);

        return Encoding.UTF8.GetString(plainBytes);
    }

    public string? EncryptNullable(string? plainText) =>
        string.IsNullOrWhiteSpace(plainText) ? null : Encrypt(plainText);

    public string? DecryptNullable(string? cipherTextBase64) =>
        string.IsNullOrWhiteSpace(cipherTextBase64) ? null : Decrypt(cipherTextBase64);
}

/// <summary>Índice ciego determinístico HMAC-SHA256 en hexadecimal minúscula (64 caracteres).</summary>
public sealed class HmacBlindIndexService : IBlindIndexService
{
    private readonly byte[] _blindIndexKey;

    public HmacBlindIndexService(IOptions<SecurityOptions> options)
    {
        var keyBase64 = options.Value.BlindIndexKey;
        if (string.IsNullOrWhiteSpace(keyBase64))
        {
            throw new InvalidOperationException("Security:BlindIndexKey no está configurada.");
        }

        _blindIndexKey = Convert.FromBase64String(keyBase64);
        if (_blindIndexKey.Length != 32)
        {
            throw new InvalidOperationException("Security:BlindIndexKey debe tener exactamente 32 bytes (256 bits) en Base64.");
        }
    }

    public string ComputeHash(string normalizedValue)
    {
        var inputBytes = Encoding.UTF8.GetBytes(normalizedValue);
        var hashBytes = HMACSHA256.HashData(_blindIndexKey, inputBytes);
        return Convert.ToHexStringLower(hashBytes);
    }
}

/// <summary>Hash SHA-256 con comparación en tiempo constante para Refresh Tokens y OTPs.</summary>
public sealed class Sha256TokenHashService : ITokenHashService
{
    public string ComputeSha256Hex(string rawValue)
    {
        var bytes = Encoding.UTF8.GetBytes(rawValue);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    public bool FixedTimeEqualsHex(string hashA, string hashB)
    {
        if (string.IsNullOrEmpty(hashA) || string.IsNullOrEmpty(hashB))
            return false;

        var bytesA = Encoding.UTF8.GetBytes(hashA);
        var bytesB = Encoding.UTF8.GetBytes(hashB);
        return CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
    }
}

/// <summary>Generador de JWT (HS256, 15 min) con claim sub = Guid y Refresh Tokens opacos de 64 bytes.</summary>
public sealed class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly JwtOptions _options;

    public JwtTokenGenerator(IOptions<JwtOptions> options)
    {
        _options = options.Value;
    }

    public (string AccessToken, int ExpiresInSeconds) GenerateAccessToken(User user)
    {
        if (string.IsNullOrWhiteSpace(_options.Secret) || Encoding.UTF8.GetByteCount(_options.Secret) < 32)
        {
            throw new InvalidOperationException("Jwt:Secret debe tener al menos 32 bytes.");
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim("role", user.Role.ToString()),
            new Claim("mustChangePassword", user.MustChangePassword ? "true" : "false"),
            new Claim("hasVerifiedEmail", user.EmailVerified ? "true" : "false"),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var expiresAt = DateTime.UtcNow.AddMinutes(_options.AccessTokenMinutes);
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expiresAt,
            signingCredentials: credentials);

        var serialized = new JwtSecurityTokenHandler().WriteToken(token);
        return (serialized, _options.AccessTokenMinutes * 60);
    }

    public (string RawRefreshToken, DateTime ExpiresAtUtc) GenerateRefreshToken(DateTime nowUtc)
    {
        var rawBytes = RandomNumberGenerator.GetBytes(64);
        var rawToken = Convert.ToBase64String(rawBytes);
        return (rawToken, nowUtc.AddDays(_options.RefreshTokenDays));
    }
}
