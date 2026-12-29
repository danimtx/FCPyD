using System.Text.Json;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fcpyd.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("usuarios");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.CiEncrypted).HasColumnName("ci_cifrado").IsRequired();
        builder.Property(x => x.ComplementEncrypted).HasColumnName("complemento_cifrado");
        builder.Property(x => x.CiHash).HasColumnName("ci_hash").HasMaxLength(64).IsRequired();
        builder.Property(x => x.EmailEncrypted).HasColumnName("email_cifrado");
        builder.Property(x => x.EmailHash).HasColumnName("email_hash").HasMaxLength(64);
        builder.Property(x => x.EmailVerified).HasColumnName("email_verificado").IsRequired();
        builder.Property(x => x.PasswordHash).HasColumnName("password_hash").IsRequired();
        builder.Property(x => x.MustChangePassword).HasColumnName("debe_cambiar_clave").IsRequired();
        builder.Property(x => x.Role).HasColumnName("rol").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("activo").IsRequired();
        builder.Property(x => x.FailedLoginAttempts).HasColumnName("intentos_fallidos").IsRequired();
        builder.Property(x => x.LockedUntilUtc).HasColumnName("bloqueado_hasta");
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(x => x.CiHash).IsUnique();
        builder.HasIndex(x => x.EmailHash).IsUnique();
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(x => x.UserId).HasColumnName("usuario_id").IsRequired();
        builder.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
        builder.Property(x => x.ExpiresAtUtc).HasColumnName("expira_at").IsRequired();
        builder.Property(x => x.Revoked).HasColumnName("revocado").IsRequired();
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at").IsRequired();

        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => new { x.UserId, x.Revoked });
    }
}

internal sealed class OtpVerificationCodeConfiguration : IEntityTypeConfiguration<OtpVerificationCode>
{
    public void Configure(EntityTypeBuilder<OtpVerificationCode> builder)
    {
        builder.ToTable("codigos_verificacion_otp");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(x => x.UserId).HasColumnName("usuario_id").IsRequired();
        builder.Property(x => x.Purpose).HasColumnName("proposito").HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.DestinationEmailEncrypted).HasColumnName("email_destino_cifrado").IsRequired();
        builder.Property(x => x.CodeHash).HasColumnName("codigo_hash").HasMaxLength(64).IsRequired();
        builder.Property(x => x.SentAtUtc).HasColumnName("enviado_at").IsRequired();
        builder.Property(x => x.ExpiresAtUtc).HasColumnName("expira_at").IsRequired();
        builder.Property(x => x.Used).HasColumnName("usado").IsRequired();
        builder.Property(x => x.FailedAttempts).HasColumnName("intentos_fallidos").IsRequired();
        builder.Property(x => x.SendsLastHour).HasColumnName("envios_ultima_hora").IsRequired();
        builder.Property(x => x.HourWindowStartUtc).HasColumnName("ventana_hora_inicio").IsRequired();

        builder.HasIndex(x => new { x.UserId, x.Purpose }).IsUnique();
    }
}

internal sealed class PasswordResetAuditConfiguration : IEntityTypeConfiguration<PasswordResetAudit>
{
    public void Configure(EntityTypeBuilder<PasswordResetAudit> builder)
    {
        builder.ToTable("auditoria_reseteo_password");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(x => x.UserId).HasColumnName("usuario_id").IsRequired();
        builder.Property(x => x.EmailUsedEncrypted).HasColumnName("email_usado_cifrado").IsRequired();
        builder.Property(x => x.OriginIp).HasColumnName("ip_origen").HasMaxLength(45);
        builder.Property(x => x.Completed).HasColumnName("completado").IsRequired();
        builder.Property(x => x.RequestedAtUtc).HasColumnName("solicitado_at").IsRequired();
        builder.Property(x => x.CompletedAtUtc).HasColumnName("completado_at");
    }
}

