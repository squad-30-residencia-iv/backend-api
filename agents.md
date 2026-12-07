# 🤖 Project Agent Guide (agents.md)

Este documento define as instruções universais para assistentes de Inteligência Artificial (Cursor, GitHub Copilot, Claude, ChatGPT, etc.) que atuarem neste repositório.

---

## 🏛️ 1. Contexto e Diretrizes Arquiteturais

- **Tecnologia Principal:** C# / .NET (Web API).
- **Metodologia:** Spec-Driven Development (SDD).
- **Premissa Central:** Nenhum código de produção deve ser gerado sem uma especificação prévia aprovada em `docs/specs/in-progress/`.
- **Determinismo Técnico:** Todo código submetido precisa compilar sem warnings e passar na suíte de testes (`dotnet test`).
- **Padrões de Código:**
  - Uso de Records para DTOs e contratos de entrada/saída.
  - Injeção de dependência via interfaces.
  - Validações centralizadas e respostas de erro estruturadas.

---

## 🔄 2. Ciclo Operacional SDD

Qualquer assistente que iniciar uma sessão de desenvolvimento deve seguir estritamente este fluxo:

1. **Início da Sessão (`resume-session`):**
   - Ler `docs/PROJECT_STATE.md` para entender as pendências e o foco atual.
   - Criar a especificação técnica em `docs/specs/in-progress/US-[ID]-[nome].md` usando o modelo em `docs/specs/templates/spec-template.md`.
   - **Proibição:** Não implementar código de produção nesta etapa; foque exclusivamente em contratos, regras e checklist.

2. **Implementação da Spec (`implement-spec`):**
   - Seguir rigorosamente o checklist da spec ativa.
   - Ordem de implementação: Contratos/DTOs $\rightarrow$ Regras de Domínio $\rightarrow$ Endpoints/Controllers $\rightarrow$ Testes unitários/integração.
   - Rodar/validar o comando `dotnet test`.

3. **Fechamento e Memória (`save-session`):**
   - Mover o arquivo de especificação para `docs/specs/completed/`.
   - Atualizar o status interno para `Status: Completed`.
   - Atualizar `docs/PROJECT_STATE.md` (concluídos e pendências).
   - Propor mensagem semântica de commit (ex.: `feat(api): ...`).

---

## 🧰 3. Catálogo de Skills (Área Extensível para o Squad 2)

> **Nota para o Squad 2:** Adicionem abaixo instruções pontuais e receitas técnicas para que qualquer IA saiba executar comandos e rotinas do projeto com precisão.

### [Skill] Execução de Testes e Validação

- Para verificar integridade antes de qualquer push:
  ```bash
  dotnet test --verbosity normal
  ```
- Para rodar a suíte de integração no PostgreSQL (com `docker compose up -d`), defina `TEST_POSTGRES_CONNECTION` sem o nome do banco. Cada `new ApiFactory()` cria um banco `vc_tests_*` próprio e o apaga no fim; sem a variável, os testes usam SQLite:
  ```bash
  TEST_POSTGRES_CONNECTION="Host=localhost;Port=5433;Username=postgres;Password=postgres" dotnet test
  ```
- Nos testes, não fixe o provider: compare com `factory.Provider` (ou `ApiFactory.DefaultProvider`), para o mesmo teste valer nos dois bancos.

### [Skill] Execução Local da API

- A Solution é `VoucherCampaigns.slnx`; o projeto de entrada é `src/VoucherCampaigns.Api`:
  ```bash
  dotnet tool restore
  dotnet run --project src/VoucherCampaigns.Api
  ```
- Sem `.env`, a API usa SQLite e aplica as migrações na inicialização. Verifique com `GET /health` e `GET /api/v1/system/status`.
- O banco é escolhido por `Database__Provider` (`Sqlite` | `Postgres`) e `Database__ConnectionString` (variáveis de ambiente, `.env` ou `appsettings.json`). Nunca referencie o provider fora de `VoucherCampaigns.Infrastructure/DependencyInjection.cs`.

### [Skill] Smoke / demo do satélite (PDV)

- Com a API no ar (Development + seed), na raiz do repositório:
  ```bash
  python scripts/smoke/smoke.py http://localhost:5026
  python scripts/smoke/motor.py http://localhost:5026
  ```
