# 🛠️ Guia de Desenvolvimento: Fluxo de Trabalho e SDD (.NET)

Este repositório adota a metodologia **Spec-Driven Development (SDD)** combinada com governança assistida por IA. O objetivo é garantir rastreabilidade, padronização de contratos de API e integridade técnica antes de qualquer código de produção ser escrito.

---

## 1. Setup Inicial Obrigatório (Configuração de Hooks)

Por questões de segurança padrão do Git, automações locais de hooks não são ativadas sozinhas após o clone.

Logo após clonar o repositório, abra o terminal na raiz do projeto e execute uma única vez:

```bash
git config core.hooksPath scripts/hooks
```

> **Por que isso é necessário?**  
> Esse comando vincula o script de `pre-push` do repositório ao seu Git local. Ele assegura que ninguém envie código se a suíte de testes falhar (`dotnet test`) ou se o relatório de estado (`docs/PROJECT_STATE.md`) não tiver sido atualizado.

---

## 2. Entendendo o Ciclo de Vida do SDD

Nenhum endpoint, serviço ou entidade de banco deve ser criado sem uma especificação prévia. O ciclo de trabalho é composto por três etapas:

1. **Início (`resume-session`):** Resgate o estado atual em `docs/PROJECT_STATE.md`, defina o escopo da tarefa e gere a especificação técnica em `docs/specs/in-progress/US-[ID]-[nome].md` usando o template oficial.
2. **Implementação (`implement-spec`):** O código é implementado respeitando a ordem: Contratos (DTOs/Records) $\rightarrow$ Validações/Regras de Domínio $\rightarrow$ Endpoints/Controllers $\rightarrow$ Testes unitários/integração.
3. **Fechamento (`save-session`):** Após validação via `dotnet test`, a especificação é movida para `docs/specs/completed/`, o arquivo `docs/PROJECT_STATE.md` é atualizado e um commit semântico é gerado.

---

## 3. Como Operar o Fluxo no Seu Editor

### Opção A: Utilizando o Cursor (Recomendado)

O Cursor já possui regras modulares integradas em `.cursor/rules/`. Você só precisa invocar os prompts no chat da IDE:

1. **Iniciar uma tarefa:**  
   Abra o chat (`Ctrl + L` ou `Cmd + L`) e envie:
   ```text
   @resume-session.md Quero implementar a história [ID-US] com o objetivo de [descrever brevemente o escopo].
   ```
2. **Implementar o código:**  
   Com a especificação aprovada em `docs/specs/in-progress/`, envie:
   ```text
   @implement-spec.md
   ```
3. **Encerrar e consolidar a memória:**  
   Após os testes passarem, envie:
   ```text
   @save-session.md
   ```

---

### Opção B: Utilizando VS Code, Visual Studio, JetBrains Rider ou Outras IAs

Se você utiliza outro editor ou assistentes externos (Claude Web, ChatGPT, GitHub Copilot, Gemini):

1. **Início da Sessão:**
   - Abra o arquivo `docs/prompts/resume-session.md`.
   - Copie o conteúdo e envie ao seu assistente de IA junto com o conteúdo de `docs/PROJECT_STATE.md`.
   - Solicite a criação da especificação técnica baseada em `docs/specs/templates/spec-template.md`.
   - Salve o arquivo gerado dentro de `docs/specs/in-progress/US-[ID]-[nome].md`.

2. **Implementação:**
   - Abra o arquivo `docs/prompts/implement-spec.md` e envie o conteúdo da sua spec ativa ao assistente de IA.
   - Implemente o código C# respeitando o checklist da spec.
   - Execute a suíte de testes no terminal:
     ```bash
     dotnet test --verbosity normal
     ```
   - Só avance quando todos os testes passarem sem erros.