internal sealed class MemberConfiguration : IEntityTypeConfiguration<Member>
{
    public void Configure(EntityTypeBuilder<Member> builder)
    {
        builder.ToTable("socios");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.UserId).HasColumnName("usuario_id").IsRequired();
        builder.Property(x => x.CiEncrypted).HasColumnName("ci_cifrado").IsRequired();
        builder.Property(x => x.ComplementEncrypted).HasColumnName("complemento_cifrado");
        builder.Property(x => x.CiHash).HasColumnName("ci_hash").HasMaxLength(64).IsRequired();
        builder.Property(x => x.FirstNameEncrypted).HasColumnName("nombres_cifrado").IsRequired();
        builder.Property(x => x.LastNameEncrypted).HasColumnName("apellidos_cifrado").IsRequired();
        builder.Property(x => x.PhoneEncrypted).HasColumnName("telefono_cifrado");
        builder.Property(x => x.MonthlyFee).HasColumnName("cuota_mensual").HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(x => x.UserId).IsUnique();
        builder.HasIndex(x => x.CiHash).IsUnique();
    }
}

internal sealed class AffiliationConfiguration : IEntityTypeConfiguration<Affiliation>
{
    public void Configure(EntityTypeBuilder<Affiliation> builder)
    {
        builder.ToTable("afiliaciones");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.MemberId).HasColumnName("socio_id").IsRequired();
        builder.Property(x => x.AffiliationNumber).HasColumnName("numero_afiliacion").IsRequired();
        builder.Property(x => x.JoinYear).HasColumnName("fecha_ingreso_anio").IsRequired();
        builder.Property(x => x.JoinMonth).HasColumnName("fecha_ingreso_mes").IsRequired();
        builder.Property(x => x.Status).HasColumnName("estado").HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.GracePeriodCompleted).HasColumnName("carencia_cumplida").IsRequired();
        builder.Property(x => x.GraceContributionsCount).HasColumnName("aportes_carencia_conteo").IsRequired();
        builder.Property(x => x.GraceContributionsAmount).HasColumnName("aportes_carencia_monto").HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.FinalWithdrawalAmount).HasColumnName("monto_retiro_definitivo").HasPrecision(18, 2);
        builder.Property(x => x.FinalWithdrawalDateUtc).HasColumnName("fecha_retiro_definitivo");
        builder.Property(x => x.CurrentBalance).HasColumnName("saldo_actual").HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at").IsRequired();

        builder.Ignore(x => x.IsRecoverable);
        builder.HasIndex(x => new { x.MemberId, x.AffiliationNumber }).IsUnique();
    }
}

internal sealed class ContributionPauseConfiguration : IEntityTypeConfiguration<ContributionPause>
{
    private static readonly JsonSerializerOptions CamelCaseJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public void Configure(EntityTypeBuilder<ContributionPause> builder)
    {
        builder.ToTable("pausas_aportes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.AffiliationId).HasColumnName("afiliacion_id").IsRequired();
        builder.Property(x => x.Type).HasColumnName("tipo").HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(x => x.StartYear).HasColumnName("anio_inicio");
        builder.Property(x => x.StartMonth).HasColumnName("mes_inicio");
        builder.Property(x => x.Periods)
            .HasColumnName("periodos")
            .HasColumnType("jsonb")
            .HasConversion(
                v => v == null ? null : JsonSerializer.Serialize(v, CamelCaseJson),
                v => v == null ? null : JsonSerializer.Deserialize<List<PausePeriod>>(v, CamelCaseJson))
            .Metadata.SetValueComparer(new ValueComparer<List<PausePeriod>?>(
                (a, b) => (a == null && b == null) || (a != null && b != null && a.SequenceEqual(b)),
                v => v == null ? 0 : v.Aggregate(0, (acc, p) => HashCode.Combine(acc, p.Year, p.Month)),
                v => v == null ? null : v.ToList()));
        builder.Property(x => x.Reason).HasColumnName("motivo").HasMaxLength(300).IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("activo").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.CancelledBy).HasColumnName("cancelado_por");
        builder.Property(x => x.CancelledAtUtc).HasColumnName("cancelado_at");
    }
}