- Roteiros por entrega: `cancelamento.py` (GH-061), `publico.py` (GH-047), `endurecimento.py` (GH-071), `tags.py` (GH-077), `desconto_unico.py` (GH-068) e `restricoes_resgate.py` (GH-070). Os dois últimos aprovam campanhas de 91% a 98% na loja online, que ganham das outras pelo desconto (D1). Rode-os por último ou numa API nova.
- No Windows: instale `tzdata` (`py -3 -m pip install tzdata`) e **não** use `python -I` (o `-I` isola o site-packages do usuário e o fuso `America/Sao_Paulo` some).
- Credenciais demo: `pdv-demo` / segredo em `appsettings.Development.json` (`Auth:Satellite:Apps`). Para repetir no Postman, mude o `transactionId` a cada nova concessão ou compra de resgate.

### [Skill] Criação de Migrações (EF Core)

- Toda migração deve existir nos dois conjuntos (SQLite e PostgreSQL). Não use `dotnet ef migrations add` diretamente; use:
  ```bash
  sh scripts/add-migration.sh NomeDaMigracao
  ```
- Com a API rodando (`bin/Debug` travado), compile e teste com `--artifacts-path <pasta temporária>`. Para a migração, rode os comandos do script com `--configuration Release`.
- Para inspecionar o DDL do PostgreSQL sem um banco disponível:
  ```bash
  Database__Provider=Postgres Database__ConnectionString="Host=localhost;Database=x" \
    dotnet ef migrations script --idempotent \
    --project src/VoucherCampaigns.Infrastructure.Migrations.Postgres \
    --startup-project src/VoucherCampaigns.Api
  ```

### [Skill] Banco Local e Dados de Demonstração

- PostgreSQL local: `docker compose up -d` (arquivo `docker-compose.yml` na raiz) e as linhas de PostgreSQL do `.env.example` no `.env`.
- Tabelas, colunas, chaves, FKs e índices ficam em `snake_case` (convenção em `Persistence/SnakeCaseNaming.cs`); os `CHECK`s nas configurações usam esses nomes e precisam funcionar em SQLite e PostgreSQL.
- Novas entidades: classe no `Domain`, `IEntityTypeConfiguration` em `Infrastructure/Persistence/Configurations` com `ToTable("nome_snake")`, `DbSet` no `AppDbContext` e migração via `scripts/add-migration.sh`. O teste `MigrationsModelTests` falha se a migração for esquecida. Filho com id gerado pela aplicação e adicionado pela coleção de um agregado rastreado (ex.: `Campaign.Items`) precisa de `ValueGeneratedNever()` na chave; sem isso o EF o toma como existente e tenta `UPDATE` (`DbUpdateConcurrencyException`).
- O seed de demonstração (`Persistence/Seed/DemoDataSeeder.cs`) só roda com `Database__SeedDemoData=true` (ligado em `appsettings.Development.json`) e quando não há nenhuma rede no banco. A carga de `users` (`UserAccountSeeder`) roda em toda subida em que a tabela está vazia, a partir de `Auth:MockUsers`, e não regrava uma linha já existente.

### [Skill] Autenticação, Papéis e Escopo

