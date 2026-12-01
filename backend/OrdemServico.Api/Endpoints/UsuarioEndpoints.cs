using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace OrdemServico.Api.Endpoints;

public record CriarUsuarioRequest(
    [Required, MaxLength(100)] string Nome,
    [Required, EmailAddress, MaxLength(200)] string Email,
    [Required, MinLength(8), MaxLength(200)] string Senha,
    Papel Papel);

/// <summary>Senha nula mantém a atual.</summary>
public record AlterarUsuarioRequest(
    [Required, MaxLength(100)] string Nome,
    Papel Papel,
    bool Ativo,
    [MinLength(8), MaxLength(200)] string? Senha);

public record PessoaDto(int Id, string Nome);

public static class UsuarioEndpoints
{
    public static void MapUsuarios(this RouteGroupBuilder api)
    {
        // Lista para escolher o técnico de uma OS: qualquer usuário logado.
        api.MapGet("/tecnicos", async (AppDb db) => await db.Usuarios
            .Where(u => u.Ativo && u.Papel == Papel.Tecnico)
            .OrderBy(u => u.Nome)
            .Select(u => new PessoaDto(u.Id, u.Nome))
            .ToListAsync());

        // Quem pode registrar a entrega de uma OS (balcão).
        api.MapGet("/atendentes", async (AppDb db) => await db.Usuarios
            .Where(u => u.Ativo && (u.Papel == Papel.Atendente || u.Papel == Papel.Admin))
            .OrderBy(u => u.Nome)
            .Select(u => new PessoaDto(u.Id, u.Nome))
            .ToListAsync());

        var g = api.MapGroup("/usuarios").RequireAuthorization(Politicas.Admin);
        g.MapGet("/", async (AppDb db) => await db.Usuarios
            .OrderBy(u => u.Nome)
            .Select(u => new UsuarioDto(u.Id, u.Nome, u.Email, u.Papel, u.Ativo))
            .ToListAsync());
        g.MapPost("/", Criar);
        g.MapPut("/{id:int}", Alterar);
    }

    static async Task<Results<Created<UsuarioDto>, ProblemHttpResult>> Criar(
        CriarUsuarioRequest req, AppDb db, IPasswordHasher<Usuario> hasher)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Usuarios.AnyAsync(u => u.Email == email))
            return TypedResults.Problem("Já existe um usuário com este e-mail.", statusCode: StatusCodes.Status409Conflict);

        var u = new Usuario { Nome = req.Nome.Trim(), Email = email, Papel = req.Papel };
        u.SenhaHash = hasher.HashPassword(u, req.Senha);
        db.Usuarios.Add(u);
        await db.SaveChangesAsync();
        return TypedResults.Created($"/api/usuarios/{u.Id}", UsuarioDto.De(u));
    }

    static async Task<Results<Ok<UsuarioDto>, NotFound, ProblemHttpResult>> Alterar(
        int id, AlterarUsuarioRequest req, AppDb db, IPasswordHasher<Usuario> hasher)
    {
        // Serializável: dois Admins rebaixando um ao outro ao mesmo tempo não zeram os Admins (o segundo leva 409).
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var u = await db.Usuarios.FindAsync(id);
        if (u is null) return TypedResults.NotFound();

        var perdeAdmin = u.Papel == Papel.Admin && u.Ativo && (req.Papel != Papel.Admin || !req.Ativo);
        if (perdeAdmin && await db.Usuarios.CountAsync(x => x.Papel == Papel.Admin && x.Ativo) == 1)
            return TypedResults.Problem("O sistema precisa de pelo menos um Admin ativo.", statusCode: StatusCodes.Status409Conflict);

        if (u.Papel != req.Papel || u.Ativo != req.Ativo || req.Senha is not null)
            u.Carimbo = Guid.NewGuid();
        u.Nome = req.Nome.Trim();
        u.Papel = req.Papel;
        u.Ativo = req.Ativo;
        if (req.Senha is not null) u.SenhaHash = hasher.HashPassword(u, req.Senha);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return TypedResults.Ok(UsuarioDto.De(u));
    }
}
