# 📋 Especificação Técnica: GH-079 - Campanha em lote na lista de vigentes do PDV

> Status: Completed
> História de Usuário Relacionada: issue #79 (emissão do lote), complemento da spec `GH-079-emissao-do-lote.md`
> Responsável: Gabriel Torres
> Data: 2026-11-30

---

## 1. Contexto & Regras de Negócio

- A emissão do lote (spec `GH-079-emissao-do-lote.md`, PR #87) tirou do motor do PDV as campanhas com grupos: `GetApprovedCampaignsAsync` passou a filtrar `!campaign.CustomerGroups.Any()`. Isso está certo para a concessão, porque o cliente ganharia de novo no caixa.
- A mesma consulta alimenta `GET /api/v1/satellite/campaigns`, a lista de campanhas vigentes do PDV. Com o filtro, a campanha em lote sumiu dessa lista, embora o PDV resgate os vouchers dela e use a lista para conhecer alvos de resgate, janelas e escopo.
- **Regra:**
  - a consulta ganha `includeBatch`: o motor passa `false` (comportamento atual) e a lista de vigentes passa `true`;
  - na lista, a campanha em lote vem com o campo novo `batch: true`;
  - na lista, a campanha em lote vem com `requiredAttributes` e `historyWindows` vazios, porque ela não passa pela avaliação do público na concessão e o PDV não tem o que mandar.
- A campanha sem grupos vem com `batch: false`, e o resto da resposta não muda.

---

## 2. Contratos & Schemas

`SatelliteCampaignResponse` ganha `bool Batch` no fim. `GetApprovedCampaignsAsync(Guid networkId, DateTime utcNow, bool includeBatch, CancellationToken)`.

---

## 3. Especificação do Serviço

- `ConcessionRepository.GetApprovedCampaignsAsync`: `(includeBatch || !campaign.CustomerGroups.Any())` e `Include(campaign => campaign.CustomerGroups)`.
- `ConcessionService.GrantAsync`: `includeBatch: false`.
- `SatelliteCampaignService.GetActiveAsync`: `includeBatch: true`; `Batch = campaign.CustomerGroups.Count > 0`.

---

## 4. Checklist de Implementação

- [x] 1. `includeBatch` na consulta e nos dois chamadores
- [x] 2. `batch` e atributos vazios na lista de vigentes
- [x] 3. Teste e `dotnet test`

---

## 5. Casos de Teste Essenciais

- [x] A campanha em lote vigente aparece em `GET /satellite/campaigns` com `batch: true` e sem atributos; a automática, com `batch: false`.
- [x] A compra no PDV continua sem conceder na campanha em lote (testes da GH-079).

Teste em `IntegrationTests/Vouchers/BatchCampaignSatelliteListTests.cs`.