- O login lê a tabela `users` (`DatabaseUserCredentialStore`). A senha é hash PBKDF2; e-mail inexistente e senha errada respondem o mesmo `401`. `FindByCredentialsAsync` e `AuthenticateAsync` são assíncronos. O perfil do `200` inclui `name` (`users.name`, 1 a 150 caracteres). O JWT não leva o nome. `Auth:MockUsers` exige `Name`; o seed grava esse valor só na tabela vazia.
- Configuração na seção `Auth` (`Infrastructure/Authentication/AuthOptions.cs`), validada no startup. A chave de desenvolvimento e a carga inicial (`Auth:MockUsers`) ficam só em `appsettings.Development.json`; nunca escreva chave ou senha no código. `Auth:MockUsers` não autentica: só grava `users` quando a tabela está vazia.
- Papéis (`Application/Authentication/Roles.cs`): `analista` e `gestor` pertencem a uma rede; `administrador` é o administrador da plataforma (PR-15), global e sem `escopoId` no token. Em `Auth:MockUsers` e em `users`, o administrador fica sem `NetworkId` e os demais exigem um; o startup recusa o contrário na carga inicial. `users.network_id` não tem chave estrangeira para `networks`.
- Rotas protegidas: `[Authorize(Policy = AuthorizationPolicies.ManageCampaigns)]` (analista e gestor), `SubmitCampaigns` (só analista), `ApproveCampaigns` (só gestor), `ReadHierarchy` (administrador, analista e gestor), `ManageHierarchy` (só administrador), `ReadCatalog` (administrador, analista e gestor) ou `ManageCatalog` (só administrador). Para restringir a escrita numa controller de leitura, some o `[Authorize]` da ação ao da classe: as policies se combinam.
- Decisão da campanha: `POST /api/v1/campaigns/{id}/submit` (analista, só de `Draft`), `POST .../approve` e `POST .../reject` (gestor, só de `PendingApproval`). O mesmo `SaveChanges` grava a campanha e uma linha em `campaign_status_events` (id da aplicação, `ValueGeneratedNever`). Aprovar com início futuro grava `Scheduled`; com a vigência já começada, `Active`. `Rejected` não volta a rascunho. A tabela `AuditEntry` do motor não entra nesse fluxo.
- Rotas que operam sobre uma rede: adicione `[ValidateTenantScope]` e receba `Guid networkId` na rota/query ou um request que implemente `INetworkScopedRequest`. Sem rede identificável o filtro falha de propósito. O filtro e o `NetworkScope.Ensure` liberam o administrador. `Guid` vazio passa pelo filtro: o serviço deve validá-lo com `InputValues.RequiredId` (`400`) e chamar `NetworkScope.Ensure`.
- Para saber quem está chamando, injete `ICurrentUser` (`UserId`, `Role`, `IsPlatformAdmin`, `NetworkId`); não leia claims direto do `HttpContext`. `NetworkId` lança para o administrador: consulte `IsPlatformAdmin` antes.
- Erros: use `ApiProblems` e `ErrorCodes` (`Api/Errors/ApiProblems.cs`). Erro de contrato → `400 VALIDATION_ERROR` (automático pelo `[ApiController]`); regra de negócio → `422` com `code` próprio; recurso ausente → `ResourceNotFoundException` (`404 NOT_FOUND`); rede descoberta só no serviço (filho cujo pai está em outra rede) → `ScopeForbiddenException` (`403 SCOPE_FORBIDDEN`). O filtro `[ValidateTenantScope]` continua obrigatório quando a rede já está na rota, na query ou no request.
- Cadastros de hierarquia e catálogo: `DELETE` inativa (`is_active`) e a cascata para os descendentes ocorre na mesma `SaveChanges` (rede → regiões → lojas; categoria → produtos). O canal é atributo da loja (PR-11), sem rota própria: `Establishment.EnableChannels` liga e desliga as linhas de `channels`, reaproveitando a linha do mesmo tipo. Pai inexistente informado no corpo → `422` com `code` e a mensagem do backlog; `404` só para o id da URL ou o pai da query. Violação de índice único vira `BusinessRuleException` em `Persistence/ConstraintSave.cs`. Categoria e produto não têm rede. `bool?` e `Guid?` nos contratos obrigatórios, para que o campo omitido seja `400` e não um valor padrão.
- Testes: `tests/VoucherCampaigns.IntegrationTests/Authentication/TestAuth.cs` faz login (`LoginAsync`) ou monta tokens com papel, rede e validade variáveis (`CreateToken`; com `Roles.Administrador` e sem rede, o token sai sem `escopoId`).
- Aplicações satélites (US-07.5): esquema `Satellite` (audiência `Auth:Satellite:Audience`), separado do JWT de usuário. Rotas de satélite ficam em `/api/v1/satellite` e usam `[Authorize(Policy = AuthorizationPolicies.SatelliteApp)]` ou a policy do escopo (`SatelliteReadCampaigns`, `SatelliteIssueVouchers`, `SatelliteRedeemVouchers`). Para saber qual aplicação chama, injete `ICurrentSatelliteApp`; `ICurrentUser` não vale para satélite. `[ValidateTenantScope]` usa a rede da aplicação. Nos testes, `TestAuth.CreateSatelliteToken` varia escopos, rede, validade e chave; a aplicação `pdv-demo` vem da carga de Development.

### [Skill] Grupos de clientes (GH-072)

- Rotas em `/api/v1/customer-groups`. Leitura `ReadHierarchy`; escrita `ManageHierarchy`. Rede na query ou no corpo, `[ValidateTenantScope]`.
- `GET` sem `activeOnly` devolve ativos e inativos. `activeOnly=true` só ativos; `activeOnly=false` só inativos. Em query string, boolean omitido vira `false` — para listar todos, **não envie** o parâmetro.
- `PUT /{id}` atualiza nome e `isActive` (reativar com `true`). `DELETE` inativa. `PUT /{id}/members` substitui a lista (1 a 10.000 CPFs, tudo ou nada). `GET /{id}/members` pagina, só administrador.
- `POST /customer-groups/preview` conta a união de CPFs dos grupos ativos da rede.
- `PUT /campaigns/{id}/customer-groups` no rascunho (`ManageCampaigns`). Lista vazia = sem lote. Grupo de outra rede → 403; inativo ou inexistente → 422. Duplicar copia os vínculos. `Submit` recusa se união × `perCustomerVoucherLimit` passa de `totalVoucherLimit`.
- Resposta da campanha traz id, nome e `uniqueCustomerCount`, nunca os CPFs. O cadastro e o vínculo não emitem; a emissão é o job da GH-079.