3. **Fechamento da Sessão:**
   - Abra o arquivo `docs/prompts/save-session.md`.
   - Mova a spec de `docs/specs/in-progress/` para `docs/specs/completed/` e altere o cabeçalho para `Status: Completed`.
   - Abra `docs/PROJECT_STATE.md`, adicione a entrega em **Últimas Entregas Concluídas** e atualize as **Tarefas em Andamento**.
   - Crie o commit semântico e envie:
     ```bash
     git add .
     git commit -m "feat(api): implementa contratos e endpoints da US-[ID]"
     git push origin [sua-branch]
     ```

---

## 4. Executando a API Localmente

Pré-requisito: **.NET SDK 10** (a versão é fixada em `global.json`).

```bash
dotnet tool restore                              # instala o dotnet-ef definido em dotnet-tools.json
dotnet run --project src/VoucherCampaigns.Api    # sobe a API em http://localhost:5026
```

O `.env` fica na raiz do repositório (a pasta do `VoucherCampaigns.slnx`); a API não lê `.env` de nenhuma outra pasta. Sem nenhuma configuração extra, em `Development` a API usa **SQLite** (`src/VoucherCampaigns.Api/vouchercampaigns.db`) e aplica as migrações pendentes na inicialização. Rotas de verificação:

- `GET /health`: estado da aplicação e do banco.
- `GET /api/v1/system/status`: provider ativo, teste de conexão e migrações aplicadas; só o administrador (spec `GH-066`, D-8). O `/health` segue anônimo.
- `POST /api/v1/auth/login` aceita até `Auth:LoginRateLimit:PermitLimit` tentativas (padrão 10) por IP a cada `WindowSeconds` (padrão 60); acima disso, `429 AUTH_LOGIN_RATE_LIMITED` com `Retry-After`. Fora de Development, a API não sobe com a chave JWT de desenvolvimento do `appsettings.Development.json`.

### Autenticação (provisória)

`POST /api/v1/auth/login` devolve um JWT com `sub`, `role` (`analista`, `gestor` ou `administrador`) e `escopoId` (Guid da rede). Envie-o como `Authorization: Bearer <token>`. O administrador da plataforma é global e o token dele não traz `escopoId`. Em Development há três usuários:

| E-mail | Senha | Papel | Rede |
|---|---|---|---|
| `analista@empresa.com` | `Senha123` | `analista` | Supermercados Norte |
| `gestor@empresa.com` | `Senha123` | `gestor` | Supermercados Norte |
| `admin@empresa.com` | `Senha123` | `administrador` | — (todas) |

### Hierarquia e catálogo

- `/api/v1/networks`, `/regions` e `/establishments`: só o **administrador** cadastra, altera e inativa (PR-15). Analista e gestor consultam a própria rede.
- O canal é atributo da loja (PR-11): `POST` e `PUT` de `/establishments` recebem `"channels": ["Physical", "Virtual"]` (um ou os dois).
- `/api/v1/categories` e `/products`: todos os papéis consultam; só o **administrador** cadastra, altera e inativa (o catálogo é global).
- `DELETE` inativa o registro e desce em cascata (rede → regiões → lojas; categoria → produtos).
- Documento OpenAPI em Development: `GET /openapi/v1.json`.

Fora de Development, defina `Auth__Jwt__SigningKey` (mínimo de 32 caracteres); sem ela a API não inicia. Os erros seguem `ProblemDetails` com a extensão `code` (ex.: `AUTH_UNAUTHENTICATED`, `SCOPE_FORBIDDEN`).

### Campanhas

`POST /api/v1/campaigns` (analista ou gestor, rede do token) cadastra a campanha em rascunho. As datas vão **sem fuso** e valem no fuso da rede (`networks.time_zone`, padrão `America/Sao_Paulo`):

```json
{ "networkId": "0199e3a0-0000-7000-8000-000000000001", "name": "Volta às Aulas",
  "startsAt": "2026-12-01T08:00:00", "endsAt": "2026-12-25T23:59:00" }
```

