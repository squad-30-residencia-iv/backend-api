# Especificação Técnica: GH-079 - Emissão do lote na virada da vigência

> Status: Completed
> História de Usuário Relacionada: issue #79 (lote por grupos, continuação da GH-072)
> Responsável: Gabriel Torres
> Data: 2026-11-30

---

## 1. Contexto & Regras de Negócio

- A campanha em lote (com grupos de clientes, GH-072) já grava os grupos, mas nenhum voucher era emitido. Esta entrega emite os vouchers quando a vigência começa. O PDV continua na concessão automática; o lote é o outro modo.
- Um serviço em segundo plano (`BatchIssuanceService`, no molde do `ReservationSweepService`) procura, a cada intervalo, as campanhas em lote aprovadas cuja vigência começou e emite para a união atual dos CPFs dos grupos.
- Cada CPF recebe `perCustomerVoucherLimit` vouchers, limitado ao teto da campanha e à cota dos alvos. O voucher nasce **disponível** (não há venda para confirmar), com a validade contada a partir da emissão (D9) e as utilizações da campanha.
- A aprovação de uma campanha em lote que já está em vigor emite na hora, com o mesmo código: sem isso, ela só seria emitida no próximo ciclo do job.
- A campanha em lote sai do motor de concessão do PDV: senão o cliente ganharia no job e de novo no caixa. A campanha sem grupos continua no motor.
- Pausada, encerrada ou cancelada não emite. O cancelamento continua invalidando os vouchers não usados, inclusive os do lote.

### 1.1 Decisões

| # | Ponto | Decisão |
|---|---|---|
| D-1 | Concorrência e idempotência. | Uma transação por voucher: trava a campanha (`LockCampaignAsync`), reconta os vouchers do CPF na campanha e só então reserva (`TryReserveAsync`) e consome a reserva. Duas passagens ou duas instâncias não duplicam: a segunda vê, sob a trava, o voucher da primeira. |
| D-2 | Fim da emissão. | `campaigns.batch_issued_at` é gravado quando a passagem termina (todos os CPFs atendidos ou campanha esgotada). O job só procura campanhas sem essa data. Passagem interrompida (queda, pausa no meio) não grava e a próxima retoma, sem duplicar (D-1). |
| D-3 | Alvo do voucher. | O primeiro alvo da campanha, na ordem cadastrada, que ainda tem cota. Alvo esgotado é pulado no resto da passagem. A reserva que falha na cota do alvo é desfeita com a transação dela. |
| D-4 | Grupos considerados. | Todos os grupos vinculados, como a contagem `uniqueCustomerCount` da campanha: o número de clientes mostrado é o número atendido. A foto dos CPFs é a do momento da emissão (fora: foto no rascunho). |
| D-5 | Voucher sem PDV. | `concession_id`, `establishment_id` e `channel` passam a aceitar nulo: o voucher do lote não tem venda, loja nem canal de origem. O resgate continua exigindo loja e canal da compra, e o escopo da campanha vale nele. Na resposta ao satélite, `concessionId` e `transactionId` vêm nulos nesses vouchers. |
| D-6 | Condições de geração e público restrito. | Não se aplicam ao lote: não há compra para avaliar, e os grupos são o público. |
| D-7 | Auditoria. | Um `Issued` no histórico de cada voucher, com a origem "lote", e um registro `CampaignBatchIssued` por passagem concluída, com clientes, emitidos e se esgotou. O autor é o sistema (`AuditActorType.System`); só quem grava o fim da passagem registra, para duas instâncias não duplicarem o resumo. |
| D-8 | Relatórios. | O voucher do lote entra nos totais. No corte por região ele não aparece, porque não foi emitido em loja nenhuma. O detalhe do voucher no portal mostra "Emissão em lote" no lugar da loja. |
| D-9 | Configuração. | `Vouchers:BatchIssuanceSeconds`, padrão 60, de 0 a 3600; 0 desliga. Os testes desligam e chamam a emissão direto, com o relógio fixo. |

---

## 2. Contratos & Schemas

```csharp
public interface IBatchIssuer
{
    Task<int> IssueDueAsync(DateTime utcNow, CancellationToken cancellationToken);
    Task<BatchIssueResult> IssueAsync(Guid campaignId, DateTime utcNow, CancellationToken cancellationToken);
}

public enum BatchIssueOutcome { Completed, SoldOut, NotActive, NotBatch, AlreadyIssued }
public record BatchIssueResult(BatchIssueOutcome Outcome, int Customers, int Issued);
```