### [Skill] Emissão do lote (GH-079)

- `BatchIssuanceService` (`BackgroundService`), ao lado de `ReservationSweepService`. `Vouchers:BatchIssuanceSeconds` (padrão 60, máximo 3600, `0` desliga). `ApiFactory` grava `0`. O primeiro tick espera o intervalo; a API não emite na subida.
- `IBatchIssuer` / `BatchIssuer`: `DueCampaignIdsAsync` e `IssueCampaignAsync` (devolve quantos vouchers nasceram). Registrado em `Program.cs`.
- Só campanha com `CampaignCustomerGroups`. `GetApprovedCampaignsAsync` exclui essas campanhas do motor do PDV. Sem grupo, a concessão do satélite não muda.
- Emite com status gravado `Scheduled` ou `Active`, `startsAt` já passado e saldo (`issued + reserved < total`). Pausada, encerrada e cancelada não emitem. CPFs: união distinta dos membros dos grupos **ativos** na hora (`ListActiveMemberDocumentsAsync`), sem foto no rascunho.
- Por CPF, até `perCustomerVoucherLimit`. Idempotência sob a trava: reconta vouchers não descartados daquele CPF (a cota pode ser > 1; não há índice único campanha + CPF). Para no `TryReserveAsync`.
- Ordem: transação, `LockCampaignAsync`, releitura, `TryReserveAsync` primeiro comando de saldo, concessão e voucher provisórios, `DetachTracked` (`ChangeTracker.Clear`) antes de `TryConfirmVoucherAsync` + `ConsumeReservationAsync`, commit. O voucher fica `Available` e o contador vai para `issuedVouchers`. `TransactionId` = `batch:{campaignId:N}:{cpf}:{índice}` (`BatchIssuer.TransactionPrefix`).
- A concessão exige loja (`establishment_id` tem FK). O lote usa a primeira loja ativa da rede e o canal `Physical`. O resgate continua olhando a loja da compra contra o escopo, não essa loja. `SatelliteAppId` = `Guid.Empty` (sem FK). Alvo = primeiro item por id. Validade = `VoucherValidity.Compute`.
- Eventos `Issued` e `Confirmed` com ator nulo (o portal mostra "Sistema"). Auditoria `VoucherIssued`, `AuditActorType.Application`, `ActorId` vazio, payload `source: batch`.
- `CampaignService.ApproveAsync`, depois do `SaveChanges`: se há grupos e `EffectiveStatus(utcNow) == Active`, chama `IssueCampaignAsync` e soma os nascidos em memória (`IssuedVouchers` da campanha e do primeiro item). A entidade já foi destacada; não há outro `SaveChanges` que regrave o contador. Agendada fica para o job.
- Cancelar a campanha segue o caminho que já invalida os `Available` sem uso. Não devolve esses vouchers a `Available`.

### [Skill] CORS do portal

- O portal e a API ficam em origens diferentes. A allowlist é `Cors:AllowedOrigins` (`Api/Cors/PortalCorsOptions.cs`), validada no startup. Em Development: `http://localhost:5173`. Em produção: `Cors__AllowedOrigins__0`, `Cors__AllowedOrigins__1`, etc.
- Origem válida é `http` ou `https` absoluta, sem caminho, consulta, fragmento ou barra final. Entrada inválida sobe com `Configuração inválida`. Lista vazia não registra a policy.
- `UseCors` fica antes de `UseAuthentication`. Métodos `GET`, `POST`, `PUT` e `DELETE`. Cabeçalhos `Authorization`, `Content-Type` e `X-Requested-With`. `AllowCredentials` só com a allowlist fechada (nunca `*`): o JWT do portal vai no cookie `vc_session`. O satélite continua com Bearer.
- A lista é da origem do portal, não do usuário. O navegador em `http://127.0.0.1:5173` não é a mesma origem de `http://localhost:5173`.

### [Skill] CORS do portal