Resposta `201` com as datas no offset da rede (`"2026-12-01T08:00:00-03:00"`). Regras de negócio violadas respondem `422` com `code` (`CAMPAIGN_INVALID_PERIOD`, `CAMPAIGN_START_IN_PAST`, `NETWORK_UNAVAILABLE`). Duas gravações simultâneas da mesma campanha (edição do rascunho ou mudança de status) não se somam: a segunda responde `422 CAMPAIGN_CONCURRENT_UPDATE` e o portal deve recarregar a campanha.

Onde a campanha vale vai em `PUT /api/v1/campaigns/{id}/scopes`, ainda em rascunho. Cada local tem região **ou** loja (sem nenhuma, a rede inteira) e os canais; na loja, só canal que ela opera:

```json
{ "scopes": [ { "establishmentId": "0199e3a0-0000-7000-8000-000000000201", "channels": ["Physical"] },
              { "regionId": "0199e3a0-0000-7000-8000-000000000101", "channels": ["Physical", "Virtual"] } ] }
```

A submissão exige o escopo. Depois da aprovação a mecânica não muda (D6): para mudar, `POST /api/v1/campaigns/{id}/duplicate` cria um rascunho com a mesma configuração (nome e vigência opcionais no corpo). `POST .../pause` pausa a ativa e `POST .../end` encerra a ativa ou a pausada (analista e gestor, sem retomada). `POST .../cancel` com `{ "reason": "..." }` (obrigatório, até 500 caracteres) cancela a agendada, ativa, pausada ou esgotada e invalida os vouchers não utilizados (RN10, spec `GH-061`): os disponíveis dentro da validade passam a `Cancelled`, os provisórios são descartados com a reserva devolvida (a confirmação depois responde `422 CONCESSION_CAMPAIGN_CANCELLED`) e os utilizados e vencidos ficam como estão. Fora desses status, `422 CAMPAIGN_CANCEL_NOT_ALLOWED`. Smoke: `python -I scripts/smoke/cancelamento.py http://localhost:5091`.

O `status` devolvido é o **efetivo** (PR-04). Uma campanha aprovada como `Scheduled` aparece `Active` a partir do início e `Ended` depois do fim (a pausada também), sem job; o banco guarda o status da decisão. O filtro `?status=` do `GET /api/v1/campaigns` usa o mesmo cálculo. Submeter, aprovar, reprovar, pausar, encerrar e duplicar também gravam um registro em `audit_entries`, que só aceita inclusão.

### Aplicações satélites (US-07.5)

O guia para o time do PDV (credencial, token, fluxo da venda, erros, novas tentativas e homologação) está em [`docs/integracao-pdv.md`](docs/integracao-pdv.md). Esta seção e as seguintes resumem as rotas.

PDV, e-commerce e app usam credencial própria, separada do login de usuário:

1. `POST /api/v1/satellite/token` com `{ "clientId": "...", "clientSecret": "..." }` devolve `accessToken` (60 min), `tokenType` `Bearer` e `scopes`.
2. As chamadas seguintes enviam `Authorization: Bearer <accessToken>`. `GET /api/v1/satellite/me` mostra a aplicação, a rede e os escopos do token.

Em Development já existe a aplicação `pdv-demo` (segredo `segredo-local-do-pdv-demo-nao-usar-em-producao`), da rede de demonstração, com os escopos `campaigns:read`, `vouchers:issue` e `vouchers:redeem`. As aplicações ficam na tabela `satellite_apps`, com o segredo só como hash; `Auth:Satellite:Apps` só faz a carga inicial quando a tabela está vazia.

Credencial errada → `401 AUTH_INVALID_CLIENT`; escopo ausente → `403 AUTH_FORBIDDEN_SCOPE`; outra rede → `403 SCOPE_FORBIDDEN`. O token de usuário não abre rota de satélite, e o de aplicação não abre rota de usuário.

### Motor de concessão (EP-04, US-07.2 e US-07.4)

