using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fcpyd.Infrastructure.Persistence.Repositories;

/// <summary>Repositorio EF Core de OTP en fila única por (usuario_id, proposito) con UPSERT atómico.</summary>
public sealed class OtpRepository : IOtpRepository
{
    private readonly FcpydDbContext _dbContext;

    public OtpRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<OtpVerificationCode?> GetByUserAndPurposeAsync(
        Guid userId,
        OtpPurpose purpose,
        CancellationToken cancellationToken = default) =>
        _dbContext.OtpVerificationCodes
            .FirstOrDefaultAsync(o => o.UserId == userId && o.Purpose == purpose, cancellationToken);

    public async Task UpsertAsync(OtpVerificationCode otp, CancellationToken cancellationToken = default)
    {
        var purposeStr = otp.Purpose.ToString();
        await _dbContext.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO codigos_verificacion_otp (
                usuario_id, proposito, email_destino_cifrado, codigo_hash,
                enviado_at, expira_at, usado, intentos_fallidos, envios_ultima_hora, ventana_hora_inicio
            )
            VALUES (
                {otp.UserId}, {purposeStr}, {otp.DestinationEmailEncrypted}, {otp.CodeHash},
                {otp.SentAtUtc}, {otp.ExpiresAtUtc}, {otp.Used}, {otp.FailedAttempts}, {otp.SendsLastHour}, {otp.HourWindowStartUtc}
            )
            ON CONFLICT (usuario_id, proposito) DO UPDATE SET
                email_destino_cifrado = EXCLUDED.email_destino_cifrado,
                codigo_hash = EXCLUDED.codigo_hash,
                enviado_at = EXCLUDED.enviado_at,
                expira_at = EXCLUDED.expira_at,
                usado = EXCLUDED.usado,
                intentos_fallidos = EXCLUDED.intentos_fallidos,
                envios_ultima_hora = EXCLUDED.envios_ultima_hora,
                ventana_hora_inicio = EXCLUDED.ventana_hora_inicio;",
            cancellationToken);
    }
}

/// <summary>Repositorio EF Core de auditoría de recuperación de contraseña.</summary>
public sealed class PasswordResetAuditRepository : IPasswordResetAuditRepository
{
    private readonly FcpydDbContext _dbContext;

    public PasswordResetAuditRepository(FcpydDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task AddAsync(PasswordResetAudit audit, CancellationToken cancellationToken = default) =>
        _dbContext.PasswordResetAudits.AddAsync(audit, cancellationToken).AsTask();

    public Task<PasswordResetAudit?> GetLatestPendingByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _dbContext.PasswordResetAudits
            .Where(a => a.UserId == userId && !a.Completed)
            .OrderByDescending(a => a.RequestedAtUtc)
            .ThenByDescending(a => a.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PasswordResetAudit>> GetPagedAsync(
        DateTime? fromUtc,
        DateTime? toUtc,
        bool? completed,
        DateTime? cursorRequestedAtUtc,
        long? cursorId,
        int takePlusOne,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.PasswordResetAudits.AsNoTracking().AsQueryable();

        if (fromUtc.HasValue)
            query = query.Where(a => a.RequestedAtUtc >= fromUtc.Value);

        if (toUtc.HasValue)
            query = query.Where(a => a.RequestedAtUtc <= toUtc.Value);

        if (completed.HasValue)
            query = query.Where(a => a.Completed == completed.Value);

        if (cursorRequestedAtUtc.HasValue && cursorId.HasValue)
        {
            var cDate = cursorRequestedAtUtc.Value;
            var cId = cursorId.Value;
            query = query.Where(a =>
                a.RequestedAtUtc < cDate ||
                (a.RequestedAtUtc == cDate && a.Id < cId));
        }

        return await query
            .OrderByDescending(a => a.RequestedAtUtc)
            .ThenByDescending(a => a.Id)
            .Take(takePlusOne)
            .ToListAsync(cancellationToken);
    }
}
