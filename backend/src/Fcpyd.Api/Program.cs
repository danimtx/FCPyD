using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Fcpyd.Api.Middlewares;
using Fcpyd.Api.Services;
using Fcpyd.Application;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Domain.Errors;
using Fcpyd.Infrastructure;
using Fcpyd.Infrastructure.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var errorJsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
};

// Capas Hexagonal (Application + Infrastructure)
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

// Controladores con respuesta estandarizada para errores de ModelState (400 VALIDACION_FALLIDA)
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var fieldErrors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .ToDictionary(
                    kvp => ToCamelCaseKey(kvp.Key),
                    kvp => kvp.Value!.Errors
                        .Select(err => string.IsNullOrWhiteSpace(err.ErrorMessage)
                            ? "El valor proporcionado no es válido."
                            : err.ErrorMessage)
                        .ToArray());

            var def = ErrorCatalog.Common.ValidationFailed;
            var payload = new ErrorResponse(
                def.StatusCode,
                def.Code,
                def.DefaultMessage,
                fieldErrors,
                context.HttpContext.TraceIdentifier);

            return new ObjectResult(payload) { StatusCode = def.StatusCode };
        };
    });

builder.Services.AddOpenApi();

// Soporte para proxy inverso (Nginx en VPS) para obtener la IP real en Rate Limiting y Auditoría
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// Autenticación JWT propia (sin Supabase Auth)
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
var signingKeyBytes = Encoding.UTF8.GetBytes(
    string.IsNullOrWhiteSpace(jwtOptions.Secret)
        ? "CLAVE_TEMPORAL_SOLO_PARA_BUILD_NO_USAR_EN_PRODUCCION_32B"
        : jwtOptions.Secret);

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(signingKeyBytes),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
            RoleClaimType = "role"
        };

        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                var def = ErrorCatalog.Common.Unauthorized;
                context.Response.StatusCode = def.StatusCode;
                context.Response.ContentType = "application/json; charset=utf-8";
                var payload = new ErrorResponse(def.StatusCode, def.Code, def.DefaultMessage, null, context.HttpContext.TraceIdentifier);
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload, errorJsonOptions));
            },
            OnForbidden = async context =>
            {
                var def = ErrorCatalog.Common.Forbidden;
                context.Response.StatusCode = def.StatusCode;
                context.Response.ContentType = "application/json; charset=utf-8";
                var payload = new ErrorResponse(def.StatusCode, def.Code, def.DefaultMessage, null, context.HttpContext.TraceIdentifier);
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload, errorJsonOptions));
            }
        };
    });

builder.Services.AddAuthorization();

// Rate Limiting nativo ASP.NET Core por IP para endpoints públicos de autenticación
builder.Services.AddRateLimiter(options =>
{
    options.OnRejected = async (context, cancellationToken) =>
    {
        var def = ErrorCatalog.Common.TooManyRequests;
        context.HttpContext.Response.StatusCode = def.StatusCode;
        context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
        var payload = new ErrorResponse(def.StatusCode, def.Code, def.DefaultMessage, null, context.HttpContext.TraceIdentifier);
        await context.HttpContext.Response.WriteAsync(JsonSerializer.Serialize(payload, errorJsonOptions), cancellationToken);
    };

    options.AddPolicy("auth-login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy("auth-refresh", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy("auth-reset-send", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));

    options.AddPolicy("auth-reset-confirm", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));
});

var app = builder.Build();

// Forwarded headers primero para que IP y esquema sean reales detrás de Nginx
app.UseForwardedHeaders();

// Middleware global de errores estandarizados (debe envolver todo el pipeline)
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<MustChangePasswordMiddleware>();
app.UseAuthorization();

app.MapControllers();

app.Run();

static string ToCamelCaseKey(string key)
{
    if (string.IsNullOrWhiteSpace(key)) return "request";
    var cleaned = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
    if (string.IsNullOrWhiteSpace(cleaned)) return "request";
    return char.ToLowerInvariant(cleaned[0]) + cleaned[1..];
}