Com o carrinho fechado e antes do pagamento, o satélite pede a concessão; depois do pagamento, confirma ou desfaz. Todas as rotas exigem o token de aplicação com o escopo `vouchers:issue`; a rede é a da aplicação.

1. `POST /api/v1/satellite/concessions` com a compra: `transactionId` (único por rede, chave de idempotência), `customer.document` (CPF), `establishmentId`, `channel` (`Physical` ou `Virtual`), `totalAmount` (bruto), `items[]` (`productCode`, `quantity`, `unitPrice`) e, opcional, `customerPurchaseCount`. Resposta `200` sempre que a compra foi avaliada: `status` `Provisional` com `voucher` e `reservedUntil`, ou `NotGranted` com `reason` (`NoCampaignMatched`, `CampaignNotActive`, `CampaignSoldOut`, `TargetSoldOut`, `CustomerLimitReached`, `CustomerNotEligible`). Não haver concessão não é erro: a venda segue. Repetir a mesma `transactionId` com a mesma compra devolve a concessão original; com outra compra, `422 TRANSACTION_PAYLOAD_MISMATCH` (spec GH-097).
2. `POST /api/v1/satellite/concessions/{id}/confirm` depois do pagamento: o voucher passa a `Available` e o saldo é consumido. `POST .../cancel` se a venda não se concluir: o voucher é descartado e o saldo devolvido. Os dois são idempotentes. Sem confirmação em `Vouchers:ReservationMinutes` (padrão 15), a reserva expira sozinha e a confirmação responde `422 CONCESSION_RESERVATION_EXPIRED`.
3. `GET /api/v1/satellite/concessions/{id}` mostra o estado atual; `POST /api/v1/satellite/customers/vouchers/search` com `{ "document", "status", "page", "pageSize" }` lista os vouchers do cliente com o status efetivo (`Provisional`, `Available`, `Redeemed`, `Expired`, `Cancelled`).

Regras aplicadas: só campanha efetivamente ativa, cujo escopo contempla a loja e o canal, com as condições de geração satisfeitas; uma compra gera no máximo um voucher (maior benefício nesta compra, depois a que termina primeiro, depois a aprovada primeiro); saldo da campanha, cota do alvo e limite por cliente; validade calculada na emissão (prazo relativo com teto, ou data fixa, até 23:59:59). Loja inativa, inexistente ou que não opera o canal → `422` com `code` `ISSUANCE_*`. O smoke test `python -I scripts/smoke/motor.py http://localhost:5026` percorre o fluxo com a API no ar.

### Público restrito (EP-06, US-04.2)

A campanha pode ser para todos os clientes ou para um público restrito, com critérios que valem juntos (AND). Spec `docs/specs/completed/GH-047-publico-restrito.md`.

- `PUT /api/v1/campaigns/{id}/audience` com `{ "audienceType": "Restricted", "criteria": [...] }`, só em rascunho. Tipos: `AgeRange` (`minAge`, `maxAge`), `Location` (`states`, `cityCodes` IBGE), `LoyaltyMember`, `TotalSpent` (`minAmount`, `windowDays`), `PurchaseFrequency` (`minPurchases`, `windowDays`), `PurchasedCategory` (`categoryId`, `windowDays`) e `SpecificCustomers` (`documents`, até 10.000 CPFs com dígito verificador). `AllCustomers` não aceita critérios e apaga os anteriores. O `CampaignResponse` traz `eligibility.criteria`; a lista de CPFs aparece só como `customerCount` e sai paginada em `GET /api/v1/campaigns/{id}/audience/customers?page=&pageSize=`.
- `POST /api/v1/campaigns/{id}/eligibility/simulate` com `{ "customer": {...} }`: resultado critério a critério (`Met`, `NotMet`, `Missing`), sem emitir voucher nem gravar nada.
- Na concessão, o satélite manda em `customer` os atributos que a campanha pede (`birthDate`, `state`, `cityCode`, `loyaltyMember` e `history[]` com `windowDays`, `totalSpent`, `purchaseCount`, `productCodes`). `GET /api/v1/satellite/campaigns` informa `requiredAttributes` e `historyWindows` de cada campanha. Atributo ausente conta como não atendido. O inelegível não reserva saldo; se outra campanha servir, ela concede, senão a resposta é `NotGranted` com `CustomerNotEligible`. A concessão guarda os atributos usados e o resultado de cada critério; o resgate não reavalia o público. Na auditoria da edição, a lista aparece só como quantidade e quantos CPFs entraram e saíram (`customerChanges`). Quem nasceu em 29/02 completa a idade em 28/02 nos anos não bissextos. Smoke: `python -I scripts/smoke/publico.py http://localhost:5091`. Contrato completo para o PDV, com exemplo: `docs/integracao-satelite-publico-elegivel.md`. A consulta de vouchers do cliente é `POST /api/v1/satellite/customers/vouchers/search`, com o CPF no corpo (spec `GH-066`, D-9); a `GET .../customers/{cpf}/vouchers` saiu na spec `GH-097`.