- O portal e a API ficam em origens diferentes. A allowlist é `Cors:AllowedOrigins` (`Api/Cors/PortalCorsOptions.cs`), validada no startup. Em Development: `http://localhost:5173`. Em produção: `Cors__AllowedOrigins__0`, `Cors__AllowedOrigins__1`, etc.
- Origem válida é `http` ou `https` absoluta, sem caminho, consulta, fragmento ou barra final. Entrada inválida sobe com `Configuração inválida`. Lista vazia não registra a policy.
- `UseCors` fica antes de `UseAuthentication`. Métodos `GET`, `POST`, `PUT` e `DELETE`. Cabeçalhos `Authorization`, `Content-Type` e `X-Requested-With`. `AllowCredentials` só com a allowlist fechada (nunca `*`): o JWT do portal vai no cookie `vc_session`. O satélite continua com Bearer.
- A lista é da origem do portal, não do usuário. O navegador em `http://127.0.0.1:5173` não é a mesma origem de `http://localhost:5173`.

### [Skill] Regras de Negócio, Datas e Fuso

- Regra de negócio violada: lance `BusinessRuleException(code, mensagem)` (Domain/Common) com código e mensagem exata do backlog; o `ApiExceptionHandler` responde `422`. Erro de contrato que só o serviço detecta: `RequestValidationException(campo, mensagem)` → `400 VALIDATION_ERROR`.
- Mensagens de validação de campo (`[Required]`, `[StringLength]`...) sempre com `ErrorMessage` em português.
- Datas de negócio digitadas pelo usuário chegam **sem fuso** (`[LocalDateTime]`) e são convertidas com `NetworkTime` usando `Network.TimeZone`; no banco ficam em UTC e voltam com o offset da rede.
- "Agora" sempre via `TimeProvider` injetado, nunca `DateTime.UtcNow` em regra de negócio. Nos testes de integração, fixe `factory.Clock.UtcNow`; como o JWT é validado com a hora real, use `TestAuth.CreateToken` (e não o login) nesses testes.
- Status da campanha para leitura ou decisão: `Campaign.EffectiveStatus(utcNow)` (PR-04), nunca `campaign.Status` direto. Agendada, ativa e pausada seguem a vigência pelo relógio, e o minuto do fim conta inteiro (D9: às 23:59:59 ainda vale); o banco guarda o status da decisão. Transição nova (como `Pause` e `End`, US-01.8) parte do status efetivo, devolve um `CampaignStatusEvent` e passa pelo `RecordStatusChange` do serviço, que grava o histórico e a auditoria. A concessão usa `CanIssueVouchers`, que já olha o efetivo.

### [Skill] Alvos da Campanha (US-01.2)

- `PUT /campaigns/{id}/items` (`CampaignService.ReplaceItemsAsync`, spec `GH-068-desconto-unico-e-alvo-por-codigo.md`):
  - O fluxo é: contrato de cada alvo (`ParseItem`, 400) → códigos de produto viram ids numa consulta (`ResolveProductCodesAsync`, 422 com `codes`) → catálogo validado em lote (`EnsureTargetsInCatalogAsync`: uma consulta para as categorias, uma para os produtos) → `Campaign.ReplaceItems`.
  - O limite é de até 1.000 alvos (`CampaignContract.MaxItems`).
  - Não volte a consultar o catálogo alvo por alvo.
- **Desconto único:** `Campaign.EnsureUniformBenefit` exige o mesmo `BenefitType` e `BenefitValue` em todos os alvos, na gravação e em `Submit` (`422 CAMPAIGN_BENEFIT_NOT_UNIFORM`).
  - O benefício continua gravado em cada alvo; não há migração.
  - Campanhas antigas com descontos diferentes seguem valendo.
- A resposta traz o `productCode` de cada alvo: `WithItems` no `CampaignRepository` inclui o produto, e a gravação relê a campanha (`MapStoredAsync`).

### [Skill] Motor de Concessão (EP-04)

