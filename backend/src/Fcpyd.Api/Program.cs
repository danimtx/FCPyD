using Fcpyd.Api.Middlewares;

var builder = WebApplication.CreateBuilder(args);

// Registro de servicios en el contenedor DI
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

// Middleware global de errores estandarizados (debe ir al inicio del pipeline)
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
