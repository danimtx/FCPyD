using Fcpyd.Application.Ports.Services;

namespace Fcpyd.Infrastructure.Services;

/// <summary>
/// Implementación del proveedor de tiempo con soporte multiplataforma (Linux/Docker y Windows)
/// para la zona horaria America/La_Paz (UTC-4).
/// </summary>
public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    private static readonly TimeZoneInfo LaPazTimeZone = ResolveLaPazTimeZone();

    public DateTime UtcNow => DateTime.UtcNow;

    public DateTime LaPazNow => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, LaPazTimeZone);

    public DateOnly LaPazToday => DateOnly.FromDateTime(LaPazNow);

    private static TimeZoneInfo ResolveLaPazTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/La_Paz");
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("SA Western Standard Time");
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone("America/La_Paz", TimeSpan.FromHours(-4), "Bolivia Time", "BOT");
            }
        }
    }
}
