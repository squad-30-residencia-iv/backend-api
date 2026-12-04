# 📋 Especificação Técnica: GH-097 - Motor e contrato (SEC-06, SEC-23, ARQ-01 e PERF-03)

> Status: Completed
> História de Usuário Relacionada: issue #97 (Grupo 3 da auditoria; fatia da issue #71)
> Responsável: Iago V. R.
> Data: 2026-12-03

---

## 1. Contexto & Regras de Negócio

O Grupo 3 foi escolhido pela squad em 2026-12-03. O usuário aceitou as recomendações dos pontos em aberto da #97 no mesmo dia: PA-1, PA-2, PA-4 e PA-5 seguem a recomendação, e o PA-3 (SEC-24) fica sem mudança (seção 6).

Validado contra a `staging` `ca1e9e9`. Três itens já tinham sido tratados em parte (GH-047, GH-066, GH-071); esta spec cobre o que sobra.

### SEC-06: retirar a `GET` com o CPF na URL

- Sai `GET /api/v1/satellite/customers/{document}/vouchers`, que estava obsoleta desde a GH-066 (D-9). Com ela saem a chave `Satellite:LegacyVoucherLookupSunset`, os cabeçalhos `Deprecation`, `Link` e `Sunset` e o log de uso (GH-071 D-7).
- Fica só `POST /api/v1/satellite/customers/vouchers/search`, que o guia do PDV (`docs/integracao-pdv.md`, #78) já manda usar.
- A rota retirada passa a responder `404`, como qualquer rota inexistente.
- **Por que agora:** a GH-071 deixou a retirada para quando o log de uso ficasse vazio (PA-3). Ainda não há deploy nem PDV em produção, então não existe chamador para medir. Retirar antes do primeiro deploy evita que o PDV real comece pela rota errada.

### SEC-23: repetição da transação com pedido diferente

Hoje a concessão e o resgate com o mesmo `transactionId` devolvem a decisão original sem olhar o pedido (GH-045 D-3 e PA-4; GH-049). Um reenvio com outro carrinho, outra loja ou outro CPF recebe a resposta antiga sem aviso, e o erro do integrador passa despercebido.

Passa a valer:

- **Impressão do pedido:** a concessão e o resgate gravam `request_hash`, o SHA-256 em hexadecimal (64 caracteres) do pedido em forma canônica, montada depois da validação (`PurchaseParsing.Parse`):
  - CPF só com dígitos, loja, canal (`Physical`/`Virtual`) e total com duas casas, em cultura invariante;
  - itens com o código em maiúsculas (`ToUpperInvariant`, como a busca do catálogo), a quantidade e o preço unitário, **ordenados**. A ordem das linhas do carrinho não muda a compra;
  - na concessão, também `customerPurchaseCount`, porque entra na avaliação das condições;
  - no resgate, também o `voucherId`.
- **Fora da impressão:** os atributos do público (`customer.birthDate`, `state`, `cityCode`, `loyaltyMember`, `history`). A GH-047 já decidiu que a repetição devolve a decisão original mesmo com outros atributos, e eles podem mudar de uma tentativa para outra sem mudar a compra.
- **Repetição igual:** devolve a decisão original, como hoje.
- **Repetição diferente:** `422 TRANSACTION_PAYLOAD_MISMATCH`, "Esta transação já foi enviada com outros dados. Use outro transactionId para uma compra diferente.", nos dois serviços. A recusa não grava nada.
- **Resgate com outro voucher:** continua `422` com o motivo `TransactionAlreadyRedeemed` (US-07.3, cenário 4), que já existia e é mais específico. A impressão é conferida quando o voucher é o mesmo.
- **Linhas antigas:** concessão ou resgate gravados antes desta mudança têm `request_hash` nulo e não são comparados.
- A comparação vale em todos os pontos onde a transação repetida é devolvida: antes da avaliação, depois da recusa e depois de perder a corrida da gravação (`TrySaveChangesAsync`).

### ARQ-01: versão da campanha exposta ao portal

A trava da GH-047 (`SaveIfUnchangedAsync`) impede que duas **requisições** simultâneas se somem. Ela não vê a edição feita fora do tempo: o analista A abre a tela, o B salva e o A salva por cima, porque cada requisição lê o estado mais recente.

- **Coluna nova `campaigns.version`** (inteiro, não nulo, padrão 1). A campanha criada ou duplicada nasce com 1. Cada gravação que passa por `SaveIfUnchangedAsync` soma 1, no mesmo comando que reivindica a linha. Isso inclui as 18 escritas da campanha: seções do rascunho, transições, tags e cancelamento.
- **`version`** entra no `CampaignResponse`, e toda resposta de `/campaigns` que traz uma campanha (leitura, criação e escritas) devolve também o cabeçalho `ETag: "<version>"`, para o portal encadear as edições sem reler (D-7).
- **`If-Match` opcional** nas escritas da campanha (`PUT`/`POST` em `/campaigns/{id}/...`):
  - **sem o cabeçalho:** nada muda. Vale só a trava por requisição, e o portal atual continua funcionando;
  - **com o cabeçalho:** se a versão lida não for a informada, a resposta é `412 CAMPAIGN_VERSION_MISMATCH`, "A campanha foi alterada depois que você a abriu. Recarregue e tente de novo.", e nada é gravado. O cabeçalho aceita `"3"`, `3` e `W/"3"`. O `*` não confere nada;
  - **cabeçalho mal formado:** `400 VALIDATION_ERROR` no campo `If-Match`.
- O cabeçalho chega ao serviço por uma porta da Application (`ICampaignVersionPrecondition`), lida pela `Api`. A conferência é feita depois de carregar a campanha e antes de qualquer regra, e a trava por requisição garante que nada mudou entre a conferência e a gravação.
- **Por que uma coluna e não o `updated_at`:** o PostgreSQL guarda microssegundos e o .NET guarda frações de 100 ns. A versão devolvida logo depois de gravar seria diferente da lida depois, e daria falso conflito.

### PERF-03: paginação opcional em todas as listagens

`GET /campaigns`, `GET /vouchers` e os membros do grupo já paginam (GH-071 D-5). Ganham o mesmo contrato:

| Rota | Ordem (estável) |
|---|---|
| `GET /networks` | nome, id |
| `GET /regions` | nome, id |
| `GET /establishments` | a atual, com id no desempate |
| `GET /categories` | nome, id |
| `GET /products` | a atual, com id no desempate |
| `GET /campaign-tags` | nome, id |
| `GET /customer-groups` | nome, id |
| `GET /satellite/apps` | nome, id |
| `GET /audit-entries` | mais recente primeiro, id no desempate |
| `POST /satellite/customers/vouchers/search` | a atual, com id no desempate; `page` e `pageSize` no corpo |

- **Contrato (o da GH-071 D-5):** `page` (a partir de 1) e `pageSize` (1 a 100), na query (no corpo, para a busca do satélite). Com qualquer um dos dois, a rota pagina e devolve o total em `X-Total-Count`. Página ou tamanho inválidos dão `400 VALIDATION_ERROR`.
- **Sem os dois, a rota devolve tudo, como hoje.** O `X-Total-Count` vem nos dois casos.
- **Na busca de vouchers do satélite,** o filtro de status passa para o SQL (`EffectiveStatusFilters`, como no portal), para a contagem e a página baterem com o filtro.
- **Por que opcional:** o portal pede listas inteiras em `campaigns.ts`, `vouchers.ts`, `audit.ts`, `catalog.ts` e `registry.ts`, e paginar à força quebraria telas e seletores. Tornar obrigatório fica para depois de o portal migrar (seção 6).

### 1.1 Decisões

| # | Ponto | Decisão |
|---|---|---|
| D-1 | Código da repetição diferente. | `422`, no padrão dos `422` da API e do rascunho IETF de `Idempotency-Key` ("422 para a mesma chave com outro conteúdo"). O mentor sugeriu `409`; o PA-2 da #97 escolheu `422`. |
| D-2 | Onde guardar a impressão. | Coluna `request_hash` em `concessions` e `redemptions`, nula para as linhas antigas. Não há índice: a busca continua sendo por rede e `transactionId`. |
| D-3 | `If-Match` com status `412`. | É o status do HTTP para precondição falha (RFC 9110), diferente do `422 CAMPAIGN_CONCURRENT_UPDATE` da corrida entre requisições, que continua igual. |
| D-4 | Versão nas linhas existentes. | A migração cria a coluna com padrão 1. As campanhas existentes começam em 1. |
| D-5 | Ordem estável nas listas paginadas. | Toda lista paginada desempata pelo id. Sem isso, duas páginas podem repetir ou pular uma linha. |
| D-6 | `X-Total-Count` sem paginação. | Vem também sem `page`/`pageSize`, com o tamanho da lista. É o que `GET /campaigns` já faz. |
| D-7 | Onde vai o `ETag`. | Num filtro de resultado do `CampaignsController` (`[CampaignETag]`), em toda resposta com um `CampaignResponse`. Decidido na implementação: só no `GET` obrigaria o portal a reler a campanha depois de cada edição para mandar o próximo `If-Match`. |
| D-8 | CORS. | Decidido na implementação: sem `If-Match` na lista de cabeçalhos aceitos, o navegador barraria a escrita do portal; sem expor `ETag` e `X-Total-Count`, o JavaScript do portal não os leria em outra origem. O `X-Total-Count` já faltava desde a GH-071. |
| D-9 | `If-Match` em `duplicate` e `eligibility/simulate`. | Ignorado: as duas não gravam na campanha lida (a duplicação cria outra). |
| D-10 | Base da branch. | A branch saiu da `feat/GH-95-higiene-da-api` (PR #96, ainda sem merge), que mexe nos mesmos serviços, controllers e `Program.cs`. O PR desta fatia mostra os commits da GH-095 até o #96 entrar na `staging`. |

---

## 2. Contratos & Schemas

- **Sai:** `GET /api/v1/satellite/customers/{document}/vouchers` (SEC-06).
- **Novo `422`:** `TRANSACTION_PAYLOAD_MISMATCH` em `POST /satellite/concessions` e `POST /satellite/redemptions`.
- **Novo campo:** `version` (inteiro) no `CampaignResponse`; `ETag` em toda resposta de `/campaigns` que traz uma campanha.
- **CORS do portal:** aceita o cabeçalho `If-Match` e expõe `ETag` e `X-Total-Count` (D-8).
- **Novo cabeçalho opcional:** `If-Match` nas escritas de `/campaigns/{id}/...`, com `412 CAMPAIGN_VERSION_MISMATCH`.
- **Novos parâmetros opcionais:** `page` e `pageSize` nas 10 listagens da tabela, com `X-Total-Count`; `CustomerVouchersSearchRequest` ganha `Page` e `PageSize`.
- **Banco:** `campaigns.version` (int, não nulo, padrão 1), `concessions.request_hash` e `redemptions.request_hash` (`varchar(64)`, nulos). Migração `MotorAndContractHardening` nos dois provedores.

---

## 3. Especificação do Serviço

- `PurchaseFingerprint.ForConcession(ParsedPurchase, int?)` e `ForRedemption(ParsedPurchase, Guid)` (Application/Vouchers): texto canônico → SHA-256 hexadecimal minúsculo.
- `ConcessionService` e `RedemptionService`: gravam `RequestHash` e, ao devolver uma transação repetida, comparam com `ConcessionErrors.PayloadMismatchCode`.
- `ICampaignVersionPrecondition { int? ExpectedVersion }` (Application) e `HttpCampaignVersionPrecondition` (Api, lê o `If-Match`); `CampaignService.RequireExistingAsync` confere.
- `CampaignRepository.SaveIfUnchangedAsync`: `SetProperty(version, version + 1)` no comando que reivindica a linha.
- `PageRequest.Parse` nas listagens; os repositórios aplicam a ordem, o `Skip`/`Take` e a contagem por uma extensão comum (`ToPagedAsync`).

---

## 4. Checklist de Implementação

- [x] 1. SEC-06: retirar a rota, a configuração e os testes da rota antiga; atualizar o guia do PDV
- [x] 2. SEC-23: `PurchaseFingerprint`, coluna `request_hash`, conferência na concessão e no resgate
- [x] 3. ARQ-01: coluna `version`, `version` na resposta, `ETag`, `If-Match` opcional com `412`
- [x] 4. PERF-03: paginação opcional nas 10 listagens, com ordem estável e `X-Total-Count`
- [x] 5. Migração nos dois provedores, conferida num banco existente
- [x] 6. Testes, build sem warnings e `dotnet test` (SQLite e PostgreSQL)

---

## 5. Casos de Teste Essenciais

- [x] SEC-06: a rota `GET` antiga responde `404`; a busca por `POST` continua igual.
- [x] SEC-23: concessão repetida igual (itens em outra ordem, código em minúsculas) devolve a mesma concessão; com outro total, outra loja, outro CPF, outro item ou outro `customerPurchaseCount`, responde `422 TRANSACTION_PAYLOAD_MISMATCH`; com outros atributos do público, devolve a original.
- [x] SEC-23: resgate repetido igual devolve o mesmo resgate; com outro carrinho, `422 TRANSACTION_PAYLOAD_MISMATCH`; com outro voucher, continua `TransactionAlreadyRedeemed`.
- [x] SEC-23: concessão gravada sem `request_hash` (linha antiga) não é comparada.
- [x] ARQ-01: a campanha nasce com `version` 1, cada edição soma 1 e o `GET` traz `ETag`.
- [x] ARQ-01: escrita com `If-Match` da versão atual grava; com versão antiga, `412` sem gravar; sem `If-Match`, grava como hoje; `If-Match` inválido, `400`.
- [x] PERF-03: cada listagem da tabela pagina com `page`/`pageSize`, devolve `X-Total-Count` e sem os parâmetros devolve tudo; página inválida dá `400`.
- [x] Build sem warnings e `dotnet test` verde no SQLite e no PostgreSQL.

---

## 6. Pontos em aberto

| # | Ponto | Por que fica de fora agora | Quando / onde retomar |
|---|---|---|---|
| PA-1 | **SEC-24: o gestor que editou o rascunho pode aprovar a mesma campanha.** | É decisão de negócio, e o cliente ainda não respondeu essa pergunta. Em 2026-11-18 ele decidiu que basta uma aprovação (GH-066 PA-4, GH-068); a pergunta sobre o editor ficou sem resposta. O risco já é limitado, porque só o analista submete e só o gestor aprova, então quem submete nunca aprova. Bloquear sem a decisão poderia travar redes com um único gestor. | Quando o cliente responder. A mudança é pequena: guardar quem editou o rascunho e recusar a aprovação com `422 CAMPAIGN_APPROVER_IS_EDITOR`. |
| PA-2 | **Paginação obrigatória.** | O portal depende das listas inteiras (seção 1, PERF-03), e paginar à força quebraria telas e seletores. | Depois de o portal migrar, pela issue do frontend que vai reunir os avisos dos Grupos 5 e 3. Aí `PageRequest.Parse` passa a usar a página 1 e 20 itens como padrão. |
| PA-3 | **`If-Match` obrigatório** nas escritas da campanha. | O portal ainda não manda o cabeçalho; obrigatório, quebraria todas as edições. | Depois de o portal adotar o `If-Match`, pela issue do frontend. |
| PA-4 | **Aviso ao frontend:** `version`, `ETag` e `If-Match` (a tela de edição pode mandar o `If-Match` para pegar a edição fora do tempo), paginação nas listas e `412 CAMPAIGN_VERSION_MISMATCH`. | O usuário quer um aviso só, com os Grupos 5 e 3. | Issue do frontend, logo depois deste grupo. |
| PA-5 | **Aviso ao PDV:** a rota `GET` saiu, existe o `422 TRANSACTION_PAYLOAD_MISMATCH` e a busca de vouchers pagina. | O guia do PDV é atualizado nesta fatia; o envio ao time do PDV segue o item que já está no `PROJECT_STATE`. | Junto do envio do guia `docs/integracao-pdv.md`. |
| PA-6 | **Monitorar desvios do satélite** (concessões por PDV e hora, ticket médio), a outra parte do SEC-23. | Precisa de métricas e alertas de operação, que ainda não existem. A confiança no satélite é a decisão D2 do backlog. | Com a observabilidade do deploy público. |

---

## 7. Resultado

- Testes novos: `PurchaseFingerprintTests` (unidade), `TransactionPayloadEndpointTests`, `CampaignVersionEndpointTests` e `ListPagingEndpointTests` (integração). Os testes da rota `GET` antiga passaram a usar o `POST` ou a conferir o `404`.
- SQLite: 360 de unidade e 676 de integração aprovados (1 ignorado).
- PostgreSQL (`127.0.0.1:5433`): 673 aprovados na suíte inteira; as 3 falhas foram `TimeoutException` do Npgsql em testes antigos (`Campaign_WithPendingApprovalStatus_IsStoredAsText`, `List_AfterSubmit_ContainsCampaignSubmitted`, `Login_FromConfiguredOrigin_AllowsThatOrigin`), a instabilidade conhecida, e passaram isolados.
- Migração aplicada numa cópia do banco local do PostgreSQL com 5 campanhas: todas ficaram com `version = 1` e `request_hash` nulo.
