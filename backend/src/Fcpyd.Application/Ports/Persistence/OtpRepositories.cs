using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;

namespace Fcpyd.Application.Ports.Persistence;

/// <summary>Repositorio de códigos OTP en fila única por (usuario_id, proposito).</summary>
public interface IOtpRepository
{
    Task<OtpVerificationCode?> GetByUserAndPurposeAsync(
        Guid userId,
        OtpPurpose purpose,
        CancellationToken cancellationToken = default);

    /// <summary>Ejecuta UPSERT atómico sobre (usuario_id, proposito).</summary>
    Task UpsertAsync(OtpVerificationCode otp, CancellationToken cancellationToken = default);
}

/// <summary>Repositorio de auditoría de recuperación de contraseña.</summary>
public interface IPasswordResetAuditRepository
{
    Task AddAsync(PasswordResetAudit audit, CancellationToken cancellationToken = default);
    Task<PasswordResetAudit?> GetLatestPendingByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PasswordResetAudit>> GetPagedAsync(
        DateTime? fromUtc,
        DateTime? toUtc,
        bool? completed,
        DateTime? cursorRequestedAtUtc,
        long? cursorId,
        int takePlusOne,
        CancellationToken cancellationToken = default);
}
