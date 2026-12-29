using Fcpyd.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fcpyd.Infrastructure.Persistence;

/// <summary>
/// Contexto principal de EF Core conectado a PostgreSQL (Supabase en Dev / Docker en Prod).
/// Aplica todas las configuraciones Fluent API del ensamblado de Infrastructure.
/// </summary>
public sealed class FcpydDbContext : DbContext
{
    public FcpydDbContext(DbContextOptions<FcpydDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<OtpVerificationCode> OtpVerificationCodes => Set<OtpVerificationCode>();
    public DbSet<PasswordResetAudit> PasswordResetAudits => Set<PasswordResetAudit>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Affiliation> Affiliations => Set<Affiliation>();
    public DbSet<ContributionPause> ContributionPauses => Set<ContributionPause>();
    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();
    public DbSet<KardexMovement> KardexMovements => Set<KardexMovement>();
    public DbSet<FeeChangeRequest> FeeChangeRequests => Set<FeeChangeRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FcpydDbContext).Assembly);
    }
}
