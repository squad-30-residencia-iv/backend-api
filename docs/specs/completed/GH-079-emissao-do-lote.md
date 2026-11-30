# Especificação Técnica: GH-079 - Emissão do lote na virada da vigência

> Status: Completed
> História de Usuário Relacionada: emissão do lote (job)
> Responsável: Danilo Araujo
> Data: 2026-11-30

---

## 1. Contexto & Regras de Negócio

Campanha com grupos de clientes não passa pelo motor do PDV. Quando a vigência começa, um job emite os vouchers da união atual dos CPFs. Aprovar uma campanha que já está efetivamente ativa usa o mesmo código, uma vez.

- Só campanha com vínculo em `campaign_customer_groups`. Sem grupos, continua no PDV (`GetApprovedCampaignsAsync` exclui quem tem grupo).
- Emite quando o status efetivo é `Active`: início já chegou, não pausada, encerrada, cancelada nem esgotada. `TryReserveAsync` continua exigindo status gravado `Scheduled` ou `Active`.
- CPFs: união distinta dos membros dos grupos **ativos** vinculados no momento da emissão. Não há foto no rascunho.
- Quantidade: `perCustomerVoucherLimit` por CPF, parando quando `TryReserveAsync` não reserva (teto da campanha ou do alvo).
- Idempotência: com a campanha travada, conta os vouchers não descartados daquele CPF. Segunda passagem ou segunda instância não passa da cota.
- Cada voucher nasce com concessão sintética (`TransactionId` = `batch:{campaignId:N}:{cpf}:{índice}`), provisória só dentro da transação. No mesmo commit: `TryConfirmVoucherAsync` e `ConsumeReservationAsync`, para o voucher ficar `Available` e o saldo em `issuedVouchers`.
- A concessão tem chave estrangeira para loja. O lote usa a primeira loja ativa da rede e o canal `Physical`. O resgate continua olhando a loja da compra, não essa loja.
- Validade: `VoucherValidity.Compute` (dias a partir da emissão, D9). Alvo: o primeiro item da campanha.
- Eventos `Issued` e `Confirmed` (autor nulo, lido como sistema). Auditoria `VoucherIssued`, ator `Application` com id vazio (o job, não uma aplicação satélite).
- Cancelar a campanha continua invalidando os `Available` não usados.
- Fora: emitir antes de `startsAt`; foto imutável de CPF; tela nova no portal.

O portal só troca o aviso do lote para: os vouchers são gerados no início da vigência.

---

## 2. Contratos & Schemas (DTOs / Records)

Não há rota nova. Configuração:

```csharp
public int BatchIssuanceSeconds { get; init; } = 60; // 0 desliga, máximo 3600
```

```csharp
public interface IBatchIssuer
{
    Task<IReadOnlyList<Guid>> DueCampaignIdsAsync(DateTime utcNow, CancellationToken cancellationToken);
    Task<int> IssueCampaignAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken);
}
```

---

## 3. Especificação do Endpoint / Serviço

- `BatchIssuanceService` (`BackgroundService`), no padrão de `ReservationSweepService`. `Vouchers:BatchIssuanceSeconds`, padrão 60; `0` desliga. `ApiFactory` desliga.
- A cada passo, lista as campanhas devidas e emite uma por vez, num escopo novo. Falha de uma campanha não impede as outras.
- `CampaignService.ApproveAsync`, depois do `SaveChanges`: se há grupos e `EffectiveStatus == Active`, chama `IssueCampaignAsync`.
- Ordem de cada voucher: transação, `LockCampaignAsync`, releitura, recontagem do CPF, `TryReserveAsync`, concessão e voucher provisórios, confirmação e consumo da reserva, commit.

---

## 4. Checklist de Implementação

- [x] 1. Opção `BatchIssuanceSeconds` e `IBatchIssuer`
- [x] 2. Emissão com trava, reserva, voucher `Available` e idempotência por CPF
- [x] 3. Job, exclusão do lote no motor do PDV e chamada na aprovação
- [x] 4. Testes de integração e texto do portal
- [x] 5. `dotnet test`

---

## 5. Casos de Teste Essenciais

- [x] Relógio em `startsAt`: N vouchers `Available` (união × cota por cliente). Segunda passagem não duplica.
- [x] Teto menor que a união: para no teto.
- [x] Aprovar já vigente emite na hora.
- [x] PDV nessa campanha não concede outro. Campanha sem grupos continua no motor.
- [x] Pausada, encerrada e cancelada não emitem. Cancelar invalida os `Available` do lote.
