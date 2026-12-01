using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace OrdemServico.Api.Endpoints;

/// <summary>Documento e CEP podem vir com ou sem pontuação; são gravados só com os dígitos.</summary>
public record ClienteRequest(
    [Required, MaxLength(150)] string Nome,
    [Required, MaxLength(30)] string Telefone,
    [EmailAddress, MaxLength(200)] string? Email,
    [MaxLength(20)] string? Documento,
    [MaxLength(10)] string? Cep = null,
    [MaxLength(150)] string? Logradouro = null,
    [MaxLength(20)] string? Numero = null,
    [MaxLength(60)] string? Complemento = null,
    [MaxLength(80)] string? Bairro = null,
    [MaxLength(80)] string? Cidade = null,
    [MaxLength(2)] string? Uf = null);

public record ClienteDto(
    int Id, string Nome, string Telefone, string? Email, string? Documento,
    string? Cep, string? Logradouro, string? Numero, string? Complemento, string? Bairro, string? Cidade, string? Uf)
{
    public static ClienteDto De(Cliente c) => new(
        c.Id, c.Nome, c.Telefone, c.Email, c.Documento,
        c.Cep, c.Logradouro, c.Numero, c.Complemento, c.Bairro, c.Cidade, c.Uf);
}

public static class ClienteEndpoints
{
    public const int TamanhoPagina = 20;

    /// <summary>Quantos registros pular; a página é limitada para o cálculo nunca estourar int.</summary>
    public static int Pular(int pagina) => (Math.Clamp(pagina, 1, 100_000) - 1) * TamanhoPagina;

    public static void MapClientes(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/clientes");
        g.MapGet("/", Listar);
        g.MapGet("/{id:int}", async Task<Results<Ok<ClienteDto>, NotFound>> (int id, AppDb db) =>
            await db.Clientes.FindAsync(id) is { } c ? TypedResults.Ok(ClienteDto.De(c)) : TypedResults.NotFound());
        g.MapPost("/", Criar).RequireAuthorization(Politicas.Balcao);
        g.MapPut("/{id:int}", Alterar).RequireAuthorization(Politicas.Balcao);
        g.MapDelete("/{id:int}", Excluir).RequireAuthorization(Politicas.Admin);
    }

    static async Task<List<ClienteDto>> Listar(AppDb db, string? busca, int pagina = 1)
    {
        var q = db.Clientes.AsQueryable();
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = $"%{busca.Trim()}%";
            // CPF/CNPJ ficam só com dígitos: "123.456" também acha "12345678909".
            var digitos = Documento.Digitos(busca);
            q = q.Where(c => EF.Functions.ILike(c.Nome, termo) || EF.Functions.ILike(c.Telefone, termo)
                || (digitos.Length >= 3 && c.Documento != null && c.Documento.Contains(digitos)));
        }
        return await q.OrderBy(c => c.Nome).ThenBy(c => c.Id)
            .Skip(Pular(pagina)).Take(TamanhoPagina)
            .Select(c => new ClienteDto(c.Id, c.Nome, c.Telefone, c.Email, c.Documento,
                c.Cep, c.Logradouro, c.Numero, c.Complemento, c.Bairro, c.Cidade, c.Uf))
            .ToListAsync();
    }

    static async Task<Created<ClienteDto>> Criar(ClienteRequest req, AppDb db)
    {
        var c = new Cliente { Nome = "", Telefone = "" };
        Aplicar(c, req);
        db.Clientes.Add(c);
        await db.SaveChangesAsync();
        return TypedResults.Created($"/api/clientes/{c.Id}", ClienteDto.De(c));
    }

    static async Task<Results<Ok<ClienteDto>, NotFound>> Alterar(int id, ClienteRequest req, AppDb db)
    {
        var c = await db.Clientes.FindAsync(id);
        if (c is null) return TypedResults.NotFound();
        Aplicar(c, req);
        await db.SaveChangesAsync();
        return TypedResults.Ok(ClienteDto.De(c));
    }

    static async Task<Results<NoContent, NotFound, ProblemHttpResult>> Excluir(int id, AppDb db)
    {
        var c = await db.Clientes.FindAsync(id);
        if (c is null) return TypedResults.NotFound();
        if (await db.Ordens.AnyAsync(o => o.ClienteId == id))
            return TypedResults.Problem("Cliente com ordens de serviço não pode ser excluído.", statusCode: StatusCodes.Status409Conflict);
        db.Clientes.Remove(c);
        await db.SaveChangesAsync();
        return TypedResults.NoContent();
    }

    static void Aplicar(Cliente c, ClienteRequest req)
    {
        static string? Limpo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        var documento = Documento.Digitos(req.Documento);
        if (documento.Length > 0 && !Documento.Valido(documento))
            throw new DomainException(documento.Length == 14 ? "CNPJ inválido." : "CPF inválido.");
        var cep = Documento.Digitos(req.Cep);
        if (cep.Length is > 0 and not 8) throw new DomainException("CEP deve ter 8 dígitos.");

        c.Nome = req.Nome.Trim();
        c.Telefone = req.Telefone.Trim();
        c.Email = Limpo(req.Email)?.ToLowerInvariant();
        c.Documento = documento.Length > 0 ? documento : null;
        c.Cep = cep.Length > 0 ? cep : null;
        c.Logradouro = Limpo(req.Logradouro);
        c.Numero = Limpo(req.Numero);
        c.Complemento = Limpo(req.Complemento);
        c.Bairro = Limpo(req.Bairro);
        c.Cidade = Limpo(req.Cidade);
        c.Uf = Limpo(req.Uf)?.ToUpperInvariant();
    }
}

/// <summary>CPF (11 dígitos) e CNPJ (14) com dígitos verificadores.</summary>
public static class Documento
{
    public static string Digitos(string? s) => s is null ? "" : new string(s.Where(char.IsAsciiDigit).ToArray());

    public static bool Valido(string d) => d.Length switch
    {
        11 => Confere(d, [10, 9, 8, 7, 6, 5, 4, 3, 2], [11, 10, 9, 8, 7, 6, 5, 4, 3, 2]),
        14 => Confere(d, [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2], [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]),
        _ => false,
    };

    // Sequências repetidas (111.111.111-11) passam na conta, mas não existem.
    static bool Confere(string d, int[] pesos1, int[] pesos2) =>
        d.Distinct().Count() > 1 && d[pesos1.Length] - '0' == Dv(d, pesos1) && d[pesos2.Length] - '0' == Dv(d, pesos2);

    static int Dv(string d, int[] pesos)
    {
        var resto = pesos.Select((p, i) => (d[i] - '0') * p).Sum() % 11;
        return resto < 2 ? 0 : 11 - resto;
    }
}