internal sealed class FiscalYearConfiguration : IEntityTypeConfiguration<FiscalYear>
{
    public void Configure(EntityTypeBuilder<FiscalYear> builder)
    {
        builder.ToTable("gestiones");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(x => x.Code).HasColumnName("codigo").HasMaxLength(15).IsRequired();
        builder.Property(x => x.StartDate).HasColumnName("fecha_inicio").IsRequired();
        builder.Property(x => x.EndDate).HasColumnName("fecha_fin").IsRequired();
        builder.Property(x => x.AnnualInterestRate).HasColumnName("tasa_interes_anual").HasPrecision(8, 4).IsRequired();
        builder.Property(x => x.SurplusFactor).HasColumnName("factor_excedente").HasPrecision(12, 8).IsRequired();
        builder.Property(x => x.MonthlyContributionDay).HasColumnName("dia_aporte_mensual").IsRequired();
        builder.Property(x => x.QuarterlyInterestDay).HasColumnName("dia_interes_corte").IsRequired();
        builder.Property(x => x.IsAnnualCloseAutomatic).HasColumnName("cierre_anual_automatico").IsRequired();
        builder.Property(x => x.AnnualCloseDay).HasColumnName("dia_cierre_anual");
        builder.Property(x => x.CloseRequestedBy).HasColumnName("cierre_solicitado_por");
        builder.Property(x => x.CloseRequestedAtUtc).HasColumnName("cierre_solicitado_at");
        builder.Property(x => x.CertificateRequiresMemberSignature).HasColumnName("certificado_requiere_firma_socio").IsRequired();
        builder.Property(x => x.IsClosed).HasColumnName("cerrada").IsRequired();
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at").IsRequired();

        builder.HasIndex(x => x.Code).IsUnique();
    }
}

internal sealed class KardexMovementConfiguration : IEntityTypeConfiguration<KardexMovement>
{
    public void Configure(EntityTypeBuilder<KardexMovement> builder)
    {
        builder.ToTable("kardex_movimientos");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        builder.Property(x => x.AffiliationId).HasColumnName("afiliacion_id").IsRequired();
        builder.Property(x => x.FiscalYearId).HasColumnName("gestion_id").IsRequired();
        builder.Property(x => x.MovementDate).HasColumnName("fecha_movimiento").IsRequired();
        builder.Property(x => x.PeriodYear).HasColumnName("anio_periodo").IsRequired();
        builder.Property(x => x.PeriodMonth).HasColumnName("mes_periodo").IsRequired();
        builder.Property(x => x.MovementType).HasColumnName("tipo_movimiento").HasConversion<string>().HasMaxLength(35).IsRequired();
        builder.Property(x => x.Amount).HasColumnName("monto").HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.PreviousBalance).HasColumnName("saldo_anterior").HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.ResultingBalance).HasColumnName("saldo_resultante").HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.AppliedRate).HasColumnName("tasa_aplicada").HasPrecision(12, 8);
        builder.Property(x => x.OriginMovementId).HasColumnName("movimiento_origen_id");
        builder.Property(x => x.Observation).HasColumnName("observacion").HasMaxLength(300);
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at").IsRequired();
    }
}

internal sealed class FeeChangeRequestConfiguration : IEntityTypeConfiguration<FeeChangeRequest>
{
    public void Configure(EntityTypeBuilder<FeeChangeRequest> builder)
    {
        builder.ToTable("solicitudes_cambio_cuota");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.MemberId).HasColumnName("socio_id").IsRequired();
        builder.Property(x => x.ChangeType).HasColumnName("tipo_cambio").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.PreviousFee).HasColumnName("cuota_anterior").HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.RequestedFee).HasColumnName("cuota_solicitada").HasPrecision(18, 2).IsRequired();
        builder.Property(x => x.EffectiveYear).HasColumnName("anio_efectivo").IsRequired();
        builder.Property(x => x.EffectiveMonth).HasColumnName("mes_efectivo").IsRequired();
        builder.Property(x => x.Status).HasColumnName("estado").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Applied).HasColumnName("aplicada").IsRequired();
        builder.Property(x => x.AppliedAtUtc).HasColumnName("aplicada_at");
        builder.Property(x => x.AdminObservation).HasColumnName("observacion_admin").HasMaxLength(300);
        builder.Property(x => x.ReviewedBy).HasColumnName("revisado_por");
        builder.Property(x => x.ReviewedAtUtc).HasColumnName("revisado_at");
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at").IsRequired();
    }
}