Mudanças de modelo: `Campaign.BatchIssuedAt` (`batch_issued_at`); `Voucher.ConcessionId`, `EstablishmentId` e `Channel` opcionais. `VoucherResponse.ConcessionId` e `TransactionId` opcionais. Migração `BatchIssuance` nos dois bancos.

---

## 3. Especificação do Serviço

- Sem rota nova. Front: nenhuma tela nova (o detalhe e a listagem já mostram `issuedVouchers`).
- `BatchIssuanceService`: a cada `BatchIssuanceSeconds`, `IBatchIssuer.IssueDueAsync(agora)`.
- `IssueDueAsync`: campanhas com grupos, sem `batch_issued_at`, status gravado agendada ou ativa e vigência que contém agora (status efetivo ativo); emite uma por uma.
- `CampaignService.ApproveAsync`: depois de gravar a aprovação, se a campanha tem grupos e o status efetivo é ativo, `IssueAsync`.
- `GetApprovedCampaignsAsync(..., includeBatch)`: o motor do PDV passa `false` e exclui campanhas com grupos. A lista de vigentes do satélite (`GET /satellite/campaigns`) passa `true`: a campanha em lote continua listada, porque o PDV resgata os vouchers dela, com `batch: true` e sem `requiredAttributes` nem `historyWindows`.

---

## 4. Checklist de Implementação

- [x] 1. Modelo, opção de configuração e migração
- [x] 2. `IBatchIssuer`, repositório do lote e serviço em segundo plano
- [x] 3. Emissão na aprovação já vigente e saída do motor do PDV
- [x] 4. Leitores que esperavam concessão, loja e canal (resgate, satélite, portal, relatório)
- [x] 5. Testes, smoke e `dotnet test`

---

## 5. Casos de Teste Essenciais

- [x] Relógio no início da vigência: N vouchers disponíveis (N = união × quantidade por cliente), validade em dias, contador de emitidos = N.
- [x] Segunda passagem não duplica; passagem refeita sem a marca também não (recontagem).
- [x] CPFs acima do teto: emite até o teto e marca a campanha como esgotada.
- [x] Compra no PDV numa campanha em lote não concede; campanha sem grupos continua concedendo.
- [x] A lista de vigentes do satélite mostra a campanha em lote com `batch: true` e sem atributos a mandar.
- [x] Pausada, encerrada ou cancelada antes do job não emite.
- [x] Aprovação já em vigor emite na hora.
- [x] O voucher do lote é resgatado no PDV, aparece no detalhe do portal e no relatório, e o cancelamento da campanha o invalida.

Testes em `IntegrationTests/Vouchers/BatchIssuanceTests.cs` e `UnitTests/Vouchers/VoucherOptionsTests.cs`.

**Validação (2026-11-30):** build sem avisos; 343 testes de unidade; 624 de integração em SQLite e em PostgreSQL 17. Smoke com a API real no PostgreSQL de desenvolvimento (upgrade com a migração `BatchIssuance`), job a cada 5 s e relógio real: aprovada antes do início fica agendada e sem voucher; no início, 6 vouchers disponíveis para 3 CPFs × 2, sem concessão, loja nem canal, com validade de 30 dias; os ciclos seguintes não duplicam; o detalhe mostra 6 emitidos; a compra no PDV responde `NotGranted` (`NoCampaignMatched`); o voucher do lote é resgatado; a aprovação já em vigor responde ativa com 6 emitidos; um `CampaignBatchIssued` por campanha, autor `System`.

---

## 6. Pontos em Aberto

| # | Ponto | Onde retomar |
|---|---|---|
| PA-1 | Grupo inativado depois do vínculo ainda entra na emissão (D-4). | Confirmar com o cliente; trocar a consulta dos CPFs. |
| PA-2 | Lote muito grande emitido na aprovação deixa a resposta lenta. | Medir; se preciso, deixar a aprovação só para o job. |
| PA-3 | Texto na revisão do portal ("os vouchers são gerados no início da vigência"). | Frontend. |
| PA-4 | O histórico do voucher no portal mostra, em todos os eventos, o local de origem (já era assim). No lote, o resgate também aparece como "Emissão em lote". | Ler a loja e o canal do payload do evento, se o portal pedir. |
