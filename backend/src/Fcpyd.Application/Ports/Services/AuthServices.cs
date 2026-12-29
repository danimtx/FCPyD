using Fcpyd.Domain.Entities;

namespace Fcpyd.Application.Ports.Services;

/// <summary>Hash irreversible de contraseñas con BCrypt (Work Factor 12).</summary>
public interface IPasswordHasher
{
    string Hash(string plainPassword);
    bool Verify(string plainPassword, string passwordHash);
}

/// <summary>Cifrado reversible AEAD (AES-256-GCM) para PII en reposo.</summary>
public interface IPiiEncryptionService
{
    string Encrypt(string plainText);
    string Decrypt(string cipherTextBase64);
    string? EncryptNullable(string? plainText);
    string? DecryptNullable(string? cipherTextBase64);
}

/// <summary>Índice ciego determinístico HMAC-SHA256 para búsquedas O(1) y restricciones UNIQUE.</summary>
public interface IBlindIndexService
{
    string ComputeHash(string normalizedValue);
}

/// <summary>Hash SHA-256 con comparación en tiempo constante para Refresh Tokens y OTPs.</summary>
public interface ITokenHashService
{
    string ComputeSha256Hex(string rawValue);
    bool FixedTimeEqualsHex(string hashA, string hashB);
}

/// <summary>Generador de Access Tokens JWT (15 min) y Refresh Tokens opacos (64 bytes).</summary>
public interface IJwtTokenGenerator
{
    (string AccessToken, int ExpiresInSeconds) GenerateAccessToken(User user);
    (string RawRefreshToken, DateTime ExpiresAtUtc) GenerateRefreshToken(DateTime nowUtc);
}
