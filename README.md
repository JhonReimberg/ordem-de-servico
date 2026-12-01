# Sistema de Ordem de Serviço — assistência técnica (projeto de portfólio)

> Do balcão à entrega: cadastro de clientes com endereço pelo CEP, abertura da OS, diagnóstico com peças e mão de obra, andamento do conserto, entrega com forma de pagamento e impressão da OS em PDF.

[![CI](https://github.com/JhonReimberg/ordem-de-servico/actions/workflows/ci.yml/badge.svg)](https://github.com/JhonReimberg/ordem-de-servico/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-Minimal_APIs-512BD4)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![TypeScript](https://img.shields.io/badge/TypeScript-strict-3178C6?logo=typescript&logoColor=white)
![Testes](https://img.shields.io/badge/testes-61_xUnit_%2B_Testcontainers-2E7D32)

## Tecnologias

<p>
  <img src="https://skillicons.dev/icons?i=cs,dotnet,postgres,react,ts,vite,docker,githubactions" alt="C#, .NET, PostgreSQL, React, TypeScript, Vite, Docker e GitHub Actions" />
</p>

| Camada | Stack |
| --- | --- |
| Backend | C# · ASP.NET Core 10 (Minimal APIs) · EF Core 10 · validação nativa (DataAnnotations) · ProblemDetails |
| Banco de dados | PostgreSQL 17 (migrations EF, concorrência otimista com `xmin`, CHECK constraints) |
| Frontend | React 19 · TypeScript strict · Vite · React Router · CSS próprio (tema claro/escuro) |
| Testes | xUnit · Testcontainers (PostgreSQL real) · WebApplicationFactory |
| Infra | Docker Compose · GitHub Actions |
| Integrações | ViaCEP (endereço pelo CEP) |

| Ordens de serviço | Nova OS (janela) |
| --- | --- |
| ![Lista de ordens de serviço](docs/screenshots/ordens.jpg) | ![Abrir nova OS](docs/screenshots/nova-os.jpg) |
| **Novo cliente com CEP e CPF** | **OS entregue (modo escuro)** |
| ![Cadastro de cliente](docs/screenshots/novo-cliente.jpg) | ![OS entregue no modo escuro](docs/screenshots/modo-escuro.jpg) |

> Os nomes, telefones e documentos que aparecem nas imagens são fictícios.

## Funcionalidades

- **Clientes**: cadastro e edição em janela, busca por nome, telefone ou CPF/CNPJ (com ou sem pontuação). Cliente com OS não pode ser excluído.
  - **CPF ou CNPJ** escolhido num botão (começa em CPF), com máscara `000.000.000-00` / `00.000.000/0000-00` e validação dos dígitos verificadores. O banco guarda só os números.
  - **Endereço pelo CEP**: digite o CEP e rua, bairro, cidade e UF se preenchem sozinhos (ViaCEP).
- **Ordens de serviço**: abertas numa janela, com busca de cliente que já seleciona o primeiro resultado e botão para cadastrar um cliente novo sem sair da OS. Número sequencial (`OS-000001`), dados do aparelho, defeito relatado, laudo e técnico responsável.
- **Orçamento**: peças (quantidade × valor unitário) + mão de obra; o total é sempre calculado no servidor, em `decimal`.
- **Entrega**: registra a forma de pagamento (dinheiro, PIX, débito ou crédito), quem atendeu e o dia da entrega (nunca no futuro nem antes da abertura).
- **Tema claro e escuro**, com a escolha salva no navegador.
- **Status** com transições controladas:

  ```
  Aberta → Em andamento → Pronta → Entregue
     ↓           ↓           ↓ (volta para a bancada)
  Cancelada   Cancelada   Cancelada / Em andamento
  ```

  Entregue e Cancelada são finais: a OS não pode mais ser alterada.
- **Usuários e papéis**:

  | Ação | Admin | Atendente | Técnico |
  |---|:-:|:-:|:-:|
  | Ver clientes e OS | ✓ | ✓ | ✓ |
  | Cadastrar/editar cliente, abrir e corrigir OS | ✓ | ✓ | |
  | Diagnóstico, peças, iniciar conserto, marcar pronta | ✓ | | ✓ |
  | Entregar e cancelar OS | ✓ | ✓ | |
  | Excluir cliente, gerenciar usuários | ✓ | | |

- **Impressão / PDF**: a própria tela da OS tem layout de impressão (A4, com linhas de assinatura). Use "Imprimir / PDF" e escolha "Salvar como PDF".

## Decisões técnicas

- **Login por cookie HttpOnly** (`SameSite=Strict`), com a API na mesma origem do site (proxy `/api`). Nenhum token fica acessível ao JavaScript, e não há CORS.
- **Sessão derrubada na hora**: desativar um usuário, trocar o papel ou a senha invalida os cookies dele já na próxima requisição.
- **Login resistente a abuso**: mensagem única para e-mail ou senha errados, tempo de resposta igual com e sem conta, limite por IP de conexão (padrão 5 tentativas por minuto, `RateLimit:LoginPorMinuto`) e limite de senhas erradas por e-mail (padrão 10 a cada 15 min, `RateLimit:LoginPorEmail`; login certo não conta). Passado o limite, a API responde `429` com `Retry-After: 900`, inclusive para e-mail inexistente, então o bloqueio não revela quais contas existem. O contador fica em memória, por instância. Em produção atrás de proxy reverso, configure `UseForwardedHeaders` com o proxy conhecido, senão todos compartilham o mesmo limite por IP.
- **Concorrência otimista** com o `xmin` do PostgreSQL: se duas pessoas editam a mesma OS, a segunda recebe `409` em vez de sobrescrever a primeira.
- **Erros padronizados** em ProblemDetails: `400` validação, `401/403` acesso, `409` conflito (versão desatualizada, e-mail duplicado, cliente com OS, último Admin, gravações simultâneas), `422` regra da OS (transição inválida, OS fechada, técnico inválido, centavos fracionados).
- **Um projeto só no backend**: endpoints usam o `DbContext` direto, e as regras ficam na entidade `Ordem` (`MudarStatus`, `Entregar`, `Total`), testadas sem banco. O status só muda por esses métodos (setter privado), então nenhuma tela ou endpoint consegue pular a tabela de transições.

## Como rodar

Requisitos: .NET SDK 10, Node 24, Docker.

```bash
# 1. Banco
cp .env.example .env              # defina POSTGRES_PASSWORD
docker compose up -d

# 2. API (http://localhost:5080)
cd backend/OrdemServico.Api
cp appsettings.Development.example.json appsettings.Development.json
# edite a senha do banco e o e-mail/senha do primeiro Admin
dotnet run

# 3. Site (http://localhost:5173), em outro terminal, a partir da raiz do repositório
cd frontend
npm install
npm run dev
```

Na primeira execução a API cria as tabelas e o usuário Admin com o e-mail e a senha de `appsettings.Development.json`. Os demais usuários são criados pela tela **Usuários**.

Acesse por `http://localhost` (não pelo IP da rede): o cookie de login é `SameSite=Strict`.

## Testes

```bash
(cd backend && dotnet test)                      # precisa do Docker rodando (Testcontainers)
(cd frontend && npm run lint && npm run build)
```

Os testes cobrem a tabela de transições de status, a entrega (pagamento, atendente, data no futuro recusada), o cálculo do total (na entidade e na listagem em SQL), login e logout, limite de senhas erradas por e-mail, a matriz de permissões por papel, sessão derrubada ao desativar usuário ou trocar papel/senha, último Admin protegido, e-mail duplicado, CPF/CNPJ válidos e inválidos, validação (incluindo papel numérico e paginação), busca, conflito de versão, troca de itens, numeração sequencial e exclusão bloqueada.

## Licença

MIT
