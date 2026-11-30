# 🗺️ Roadmap do Backend — VoucherCampaigns

> Data: 2026-10-20 (estado atualizado em 2026-11-09, a partir de `docs/PROJECT_STATE.md`)
> Autor: Iago V. R.
> Base: backlog oficial em `D:\residenciaIV\docs` (EP-01 a EP-07) e estado atual do repositório (`docs/PROJECT_STATE.md`)

Objetivo: chegar o quanto antes a uma **base útil** (campanha configurada, aprovada e concedendo voucher a uma aplicação satélite) e organizar o trabalho em **trilhas paralelas**, de modo que cada integrante, apoiado por IA (Claude, Codex, Cursor), consiga entregar um épico ou uma fatia grande dele sem depender dos outros a cada passo.

---

## 1. Estado atual

| Item | Situação | Entrega |
|---|---|---|
| GH-010 Setup do projeto | ✅ Mesclado | Solution .NET 10 em camadas, SQLite/PostgreSQL por configuração, testes |
| GH-008 Banco de dados | ✅ Mesclado | Hierarquia, catálogo e campanhas; `CHECK`s; seed de demonstração |
| US-02.5 Escopo de atuação | ✅ Mesclado (#16) | Login provisório, papéis `analista`/`gestor`, TenantGuard, erros `ProblemDetails` com `code` |
| US-01.1 Cadastrar campanha | ✅ Mesclado (#17) | `POST /api/v1/campaigns` em rascunho, RN02 no fuso da rede, `Network.TimeZone` |
| US-02.1 / 02.2 / 02.4 Hierarquia e catálogo | ✅ Mesclado (#22, revisão TS#9) | CRUD de rede, região, loja, categoria e produto; inativação em cascata; canais da loja; papel `administrador` |
| EP-01 Trilha A (configuração da campanha em rascunho) | ✅ Mesclado (#30) | 01.9, 01.2, 01.3, 01.4, 01.5 ("todos"), 01.12, 01.7 (só rascunho). Público restrito segue no EP-06 |
| GH-023 Modelo único de condições | ✅ Mesclado | Fica `Domain.Campaigns.CampaignCondition` (`campaign_conditions`). Sai o modelo do #36. Migração `RemoveMotorCampaignConditions` |
| US-01.6 / US-01.11 Submeter, aprovar e reprovar | ✅ Mesclado (#42, #43) | Analista submete, gestor aprova (`Scheduled`/`Active`) ou reprova; histórico em `campaign_status_events` |
| Issue #26 Auditoria, status efetivo e US-07.5 | ✅ Concluído | `audit_entries` append-only; status efetivo na leitura (PR-04); client credentials das aplicações satélites (`satellite_apps`, esquema `Satellite`) |
| Issue #45 Motor de concessão (EP-04, 07.2, 07.4) | ✅ Na `staging` e na `main` (PR #53, 2026-11-11) | Concessão em duas fases (`concessions`, `vouchers`, `voucher_events`), saldo atômico, esgotada derivada, idempotência, rotas `/api/v1/satellite/concessions` e `/customers/{cpf}/vouchers` (spec `GH-045-motor-de-concessao.md`) |
| Issue #49 Resgate (EP-05, 07.1, 07.3) | ✅ Na `staging` (PR #58, 2026-11-12) e na `main` (PR #64, 2026-11-20) | Verificação de aplicáveis com desconto previsto e recomendado, resgate com utilização atômica e um voucher por compra, estorno, provisório resgatável na própria compra, campanhas vigentes por API (spec `GH-049-resgate-de-vouchers.md`) |
| Issue #47 Público restrito (EP-06, 04.2) | ✅ Na `staging` (PR #60, 2026-11-13) e na `main` (PR #64, 2026-11-20) | Critérios de perfil, histórico com janela, combinação, clientes específicos, avaliação na emissão com snapshot e simulação (spec `GH-047-publico-restrito.md`) |
| Issue #50 Acompanhamento (EP-03) | ✅ Na `staging` (PR #59, 2026-11-13) e na `main` (PR #64, 2026-11-20) | Indicadores por campanha e por rede com filtros, trilha de auditoria da campanha (criação e edições auditadas), exportação CSV (spec `GH-050-acompanhamento-da-campanha.md`) |
| Issue #61 Cancelar campanha (01.8, RN10) | ✅ Na `staging` (PR #63) e na `main` (PR #64, 2026-11-20) | `POST /campaigns/{id}/cancel` com motivo; vouchers não usados invalidados em lote. Pontos em aberto na issue #62 |
| Leituras do portal (EP-03) | ✅ Na `staging` (PR #65) e na `main` (PR #64, 2026-11-20) | `GET /vouchers`, `GET /reports/overview` e `GET /reports/catalog`, `GET /audit-entries` |
| Issue #66 Ajustes do cliente e auditoria urgente | ✅ Na `staging` (PR #67) e na `main` (PR #64, 2026-11-20) | Validade só em dias, lojas e produtos em lote, limite por CPF atômico, SEC-01, 02, 04, 06, 07, 08 e 21 |
| Issue #68 Desconto único e alvo por código | ✅ Na `staging` (PR #69) e na `main` (PR #64, 2026-11-20) | Um desconto por campanha, `productCode` e até 1.000 alvos |
| Issue #70 Restrições no resgate | ✅ Na `staging` (PR #72) e na `main` (PR #64, 2026-11-20) | Alvos de resgate e janelas de dias e horários |
| Issue #79 Emissão do lote na virada da vigência | 🔄 PR para a `staging` (2026-11-30) | Job e aprovação já vigente emitem para a união dos CPFs dos grupos (GH-072); campanha em lote fora do motor do PDV (spec `GH-079`) |
| Issue #71 Endurecimento, fatia 1 | ✅ Na `staging` (PR #73) e na `main` (PR #64, 2026-11-20) | SEC-03, SEC-05, PERF-01 a 03, trilha resumida e `Sunset` da rota antiga; a issue segue aberta para as fatias seguintes |

---

## 2. Dependências entre US

### 2.1 Cadeia principal

```mermaid
flowchart LR
    U011["01.1 Cadastro ✅"] --> U012["01.2 Alvos e benefícios ✅"]
    U024["02.4 Catálogo ✅"] -.alvos produto/categoria.-> U012
    U012 --> U013["01.3 Quantidades e cotas ✅"]
    U011 --> U014["01.4 Condições de geração ✅"]
    U011 --> U015["01.5 Público todos ✅"]
    EP06["06.1–06.4 Critérios"] -.público restrito.-> U015
    U021["02.1 Hierarquia ✅"] --> U022["02.2 Inativação ✅"] --> U023["02.3 Escopo e canais ✅"]
    U0112["01.12 Validade e restrições ✅"]
    U013 & U014 & U015 & U023 & U0112 --> U016["01.6 Submeter ✅"]
    U016 --> U0111["01.11 Aprovar ✅"]
    AUD["Auditoria ✅"] --> U0111
    U0111 --> EP04["EP-04 Motor de concessão"]
    U075["07.5 Auth satélite ✅"] --> EP04
    EP04 --> EP05["EP-05 Resgate"]
    EP05 --> EP03["EP-03 Acompanhamento"]
```

\* A US-01.12 foi implementada no EP-01 (ver seção 2.3). O público restrito da 01.5 continua no EP-06.

### 2.2 Peças transversais (construir uma vez, cedo)

| Peça | Quem depende | Observação |
|---|---|---|
| **Trilha de auditoria** (eventos imutáveis) | 01.11, 03.4, 04.7, 05.4 | ✅ `IAuditTrail` e `audit_entries` (spec `GH-026-trilha-de-auditoria.md`); submeter, aprovar e reprovar já gravam |
| **US-07.5** Autenticar aplicações satélites | Toda a EP-07 e o acesso ao motor via API | ✅ `POST /api/v1/satellite/token` e policies por escopo (spec `US-07.5-autenticar-aplicacoes-satelite.md`) |
| **Status efetivo** (agendada → ativa → encerrada pelas datas, PR-04) | 01.9, 01.11, EP-04 | ✅ `Campaign.EffectiveStatus`, calculado na leitura, sem job (spec `GH-026-status-efetivo.md`) |
| **Projeção local de usuários** | 01.6 e 01.11 (quem submeteu e quem aprovou) | Depende do cliente; até lá, gravar o `UserId` do token |

### 2.3 Validade e restrições do voucher (US-01.12)

A lacuna que bloqueava a 04.3, a 05.2, a 05.3 e a 05.4 foi fechada no EP-01. A US-01.12 grava, em rascunho:

- a **regra de validade do voucher** (prazo relativo ou data fixa, com teto);
- as **restrições de uso** (valor mínimo e máximo da compra, limite de utilizações por voucher).

O cálculo na emissão e a recusa no resgate continuam no EP-04 e no EP-05. A spec está em `docs/specs/completed/US-01.12-configurar-validade-e-restricoes-do-voucher.md`.

### 2.4 Decisões em aberto com o cliente

Nenhuma das D1–D9 permanece em aberto. O aceite está na seção 2.5.

O cliente respondeu em 2026-11-18 aos pontos da issue #66 (spec `GH-066`, seção 6). As respostas viraram a issue #68 (spec `GH-068`):
- um único desconto por campanha;
- o alvo pode ser informado pelo código de produto já cadastrado, com até 1.000 alvos;
- só um voucher por compra;
- uma aprovação basta;
- a validade continua contada a partir do horário da emissão.

Em 2026-11-19 o cliente escolheu as restrições do resgate (issue #70, spec `GH-070`): alvos de resgate e janelas de dias e horários são novos; o CPF titular e o mínimo de resgate separado já existiam; lojas e canais de resgate diferentes não entram.

### 2.5 Decisões aceitas

| # | Decisão | Registrado em | Observação |
|---|---|---|---|
| D1 | **Uma compra usa uma única campanha.** Se mais de uma servir, vence a de maior benefício naquela compra; no empate, a que termina primeiro; se ainda empatar, a aprovada primeiro. | Issue #45 (2026-11-09); aceita como decisão em 2026-11-10 | Substitui o default do #36. Implementação na spec `GH-045-motor-de-concessao.md` (D-9). |
| D2 | **O satélite envia a quantidade de compras do cliente.** A plataforma não grava o histórico de compras. | Issue #45 | Libera a condição `CustomerPurchaseCount` (US-01.4, D-2). |
| D3 | **Concessão em duas fases, como no backlog** (PR-06, PR-17, RF14c, US-04.9): o voucher nasce **provisório** e reserva o saldo da campanha e do alvo. A confirmação da venda o torna **disponível** e consome o saldo. O desfazimento ou a expiração do prazo de reserva o descarta e devolve o saldo. | Default de 2026-11-07; confirmado pela issue #45 (2026-11-09) | Substitui o default da spec do #36 (`GH-023-base-motor-e-decisoes.md`), que tratava de chamada síncrona contra fila, e não do voucher provisório. O `VoucherStatus` ganha `Provisional` na spec da #27. Se o representante optar por uma fase só, a mudança fica concentrada no motor (EP-04). |
| D4 | **A chamada de concessão recebe o CPF e só os dados que a condição da campanha exige.** | Issue #45 | Sem cadastro de cliente na plataforma. |
| D5 | **Projeção local.** O login confere e-mail e senha na tabela `users` (hash PBKDF2). `Auth:MockUsers` só abastece a tabela quando ela está vazia. | Implementado em 2026-11-08, spec `US-02.5-usuarios-locais.md` | Importação ou SSO, se vierem depois, trocam o `IUserCredentialStore`. |
| D6 | Campanha agendada não se edita. A mecânica congela na aprovação. O motivo da reprovação continua opcional. | 2026-11-09 | Mudar a mecânica exige outra campanha. |
| D7 | **Loja inativada não encerra a campanha:** a concessão naquela loja é recusada até a loja voltar; campanha da rede inteira não para. | Issue #45 | Spec `GH-045` (D-13). |
| D8 | Exportação em CSV, no formato que as telas de relatório e auditoria já baixam. | 2026-11-09 | Sem PDF e sem planilha nativa nesta fase. |
| D9 | **Fim de vigência às 23:59 vale até 23:59:59, no fuso da rede.** | Issue #45 | Altera a D-4 da spec `GH-026-status-efetivo.md` (fim exclusivo). Spec `GH-045` (D-7). |

---

## 3. Plano em ondas

### Onda 0 — Destravar o paralelismo (1 a 2 pessoas)

1. Mesclar os PRs da US-02.5 e da US-01.1.
2. **Spec de contratos compartilhados:** esquema de `Voucher`, `VoucherEvent`, `AuditEntry`, `CampaignCondition` e `EligibilityCriterion` (entidades, enums e migração). Assim, cada trilha implementa sobre o mesmo modelo.
3. **Reduzir conflitos entre branches paralelas:**
   - cada módulo registra seus serviços em um método próprio (`AddCampaignsModule()`, `AddVouchersModule()`...), para que `Program.cs` e `DependencyInjection.cs` não entrem em conflito a cada PR;
   - migrações: uma por PR; quem rebasear depois de outra migração entrar regenera a sua com `sh scripts/add-migration.sh`.
4. Levar a lista de decisões ao cliente. D1–D9 aceitas em 2026-11-09 (seção 2.5). A US-01.12 já foi implementada; o aceite do PO sobre o texto do backlog continua em aberto.

### Onda 1 — Configuração completa (4 trilhas em paralelo)

| Trilha | Responsável | Sequência |
|---|---|---|
| **A — Configuração da campanha (EP-01)** | Pessoa 1 | ✅ na `main` (#30): 01.9 → 01.2 → 01.3 → 01.4 → 01.5 ("todos") → 01.12 → 01.7 (só rascunho). Fora desta onda: submeter, aprovar, duplicar, pausar e editar após o vigor |
| **B — Cadastros de apoio (EP-02)** | Pessoa 2 | 02.4 catálogo → 02.1 hierarquia → 02.2 inativação → 02.3 escopo e canais → 02.6 herança de fuso e moeda |
| **C — Governança e integrações** | Pessoa 3 | Auditoria → status efetivo → 07.5 auth satélite e padrão de erros da EP-07 |
| **D — Elegibilidade (EP-06, configuração)** | Pessoa 4 | ✅ Issue #47 (spec `GH-047`): 06.1 perfil → 06.2 histórico → 06.3 combinação → 06.4 grupos e clientes específicos |

**Pontos de contato:**

- A trilha A já grava alvo de categoria e produto (US-02.4 na `main`). Público restrito continua esperando a trilha D.
- A 01.5 com público restrito se liga aos critérios da trilha D quando estiverem prontos.

### Onda 2 — Ciclo de vida e motor (🎯 Marco 1: base útil)

| Trilha | Sequência |
|---|---|
| **A** | 01.10 duplicar ✅ → 01.8 pausar e encerrar ✅ (efeito sobre vouchers vem na onda 3) |
| **C** | 01.6 submeter (RN01) → 01.11 aprovar (alçada e auditoria) |
| **E — Motor (EP-04 + 07.2 / 07.4)** | ✅ Issue #45 (spec `GH-045`): 04.3, 04.4, 04.1 (valor total, itens, categoria, produto e quantidade de compras), 04.5, 04.6, 04.9, 04.7, 04.8 + 07.2 / 07.4. A 04.2 com critérios veio com a #47 |
| **D** | ✅ 06.5 elegibilidade na emissão (junto da 04.2) → 06.6 simulação (sem a consulta em massa) |

> **Marco 1:** o analista configura e submete, o gestor aprova, a campanha fica ativa e uma aplicação satélite autenticada recebe o voucher por API.

### Onda 3 — Resgate (🎯 Marco 2: ciclo completo)

| Trilha | Sequência |
|---|---|
| **F — Resgate (EP-05 + 07.3)** | ✅ Issue #49 (spec `GH-049`): 05.1 verificação → 05.2 restrições → 05.3 validade → 05.4 utilizações e concorrência → 05.6 alvo mais específico → 05.5 efeito do status da campanha (cenário 1 e recusa de voucher de campanha `Cancelled`), mais o estorno do resgate. Falta a invalidação em lote, que vem com o cancelar da trilha A |
| **A** | 01.8 cancelar (invalida vouchers, junto da 05.5) → 01.9 com "esgotada" e emitidos → 01.7 edição após entrar em vigor (RN03b, RN02a) |
| **C** | ✅ 07.1 campanhas vigentes por API (issue #49) |

> **Marco 2:** voucher emitido e resgatado nos canais, com histórico completo.

### Onda 4 — Acompanhamento (EP-03)

✅ Issue #50 (spec `GH-050`): 03.1 indicadores → 03.3 portfólio → 03.2 filtros → 03.4 tela de auditoria (criação e edições da campanha passaram a ser auditadas) → 03.5 exportação em CSV (D8). Falta conferir o formato do CSV com as telas do frontend (PA-4 da spec).

---

## 4. Lista consolidada por prioridade

| Prioridade | US |
|---|---|
| **P0 — Fundações** | 02.5 e 01.1 já mescladas · contratos compartilhados ✅ (`Concession`, `Voucher` e `VoucherEvent` da issue #45 substituíram os do #36) · auditoria ✅ · status efetivo ✅ · 07.5 ✅ |
| **P1 — Configuração** | 01.9 ✅, 01.2 ✅, 01.3 ✅, 01.4 ✅, 01.5 ✅, 01.12 ✅, 02.4 ✅, 02.1 ✅, 02.2 ✅, 02.3 ✅, 06.1 ✅, 06.2 ✅, 06.3 ✅, 06.4 ✅ |
| **P2 — Base útil** | 01.6 ✅, 01.11 ✅, 04.1 a 04.9 ✅, 06.5 ✅, 07.2 ✅, 07.4 ✅, 01.10 ✅, 01.8 (pausar e encerrar) ✅ |
| **P3 — Resgate** | 05.1 a 05.6 ✅ (05.5 sem a invalidação em lote), 07.3 ✅, 07.1 ✅, 01.7 (após vigor), 01.8 (cancelar) |
| **P4 — Gestão** | 03.1 a 03.5 ✅, 02.6 completa, 06.6 ✅ (sem a consulta em massa) |

A US-01.12 já está implementada. O que resta sem ✅ continua pendente.

---

## 5. Fluxo de desenvolvimento por US (com IA)

Ciclo SDD já usado nas US-02.5 e US-01.1 (`docs/prompts/` e `agents.md`):

1. **Branch:** `feat/US-XX.Y-nome` a partir da `main`. Empilhar sobre outra branch só quando depender de um PR ainda aberto (a base do PR passa a ser essa branch).
   - **Épico entregue em fatias:** criar a branch do épico `feat/EP-XX-nome` a partir da `main`. Cada US sai da branch do épico, já com a US anterior mesclada, e abre PR para ela. O PR final leva o épico para a `main`. Trazer a `main` para a branch do épico após cada US mesclada; o CI roda nos PRs para `feat/EP-*`.
2. **Spec (`resume-session`):** a IA lê a US no backlog e escreve a spec em `docs/specs/in-progress/US-XX.Y-nome.md`, a partir do template. A spec deve listar as **decisões e as divergências** encontradas no backlog: é o que mais evita retrabalho.
3. **Aprovação da spec:** o responsável pela trilha aprova as decisões. Nenhum código de produção antes disso.
4. **Implementação (`implement-spec`):** contratos → domínio → infraestrutura → endpoint → testes, seguindo as skills do `agents.md`:
   - `BusinessRuleException` → `422`;
   - "agora" sempre via `TimeProvider`;
   - `[ValidateTenantScope]` em rotas de rede;
   - migrações pelo script, nos dois conjuntos.
5. **Validação:** `dotnet test` verde e sem warnings, mais teste manual (Postman e PostgreSQL via `docker compose`).
6. **Fechamento (`save-session`):** spec em `docs/specs/completed/` com `Status: Completed`, `docs/PROJECT_STATE.md` atualizado e commit semântico.
7. **PR:** template com a seção de governança de IA; revisão pelo squad-3 (@squad-3-aiops).

**Por que uma pessoa por épico é viável:** `agents.md`, as specs concluídas e o `PROJECT_STATE.md` funcionam como memória compartilhada. Qualquer assistente começa a sessão conhecendo os padrões do projeto. O gargalo deixa de ser escrever código e passa a ser tomar decisões de negócio, por isso a onda 0 leva as decisões ao cliente logo de início.

---

## 6. Próximos passos imediatos

- [x] Revisar e mesclar os PRs da US-02.5 e da US-01.1
- [x] Mesclar hierarquia e catálogo (US-02.1, 02.2, 02.4)
- [x] Trilha A na `main` (#30): 01.9, 01.2, 01.3, 01.4, 01.5 ("todos"), 01.7 (rascunho) e 01.12
- [x] Reconciliar o modelo de condições (GH-023): fica o da US-01.4
- [x] Issue #26 antes da #27: US-01.6, US-01.11, status efetivo, auditoria e US-07.5
- [x] Issue #45 (fatia da #27): motor de concessão, com `Concession`, `Voucher` e `VoucherEvent` em `Domain/Vouchers`
- [x] Issue #49 (fatia da #27): verificação de aplicáveis, resgate, estorno e campanhas vigentes (EP-05, US-07.1, US-07.3) sobre o `Voucher` da #45
- [x] Issue #50 (fatia da #27): dashboard, filtros, trilha de auditoria da campanha e CSV (EP-03)
- [x] D1 a D9 aceitas (`docs/ROADMAP.md` 2.5). D1, D2, D3, D4, D7 e D9 estão no código da issue #45. D6: agendada não se edita e o motivo da reprovação é opcional. D8: exportação em CSV
- [x] US-02.3 escopo por região, loja e canal (issue #46, com 01.10 duplicar e 01.8 pausar e encerrar)
- [ ] US-02.6 herança de fuso e moeda
- [x] Issue #47 (última fatia da #27): público restrito, US-04.2 com critérios, US-06.1 a 06.5 e a simulação da 06.6 (spec `GH-047`)
- [x] US-01.8 cancelar campanha (RN10) com invalidação em lote dos vouchers não utilizados (US-05.5 cenários 2 e 3; PA-1 da spec `GH-049`): issue #61, spec `GH-061`, na `staging` pelo PR #63 (2026-11-14); pontos em aberto na issue #62
- [x] Issue #66: pontos do cliente de 2026-11-18 (validade só em dias, lojas e produtos em lote, limite por CPF atômico, contrato do público para o PDV) e correções urgentes da auditoria (SEC-01, SEC-02, SEC-04, SEC-06, SEC-07, SEC-08, SEC-21); spec `GH-066`, na `staging` pelo PR #67 (2026-11-18)
- [x] Issue #68: respostas do cliente aos PAs da `GH-066`. Desconto único por campanha, alvo pelo código do produto e até 1.000 alvos. Spec `GH-068`, na `staging` pelo PR #69 (2026-11-19).
- [x] Restrições na etapa de resgate (PA-1 da `GH-068`): issue #70, spec `GH-070`. Alvos de resgate e janelas de dias e horários.
- [x] Issue #71, fatia 1: achados médios da auditoria (SEC-03, SEC-05, PERF-01 a PERF-03, trilha e `Sunset` da rota antiga), spec `GH-071`.
- [x] Issue #79: emissão do lote na virada da vigência, spec `GH-079`.
- [ ] Issue #71, fatias seguintes: achados de severidade baixa e informativa, antes do deploy público.
- [ ] US-01.7 edição da campanha após entrar em vigor (RN03b, RN02a)
- [ ] Issue #57: pontos em aberto da spec `GH-045` (PA-4 a PA-14)
- [ ] Avisar o frontend e o PDV das rotas novas (resgate, campanhas vigentes, dashboard) e conferir o formato do CSV
