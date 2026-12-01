using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace OrdemServico.Api.Endpoints;

public record DadosOrdemRequest(
    int ClienteId,
    [Required, MaxLength(30)] string AparelhoTipo,
    [Required, MaxLength(60)] string Marca,
    [Required, MaxLength(80)] string Modelo,
    [MaxLength(80)] string? NumeroSerie,
    [Required, MaxLength(2000)] string Defeito);

public record AlterarOrdemRequest(uint Versao, [Required] DadosOrdemRequest Dados);

public record ItemRequest(
    [Required, MaxLength(200)] string Descricao,
    [Range(1, 9999)] int Quantidade,
    [Range(typeof(decimal), "0", "99999999.99")] decimal ValorUnitario);

public record DiagnosticoRequest(
    uint Versao,
    [MaxLength(4000)] string? Laudo,
    int? TecnicoId,
    [Range(typeof(decimal), "0", "99999999.99")] decimal MaoDeObra,
    [Required, MaxLength(100)] List<ItemRequest> Itens);

public record StatusRequest(uint Versao, StatusOs Novo);

/// <summary>Data com fuso (DateTimeOffset): vira UTC no servidor, seja qual for o fuso do navegador.</summary>
public record EntregaRequest(uint Versao, FormaPagamento FormaPagamento, int AtendenteId, DateTimeOffset Data);

public record ItemDto(string Descricao, int Quantidade, decimal ValorUnitario, decimal Subtotal);

public record OrdemResumoDto(int Id, long Numero, string Cliente, string Aparelho, StatusOs Status, decimal Total, DateTime CriadaEm);

public record OrdemDto(
    int Id, long Numero, ClienteDto Cliente,
    string AparelhoTipo, string Marca, string Modelo, string? NumeroSerie, string Defeito,
    string? Laudo, PessoaDto? Tecnico, StatusOs Status,
    decimal MaoDeObra, List<ItemDto> Itens, decimal Total,
    DateTime CriadaEm, DateTime AtualizadaEm,
    DateTime? EntregueEm, FormaPagamento? FormaPagamento, PessoaDto? EntreguePor, uint Versao)
{
    public static OrdemDto De(Ordem o) => new(
        o.Id, o.Numero, ClienteDto.De(o.Cliente!),
        o.AparelhoTipo, o.Marca, o.Modelo, o.NumeroSerie, o.Defeito,
        o.Laudo, Pessoa(o.Tecnico), o.Status,
        o.MaoDeObra, [.. o.Itens.OrderBy(i => i.Id).Select(i => new ItemDto(i.Descricao, i.Quantidade, i.ValorUnitario, i.Quantidade * i.ValorUnitario))],
        o.Total, o.CriadaEm, o.AtualizadaEm,
        o.EntregueEm, o.FormaPagamento, Pessoa(o.EntreguePor), o.Versao);

    static PessoaDto? Pessoa(Usuario? u) => u is null ? null : new(u.Id, u.Nome);
}

public static class OrdemEndpoints
{
    public static void MapOrdens(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/ordens");
        g.MapGet("/", Listar);
        g.MapGet("/{id:int}", async Task<Results<Ok<OrdemDto>, NotFound>> (int id, AppDb db) =>
            await Carregar(db, id) is { } o ? TypedResults.Ok(OrdemDto.De(o)) : TypedResults.NotFound());
        g.MapPost("/", Abrir).RequireAuthorization(Politicas.Balcao);
        g.MapPut("/{id:int}", Alterar).RequireAuthorization(Politicas.Balcao);
        g.MapPut("/{id:int}/diagnostico", Diagnosticar).RequireAuthorization(Politicas.Bancada);
        g.MapPost("/{id:int}/status", MudarStatus);
        g.MapPost("/{id:int}/entrega", Entregar).RequireAuthorization(Politicas.Balcao);
    }

    static Task<Ordem?> Carregar(AppDb db, int id) => db.Ordens
        .Include(o => o.Cliente).Include(o => o.Tecnico).Include(o => o.EntreguePor).Include(o => o.Itens)
        .SingleOrDefaultAsync(o => o.Id == id);

    static async Task<Results<Ok<OrdemDto>, NotFound>> Entregar(int id, EntregaRequest req, AppDb db)
    {
        var o = await Carregar(db, id);
        if (o is null) return TypedResults.NotFound();
        var atendente = await db.Usuarios.SingleOrDefaultAsync(u =>
                u.Id == req.AtendenteId && u.Ativo && (u.Papel == Papel.Atendente || u.Papel == Papel.Admin))
            ?? throw new DomainException("Atendente não encontrado ou inativo.");
        o.Entregar(req.FormaPagamento, atendente, req.Data.UtcDateTime, DateTime.UtcNow);
        return TypedResults.Ok(await Salvar(o, req.Versao, db));
    }

