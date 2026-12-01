using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrdemServico.Api;
using Testcontainers.PostgreSql;

namespace OrdemServico.Tests;

/// <summary>API real contra um Postgres descartável (Docker). Um container para todos os testes da coleção.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Senha = "Senha-Teste-123";
    public const string Admin = "admin@os.test";
    public const string Atendente = "atendente@os.test";
    public const string Tecnico = "tecnico@os.test";
    public const int LimitePorEmail = 3;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17-alpine").Build();
    readonly string _keys = Path.Combine(Path.GetTempPath(), "os-tests-keys-" + Guid.NewGuid());

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Os", _db.GetConnectionString());
        builder.UseSetting("Admin:Email", Admin);
        builder.UseSetting("Admin:Senha", Senha);
        builder.UseSetting("DataProtection:Path", _keys);
        builder.UseSetting("RateLimit:LoginPorMinuto", "1000");
        // Só senha errada conta; a suíte quase só faz logins certos.
        builder.UseSetting("RateLimit:LoginPorEmail", LimitePorEmail.ToString());
    }

    public async Task InitializeAsync()
    {
        await _db.StartAsync();
        // O primeiro acesso a Services sobe a API: migra o banco e cria o Admin.
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Usuario>>();
        foreach (var (email, papel) in new[] { (Atendente, Papel.Atendente), (Tecnico, Papel.Tecnico) })
        {
            var u = new Usuario { Nome = papel.ToString(), Email = email, Papel = papel };
            u.SenhaHash = hasher.HashPassword(u, Senha);
            db.Usuarios.Add(u);
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Cliente HTTP já logado (o cookie fica no HttpClient).</summary>
    public async Task<HttpClient> Entrar(string email, string senha = Senha)
    {
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { email, senha });
        res.EnsureSuccessStatusCode();
        return client;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _db.DisposeAsync();
        try { Directory.Delete(_keys, recursive: true); } catch (IOException) { }
    }
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFactory>;