- Fluxo em `Application/Vouchers/ConcessionService.cs` (spec `GH-045-motor-de-concessao.md`, seção 1.2): loja e canal → idempotência por rede + `transactionId` → liberação das reservas vencidas → candidatas aprovadas no escopo → `ConcessionEvaluator` (domínio, sem I/O: condições, status efetivo, limite por cliente, alvo e desempate D1) → reserva atômica → voucher provisório, `VoucherEvent` e auditoria no mesmo `SaveChanges`.
- Saldo e status do voucher mudam só por comandos condicionais do `IConcessionRepository` (`UPDATE ... WHERE`, via `ExecuteUpdateAsync`): `TryReserveAsync` é o **primeiro comando da transação** e trava a linha da campanha; `TryConfirmVoucherAsync`, `TryDiscardVoucherAsync`, `ConsumeReservationAsync` e `ReleaseReservationAsync` nunca leem o contador para gravar. Não some nem subtraia `IssuedVouchers`/`ReservedVouchers` na mão. No SQLite, uma transação que lê antes de escrever recebe `database is locked` sob concorrência: por isso a escrita vem primeiro.
- Esgotada é derivada: `Campaign.EffectiveStatus` devolve `SoldOut` quando `issued + reserved >= total`; a reserva vencida devolve o saldo (`IReservationReleaser`, chamado na concessão, na confirmação/desfazimento e pelo `ReservationSweepService` a cada `Vouchers:ReservationSweepSeconds`; `0` desliga, e o `ApiFactory` desliga).
- Status do voucher e da concessão na leitura são os efetivos (`Voucher.EffectiveStatus`, `Concession.EffectiveStatus`): provisório vencido = `Discarded`/`Expired`, disponível vencido = `Expired`. A validade é inclusiva até o último segundo (`BusinessTime`, D9); o mesmo vale para o fim da vigência da campanha.
- Rotas em `Api/Controllers/SatelliteConcessionsController.cs` (policy `SatelliteIssueVouchers`); mensagens em `ConcessionContract`, regras em `Domain/Vouchers/ConcessionErrors.cs`. Nos testes de integração, `Vouchers/MotorScenario.cs` cria uma loja por cenário para as campanhas dos outros testes não alcançarem a compra.

- Resgate (spec `GH-049-resgate-de-vouchers.md`, seção 1.2): `Application/Vouchers/RedemptionService.cs` recebe a mesma compra da concessão (`IPurchaseRequest`, parsing em `PurchaseParsing`), lista os vouchers do CPF e passa cada um por `RedemptionEvaluator.Refusal` (domínio, sem I/O: já resgatado nesta compra → status efetivo → campanha cancelada → escopo → faixa de valor → alvo → compra já com outro resgate); o desconto é do alvo do voucher (`RedemptionEvaluator.Discount`, D-7). O resgate consome a utilização por `IRedemptionRepository.TryConsumeUseAsync` (primeiro comando da transação) e grava `redemptions` (único por rede + `transactionId`), evento `Redeemed` e auditoria. O provisório da própria compra resgata antes da confirmação (D-10); `ConcessionService.CancelAsync` e `ReservationReleaser` chamam `IRedemptionReverser` para estornar. Rotas em `SatelliteRedemptionsController` (policy `SatelliteRedeemVouchers`) e `SatelliteCampaignsController` (US-07.1, `SatelliteReadCampaigns`).
- Restrições no resgate (spec `GH-070-restricoes-no-resgate.md`): `campaign.RedemptionTargets` (categoria ou produto; vazio = alvo da concessão) e `campaign.RedemptionWindows` (máscara de dias + minutos do dia, no fuso da rede; fim antes do início = vira a noite e pertence ao dia do início). O `RedemptionService` converte o "agora" para o fuso da rede e passa ao `RedemptionEvaluator.Refusal` (`networkLocalNow`); o domínio não conhece fuso. A janela vem logo depois do escopo; o alvo de resgate troca o alvo da concessão na checagem e na base do desconto (`Discount(..., redemptionTargets)`), mas o benefício continua o do alvo da concessão. Toda leitura de voucher que avalia o resgate precisa incluir as duas coleções (`RedemptionRepository.WithNavigations`); as leituras da campanha também (`CampaignRepository.WithItems`, `ConcessionRepository.GetApprovedCampaignsAsync`, usada por `GET /satellite/campaigns`).
- Cancelamento da campanha (spec `GH-061-cancelar-campanha.md`): `CampaignService.CancelAsync` → `Campaign.Cancel` (status efetivo) → `SaveIfUnchangedAsync` com `withinTransaction`, onde `ICampaignVoucherCanceller` descarta os provisórios em dia (mesmo caminho do desfazimento da concessão), leva os disponíveis a `Cancelled` num `UPDATE` só e grava um `VoucherEvent` por voucher. A reserva (`TryReserveAsync`) exige o status gravado `Scheduled` ou `Active`; o estorno não devolve a `Available` o voucher de campanha `Cancelled`. **Ordem das travas:** toda transação que mexe no voucher e na campanha trava a campanha primeiro (`LockCampaignAsync` / `CampaignRowLock`), como a reserva, o cancelamento e as transições; inverter a ordem dá deadlock no PostgreSQL.