### Verificação de aplicáveis e resgate (EP-05, US-07.1 e US-07.3)

Com o cliente identificado e o carrinho fechado, o satélite pergunta quais vouchers servem nesta compra, mostra ao cliente e resgata o escolhido. Rotas com o escopo `vouchers:redeem` (`GET /campaigns` com `campaigns:read`); a rede é a da aplicação do token. Spec `docs/specs/completed/GH-049-resgate-de-vouchers.md`.

1. `POST /api/v1/satellite/vouchers/check` com a mesma compra da concessão (`transactionId`, `customer.document`, `establishmentId`, `channel`, `totalAmount`, `items[]`). Resposta `200`: `applicable[]` (voucher, `discountAmount` previsto, `recommended` no de maior desconto) e `notApplicable[]` com `reason` (`NotConfirmed`, `SamePurchaseNotAllowed`, `Expired`, `NoUsesLeft`, `Cancelled`, `CampaignCancelled`, `OutOfScope`, `AmountBelowMinimum`, `AmountAboveMaximum`, `TargetNotInPurchase`, `TransactionAlreadyRedeemed`, `AlreadyRedeemedInThisPurchase`) e `detail`. Não grava nada. Um voucher provisório da própria compra entra como aplicável se a campanha permite uso na mesma compra.
2. `POST /api/v1/satellite/redemptions` com `voucherId` mais a compra: consome uma utilização (`Available` com `remainingUses` menor, ou `Redeemed` ao chegar ao limite), grava `redemptions`, o evento `Redeemed` e a auditoria. Um voucher por compra: a mesma `transactionId` com o mesmo voucher e a mesma compra devolve o resgate original; com outro voucher, `422 REDEMPTION_TRANSACTION_ALREADY_REDEEMED`; com outra compra, `422 TRANSACTION_PAYLOAD_MISMATCH`. Recusas: `422 REDEMPTION_<motivo>` (ex.: `REDEMPTION_EXPIRED`, `REDEMPTION_NO_USES_LEFT`, `REDEMPTION_OUT_OF_SCOPE`); loja e canal, `REDEMPTION_ESTABLISHMENT_NOT_FOUND`, `REDEMPTION_ESTABLISHMENT_INACTIVE` e `REDEMPTION_CHANNEL_NOT_ENABLED`; voucher de outro CPF ou de outra rede, `404`. Um provisório resgatado na própria compra fica `Provisional` até a confirmação da concessão (que o leva a `Available` ou `Redeemed`); desfazer a concessão ou a reserva expirar estorna o resgate.
3. `POST /api/v1/satellite/redemptions/{id}/reverse` estorna (a utilização volta ao voucher; `Redeemed` vira `Available`), idempotente; `GET /api/v1/satellite/redemptions/{id}` consulta.
4. `GET /api/v1/satellite/campaigns?establishmentId=&channel=` lista as campanhas efetivamente ativas da rede (sem saldo), filtradas pela loja (`404` se não existir na rede) e pelo canal.

