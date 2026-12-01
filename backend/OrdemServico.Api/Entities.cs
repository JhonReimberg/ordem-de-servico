namespace OrdemServico.Api;

public enum Papel { Admin, Atendente, Tecnico }

public enum StatusOs { Aberta, EmAndamento, Pronta, Entregue, Cancelada }

public enum FormaPagamento { Dinheiro, Pix, CartaoDebito, CartaoCredito }

/// <summary>Regra de negócio violada; vira 422 com a mensagem para o usuário.</summary>
public class DomainException(string message) : Exception(message);

public class Usuario
{
    public int Id { get; set; }
    public required string Nome { get; set; }
    public required string Email { get; set; }
    public string SenhaHash { get; set; } = "";
    public Papel Papel { get; set; }
    public bool Ativo { get; set; } = true;
    /// <summary>Muda quando papel, senha ou status mudam: derruba os cookies de login antigos.</summary>
    public Guid Carimbo { get; set; } = Guid.NewGuid();
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}

public class Cliente
{
    public int Id { get; set; }
    public required string Nome { get; set; }
    public required string Telefone { get; set; }
    public string? Email { get; set; }
    /// <summary>CPF (11) ou CNPJ (14), só dígitos.</summary>
    public string? Documento { get; set; }
    /// <summary>Só dígitos (8).</summary>
    public string? Cep { get; set; }
    public string? Logradouro { get; set; }
    public string? Numero { get; set; }
    public string? Complemento { get; set; }
    public string? Bairro { get; set; }
    public string? Cidade { get; set; }
    public string? Uf { get; set; }
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}

public class ItemPeca
{
    public int Id { get; set; }
    public int OrdemId { get; set; }
    public required string Descricao { get; set; }
    public int Quantidade { get; set; }
    public decimal ValorUnitario { get; set; }
}

public class Ordem
{
    static readonly Dictionary<StatusOs, StatusOs[]> Permitidas = new()
    {
        [StatusOs.Aberta] = [StatusOs.EmAndamento, StatusOs.Cancelada],
        [StatusOs.EmAndamento] = [StatusOs.Pronta, StatusOs.Cancelada],
        // Volta para a bancada se o conserto falhar no teste final.
        [StatusOs.Pronta] = [StatusOs.Entregue, StatusOs.EmAndamento, StatusOs.Cancelada],
        [StatusOs.Entregue] = [],
        [StatusOs.Cancelada] = [],
    };

    public int Id { get; set; }
    public long Numero { get; set; }
    public int ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public required string AparelhoTipo { get; set; }
    public required string Marca { get; set; }
    public required string Modelo { get; set; }
    public string? NumeroSerie { get; set; }
    public required string Defeito { get; set; }
    public string? Laudo { get; set; }
    public int? TecnicoId { get; set; }
    public Usuario? Tecnico { get; set; }
    /// <summary>Só muda por MudarStatus, que aplica a tabela de transições.</summary>
    public StatusOs Status { get; private set; } = StatusOs.Aberta;
    public decimal MaoDeObra { get; set; }
    public List<ItemPeca> Itens { get; set; } = [];
    public DateTime CriadaEm { get; set; } = DateTime.UtcNow;
    public DateTime AtualizadaEm { get; set; } = DateTime.UtcNow;
    public DateTime? EntregueEm { get; private set; }
    public FormaPagamento? FormaPagamento { get; private set; }
    public int? EntreguePorId { get; private set; }
    public Usuario? EntreguePor { get; private set; }
    /// <summary>xmin do Postgres: o cliente devolve o valor que leu, e a gravação falha (409) se outro usuário mudou a OS.</summary>
    public uint Versao { get; set; }

    public decimal Total => MaoDeObra + Itens.Sum(i => i.Quantidade * i.ValorUnitario);

    public bool Fechada => Status is StatusOs.Entregue or StatusOs.Cancelada;

    public static bool PodeIr(StatusOs de, StatusOs para) => Permitidas[de].Contains(para);

    public void MudarStatus(StatusOs novo)
    {
        if (novo == StatusOs.Entregue)
            throw new DomainException("Para entregar, informe a forma de pagamento, quem atendeu e a data.");
        Mover(novo);
    }

    /// <summary>Fecha a OS registrando como foi paga, quem entregou e quando (pode ser um dia anterior, nunca no futuro).</summary>
    public void Entregar(FormaPagamento forma, Usuario atendente, DateTime quando, DateTime agora)
    {
        if (quando > agora.AddMinutes(5)) throw new DomainException("A data de entrega não pode ser no futuro.");
        if (quando < CriadaEm.AddMinutes(-5)) throw new DomainException("A data de entrega não pode ser antes da abertura da OS.");
        Mover(StatusOs.Entregue);
        FormaPagamento = forma;
        EntreguePor = atendente;
        EntreguePorId = atendente.Id;
        EntregueEm = quando;
    }

    void Mover(StatusOs novo)
    {
        if (!PodeIr(Status, novo))
            throw new DomainException($"A OS não pode passar de {Status} para {novo}.");
        Status = novo;
    }

    public void GarantirAberta()
    {
        if (Fechada) throw new DomainException($"A OS está {Status} e não pode mais ser alterada.");
    }
}
