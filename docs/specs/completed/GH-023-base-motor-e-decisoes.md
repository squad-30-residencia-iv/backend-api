# Especificação Técnica: US-01.12 e Base Persistente do Motor de Vouchers

> **Status: Completed (substituída em partes).** Registro histórico do que foi decidido na issue #23. A `CampaignCondition` e a `EligibilityCriterion` da seção 3 **não existem mais** no código: as condições em vigor são as da US-01.4 (`Domain.Campaigns.CampaignCondition`) e o público é o de `CampaignEligibilityCriterion`. Para o estado atual, valem `GH-023-reconciliar-condicoes-e-corrigir-main.md` e as specs seguintes; o corpo abaixo não foi atualizado (spec GH-095, QUA-08).

> **Nota (2026-11-07, `GH-023-reconciliar-condicoes-e-corrigir-main.md`):** antes se chamava `US-01.12-base-motor-e-decisoes.md`. Foi renomeada porque o id US-01.12 é da spec `US-01.12-configurar-validade-e-restricoes-do-voucher.md`; o card de origem é a issue #23. O conteúdo abaixo não foi alterado, mas duas partes foram substituídas:
> - **`CampaignCondition` (seção 3, item 4):** foi removida em favor do modelo tipado da US-01.4 (`Domain.Campaigns.CampaignCondition`, tabela `campaign_conditions`).
> - **D3 (seção 2):** a pergunta do backlog (P12) é se o voucher nasce **provisório** até a confirmação da venda (RF14c, US-04.9), e não se a chamada é síncrona. O default adotado agora é o das duas fases do backlog (`docs/ROADMAP.md`, seção 2.5).

**Status:** Completed (substituída em partes; ver o aviso do topo)  
**Épico:** 01 (Campanhas) e Base do Motor (EP-04/05)  
**Autor (IA):** Gemini  

## 1. Visão Geral
Esta especificação define a base de persistência (entidades e configurações do EF Core) necessária para o motor de emissão e resgate de vouchers. Além de modelar as tabelas `Voucher`, `VoucherEvent`, `AuditEntry`, `CampaignCondition` e `EligibilityCriterion`, este documento formaliza as regras de negócio de validade (US-01.12) e resolve pendências estratégicas (Decisões D1–D4, D9) para evitar ambiguidades em sprints futuras. NENHUM endpoint será construído nesta task.

## 2. Decisões de Negócio Homologadas (Critério A)
Conforme alinhamento estratégico, as seguintes premissas passam a ser os *defaults* do sistema:
*   **D9 (Fim de vigência 23:59):** Qualquer data final de campanha ou validade de voucher sem hora explícita será tratada no sistema como `23:59:59` (Timezone local do tenant/sistema).
*   **D1 (Desempate entre campanhas):** Se um cliente for elegível a múltiplas campanhas na mesma compra e não houver empilhamento permitido, o motor priorizará a campanha que oferecer o **maior desconto absoluto/percentual**. Em caso de empate, vence a campanha com **data de expiração mais próxima**.
*   **D2 (Contador de compras):** Para o MVP, o controle de "quantidade de compras realizadas" dependerá dos dados enviados pelo sistema satélite no payload de requisição. A API não manterá um histórico transacional completo do cliente.
*   **D3 (Concessão provisória no MVP):** A geração e validação de vouchers ocorrerá de forma síncrona, no momento em que os critérios da requisição baterem com as regras da campanha (não haverá fila assíncrona ou status "pendente de aprovação" no MVP).
*   **D4 (Atributos do cliente no satélite):** O sistema não terá um módulo de CRM complexo. Dados cadastrais do cliente (como idade, localização, histórico) para bater com `EligibilityCriterion` deverão ser injetados pelo sistema satélite durante a chamada de emissão.

## 3. Modelo de Dados e Domínio (Critério B)
As seguintes entidades serão introduzidas no `VoucherCampaigns.Domain`, vinculadas ao esquema existente da Campanha:

**1. `Voucher`**
*   `Id` (Guid)
*   `Code` (string, Unique)
*   `CampaignId` (Guid, FK)
*   `Status` (Enum: Available, Redeemed, Expired, Canceled)
*   `ExpirationDate` (DateTime, com regra D9 aplicada)
*   `UsageLimit` (int - qtd máxima de usos por este voucher específico)
*   `CurrentUsageCount` (int)

**2. `VoucherEvent` (Trilha de Auditoria e Ciclo de Vida do Voucher)**
*   `Id` (Guid)
*   `VoucherId` (Guid, FK)
*   `EventType` (Enum: Generated, Validated, Redeemed, Expired, Canceled)
*   `Timestamp` (DateTime)
*   `Details` (string - JSON payload ou observações)

**3. `AuditEntry` (Auditoria de Ações do Sistema - Ex: Edição de Campanha)**
*   `Id` (Guid)
*   `UserId` (string)
*   `Action` (string - ex: "UpdateCampaign")
*   `EntityName` (string)
*   `EntityId` (string)
*   `Timestamp` (DateTime)
*   `Changes` (string - JSON com `oldValue` e `newValue`)

**4. `CampaignCondition` (US-01.12 - Condições e Restrições)**
*   `Id` (Guid)
*   `CampaignId` (Guid, FK)
*   `ConditionType` (Enum: MinPurchaseValue, SpecificProduct, SpecificCategory, DateRange, etc.)
*   `Value` (string - valor serializado da regra)
*   `Operator` (Enum: Equals, GreaterThan, Contains, etc.)

**5. `EligibilityCriterion` (Elegibilidade do Cliente)**
*   `Id` (Guid)
*   `CampaignId` (Guid, FK)
*   `CriterionType` (Enum: AgeGroup, Location, CustomerTag, NewCustomer)
*   `Value` (string)

## 4. Ambiente Local do Banco (Critério C)
A documentação de setup do ambiente (`README.md` ou `.env.example`) deverá orientar explicitamente:
1. Utilização de `docker compose up -d` para subir o PostgreSQL 17.
2. Definição da variável `Database__Provider=Postgres` e `Database__ConnectionString` no `.env`.
3. Execução de `dotnet run` para aplicação automática das migrações via startup do projeto `Api`.

## 5. Checklist de Execução SDD
- [ ] 1. Criar entidades de domínio e Enums no projeto `Domain`.
- [ ] 2. Mapear as entidades via *Fluent API* no `ApplicationDbContext` (projeto `Infrastructure`).
- [ ] 3. Gerar as migrações duplas utilizando `sh scripts/add-migration.sh AddMotorBaseEntities`.
- [ ] 4. Atualizar o ficheiro `.env.example` e documentação de ambiente com as instruções de Docker Compose (PostgreSQL).
- [ ] 5. Executar `dotnet test` para validar integridade da solution e dos `MigrationsModelTests`.
- [ ] 6. Adicionar as decisões de negócio (D1-D4, D9) num local fixo no `PROJECT_STATE.md`.