### [Skill] Acompanhamento (EP-03)

- `Application/Dashboard/DashboardService.cs` (spec `GH-050-acompanhamento-da-campanha.md`): indicadores agregados por consulta em `DashboardRepository.CountVouchersAsync` (um `GROUP BY` sobre `vouchers` com o status efetivo repetido no SQL, outro sobre `redemptions`), sem contadores novos em `campaigns`. Cada voucher emitido cai num único balde; ao mudar um balde, mantenha a soma `issued = redeemed + expiredUnused + cancelledUnused + available` e o teste que a confere.
- A trilha lê `audit_entries` com `entity_type = Campaign`; a criação e cada `PUT` de rascunho gravam `CampaignCreated`/`CampaignUpdated` pelo `CampaignService` (`AuditSection`, só quando a seção mudou; snapshots sem ids e com decimais em 2 casas). Ids da auditoria vêm de `AuditIds.Next(occurredAt)` para a ordem valer dentro do mesmo instante.
- CSV por `Csv.Build` (UTF-8 com BOM, `;`, `CRLF`); nada de PDF ou planilha (D8).

### [Skill] Trilha de Auditoria

- Escopo da campanha (US-02.3): `campaign_scopes` tem uma linha por local e canal; região e loja nulas = rede inteira, e a campanha vale na união dos locais. Uma coleção da campanha substituída por inteiro (itens, condições, escopo) usa `ValueGeneratedNever` na chave e ids v7 em sequência para manter a ordem informada.
- Ação relevante (submeter, aprovar, reprovar, pausar, encerrar, duplicar, emitir, confirmar e desfazer a concessão, resgatar, recusar o resgate e estornar): monte um `AuditEntry` (`Domain/Audit`) e chame `IAuditTrail.Append` antes do `SaveChanges` da operação, que grava os dois juntos. Tipo do evento em `AuditEventTypes`; autor `AuditActorType.User` (`sub` do token) ou `Application` (id da aplicação satélite); payload JSON curto.
- `AuditEntry`, `CampaignStatusEvent` e `VoucherEvent` implementam `IAppendOnly`: o `AppDbContext` recusa alterar ou apagar esses registros. Não crie rota de alteração para eles.

### [Skill] Tags de campanha (spec GH-077)

- Cadastro em `CampaignTagService` (`/api/v1/campaign-tags`), no padrão dos grupos da GH-072: rede no corpo ou na query com `[ValidateTenantScope]`, leitura `ReadHierarchy`, escrita `ManageHierarchy`. O nome único usa `CampaignTag.NormalizedName` (maiúsculas, sem espaços sobrando).
- `Campaign.ReplaceTags` **não** chama `EnsureDraft` (a tag só agrupa); o serviço usa `RequireExistingAsync`, não `RequireForUpdateAsync`. A troca mantém os vínculos que continuam (não faça `Clear()` e recriar a mesma tag).
- O filtro `tagId` entra em `CampaignRepository.GetPageByNetworkAsync`, antes da contagem e da página.

### [Skill] Público restrito no portal (spec GH-075)

- O catálogo `GET /api/v1/eligibility/criteria` (`EligibilityCatalog`) é montado das constantes de `EligibilityContract`. Critério novo ou limite novo: mude a validação e o catálogo juntos; o teste `Catalog_DescribesEveryCriterionType_...` falha se um tipo do enum ficar de fora.
- Os atributos que cada critério pede ao satélite estão só em `EligibilityAttributes`, usado pelo catálogo e pelos `requiredAttributes` de `GET /satellite/campaigns`.

### [Skill] Endurecimento (spec GH-071)

- **Token do satélite:** leva a claim `stamp` (`SatelliteApp.SecurityStamp`), conferida no `OnTokenValidated` por `ISatelliteAppStatus` (cache de `Auth:Satellite:StampCacheSeconds`). Toda mudança que deve derrubar tokens chama `app.RotateStamp()` e, depois do `SaveChanges`, `appStatus.Forget(app.Id)`. Nos testes, `TestAuth.CreateSatelliteToken` usa o id e o carimbo reais do `pdv-demo`.
- **Listagens:** `PageRequest.Parse(page, pageSize)` (sem os dois, traz tudo) e o total em `X-Total-Count` (`PagingHeaders`). O status efetivo no SQL está em `EffectiveStatusFilters`; ao mudar `Campaign.EffectiveStatus` ou `Voucher.EffectiveStatus`, mude os predicados junto (o teste `CampaignStatusFilterInTheDatabase_...` confere a paridade).
- **Concessão:** `GetApprovedCampaignsAsync(networkId, utcNow)` só traz agendada, ativa ou pausada dentro da vigência; o resto não chega ao avaliador (`NoCampaignMatched`).
- **Trilha:** seção que pode crescer com a lista precisa de resumo próprio (alvos, alvos de resgate, escopo, público), com o que entrou e saiu no depois, senão dois resumos iguais escondem a troca. `AppendAudit` grava `truncated` se ainda passar de `AuditJson.MaxPayloadLength`.