Pausa, encerramento e esgotamento da campanha não impedem o resgate; a validade própria do voucher (inclusiva até 23:59:59) e as restrições de valor da campanha valem sempre. Voucher vencido na tentativa de resgate passa a `Expired` no banco.

### Acompanhamento da campanha (EP-03)

Rotas de leitura para analista e gestor da rede (policy `ManageCampaigns`). Spec `docs/specs/completed/GH-050-acompanhamento-da-campanha.md`.

- `GET /api/v1/campaigns/{id}/dashboard?from&to&establishmentId&regionId&categoryId`: indicadores da campanha calculados na leitura pelo status efetivo de cada voucher: `issued`, `reserved`, `redeemed` (usados ao menos uma vez), `expiredUnused`, `cancelledUnused`, `available`, `utilizationRate` (`redeemed / issued`, nulo sem emissão), `redemptions` e `discountTotal`. Vale `issued = redeemed + expiredUnused + cancelledUnused + available`. O período filtra pela data de emissão, no fuso da rede; a categoria, pelo alvo do voucher.
- `GET /api/v1/dashboard?networkId&status&from&to&establishmentId&regionId&categoryId&audience`: todas as campanhas da rede, em qualquer status, com os indicadores e os totais.
- `GET /api/v1/campaigns/{id}/audit`: trilha de criação, edições (`CampaignUpdated` com `section`, `before` e `after`), submissão, aprovação, reprovação, pausa, encerramento e duplicação, com o responsável. Campanha anterior à auditoria da criação mostra um `CampaignCreated` sintético.
- `GET /api/v1/dashboard/export` e `GET /api/v1/campaigns/{id}/audit/export`: o mesmo conteúdo em CSV (UTF-8 com BOM, `;`, datas no fuso da rede); lista vazia responde `422 EXPORT_EMPTY`.

### Estrutura da Solution (`VoucherCampaigns.slnx`)

| Projeto | Responsabilidade |
|---|---|
| `src/VoucherCampaigns.Api` | Controllers, `Program.cs` e composição |
| `src/VoucherCampaigns.Application` | Serviços de aplicação, portas (interfaces) e contratos (Records) |
| `src/VoucherCampaigns.Domain` | Entidades e regras de domínio |
| `src/VoucherCampaigns.Infrastructure` | `AppDbContext`, repositórios e registro de DI |
| `src/VoucherCampaigns.Infrastructure.Migrations.Sqlite` / `.Postgres` | Migrações EF Core de cada banco |
| `tests/VoucherCampaigns.UnitTests` / `.IntegrationTests` | Testes unitários e de integração |

### Trocando de banco (SQLite ⇄ PostgreSQL)

A troca é apenas configuracional. Copie `.env.example` para `.env` na raiz do repositório e ajuste (o `.env` só é lido com `ASPNETCORE_ENVIRONMENT=Development`; fora disso, use variáveis de ambiente):

```dotenv
Database__Provider=Postgres
Database__ConnectionString="Host=localhost;Port=5433;Database=vouchercampaigns;Username=postgres;Password=postgres"
```

Ordem de precedência: variáveis de ambiente reais > `.env` > `appsettings.Development.json` > `appsettings.json`. Valores aceitos em `Database__Provider`: `Sqlite` e `Postgres`; uma configuração inválida impede a inicialização.

### Fora de Development (homologação e produção)

Spec `docs/specs/completed/GH-071-superficie-http-e-deploy.md`.

