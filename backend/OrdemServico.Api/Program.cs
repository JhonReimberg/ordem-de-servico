using System.Globalization;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrdemServico.Api;
using OrdemServico.Api.Endpoints;

// A máquina pode estar em pt-BR: números e datas nunca dependem da cultura do servidor.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddDbContext<AppDb>(o => o
    .UseNpgsql(config.GetConnectionString("Os"))
    .UseSnakeCaseNamingConvention());
builder.Services.AddSingleton<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));

// Chaves que assinam o cookie: persistidas para um restart não deslogar todo mundo.
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(config["DataProtection:Path"] ?? "keys"));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "os.auth";
        o.Cookie.HttpOnly = true;
        // Strict + mesma origem (proxy /api) é a defesa contra CSRF: nunca habilitar CORS com credenciais.
        o.Cookie.SameSite = SameSiteMode.Strict;
        // Em produção sempre Secure (mesmo atrás de proxy que termina o TLS); http só em dev e testes.
        o.Cookie.SecurePolicy = builder.Environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(10);
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
        o.Events.OnValidatePrincipal = AuthEndpoints.ValidarSessao;
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Politicas.Admin, p => p.RequireRole(nameof(Papel.Admin)))
    .AddPolicy(Politicas.Balcao, p => p.RequireRole(nameof(Papel.Admin), nameof(Papel.Atendente)))
    .AddPolicy(Politicas.Bancada, p => p.RequireRole(nameof(Papel.Admin), nameof(Papel.Tecnico)))
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = config.GetValue("RateLimit:LoginPorMinuto", 5),
            Window = TimeSpan.FromMinutes(1),
        }));
});

// Tentativas de senha ERRADA por e-mail (vários IPs contra a mesma conta). Login certo não gasta.
// shortcut: contador em memória por processo; com mais de uma instância, mover para um store compartilhado (Redis/banco).
builder.Services.AddSingleton(PartitionedRateLimiter.Create<string, string>(email =>
    RateLimitPartition.GetFixedWindowLimiter(email, _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = config.GetValue("RateLimit:LoginPorEmail", 10),
        Window = TimeSpan.FromMinutes(15),
    })));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

var api = app.MapGroup("/api");
api.MapAuth();
api.MapUsuarios();
api.MapClientes();
api.MapOrdens();

await Inicializar(app);
app.Run();

// shortcut: migra no startup, ok para uma instância só; com várias, rodar a migration no deploy.
static async Task Inicializar(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    await db.Database.MigrateAsync();
    if (await db.Usuarios.AnyAsync()) return;

    var email = app.Configuration["Admin:Email"]?.Trim().ToLowerInvariant();
    var senha = app.Configuration["Admin:Senha"];
    // A senha do arquivo de exemplo é pública (repo aberto): nunca vira senha de Admin.
    if (string.IsNullOrEmpty(email) || senha is null || senha.Length < 8 || senha == "troque-esta-senha")
        throw new InvalidOperationException(
            "Banco sem usuários: configure Admin:Email e Admin:Senha (mínimo 8 caracteres, diferente do exemplo) para criar o primeiro Admin.");

    var admin = new Usuario { Nome = "Administrador", Email = email, Papel = Papel.Admin };
    admin.SenhaHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Usuario>>().HashPassword(admin, senha);
    db.Usuarios.Add(admin);
    await db.SaveChangesAsync();
}

public partial class Program;

static class Politicas
{
    public const string Admin = "admin";
    /// <summary>Admin + Atendente: clientes e dados da OS. (Quem muda cada status é checado em OrdemEndpoints.MudarStatus.)</summary>
    public const string Balcao = "balcao";
    /// <summary>Admin + Técnico: diagnóstico e peças.</summary>
    public const string Bancada = "bancada";
}