### [Skill] Rede do recurso × rede informada (spec GH-095)

- **Recurso carregado pelo id** (rota ou id no corpo): `NetworkScope.EnsureVisible(currentUser, recurso.NetworkId, () => <exceção de "não encontrado" do recurso>)`. Outra rede responde igual ao inexistente (`404`, ou o `422` do campo), para não revelar que o id existe (SEC-14).
- **Rede informada por quem chama** (`networkId` no filtro ou no corpo, `/networks/{id}`): `NetworkScope.Ensure` e o `[ValidateTenantScope]`, com `403 SCOPE_FORBIDDEN` (US-02.5).
- Serviços novos da Application são registrados em `Application/DependencyInjection.cs` (`AddApplication()`); configuração nova é conferida em `StartupConfiguration.ValidateConfiguration`, que roda antes do `--migrate`.

### [Skill] Motor e contrato (spec GH-097)

- **Listagem nova:** paginação opcional desde o início. O repositório recebe `PageRequest?`, ordena com o id no desempate e termina em `ToPagedAsync` (`QueryPaging`); o controller devolve `this.OkPage(result)`, que escreve o `X-Total-Count`.
- **Escrita da campanha:** carregue por `RequireExistingAsync`/`RequireForUpdateAsync` (conferem o `If-Match`) e grave por `SaveGuardedAsync` (sobe a `version`). Uma escrita que fuja desses dois não conta versão nem recusa a edição antiga.
- **Idempotência por `transactionId`:** toda devolução da transação repetida passa por `PurchaseFingerprint.EnsureSame`. Campo novo que muda a compra entra no texto canônico de `PurchaseFingerprint`; atributo do público não entra.

### [Skill] Endurecimento de produção (spec GH-081)

- `Api/Security/ProductionHardeningExtensions.cs`: `builder.AddProductionHardening()` registra as opções (lidas depois do `Build`, como `AuthOptions`); `app.UseProductionHardening()` valida e entra antes de `UseExceptionHandler`, `UseHttpsRedirection`, `UseCors` e `UseRateLimiter`. Configuração inválida impede a inicialização (`Configuração inválida`).
- Proxy: sem `Hosting:ForwardedHeaders:KnownProxies` ou `KnownNetworks` (CIDR), nenhum `X-Forwarded-*` é aceito. Atrás de proxy, sem isso o limite por IP (login e `POST /satellite/token`) vê só o IP do proxy.
- Fora de Development e Testing: `AllowedHosts` não pode ser `*` nem vazio, e valor com `nao-usar-em-producao` na seção `Auth` derruba o startup. Teste que sobe com `UseEnvironment("Production")` precisa de `AllowedHosts` (ex.: `localhost`) nas configurações.
- Cabeçalhos de segurança e HSTS em `Hosting:SecurityHeaders`; a CSP da API não vale em Development.
- O bloqueio de `POST /satellite/token` por `clientId` + IP é `DatabaseSatelliteTokenRateLimiter` (tabela `satellite_token_attempts`), assíncrono, com `LockoutRemainingAsync` para o `Retry-After`.
- Testes em `tests/VoucherCampaigns.IntegrationTests/Hardening` sobem um host mínimo com `TestServer`, sem `ApiFactory` nem banco.
- `appsettings.Development.json` fica fora do `dotnet publish`; `.gitleaks.toml` tem exceção para ele. Nunca coloque segredo novo ali. Segurança de pacotes e segredos em `.github/workflows/security.yml`; testes em PostgreSQL no job `ci-postgres` do `standard.yml`.

### [Skill] Dependências entre Camadas

- `Domain` não referencia nada; `Application` → `Domain`; `Infrastructure` → `Application`; `Api` compõe tudo.
- Versões de pacotes NuGet ficam somente em `Directory.Packages.props`; warnings quebram o build (`Directory.Build.props`).
