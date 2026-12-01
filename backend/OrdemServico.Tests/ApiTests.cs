using System.Net;
using System.Net.Http.Json;
using OrdemServico.Api;
using OrdemServico.Api.Endpoints;

namespace OrdemServico.Tests;

[Collection("api")]
public class ApiTests(ApiFactory api)
{
    static async Task<T> Ler<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(ApiFactory.Json))!;
    }

    static Task<HttpResponseMessage> Enviar<T>(HttpClient c, HttpMethod metodo, string url, T corpo) =>
        c.SendAsync(new HttpRequestMessage(metodo, url) { Content = JsonContent.Create(corpo, options: ApiFactory.Json) });

    async Task<(HttpClient balcao, OrdemDto os)> AbrirOs()
    {
        var balcao = await api.Entrar(ApiFactory.Atendente);
        var cliente = await Ler<ClienteDto>(await balcao.PostAsJsonAsync("/api/clientes",
            new ClienteRequest("Maria Souza", "(19) 99999-0000", null, null)));
        var os = await Ler<OrdemDto>(await balcao.PostAsJsonAsync("/api/ordens",
            new DadosOrdemRequest(cliente.Id, "Celular", "Samsung", "A32", null, "Tela trincada")));
        return (balcao, os);
    }

    // ---- Login e permissões ----

    [Fact]
    public async Task Sem_login_responde_401_e_nao_redireciona()
    {
        var res = await api.CreateClient().GetAsync("/api/ordens");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Theory]
    [InlineData(ApiFactory.Admin, "senha-errada")]
    [InlineData("ninguem@os.test", ApiFactory.Senha)]
    public async Task Login_invalido_da_a_mesma_resposta(string email, string senha)
    {
        var res = await api.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, senha });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Contains("E-mail ou senha inválidos", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Senhas_erradas_bloqueiam_so_aquele_email()
    {
        var admin = await api.Entrar(ApiFactory.Admin);
        var email = $"alvo-{Guid.NewGuid():N}@os.test";
        await Ler<UsuarioDto>(await admin.PostAsJsonAsync("/api/usuarios",
            new CriarUsuarioRequest("Alvo", email, ApiFactory.Senha, Papel.Atendente), ApiFactory.Json));
        var c = api.CreateClient();
        Task<HttpResponseMessage> Login(string senha) => c.PostAsJsonAsync("/api/auth/login", new { email, senha });

        // Login certo não gasta o limite: dá para entrar várias vezes seguidas.
        for (var i = 0; i < ApiFactory.LimitePorEmail + 1; i++)
            Assert.Equal(HttpStatusCode.OK, (await Login(ApiFactory.Senha)).StatusCode);

        for (var i = 0; i < ApiFactory.LimitePorEmail; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Login("errada")).StatusCode);

        // Bloqueado até para a senha certa, com Retry-After; outro e-mail segue normal.
        var bloqueado = await Login(ApiFactory.Senha);
        Assert.Equal(HttpStatusCode.TooManyRequests, bloqueado.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(900), bloqueado.Headers.RetryAfter!.Delta);
        Assert.Contains("Aguarde 15 minutos", await bloqueado.Content.ReadAsStringAsync());
        await api.Entrar(ApiFactory.Atendente);

        // E-mail que não existe bloqueia do mesmo jeito: o 429 não revela quais contas existem.
        var fantasma = $"fantasma-{Guid.NewGuid():N}@os.test";
        for (var i = 0; i < ApiFactory.LimitePorEmail; i++)
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await c.PostAsJsonAsync("/api/auth/login", new { email = fantasma, senha = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await c.PostAsJsonAsync("/api/auth/login", new { email = fantasma, senha = "x" })).StatusCode);
    }

    [Fact]
    public async Task Login_e_me_devolvem_o_papel()
    {
        var c = await api.Entrar(ApiFactory.Tecnico);
        var me = await Ler<UsuarioDto>(await c.GetAsync("/api/auth/me"));
        Assert.Equal(Papel.Tecnico, me.Papel);

        await c.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Tecnico_nao_gerencia_usuarios_nem_abre_os()
    {
        var c = await api.Entrar(ApiFactory.Tecnico);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/usuarios")).StatusCode);
        var res = await c.PostAsJsonAsync("/api/ordens", new DadosOrdemRequest(1, "Celular", "X", "Y", null, "Z"));
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Usuario_desativado_perde_a_sessao_na_hora()
    {
        var admin = await api.Entrar(ApiFactory.Admin);
        var email = $"temp-{Guid.NewGuid():N}@os.test";
        var novo = await Ler<UsuarioDto>(await admin.PostAsJsonAsync("/api/usuarios",
            new CriarUsuarioRequest("Temp", email, ApiFactory.Senha, Papel.Atendente), ApiFactory.Json));

        var sessao = await api.Entrar(email);
        Assert.Equal(HttpStatusCode.OK, (await sessao.GetAsync("/api/auth/me")).StatusCode);

        await Ler<UsuarioDto>(await Enviar(admin, HttpMethod.Put, $"/api/usuarios/{novo.Id}",
            new AlterarUsuarioRequest("Temp", Papel.Atendente, Ativo: false, Senha: null)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await sessao.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Ultimo_admin_nao_pode_ser_rebaixado()
    {
        var admin = await api.Entrar(ApiFactory.Admin);
        var me = await Ler<UsuarioDto>(await admin.GetAsync("/api/auth/me"));
        var res = await Enviar(admin, HttpMethod.Put, $"/api/usuarios/{me.Id}",
            new AlterarUsuarioRequest(me.Nome, Papel.Atendente, Ativo: true, Senha: null));
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Troca_de_papel_ou_senha_derruba_a_sessao(bool trocaSenha)
    {
        var admin = await api.Entrar(ApiFactory.Admin);
        var email = $"temp-{Guid.NewGuid():N}@os.test";
        var novo = await Ler<UsuarioDto>(await admin.PostAsJsonAsync("/api/usuarios",
            new CriarUsuarioRequest("Temp", email, ApiFactory.Senha, Papel.Atendente), ApiFactory.Json));
        var sessao = await api.Entrar(email);

        // Usuário continua ativo: só a rotação do carimbo pode derrubar a sessão.
        var req = trocaSenha
            ? new AlterarUsuarioRequest("Temp", Papel.Atendente, Ativo: true, Senha: "Outra-Senha-456")
            : new AlterarUsuarioRequest("Temp", Papel.Tecnico, Ativo: true, Senha: null);
        await Ler<UsuarioDto>(await Enviar(admin, HttpMethod.Put, $"/api/usuarios/{novo.Id}", req));
        Assert.Equal(HttpStatusCode.Unauthorized, (await sessao.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Email_duplicado_da_409_mesmo_com_maiusculas()
    {
        var admin = await api.Entrar(ApiFactory.Admin);
        var email = $"dup-{Guid.NewGuid():N}@os.test";
        await Ler<UsuarioDto>(await admin.PostAsJsonAsync("/api/usuarios",
            new CriarUsuarioRequest("A", email, ApiFactory.Senha, Papel.Atendente), ApiFactory.Json));
        var res = await admin.PostAsJsonAsync("/api/usuarios",
            new CriarUsuarioRequest("B", $"  {email.ToUpperInvariant()} ", ApiFactory.Senha, Papel.Atendente), ApiFactory.Json);
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Matriz_de_permissoes_nega_o_que_o_papel_nao_pode()
    {
        var (atendente, os) = await AbrirOs();
        var tecnico = await api.Entrar(ApiFactory.Tecnico);
        var cliente = new ClienteRequest("X", "1", null, null);
        var diagnostico = new DiagnosticoRequest(os.Versao, null, null, 0m, []);
        var dados = new AlterarOrdemRequest(os.Versao, new DadosOrdemRequest(os.Cliente.Id, "Celular", "X", "Y", null, "Z"));

        (HttpClient quem, HttpMethod metodo, string url, object? corpo)[] negados =
        [
            (atendente, HttpMethod.Put, $"/api/ordens/{os.Id}/diagnostico", diagnostico),
            (atendente, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.EmAndamento)),
            (atendente, HttpMethod.Delete, $"/api/clientes/{os.Cliente.Id}", null),
            (atendente, HttpMethod.Post, "/api/usuarios", new CriarUsuarioRequest("X", "x2@os.test", ApiFactory.Senha, Papel.Admin)),
            (tecnico, HttpMethod.Post, "/api/clientes", cliente),
            (tecnico, HttpMethod.Put, $"/api/clientes/{os.Cliente.Id}", cliente),
            (tecnico, HttpMethod.Put, $"/api/ordens/{os.Id}", dados),
            (tecnico, HttpMethod.Delete, $"/api/clientes/{os.Cliente.Id}", null),
            (tecnico, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.Cancelada)),
        ];
        foreach (var (quem, metodo, url, corpo) in negados)
        {
            var res = corpo is null ? await quem.SendAsync(new(metodo, url)) : await Enviar(quem, metodo, url, corpo);
            Assert.True(res.StatusCode == HttpStatusCode.Forbidden, $"{metodo} {url} deu {(int)res.StatusCode}");
        }
    }

    // ---- Validação ----

    [Fact]
    public async Task Cliente_sem_nome_da_400_com_o_campo()
    {
        var c = await api.Entrar(ApiFactory.Atendente);
        var res = await c.PostAsJsonAsync("/api/clientes", new ClienteRequest("", "123", "nao-e-email", null));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var corpo = await res.Content.ReadAsStringAsync();
        Assert.Contains("Nome", corpo);
        Assert.Contains("Email", corpo);
    }

    [Theory]
    [InlineData("529.982.247-25", "52998224725")]
    [InlineData("11.222.333/0001-81", "11222333000181")]
    public async Task Cpf_e_cnpj_validos_sao_gravados_so_com_digitos(string digitado, string gravado)
    {
        var c = await api.Entrar(ApiFactory.Atendente);
        var cliente = await Ler<ClienteDto>(await c.PostAsJsonAsync("/api/clientes", new ClienteRequest(
            "Doc", "1", null, digitado, "13400-000", "Rua das Flores", "100", null, "Centro", "Piracicaba", "sp")));
        Assert.Equal(gravado, cliente.Documento);
        Assert.Equal("13400000", cliente.Cep);
        Assert.Equal("SP", cliente.Uf);
        // A busca acha pelo documento digitado com pontuação.
        var achados = await Ler<List<ClienteDto>>(await c.GetAsync($"/api/clientes?busca={Uri.EscapeDataString(digitado[..7])}"));
        Assert.Contains(achados, x => x.Id == cliente.Id);
    }

    [Theory]
    [InlineData("529.982.247-24")]
    [InlineData("111.111.111-11")]
    [InlineData("11.222.333/0001-80")]
    [InlineData("1234")]
    public async Task Documento_invalido_da_422(string documento)
    {
        var c = await api.Entrar(ApiFactory.Atendente);
        var res = await c.PostAsJsonAsync("/api/clientes", new ClienteRequest("Doc", "1", null, documento));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
    }

    [Theory]
    [InlineData(99)]
    [InlineData("99")]
    public async Task Papel_numerico_e_recusado(object papel)
    {
        var admin = await api.Entrar(ApiFactory.Admin);
        var res = await admin.PostAsJsonAsync("/api/usuarios",
            new { nome = "X", email = "x@os.test", senha = ApiFactory.Senha, papel });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Pagina_enorme_nao_quebra()
    {
        var c = await api.Entrar(ApiFactory.Atendente);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/clientes?pagina={int.MaxValue}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/ordens?pagina={int.MaxValue}")).StatusCode);
    }

    // ---- Ordem de serviço ----

    [Fact]
    public async Task Fluxo_completo_do_balcao_a_entrega()
    {
        var (balcao, os) = await AbrirOs();
        Assert.Equal(StatusOs.Aberta, os.Status);
        Assert.True(os.Numero > 0);

        var tecnico = await api.Entrar(ApiFactory.Tecnico);
        var tecnicos = await Ler<List<PessoaDto>>(await tecnico.GetAsync("/api/tecnicos"));
        os = await Ler<OrdemDto>(await Enviar(tecnico, HttpMethod.Put, $"/api/ordens/{os.Id}/diagnostico",
            new DiagnosticoRequest(os.Versao, "Display quebrado", tecnicos[0].Id, 50.00m,
                [new("Tela", 2, 10.25m), new("Parafuso", 3, 0.10m)])));
        Assert.Equal(70.80m, os.Total);
        Assert.Equal(2, os.Itens.Count);
        // O total da lista é calculado em SQL; tem de bater com o do detalhe.
        var lista = await Ler<List<OrdemResumoDto>>(await balcao.GetAsync($"/api/ordens?busca={os.Numero}"));
        Assert.Equal(70.80m, Assert.Single(lista, o => o.Id == os.Id).Total);

        os = await Ler<OrdemDto>(await Enviar(tecnico, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.EmAndamento)));

        // O balcão não marca como pronta; o técnico não entrega.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Enviar(balcao, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.Pronta))).StatusCode);
        os = await Ler<OrdemDto>(await Enviar(tecnico, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.Pronta)));
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Enviar(tecnico, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.Entregue))).StatusCode);

        // Entregar exige pagamento, atendente e data: pelo status simples é recusado.
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await Enviar(balcao, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.Entregue))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Enviar(tecnico, HttpMethod.Post, $"/api/ordens/{os.Id}/entrega", new EntregaRequest(os.Versao, FormaPagamento.Pix, 1, DateTimeOffset.UtcNow))).StatusCode);

        var eu = await Ler<UsuarioDto>(await balcao.GetAsync("/api/auth/me"));
        Assert.Contains(await Ler<List<PessoaDto>>(await balcao.GetAsync("/api/atendentes")), p => p.Id == eu.Id);
        var umMinutoAtras = DateTimeOffset.Now.AddMinutes(-1);
        os = await Ler<OrdemDto>(await Enviar(balcao, HttpMethod.Post, $"/api/ordens/{os.Id}/entrega",
            new EntregaRequest(os.Versao, FormaPagamento.CartaoCredito, eu.Id, umMinutoAtras)));
        Assert.Equal(StatusOs.Entregue, os.Status);
        Assert.Equal(FormaPagamento.CartaoCredito, os.FormaPagamento);
        Assert.Equal(eu.Id, os.EntreguePor!.Id);
        Assert.Equal(umMinutoAtras.UtcDateTime, os.EntregueEm!.Value, TimeSpan.FromMilliseconds(1));

        // Entregue é final: não aceita mais diagnóstico.
        var res = await Enviar(tecnico, HttpMethod.Put, $"/api/ordens/{os.Id}/diagnostico",
            new DiagnosticoRequest(os.Versao, null, null, 0m, []));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
    }

    [Fact]
    public async Task Entrega_com_tecnico_como_atendente_ou_data_futura_da_422()
    {
        var (balcao, os) = await AbrirOs();
        var tecnico = await api.Entrar(ApiFactory.Tecnico);
        os = await Ler<OrdemDto>(await Enviar(tecnico, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.EmAndamento)));
        os = await Ler<OrdemDto>(await Enviar(tecnico, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.Pronta)));
        var idTecnico = (await Ler<List<PessoaDto>>(await balcao.GetAsync("/api/tecnicos")))[0].Id;
        var eu = await Ler<UsuarioDto>(await balcao.GetAsync("/api/auth/me"));
        var url = $"/api/ordens/{os.Id}/entrega";

        var comTecnico = await Enviar(balcao, HttpMethod.Post, url, new EntregaRequest(os.Versao, FormaPagamento.Dinheiro, idTecnico, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, comTecnico.StatusCode);
        var noFuturo = await Enviar(balcao, HttpMethod.Post, url, new EntregaRequest(os.Versao, FormaPagamento.Dinheiro, eu.Id, DateTimeOffset.UtcNow.AddDays(2)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noFuturo.StatusCode);
    }

    [Fact]
    public async Task Transicao_invalida_da_422()
    {
        var (balcao, os) = await AbrirOs();
        var res = await Enviar(balcao, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(os.Versao, StatusOs.Entregue));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
    }

    [Fact]
    public async Task Versao_antiga_da_409_e_nao_sobrescreve()
    {
        var (balcao, os) = await AbrirOs();
        var dados = new DadosOrdemRequest(os.Cliente.Id, "Celular", "Samsung", "A52", null, "Tela trincada");
        await Ler<OrdemDto>(await Enviar(balcao, HttpMethod.Put, $"/api/ordens/{os.Id}", new AlterarOrdemRequest(os.Versao, dados)));

        var res = await Enviar(balcao, HttpMethod.Put, $"/api/ordens/{os.Id}",
            new AlterarOrdemRequest(os.Versao, dados with { Modelo = "S20" }));
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal("A52", (await Ler<OrdemDto>(await balcao.GetAsync($"/api/ordens/{os.Id}"))).Modelo);
    }

    [Fact]
    public async Task Item_com_quantidade_zero_ou_centavo_fracionado_e_recusado()
    {
        var (_, os) = await AbrirOs();
        var tecnico = await api.Entrar(ApiFactory.Tecnico);
        var url = $"/api/ordens/{os.Id}/diagnostico";

        var zero = await Enviar(tecnico, HttpMethod.Put, url, new DiagnosticoRequest(os.Versao, null, null, 0m, [new("Tela", 0, 10m)]));
        Assert.Equal(HttpStatusCode.BadRequest, zero.StatusCode);

        var fracionado = await Enviar(tecnico, HttpMethod.Put, url, new DiagnosticoRequest(os.Versao, null, null, 10.005m, []));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, fracionado.StatusCode);
    }

    [Fact]
    public async Task Novo_diagnostico_substitui_itens_e_versao_velha_no_status_da_409()
    {
        var (_, os) = await AbrirOs();
        var tecnico = await api.Entrar(ApiFactory.Tecnico);
        var url = $"/api/ordens/{os.Id}/diagnostico";
        var v1 = await Ler<OrdemDto>(await Enviar(tecnico, HttpMethod.Put, url,
            new DiagnosticoRequest(os.Versao, null, null, 0m, [new("A", 1, 1m), new("B", 1, 1m)])));
        var v2 = await Ler<OrdemDto>(await Enviar(tecnico, HttpMethod.Put, url,
            new DiagnosticoRequest(v1.Versao, null, null, 0m, [new("C", 1, 5m)])));
        Assert.Equal("C", Assert.Single(v2.Itens).Descricao);

        var res = await Enviar(tecnico, HttpMethod.Post, $"/api/ordens/{os.Id}/status", new StatusRequest(v1.Versao, StatusOs.EmAndamento));
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Os_com_tecnico_desativado_ainda_aceita_diagnostico()
    {
        var admin = await api.Entrar(ApiFactory.Admin);
        var email = $"tec-{Guid.NewGuid():N}@os.test";
        var tec = await Ler<UsuarioDto>(await admin.PostAsJsonAsync("/api/usuarios",
            new CriarUsuarioRequest("Tec", email, ApiFactory.Senha, Papel.Tecnico), ApiFactory.Json));
        var (_, os) = await AbrirOs();
        var url = $"/api/ordens/{os.Id}/diagnostico";
        os = await Ler<OrdemDto>(await Enviar(admin, HttpMethod.Put, url, new DiagnosticoRequest(os.Versao, null, tec.Id, 0m, [])));

        await Ler<UsuarioDto>(await Enviar(admin, HttpMethod.Put, $"/api/usuarios/{tec.Id}",
            new AlterarUsuarioRequest("Tec", Papel.Tecnico, Ativo: false, Senha: null)));
        os = await Ler<OrdemDto>(await Enviar(admin, HttpMethod.Put, url, new DiagnosticoRequest(os.Versao, "ok", tec.Id, 10m, [])));
        Assert.Equal(tec.Id, os.Tecnico!.Id);

        // Mas não dá para escolher um técnico inativo numa OS que não era dele.
        var (_, outra) = await AbrirOs();
        var res = await Enviar(admin, HttpMethod.Put, $"/api/ordens/{outra.Id}/diagnostico", new DiagnosticoRequest(outra.Versao, null, tec.Id, 0m, []));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
    }

    [Fact]
    public async Task Numero_da_os_e_sequencial()
    {
        var (_, a) = await AbrirOs();
        var (_, b) = await AbrirOs();
        Assert.True(b.Numero > a.Numero);
    }

    [Fact]
    public async Task Cliente_com_os_nao_pode_ser_excluido()
    {
        var (_, os) = await AbrirOs();
        var admin = await api.Entrar(ApiFactory.Admin);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/clientes/{os.Cliente.Id}")).StatusCode);
    }

    [Fact]
    public async Task Busca_encontra_por_numero_e_por_cliente()
    {
        var (balcao, os) = await AbrirOs();
        var porNumero = await Ler<List<OrdemResumoDto>>(await balcao.GetAsync($"/api/ordens?busca={os.Numero}"));
        Assert.Contains(porNumero, o => o.Id == os.Id);
        var porStatus = await Ler<List<OrdemResumoDto>>(await balcao.GetAsync("/api/ordens?status=Aberta&busca=maria"));
        Assert.Contains(porStatus, o => o.Id == os.Id);
    }
}
