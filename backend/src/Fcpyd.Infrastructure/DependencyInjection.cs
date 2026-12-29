using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Infrastructure.Email;
using Fcpyd.Infrastructure.Options;
using Fcpyd.Infrastructure.Persistence;
using Fcpyd.Infrastructure.Persistence.Repositories;
using Fcpyd.Infrastructure.Security;
using Fcpyd.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Fcpyd.Infrastructure;

/// <summary>
/// Registro de adaptadores de infraestructura (EF Core PostgreSQL, criptografía, Brevo, caché).
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<SecurityOptions>(configuration.GetSection(SecurityOptions.SectionName));
        services.Configure<BrevoOptions>(configuration.GetSection(BrevoOptions.SectionName));

        var connectionString = configuration.GetConnectionString("DefaultConnection") ?? string.Empty;
        services.AddDbContext<FcpydDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddMemoryCache();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Seguridad y Criptografía PII
        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddSingleton<IPiiEncryptionService, AesGcmPiiEncryptionService>();
        services.AddSingleton<IBlindIndexService, HmacBlindIndexService>();
        services.AddSingleton<ITokenHashService, Sha256TokenHashService>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();

        // Correo transaccional Brevo
        services.AddHttpClient<IEmailService, BrevoEmailService>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<BrevoOptions>>().Value;
            client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(opts.BaseUrl) ? "https://api.brevo.com/v3/" : opts.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        // Repositorios Módulo 0
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IOtpRepository, OtpRepository>();
        services.AddScoped<IPasswordResetAuditRepository, PasswordResetAuditRepository>();

        // Repositorios y caché Módulos 1, 2 y 4
        services.AddScoped<IMemberRepository, MemberRepository>();
        services.AddScoped<IAffiliationRepository, AffiliationRepository>();
        services.AddScoped<IContributionPauseRepository, ContributionPauseRepository>();
        services.AddScoped<IFiscalYearRepository, FiscalYearRepository>();
        services.AddScoped<IKardexRepository, KardexRepository>();
        services.AddScoped<IFeeChangeRequestRepository, FeeChangeRequestRepository>();
        services.AddScoped<IMemberSearchCacheService, MemberSearchCacheService>();

        return services;
    }
}
