using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.Services;
using Fcpyd.Application.UseCases.Auth;
using Fcpyd.Application.UseCases.FeeChangeRequests;
using Fcpyd.Application.UseCases.Kardex;
using Fcpyd.Application.UseCases.Members;
using Fcpyd.Application.UseCases.Portal;
using Microsoft.Extensions.DependencyInjection;

namespace Fcpyd.Application;

/// <summary>
/// Registro de casos de uso y servicios de la capa Application en el contenedor DI.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Servicios de aplicación
        services.AddScoped<IOtpService, OtpService>();

        // Módulo 0 — Auth y OTP
        services.AddScoped<LoginUseCase>();
        services.AddScoped<RefreshTokenUseCase>();
        services.AddScoped<LogoutUseCase>();
        services.AddScoped<SendFirstLoginOtpUseCase>();
        services.AddScoped<CompleteFirstLoginUseCase>();
        services.AddScoped<SendPasswordResetOtpUseCase>();
        services.AddScoped<ConfirmPasswordResetUseCase>();

        // Módulo 1 — Socios (Consultas, Comandos y Pausas)
        services.AddScoped<ListMembersUseCase>();
        services.AddScoped<GetMemberByIdUseCase>();
        services.AddScoped<GetMemberAffiliationsUseCase>();
        services.AddScoped<CreateMemberUseCase>();
        services.AddScoped<UpdateMemberUseCase>();
        services.AddScoped<RejoinMemberUseCase>();
        services.AddScoped<ListContributionPausesUseCase>();
        services.AddScoped<CreateContributionPauseUseCase>();
        services.AddScoped<CancelContributionPauseUseCase>();

        // Módulo 2 — Kardex y Operaciones Financieras
        services.AddScoped<RegisterManualContributionUseCase>();
        services.AddScoped<RegisterPartialWithdrawalUseCase>();
        services.AddScoped<RegisterFinalWithdrawalUseCase>();
        services.AddScoped<GetMemberKardexUseCase>();
        services.AddScoped<GetMonthlySummaryUseCase>();

        // Módulo 4 — Portal del Socio, Auditoría y Solicitudes de Cambio de Cuota
        services.AddScoped<GetPortalMeUseCase>();
        services.AddScoped<GetPortalFiscalYearsUseCase>();
        services.AddScoped<GetPortalKardexUseCase>();
        services.AddScoped<ListPasswordResetAuditsUseCase>();
        services.AddScoped<ListPortalFeeChangeRequestsUseCase>();
        services.AddScoped<CreateFeeChangeRequestUseCase>();
        services.AddScoped<CancelFeeChangeRequestUseCase>();
        services.AddScoped<ListAdminFeeChangeRequestsUseCase>();
        services.AddScoped<ApproveFeeChangeRequestUseCase>();
        services.AddScoped<RejectFeeChangeRequestUseCase>();

        return services;
    }
}
