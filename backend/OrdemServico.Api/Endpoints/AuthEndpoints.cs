using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace OrdemServico.Api.Endpoints;

public record LoginRequest([Required, EmailAddress, MaxLength(200)] string Email, [Required, MaxLength(200)] string Senha);

public record UsuarioDto(int Id, string Nome, string Email, Papel Papel, bool Ativo)
{
    public static UsuarioDto De(Usuario u) => new(u.Id, u.Nome, u.Email, u.Papel, u.Ativo);
}

public static class AuthEndpoints
{
    const string ClaimCarimbo = "carimbo";

    // Hash de uma senha qualquer: o login gasta o mesmo tempo com e sem conta, sem revelar quais e-mails existem.
    static readonly string HashFantasma = new PasswordHasher<Usuario>()
        .HashPassword(new Usuario { Nome = "", Email = "" }, Guid.NewGuid().ToString());

    public static void MapAuth(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth");
        g.MapPost("/login", Login).AllowAnonymous().RequireRateLimiting("login");
        g.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync();
            return TypedResults.NoContent();
        }).AllowAnonymous();
        g.MapGet("/me", async Task<Results<Ok<UsuarioDto>, UnauthorizedHttpResult>> (ClaimsPrincipal user, AppDb db) =>
        {
            var u = await db.Usuarios.FindAsync(UsuarioId(user));
            return u is null ? TypedResults.Unauthorized() : TypedResults.Ok(UsuarioDto.De(u));
        });
    }

    public static int UsuarioId(ClaimsPrincipal user) => int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    static async Task<Results<Ok<UsuarioDto>, ProblemHttpResult>> Login(
        LoginRequest req, AppDb db, IPasswordHasher<Usuario> hasher, HttpContext http,
        PartitionedRateLimiter<string> errosPorEmail)
    {
        var email = req.Email.Trim().ToLowerInvariant();

        // Consulta sem gastar (0 permissões); responde igual para e-mail que existe ou não.
        // Risco aceito: N senhas erradas (padrão 10, RateLimit:LoginPorEmail) bloqueiam aquele e-mail por até 15 min (o limite por IP freia isso).
        using (var consulta = errosPorEmail.AttemptAcquire(email, 0))
            if (!consulta.IsAcquired)
            {
                http.Response.Headers.RetryAfter = "900";
                return TypedResults.Problem(
                    "Muitas tentativas erradas para este e-mail. Aguarde 15 minutos e tente de novo.",
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

        var u = await db.Usuarios.SingleOrDefaultAsync(x => x.Email == email && x.Ativo);
        var alvo = u ?? new Usuario { Nome = "", Email = "", SenhaHash = HashFantasma };
        var resultado = hasher.VerifyHashedPassword(alvo, alvo.SenhaHash, req.Senha);
        if (u is null || resultado == PasswordVerificationResult.Failed)
        {
            errosPorEmail.AttemptAcquire(email).Dispose();
            return TypedResults.Problem("E-mail ou senha inválidos.", statusCode: StatusCodes.Status401Unauthorized);
        }

        if (resultado == PasswordVerificationResult.SuccessRehashNeeded)
        {
            u.SenhaHash = hasher.HashPassword(u, req.Senha);
            await db.SaveChangesAsync();
        }

        ClaimsIdentity identity = new(
        [
            new(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new(ClaimTypes.Name, u.Nome),
            new(ClaimTypes.Role, u.Papel.ToString()),
            new(ClaimCarimbo, u.Carimbo.ToString()),
        ], CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(new ClaimsPrincipal(identity));
        return TypedResults.Ok(UsuarioDto.De(u));
    }

    /// <summary>A cada requisição: usuário desativado ou com papel/senha trocados perde a sessão na hora.</summary>
    public static async Task ValidarSessao(CookieValidatePrincipalContext ctx)
    {
        var principal = ctx.Principal!;
        var valido = int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            && Guid.TryParse(principal.FindFirstValue(ClaimCarimbo), out var carimbo)
            && await ctx.HttpContext.RequestServices.GetRequiredService<AppDb>()
                .Usuarios.AnyAsync(u => u.Id == id && u.Ativo && u.Carimbo == carimbo);
        if (valido) return;
        ctx.RejectPrincipal();
        await ctx.HttpContext.SignOutAsync();
    }
}
