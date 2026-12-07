using DotNetEnv;
using Microsoft.Net.Http.Headers;
using VoucherCampaigns.Api.Authentication;
using VoucherCampaigns.Api.Configuration;
using VoucherCampaigns.Api.Controllers;
using VoucherCampaigns.Api.Cors;
using VoucherCampaigns.Api.Errors;
using VoucherCampaigns.Api.Security;
using VoucherCampaigns.Api.Vouchers;
using VoucherCampaigns.Application;
using VoucherCampaigns.Infrastructure;
using VoucherCampaigns.Infrastructure.Persistence;

// O .env é conveniência local (spec GH-066, D-7; SEC-21): só em Development, sem sobrescrever variáveis já definidas.
// Só o .env da raiz do repositório, a pasta do VoucherCampaigns.slnx (spec GH-071, D-7): o TraversePath carregava o
// primeiro .env que achasse subindo pelas pastas, inclusive fora do repositório. Fora de Development a configuração vem
// só do ambiente e dos appsettings.
var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
    ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");

if (string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase)
    && LocalEnvFile.Find(Directory.GetCurrentDirectory()) is { } envFile)
{
    Env.NoClobber().Load(envFile);
}

// `--migrate` aplica as migrações e encerra (spec GH-071, D-1): é o passo do deploy fora de Development.
// Sai dos argumentos antes do host, que leria o resto da linha de comando como configuração.
const string MigrateArgument = "--migrate";
var migrateOnly = args.Contains(MigrateArgument, StringComparer.OrdinalIgnoreCase);
var hostArgs = args.Where(argument => !string.Equals(argument, MigrateArgument, StringComparison.OrdinalIgnoreCase)).ToArray();

var builder = WebApplication.CreateBuilder(hostArgs);
builder.AddProductionHardening();

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = ApiProblems.Validation);
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddApplication();
builder.Services.AddHostedService<ReservationSweepService>();
builder.Services.AddHostedService<BatchIssuanceService>();
builder.Services.AddInfrastructure();
builder.Services.AddApiAuthentication();
builder.Services.AddLoginRateLimit();
builder.Services.AddPortalCors();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>();

var app = builder.Build();

// Falha na inicialização com configuração inválida, antes do --migrate e da primeira requisição (spec GH-095, QUA-06).
app.Services.ValidateConfiguration(app.Environment);
var portalCors = app.Services.GetRequiredService<PortalCorsOptions>();

if (migrateOnly)
{
    await app.Services.MigrateDatabaseAsync();
    app.Logger.LogInformation("Migrações aplicadas no ambiente {Environment}.", app.Environment.EnvironmentName);
    return;
}

// Migração automática só em Development (spec GH-071; ARQ-02). Nos outros ambientes o deploy roda `--migrate` antes.
if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync();
}

// Spec GH-081: Forwarded Headers, cabeçalhos de segurança e HSTS vêm antes de tudo; o limite por IP precisa do IP real.
app.UseProductionHardening();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

if (portalCors.AllowedOrigins.Count > 0)
{
    app.UseCors(policy => policy
        .WithOrigins([.. portalCors.AllowedOrigins])
        .WithHeaders(HeaderNames.Authorization, HeaderNames.ContentType, SessionCookie.CsrfHeader, HeaderNames.IfMatch)
        // Spec GH-097: o portal lê a versão da campanha (ARQ-01) e o total das listas paginadas (PERF-03).
        .WithExposedHeaders(HeaderNames.ETag, PagingHeaders.TotalCount)
        .AllowCredentials()
        .WithMethods(HttpMethods.Get, HttpMethods.Post, HttpMethods.Put, HttpMethods.Delete));
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
