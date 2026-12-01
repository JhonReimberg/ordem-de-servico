using OrdemServico.Api;

namespace OrdemServico.Tests;

/// <summary>Regras puras da OS, sem banco.</summary>
public class RegrasOrdemTests
{
    static readonly HashSet<(StatusOs, StatusOs)> Validas =
    [
        (StatusOs.Aberta, StatusOs.EmAndamento), (StatusOs.Aberta, StatusOs.Cancelada),
        (StatusOs.EmAndamento, StatusOs.Pronta), (StatusOs.EmAndamento, StatusOs.Cancelada),
        (StatusOs.Pronta, StatusOs.Entregue), (StatusOs.Pronta, StatusOs.EmAndamento), (StatusOs.Pronta, StatusOs.Cancelada),
    ];

    public static TheoryData<StatusOs, StatusOs> TodosOsPares()
    {
        var data = new TheoryData<StatusOs, StatusOs>();
        foreach (var de in Enum.GetValues<StatusOs>())
            foreach (var para in Enum.GetValues<StatusOs>())
                data.Add(de, para);
        return data;
    }

    // Caminho válido desde Aberta até cada status (Status só muda por MudarStatus).
    static readonly Dictionary<StatusOs, StatusOs[]> Caminho = new()
    {
        [StatusOs.Aberta] = [],
        [StatusOs.EmAndamento] = [StatusOs.EmAndamento],
        [StatusOs.Pronta] = [StatusOs.EmAndamento, StatusOs.Pronta],
        [StatusOs.Entregue] = [StatusOs.EmAndamento, StatusOs.Pronta, StatusOs.Entregue],
        [StatusOs.Cancelada] = [StatusOs.Cancelada],
    };

    static readonly Usuario Atendente = new() { Id = 7, Nome = "Ana", Email = "ana@os.test", Papel = Papel.Atendente };

    // Entregue só se alcança por Entregar (pede pagamento, atendente e data); o resto por MudarStatus.
    static void Ir(Ordem os, StatusOs para)
    {
        if (para == StatusOs.Entregue) os.Entregar(FormaPagamento.Pix, Atendente, DateTime.UtcNow, DateTime.UtcNow);
        else os.MudarStatus(para);
    }

    static Ordem NovaOrdem(StatusOs status = StatusOs.Aberta)
    {
        var os = new Ordem { AparelhoTipo = "Celular", Marca = "X", Modelo = "Y", Defeito = "Z" };
        foreach (var passo in Caminho[status]) Ir(os, passo);
        return os;
    }

    [Theory]
    [MemberData(nameof(TodosOsPares))]
    public void Transicoes_seguem_a_tabela(StatusOs de, StatusOs para)
    {
        var os = NovaOrdem(de);
        if (Validas.Contains((de, para)))
        {
            Ir(os, para);
            Assert.Equal(para, os.Status);
        }
        else
        {
            Assert.Throws<DomainException>(() => Ir(os, para));
            Assert.Equal(de, os.Status);
        }
    }

    [Fact]
    public void Entregar_registra_pagamento_atendente_e_data()
    {
        var os = NovaOrdem(StatusOs.Pronta);
        var quando = DateTime.UtcNow;
        os.Entregar(FormaPagamento.Dinheiro, Atendente, quando, quando);
        Assert.Equal(quando, os.EntregueEm);
        Assert.Equal(FormaPagamento.Dinheiro, os.FormaPagamento);
        Assert.Equal(Atendente.Id, os.EntreguePorId);
        Assert.True(os.Fechada);
    }

    [Fact]
    public void Entrega_no_futuro_ou_antes_da_abertura_e_recusada()
    {
        var os = NovaOrdem(StatusOs.Pronta);
        var agora = DateTime.UtcNow;
        Assert.Throws<DomainException>(() => os.Entregar(FormaPagamento.Pix, Atendente, agora.AddDays(1), agora));
        Assert.Throws<DomainException>(() => os.Entregar(FormaPagamento.Pix, Atendente, os.CriadaEm.AddDays(-1), agora));
        Assert.Equal(StatusOs.Pronta, os.Status);
        Assert.Null(os.FormaPagamento);
    }

    [Fact]
    public void Mudar_status_para_entregue_sem_os_dados_e_recusado()
    {
        var os = NovaOrdem(StatusOs.Pronta);
        Assert.Throws<DomainException>(() => os.MudarStatus(StatusOs.Entregue));
    }

    [Fact]
    public void Total_soma_pecas_e_mao_de_obra_sem_erro_de_arredondamento()
    {
        var os = NovaOrdem();
        os.MaoDeObra = 50.00m;
        os.Itens.Add(new ItemPeca { Descricao = "Tela", Quantidade = 2, ValorUnitario = 10.25m });
        os.Itens.Add(new ItemPeca { Descricao = "Parafuso", Quantidade = 3, ValorUnitario = 0.10m });
        Assert.Equal(70.80m, os.Total);
    }
}