    static async Task<List<OrdemResumoDto>> Listar(AppDb db, StatusOs? status, string? busca, int pagina = 1)
    {
        var q = db.Ordens.AsQueryable();
        if (status is not null) q = q.Where(o => o.Status == status);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var texto = busca.Trim();
            var termo = $"%{texto}%";
            var numero = long.TryParse(texto, out var n) ? n : -1;
            q = q.Where(o => o.Numero == numero || EF.Functions.ILike(o.Cliente!.Nome, termo)
                || EF.Functions.ILike(o.Modelo, termo) || EF.Functions.ILike(o.Marca, termo));
        }
        return await q.OrderByDescending(o => o.Numero)
            .Skip(ClienteEndpoints.Pular(pagina)).Take(ClienteEndpoints.TamanhoPagina)
            .Select(o => new OrdemResumoDto(o.Id, o.Numero, o.Cliente!.Nome, o.Marca + " " + o.Modelo, o.Status,
                o.MaoDeObra + o.Itens.Sum(i => i.Quantidade * i.ValorUnitario), o.CriadaEm))
            .ToListAsync();
    }

    static async Task<Created<OrdemDto>> Abrir(DadosOrdemRequest req, AppDb db)
    {
        var o = new Ordem { AparelhoTipo = "", Marca = "", Modelo = "", Defeito = "" };
        await Aplicar(o, req, db);
        db.Ordens.Add(o);
        await db.SaveChangesAsync();
        return TypedResults.Created($"/api/ordens/{o.Id}", OrdemDto.De(o));
    }

    static async Task<Results<Ok<OrdemDto>, NotFound>> Alterar(int id, AlterarOrdemRequest req, AppDb db)
    {
        var o = await Carregar(db, id);
        if (o is null) return TypedResults.NotFound();
        o.GarantirAberta();
        await Aplicar(o, req.Dados, db);
        return TypedResults.Ok(await Salvar(o, req.Versao, db));
    }

    static async Task<Results<Ok<OrdemDto>, NotFound>> Diagnosticar(int id, DiagnosticoRequest req, AppDb db)
    {
        var o = await Carregar(db, id);
        if (o is null) return TypedResults.NotFound();
        o.GarantirAberta();

        // Só valida quando troca: uma OS antiga pode continuar com um técnico que já foi desativado.
        if (req.TecnicoId != o.TecnicoId)
            o.Tecnico = req.TecnicoId is { } tecnicoId
                ? await db.Usuarios.SingleOrDefaultAsync(u => u.Id == tecnicoId && u.Ativo && u.Papel == Papel.Tecnico)
                    ?? throw new DomainException("Técnico não encontrado ou inativo.")
                : null;

        if (req.Itens.Any(i => i.ValorUnitario != decimal.Round(i.ValorUnitario, 2)) || req.MaoDeObra != decimal.Round(req.MaoDeObra, 2))
            throw new DomainException("Valores em dinheiro aceitam no máximo 2 casas decimais.");

        o.Laudo = string.IsNullOrWhiteSpace(req.Laudo) ? null : req.Laudo.Trim();
        o.MaoDeObra = req.MaoDeObra;
        o.Itens.Clear();
        o.Itens.AddRange(req.Itens.Select(i => new ItemPeca
        {
            Descricao = i.Descricao.Trim(), Quantidade = i.Quantidade, ValorUnitario = i.ValorUnitario,
        }));
        return TypedResults.Ok(await Salvar(o, req.Versao, db));
    }

    static async Task<Results<Ok<OrdemDto>, NotFound, ForbidHttpResult>> MudarStatus(
        int id, StatusRequest req, AppDb db, ClaimsPrincipal user)
    {
        // Técnico conduz o conserto; o balcão entrega e cancela. Admin faz tudo.
        var podeMover = user.IsInRole(nameof(Papel.Admin)) || req.Novo switch
        {
            StatusOs.EmAndamento or StatusOs.Pronta => user.IsInRole(nameof(Papel.Tecnico)),
            StatusOs.Entregue or StatusOs.Cancelada => user.IsInRole(nameof(Papel.Atendente)),
            _ => false,
        };
        if (!podeMover) return TypedResults.Forbid();

        var o = await Carregar(db, id);
        if (o is null) return TypedResults.NotFound();
        o.MudarStatus(req.Novo);
        return TypedResults.Ok(await Salvar(o, req.Versao, db));
    }

    static async Task Aplicar(Ordem o, DadosOrdemRequest req, AppDb db)
    {
        o.Cliente = await db.Clientes.FindAsync(req.ClienteId) ?? throw new DomainException("Cliente não encontrado.");
        o.AparelhoTipo = req.AparelhoTipo.Trim();
        o.Marca = req.Marca.Trim();
        o.Modelo = req.Modelo.Trim();
        o.NumeroSerie = string.IsNullOrWhiteSpace(req.NumeroSerie) ? null : req.NumeroSerie.Trim();
        o.Defeito = req.Defeito.Trim();
    }

    /// <summary>Grava só se a OS ainda está na versão que o usuário viu; senão o handler devolve 409.</summary>
    static async Task<OrdemDto> Salvar(Ordem o, uint versao, AppDb db)
    {
        db.Entry(o).Property(x => x.Versao).OriginalValue = versao;
        o.AtualizadaEm = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return OrdemDto.De(o);
    }
}
