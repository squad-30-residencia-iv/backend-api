# 📋 Especificação Técnica: GH-095 - Higiene da API (SEC-14, QUA-03 a QUA-06 e QUA-08)

> Status: Completed
> História de Usuário Relacionada: issue #95 (Grupo 5 da auditoria; fatia da issue #71)
> Responsável: Iago V. R.
> Data: 2026-12-03

---

## 1. Contexto & Regras de Negócio

Fatia escolhida pela squad em 2026-12-03 entre os pendentes da auditoria do mentor (`docs/squad-30__backend-api.md`, reconferida na #80). São achados de severidade baixa ou informativa. Só o SEC-14 muda o contrato. O resto é arrumação interna sem efeito para o portal e o PDV, fora o `Retry-After` novo do QUA-05.

Respostas aos pontos em aberto da issue (2026-12-03): PA-1 aceito (404 nos dois casos); PA-2: os dois códigos 429 ficam; PA-3: o QUA-07 vai para uma issue no frontend, aberta depois deste grupo e do próximo (seção 6).

### SEC-14: 404 em vez de 403 para recurso de outra rede

Hoje o serviço carrega o recurso pelo id (`404` se não existe) e depois confere a rede (`403 SCOPE_FORBIDDEN` se é de outra). A diferença confirma a quem chama que o id existe em outra rede (CWE-204).

Passa a valer, para **quem não é administrador da plataforma**: recurso de outra rede responde exatamente como recurso inexistente, com o mesmo status, código e mensagem. Há dois tipos de chamada:

| Tipo | Exemplo | Hoje | Passa a ser |
|---|---|---|---|
| **A. Recurso pelo id** (rota) | `GET /campaigns/{id}` de outra rede | `403 SCOPE_FORBIDDEN` | `404 NOT_FOUND`, com a mensagem do recurso |
| **B. Id referenciado no corpo** | região de outra rede no `POST /establishments` | `403 SCOPE_FORBIDDEN` | o `422` de "não encontrado" que já existe para aquele campo |
| **C. Rede informada por quem chama** | `GET /campaigns?networkId=` de outra rede, `POST /regions` com `networkId` de outra rede, `GET /networks/{id}` | `403 SCOPE_FORBIDDEN` | **sem mudança** |

O tipo C continua `403` porque a resposta não depende da existência da rede: um id qualquer de outra rede, existente ou não, já recebe o mesmo `403`. É a regra do backlog na US-02.5 ("Escopo organizacional fora da sua permissão de acesso"), e o `ValidateTenantScope` segue igual.

Pontos que mudam (17):

| Serviço | Onde | Resposta nova |
|---|---|---|
| `CampaignService` | `GetByIdAsync`, `DuplicateAsync`, `GetEligibleCustomersAsync`, `SimulateEligibilityAsync`, `RequireExistingAsync` (todas as escritas na campanha) | `404`, "Campanha não encontrada" (`CampaignContract.CampaignNotFound`) |
| `CampaignTagService` | `RequireAsync` (editar, inativar) | `404`, `CampaignTagContract.NotFound` |
| `CustomerGroupService` | `RequireAsync` e a troca de membros | `404`, `CustomerGroupErrors.NotFoundMessage` |
| `CustomerGroupService` | grupo de outra rede na lista de grupos da campanha e na prévia (`EnsureActiveInNetworkAsync`) | `422` com o código do grupo inexistente (`CustomerGroupErrors.NotFoundCode`) |
| `DashboardService` | painel da campanha | `404`, "Campanha não encontrada" |
| `RegionService` | região pelo id | `404`, `OrganizationContract.RegionNotFound` |
| `EstablishmentService` | lista por `regionId` | `404`, `OrganizationContract.RegionNotFound` |
| `EstablishmentService` | região do corpo na criação e na importação em lote | `422 ESTABLISHMENT_REGION_NOT_FOUND` |
| `EstablishmentService` | loja pelo id (`RequireInScopeAsync`) | `404`, `OrganizationContract.EstablishmentNotFound` (hoje a loja de outra rede passa pela região e responde `403`) |
| `AuditQueryService` | entrada da trilha pelo id | `404`, `AuditQueryContract.EntryNotFound` |
| `PortalVoucherQueryService` | voucher pelo id | `404`, `PortalVoucherContract.VoucherNotFound` |

O administrador da plataforma não muda: ele enxerga todas as redes. As escritas de tag, grupo e loja (e a importação de lojas) são só do administrador hoje; nelas a troca é defensiva, para valer se outro papel passar a escrever.

### QUA-03: código morto

Conferido na `staging` `ca1e9e9`. A entidade `Domain.Entities.EligibilityCriterion`, o `DbSet` dela e as duas policies apontadas já foram resolvidos: as policies hoje são usadas pelos controllers do satélite. Sobram:

- `PortalCorsOptions.PolicyName`: nenhum código usa, porque o `UseCors` monta a policy na hora. Sai.
- Pacote `System.IdentityModel.Tokens.Jwt` no `Infrastructure.csproj`: nenhum tipo dele é usado. O código usa `JsonWebTokenHandler` (`Microsoft.IdentityModel.JsonWebTokens`), que hoje só chega **por dentro** desse pacote. A referência passa a ser direta ao `Microsoft.IdentityModel.JsonWebTokens`, na mesma versão (8.23.0), e o `System.IdentityModel.Tokens.Jwt` sai do `Directory.Packages.props` (D-3).

### QUA-04: serviço de aplicações satélite na camada certa

`SatelliteAppManagementService` está na `Infrastructure`, usa o `AppDbContext` direto, tem 7 mensagens de validação escritas no próprio código, usa nomes de campo em minúsculas (`"name"`) e é registrado com o nome completo do tipo. Passa a ser:

- **Serviço:** `Application/Identity/SatelliteAppManagementService.cs`, falando só com portas.
- **Porta de dados:** `ISatelliteAppRepository` (`Application/Identity`), com `GetNetworkActiveAsync`, `AddAsync` (o `clientId` repetido continua decidido pelo índice único, com `ConstraintSave`, como na GH-071 QUA-01), `FindAsync`, `FindForUpdateAsync`, `ListByNetworkAsync` e `SaveAsync`. A implementação fica em `Infrastructure/Persistence/Repositories/SatelliteAppRepository.cs`.
- **Segredo:** `ISatelliteSecretGenerator`, uma porta para gerar e fazer o hash do segredo, porque o `PasswordHasher` e o `RandomNumberGenerator` ficam na `Infrastructure`. O formato não muda (`sec_` + 48 hexadecimais) e o hash também não (PBKDF2 do `PasswordHasher`).
- **Mensagens e códigos:** `SatelliteAppContract`, com as mensagens de validação, e `SatelliteAppErrors`, com os códigos de `422`. Os textos e códigos atuais não mudam.
- **Validação:** `InputValues.RequiredText`/`RequiredId`, como nos outros serviços. O campo do erro passa a vir em PascalCase (`Name`, `ClientId`, `NetworkId`, `Scopes`), como no resto da API (D-4).

O comportamento não muda: mesmas rotas, mesmos status, mesmos códigos, carimbo do token girado nas mesmas situações e `ISatelliteAppStatus.Forget` depois de gravar.

### QUA-05: o código 429 do bloqueio do token no catálogo

O `POST /satellite/token` tem duas proteções, e cada uma tem seu código, como já está no `docs/integracao-pdv.md`:

| Proteção | Quando | Código | `Retry-After` |
|---|---|---|---|
| Limite por IP (`SatelliteTokenRateLimitOptions`) | mais de 20 pedidos por minuto do mesmo IP | `SATELLITE_TOKEN_RATE_LIMITED` | já tem |
| Bloqueio por `clientId` + IP (`SatelliteTokenRateLimiter`) | 5 segredos errados em 1 minuto | `SATELLITE_TOKEN_RATE_LIMIT_EXCEEDED` | **passa a ter** |

- O código do bloqueio vai para `ErrorCodes.SatelliteTokenLockedOut` e a mensagem para `ApiProblems.SatelliteTokenLockedOutDetail`. Os dois valores continuam os de hoje.
- O limitador passa a informar quanto falta do bloqueio: `IsLockedOut` dá lugar a `TimeSpan? LockoutRemaining(clientId, origin)`, que devolve `null` quando não há bloqueio. O controller manda `Retry-After` com os segundos que faltam, arredondados para cima, no mínimo 1.

### QUA-06: registro de dependências e configurações

- **`AddApplication()`**: novo `Application/DependencyInjection.cs` registra os 17 serviços que hoje estão um a um no `Program.cs`, mais o `SatelliteAppManagementService` (QUA-04). O `Program.cs` chama `AddApplication()`, como já faz com `AddInfrastructure()`. Para isso a `Application` passa a referenciar `Microsoft.Extensions.DependencyInjection.Abstractions`, só as abstrações.
- **Configurações**: ficam os records com `FromConfiguration` e `Validate()` (D-1). Muda a conferência na subida: a lista solta de `GetRequiredService<...Options>()` no `Program.cs` vira um único `app.Services.ValidateConfiguration()` (`Api/Configuration/StartupConfiguration.cs`), que resolve todas as configurações e faz a recusa da chave de desenvolvimento fora de `Development`. Continua rodando antes do `--migrate`.
- **CORS**: o registro do `PortalCorsOptions` sai do meio do `Program.cs` para um `AddPortalCors()` (`Api/Cors`), ao lado das opções.

### QUA-08: specs do SDD com status errado

O `.pyc` já foi resolvido: nenhum está versionado, e `__pycache__/` e `*.pyc` estão no `.gitignore`. As specs em `completed/` são a memória do SDD e ficam, mas com o status certo:

- `GH-023-base-motor-e-decisoes.md`: `Status: Completed (substituída em partes)`. A nota do topo passa a dizer, logo no início, que a `CampaignCondition` e a `EligibilityCriterion` da seção 3 não existem mais e que valem a US-01.4 e a `GH-023-reconciliar-condicoes-e-corrigir-main.md`. O corpo não muda: é o registro do que foi decidido na época.
- `GH-061-cancelar-campanha.md`: diz `In Progress`, mas a issue #61 foi fechada e o PR #63 está na `main`. Passa a `Completed`, mantendo o texto sobre as decisões e os PAs da issue #62.
- `docs/PROJECT_STATE.md`: a observação de 2026-11-08 sobre o corpo da GH-023 dizer `Draft` sai.

### 1.1 Decisões

| # | Ponto | Decisão |
|---|---|---|
| D-1 | Trocar as configurações por `IOptions<T>` com `ValidateOnStart`, como sugere o QUA-06. | **Não nesta fatia.** O `ValidateOnStart` só roda no `StartAsync` do host, e o `--migrate` termina antes disso: a migração do deploy rodaria sem conferir a configuração. Os `FromConfiguration` também dão mensagens com a chave exata (`'Vouchers:ReservationMinutes' deve ser um número inteiro`), que o `Bind` não dá, e têm testes próprios. Fica a conferência centralizada num lugar só. |
| D-2 | Como esconder a outra rede. | Um método novo, `NetworkScope.EnsureVisible(currentUser, networkId, notFound)`, que lança a exceção de "não encontrado" do próprio recurso. O `NetworkScope.Ensure` (403) fica para o tipo C. Mesma regra para todos os serviços, sem mudar consultas nem repositórios. |
| D-3 | `System.IdentityModel.Tokens.Jwt`. | Trocado pela referência direta ao `Microsoft.IdentityModel.JsonWebTokens`, que é o que o código usa. Só remover o pacote quebraria o build da `Infrastructure`. A `Api` continua recebendo o pacote por dentro do `JwtBearer`, o que não é problema nosso. |
| D-4 | Nome do campo no `400` das aplicações satélite. | PascalCase, como no resto da API. O frontend não depende da chave: o formulário valida antes de enviar, e o `problemDetails.ts` mostra a primeira mensagem de `errors`, seja qual for a chave (conferido na `origin/staging` do `frontend-web`). Entra no aviso ao frontend (seção 6). |
| D-5 | Testes do SEC-14. | Os testes de integração que esperam `403` para recurso de outra rede passam a esperar o `404` ou o `422` da tabela. Os do tipo C continuam `403`. Cada serviço da tabela ganha pelo menos um caso "outra rede responde igual a inexistente", comparando status, `code` e `detail`. |

---

## 2. Contratos & Schemas

- **Muda (SEC-14):** recurso de outra rede responde `404 NOT_FOUND` ou o `422` de "não encontrado" do campo, nos 17 pontos da tabela. O `403 SCOPE_FORBIDDEN` continua para a rede informada por quem chama.
- **Muda (QUA-05):** o `429 SATELLITE_TOKEN_RATE_LIMIT_EXCEEDED` ganha o cabeçalho `Retry-After`. Código e mensagem iguais.
- **Muda (QUA-04, D-4):** no `400` de `POST`/`PUT /satellite/apps` montado pelo serviço, a chave do campo em `errors` passa a vir em PascalCase.
- **Sem mudança:** rotas, DTOs, banco e migrações.

---

## 3. Especificação do Serviço

- `NetworkScope.EnsureVisible(ICurrentUser currentUser, Guid networkId, Func<Exception> notFound)`: se quem chama não é administrador e a rede é outra, lança `notFound()`.
- `ISatelliteAppRepository`, `ISatelliteSecretGenerator`, `SatelliteAppContract` e `SatelliteAppErrors` em `Application/Identity`; `SatelliteAppRepository` e `SatelliteSecretGenerator` na `Infrastructure`.
- `ISatelliteTokenRateLimiter.LockoutRemaining(string clientId, string? origin = null)`: `TimeSpan?` no lugar de `IsLockedOut`.
- `Application.DependencyInjection.AddApplication(IServiceCollection)`.
- `StartupConfiguration.ValidateConfiguration(IServiceProvider, IHostEnvironment)` e `PortalCorsSetup.AddPortalCors(IServiceCollection)` na `Api`.

---

## 4. Checklist de Implementação

- [x] 1. SEC-14: `NetworkScope.EnsureVisible` e os 17 pontos da tabela
- [x] 2. QUA-03: tirar `PortalCorsOptions.PolicyName`; trocar `System.IdentityModel.Tokens.Jwt` por `Microsoft.IdentityModel.JsonWebTokens`
- [x] 3. QUA-04: portas, contrato e erros na `Application`; serviço movido; repositório e gerador de segredo na `Infrastructure`
- [x] 4. QUA-05: código e mensagem no catálogo; `LockoutRemaining`; `Retry-After` no bloqueio
- [x] 5. QUA-06: `AddApplication()`, `ValidateConfiguration()` e `AddPortalCors()`
- [x] 6. QUA-08: status das specs GH-023 e GH-061 e observação do `PROJECT_STATE`
- [x] 7. Testes, build sem warnings e `dotnet test` (SQLite e PostgreSQL)

---

## 5. Casos de Teste Essenciais

- [x] SEC-14, tipo A: analista de outra rede pede campanha, tag, grupo, região, loja, entrada da trilha, voucher e painel da campanha pelo id: recebe o mesmo `404` (status, `code` e `detail`) que recebe para um id inexistente (`NetworkVisibilityEndpointTests`, `GetCampaignsEndpointTests`, `CatalogAndOrganizationEndpointTests` e os testes de "outra rede" das rotas de campanha).
- [x] SEC-14, tipo B: grupo de outra rede na campanha e na prévia recebe o mesmo `422` do grupo inexistente. A região de outra rede na loja não tem teste HTTP: só o administrador grava lojas, e ele enxerga todas as redes.
- [x] SEC-14, tipo C: `GET /campaigns?networkId=<outra>` e `POST /regions` com outra rede continuam `403 SCOPE_FORBIDDEN`.
- [x] SEC-14: o administrador da plataforma continua alcançando o recurso de qualquer rede (loja de outra rede).
- [x] QUA-04: os testes atuais de `/satellite/apps` passam sem mudança de status e código; o `400` do serviço traz o campo em PascalCase; os testes do serviço usam o repositório e o gerador reais sobre SQLite em memória, mais o caso de aplicação inexistente em cada operação.
- [x] QUA-05: 5 segredos errados → `429 SATELLITE_TOKEN_RATE_LIMIT_EXCEEDED` com `Retry-After` entre 1 e 60; depois do bloqueio, o token volta a sair.
- [x] QUA-06: a API não sobe com configuração inválida (testes atuais de configuração); `--migrate` continua recusando configuração inválida.
- [x] Build sem warnings e `dotnet test` verde no SQLite (346 unitários e 644 de integração, 1 ignorado). No PostgreSQL (`docker compose`, porta 5433), duas rodadas inteiras tiveram 4 e 5 falhas por `TimeoutException` do Npgsql ao criar ou apagar os bancos de teste, em testes diferentes a cada rodada e fora do código desta fatia; os que falharam, junto com os novos, passaram isolados (47 de 47).

---

## 6. Pontos em aberto

| # | Ponto | Por que fica de fora agora | Quando / onde retomar |
|---|---|---|---|
| PA-1 | **QUA-07:** retirar `newSecret` e `isActive` da resposta das aplicações satélite (o segredo sai duas vezes). | Decisão de 2026-12-03: a mudança de contrato espera a validação da equipe do front. A conferência no código do frontend (todas as branches) mostrou que só `clientSecret` e `active` são usados (comentário na #95). | Na issue do frontend que será aberta depois deste grupo e do próximo. Com o aceite, é uma mudança de duas linhas em `SatelliteAppModels.cs`. |
| PA-2 | **Aviso ao frontend** das mudanças desta fatia: `404` no lugar de `403` para recurso de outra rede (SEC-14) e campo em PascalCase no `400` das aplicações satélite (D-4). | O usuário quer um aviso só, reunindo este grupo e o próximo. | Mesma issue do frontend do PA-1. No código do portal (`origin/staging`), o `403 SCOPE_FORBIDDEN` só aparece nos mocks (`campaigns.ts`, `portalReads.ts`), que precisam passar a devolver `404` no caso de recurso pelo id. |
| PA-3 | **`422` de referência a outra rede com código próprio:** `CAMPAIGN_SCOPE_OUTSIDE_NETWORK` (escopo da campanha), `CAMPAIGN_TAG_OUTSIDE_NETWORK` (tags) e o `400` de loja ou região fora da rede no filtro do painel. Também mostram que o id existe em outra rede. | Não são o 404 × 403 do SEC-14. São códigos de `422` documentados e tratados no portal, com mensagens próprias, e juntá-los ao "não encontrado" muda o contrato de três telas. O risco é o mesmo, e baixo: os ids são Guid v7. | Numa próxima fatia de endurecimento (#71), junto do aviso ao frontend, se o PO quiser estender a regra do SEC-14. |
| PA-4 | **`IOptions<T>` e `ValidateOnStart`** (resto do QUA-06). | D-1: o `--migrate` termina antes do `StartAsync`, e as mensagens dos `FromConfiguration` são melhores. | Se alguma configuração precisar ser recarregada sem reiniciar (`IOptionsMonitor`), o que hoje não acontece. |
| PA-5 | **Avisar o PDV** do `Retry-After` novo no `429 SATELLITE_TOKEN_RATE_LIMIT_EXCEEDED`. | É só um cabeçalho a mais, e nenhum PDV depende da ausência dele. | Atualizar a seção 3 do `docs/integracao-pdv.md` nesta fatia; o envio ao time do PDV segue o item que já está no `PROJECT_STATE`. |