- **Banco obrigatório:** o SQLite padrão existe só no `appsettings.Development.json`. Sem `Database__Provider` e `Database__ConnectionString`, a API não sobe.
- **Migração é um passo do deploy:** a API não aplica migrações na subida. Antes de subir a versão nova, rode `dotnet VoucherCampaigns.Api.dll --migrate` (ou `docker run --rm --env-file <arquivo> <imagem> --migrate`), com as mesmas variáveis da API. Ele aplica as migrações, faz a carga inicial de `users` quando a tabela está vazia e encerra.
- **Imagem:** `docker build -t vouchercampaigns-api .` gera a imagem, que roda na porta `8080` com um usuário sem privilégio. O `.dockerignore` deixa `.env`, bancos SQLite, testes e docs fora do contexto do build.
- O `.env` não é lido fora de `Development`; use variáveis de ambiente.

### PostgreSQL local com Docker

O `docker-compose.yml` da raiz sobe um PostgreSQL 17 com o banco `vouchercampaigns` (usuário e senha `postgres`), na porta **5433**, só em `127.0.0.1` (não fica exposto na rede nem disputa a porta com um PostgreSQL instalado). Quem já tinha o contêiner na 5432 precisa recriá-lo com `docker compose up -d`:

```bash
docker compose up -d       # sobe o banco
docker compose down        # para (os dados ficam no volume)
docker compose down -v     # para e apaga os dados
```

Depois, use as linhas de PostgreSQL do `.env.example` no seu `.env` e rode a API: as migrações são aplicadas na inicialização.

Para rodar os testes de integração nesse PostgreSQL em vez do SQLite (cada teste cria e apaga um banco `vc_tests_*`):

```bash
TEST_POSTGRES_CONNECTION="Host=localhost;Port=5433;Username=postgres;Password=postgres" dotnet test
```

**Supabase:** como ele é um PostgreSQL gerenciado, basta trocar a `Database__ConnectionString` pela do painel do projeto (conexão direta ou *Session pooler*, com `SSL Mode=Require`). As mesmas migrações são usadas.

### Tabelas do núcleo inicial

| Grupo | Tabelas |
|---|---|
| Hierarquia organizacional | `networks` → `regions` → `establishments` → `channels` |
| Catálogo | `categories` → `products` |
| Campanhas | `campaigns`, `campaign_items` (alvo, benefício e quantidade), `campaign_scopes` (rede, região ou loja + canal) |
| Governança | `campaign_status_events` (histórico de status), `audit_entries` (trilha de auditoria, só inclusão) |
| Acesso | `users` (portal), `satellite_apps` (aplicações satélites) |

Nomes em `snake_case`; enums gravados como texto. A especificação completa (chaves, índices e `CHECK`s) está em `docs/specs/completed/GH-008-banco-de-dados.md`.

### Dados de demonstração (seed)

Em ambiente `Development`, a API insere 1 rede, 1 região, 3 lojas (001 Loja Centro, 002 Loja Shopping, 003 Loja Online) com seus canais, 3 categorias e 3 produtos, logo após aplicar as migrações. O seed só roda se o banco ainda não tiver nenhuma rede. Ele é controlado por `Database__SeedDemoData` (`true`/`false`) e nunca deve ser ligado em produção.

### Criando uma migração

O DDL do EF Core é específico de cada banco, por isso toda migração é gerada nos dois conjuntos:

```bash
sh scripts/add-migration.sh NomeDaMigracao
```

Faça o commit dos arquivos gerados nos dois projetos `Infrastructure.Migrations.*`. Em `Development` elas são aplicadas no próximo start da API; nos outros ambientes, pelo `--migrate` do deploy.

---

## 5. Travas e Boas Práticas

- **Não use `--no-verify` no push:** Se o push for bloqueado, verifique a saída do terminal. Isso indica que os testes falharam ou que o arquivo `docs/PROJECT_STATE.md` não foi modificado nesta ramificação.
- **Padronização de Quebras de Linha (`LF`):** Arquivos de scripts em `scripts/` e arquivos de governança devem ser salvos com terminação Unix (`LF`) para evitar falhas de execução no Git e em containers Docker.
