# 📋 Especificação Técnica: GH-071 - Contexto limpo depois do conflito de gravação (QUA-02)

> Status: Completed
> História de Usuário Relacionada: issue #71 (endurecimento; "Autorização e integridade", QUA-02)
> Responsável: Gabriel Torres
> Data: 2026-11-30

---

## 1. Contexto & Regras de Negócio

Fatia 4 da fila da auditoria alinhada em 2026-11-30. O handoff põe o QUA-02 entre os dois itens da fatia 4 que valem um commit curto.

- A concessão e o resgate gravam com `TrySaveChangesAsync`. Quando dois pedidos da mesma `transactionId` chegam juntos, o segundo bate no índice único e o método devolve `false`.
- O comentário do método dizia que "quem chamou não grava de novo nesta requisição", e isso não vale:
  - **Concessão:** depois do conflito, se a concessão do outro pedido ainda não aparece, o serviço grava a recusa (`NotGranted`).
  - **Resgate:** depois do conflito, se não foi um pedido igual, o serviço reavalia o voucher e pode gravar de novo.
- Nos dois casos, as entidades da tentativa perdida continuam no contexto como novas: a concessão, o voucher provisório, o evento e a auditoria (ou o resgate). A gravação seguinte tenta inseri-las de novo. O resultado é outro conflito, que vira `500` ("A concessão repetida não foi encontrada depois do conflito"), ou um voucher gravado sem a reserva, que já foi desfeita.
- **Regra:** no conflito de índice único, o `TrySaveChangesAsync` limpa o contexto (`ChangeTracker.Clear()`) antes de devolver `false`. A próxima gravação da requisição só leva o que for adicionado depois.

### 1.1 Decisões

| # | Ponto | Decisão |
|---|---|---|
| D-1 | Onde limpar. | No próprio `TrySaveChangesAsync` dos dois repositórios: é o único ponto que sabe que a gravação falhou por conflito, e os dois serviços já tratam o `false` como "a tentativa não valeu". |
| D-2 | O que mais estava rastreado. | Nada que a requisição precise depois do conflito. As leituras seguintes são sem rastreamento (`FindByTransactionAsync`, campanhas do motor), e a recusa e a auditoria são entidades novas. A transação do banco não muda: ela é desfeita quando o serviço sai do laço. |
| D-3 | Resgate junto. | O `RedemptionRepository.TrySaveChangesAsync` tem o mesmo padrão e o mesmo risco, porque o serviço reavalia e grava de novo. Por isso recebe a mesma correção. |

---

## 2. Contratos & Schemas

Sem mudança de contrato.

---

## 3. Especificação do Serviço

- `ConcessionRepository.TrySaveChangesAsync` e `RedemptionRepository.TrySaveChangesAsync`: no `DbUpdateException` de índice único, `context.ChangeTracker.Clear()` e `return false`.
- Comentários das interfaces atualizados.

---

## 4. Checklist de Implementação

- [x] 1. Limpar o contexto no conflito dos dois repositórios
- [x] 2. Testes de repositório: depois do conflito, a próxima gravação grava só o que foi adicionado depois
- [x] 3. `dotnet test`

---

## 5. Casos de Teste Essenciais

- [x] Concessão: uma concessão com `transactionId` já gravada devolve `false`, e a gravação seguinte, de outra transação, passa e grava só a nova.
- [x] Resgate: o mesmo, com um resgate repetido.
- [x] Os testes de concorrência da concessão e do resgate continuam verdes.

Testes em `IntegrationTests/Vouchers/WriteConflictTests.cs`.

**Validação (2026-11-30):**
- Sem a correção, os dois testes falham com o mesmo defeito: a gravação seguinte tenta inserir de novo a tentativa perdida e bate no índice único (`concessions` e `redemptions`, `network_id` + `transaction_id`).
- Com a correção, os testes de conflito e de concorrência passam em SQLite e em PostgreSQL 17 (7 de 7). O `dotnet test` completo roda no hook do push.
