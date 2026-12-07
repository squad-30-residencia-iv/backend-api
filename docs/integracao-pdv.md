# Integração do PDV

Guia para quem desenvolve o PDV (ou o e-commerce) que vai se conectar à plataforma de campanhas de voucher. Cobre credencial, token, o fluxo da venda, as consultas, os erros e um roteiro de homologação.

Todas as rotas ficam em `/api/v1/satellite`. Os exemplos de resposta foram tirados da API rodando localmente em 2026-11-30; só os ids e os textos foram encurtados.

Para o público restrito (dados do cliente que algumas campanhas pedem), veja também [integracao-satelite-publico-elegivel.md](integracao-satelite-publico-elegivel.md).

---

## 1. Visão geral

A plataforma decide quem ganha voucher e quanto de desconto cada voucher dá. O PDV informa a compra e aplica o desconto que a plataforma devolver. O PDV não guarda regra de campanha.

Uma venda com o cliente identificado pelo CPF segue esta ordem:

```
Carrinho fechado, cliente informou o CPF
  1. POST /satellite/concessions                → a compra gera voucher? (nasce provisório)
  2. POST /satellite/vouchers/check             → quais vouchers do cliente servem nesta compra
  3. POST /satellite/redemptions                → aplica o voucher escolhido (desconto)
  4. o PDV cobra
  5. POST /satellite/concessions/{id}/confirm   → pagou: o voucher ganho fica disponível
     ou POST /satellite/concessions/{id}/cancel → desistiu: o voucher ganho é descartado

Depois da venda, se houver devolução:
     POST /satellite/redemptions/{id}/reverse   → o voucher usado volta para o cliente
```

- O passo 1 vale para toda venda com CPF. Os passos 2 e 3 são só para quando o cliente quer usar um voucher.
- A concessão vem antes da verificação por um motivo. Algumas campanhas deixam usar o voucher na mesma compra que o gerou (`allowUseInSamePurchase`); nessa ordem, ele já aparece na verificação.
- Uma compra gera no máximo um voucher e usa no máximo um voucher.

---

## 2. Antes de começar

### 2.1 Credencial da aplicação

O administrador da plataforma cadastra a aplicação do PDV (`POST /api/v1/satellite/apps`) com nome, `clientId`, rede e escopos. A resposta traz o `clientSecret` **uma única vez**: guarde-o num cofre do servidor do PDV, nunca no código-fonte nem no terminal do caixa.

Se o segredo vazar, o administrador gera outro (`POST /api/v1/satellite/apps/{id}/rotate-secret`). Os tokens emitidos com o segredo antigo param de valer na hora.

| Escopo | Libera |
|---|---|
| `campaigns:read` | `GET /satellite/campaigns` |
| `vouchers:issue` | Concessão, confirmação, desfazimento e consulta dos vouchers do cliente |
| `vouchers:redeem` | Verificação, resgate e estorno |

A aplicação pertence a **uma rede**. Tudo o que ela faz vale só para essa rede, e o PDV nunca manda o id da rede.

### 2.2 Dados que o PDV precisa ter

- **Id de cada loja** (`establishmentId`, um Guid). O administrador fornece o id a partir do cadastro de lojas. Cada loja tem os canais que opera: `Physical` (loja física) e `Virtual` (e-commerce).
- **Código de cada produto** (`productCode`): o mesmo código do catálogo da plataforma.

### 2.3 Ambientes

| Ambiente | Endereço | Credencial |
|---|---|---|
| Local (desenvolvimento) | `http://localhost:5026` | `clientId` `pdv-demo`, segredo `segredo-local-do-pdv-demo-nao-usar-em-producao`, rede de demonstração, os três escopos |
| Homologação e produção | A combinar | Cadastrada pelo administrador |

No ambiente local, a loja de demonstração "Loja Centro" tem o id `0199e3a0-0000-7000-8000-000000000201`. O contrato OpenAPI fica em `/openapi/v1.json` (só em desenvolvimento), e `GET /health` responde `200` com a API no ar.

---

## 3. Autenticação

O PDV troca o `clientId` e o `clientSecret` por um token (client credentials):

```http
POST /api/v1/satellite/token
Content-Type: application/json

{ "clientId": "pdv-demo", "clientSecret": "segredo-local-do-pdv-demo-nao-usar-em-producao" }
```

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIs...",
  "tokenType": "Bearer",
  "expiresIn": 3600,
  "scopes": ["campaigns:read", "vouchers:issue", "vouchers:redeem"]
}
```

Todas as outras chamadas levam o cabeçalho `Authorization: Bearer <accessToken>`.

- **Validade:** `expiresIn` em segundos (60 minutos). Peça um token novo um pouco antes de vencer e reaproveite o mesmo token entre as vendas; não peça um por chamada.
- **Token derrubado:** o token para de valer antes do prazo quando o administrador inativa a aplicação, troca o segredo ou muda os escopos. Ao receber `401` numa chamada, peça um token novo **uma vez** e repita a chamada. Se voltar `401` de novo, a credencial não vale mais: avise o suporte.
- **Conferir a credencial:** `GET /api/v1/satellite/me` devolve a aplicação, a rede e os escopos do token.
- **Limites do `POST /token`:**
  - até 20 pedidos por minuto por IP; acima disso, `429 SATELLITE_TOKEN_RATE_LIMITED` com o cabeçalho `Retry-After`;
  - 5 segredos errados em 1 minuto bloqueiam aquele `clientId` naquele IP por 1 minuto, com `429 SATELLITE_TOKEN_RATE_LIMIT_EXCEEDED` e o cabeçalho `Retry-After` (segundos que faltam do bloqueio).
- O token de usuário do portal não abre rota de satélite, e o token da aplicação não abre rota do portal.

---

## 4. Convenções

- **Formato:** JSON em `camelCase`, `Content-Type: application/json`.
- **Datas:** ISO 8601 com o offset do fuso da rede, por exemplo `2026-12-30T15:50:09-03:00`. A validade do voucher (`validUntil`) é inclusiva.
- **Valores:** número decimal com até 2 casas. `totalAmount` é o valor **bruto** da compra, antes de qualquer desconto, maior que zero e até 99.999.999,99.
- **CPF:** 11 dígitos, com ou sem pontuação (`123.456.789-09` ou `12345678909`).
- **Canal:** `Physical` ou `Virtual`.
- **Erros:** corpo `ProblemDetails` com o campo `code`, estável. Trate o erro pelo `code`, não pelo texto de `detail`.

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Unprocessable Entity",
  "status": 422,
  "detail": "A loja L88481 não opera o canal virtual.",
  "traceId": "00-f194c4c333b64f41e7fc62ee1ece446d-c0ca2cb4259b224a-00",
  "code": "ISSUANCE_CHANNEL_NOT_ENABLED"
}
```

| Status | Quando |
|---|---|
| `200` | Deu certo. Na concessão, também quando a compra **não** gerou voucher (`status: "NotGranted"`): não é erro, a venda segue. |
| `400 VALIDATION_ERROR` | Corpo inválido. `errors` traz a mensagem de cada campo, por exemplo `"Customer.Document": ["O CPF deve ter 11 dígitos."]`. Corrija o envio; repetir igual não adianta. |
| `401` | Sem token, token vencido ou derrubado (`AUTH_UNAUTHENTICATED`); credencial errada no `/token` (`AUTH_INVALID_CLIENT`). |
| `403` | Token sem o escopo da rota (`AUTH_FORBIDDEN_SCOPE`) ou aplicação sem acesso à rede (`SCOPE_FORBIDDEN`). |
| `404 NOT_FOUND` | Concessão, resgate ou voucher inexistente, de outra rede ou de outro CPF. |
| `422` | Regra de negócio: loja, canal, estado da concessão ou motivo da recusa do resgate (seção 9). |
| `429` | Limite do `/token` (seção 3). |
| `5xx` | Falha da plataforma. Repita com a mesma `transactionId` (seção 8). |

---

## 5. A compra

Concessão, verificação e resgate recebem a mesma compra, no mesmo formato. O PDV monta o corpo uma vez e reaproveita.

```json
{
  "transactionId": "PDV-0042-20261130-0001",
  "customer": { "document": "123.456.789-09" },
  "establishmentId": "0199e3a0-0000-7000-8000-000000000201",
  "channel": "Physical",
  "totalAmount": 250.00,
  "items": [
    { "productCode": "MOD-001", "quantity": 1, "unitPrice": 250.00 }
  ]
}
```

| Campo | Regra |
|---|---|
| `transactionId` | Obrigatório, até 100 caracteres. Identifica a venda no PDV e é **única por venda na rede**: é a chave de idempotência (seção 8). Use o mesmo valor nas chamadas da mesma venda e um valor novo a cada venda. |
| `customer.document` | Obrigatório. CPF do cliente. |
| `customer.*` (outros) | Opcionais. Dados do público restrito (`birthDate`, `state`, `cityCode`, `loyaltyMember`, `history`); veja o guia do público elegível. |
| `establishmentId` | Obrigatório. Loja da venda, da rede da aplicação. |
| `channel` | Obrigatório. `Physical` ou `Virtual`, e a loja precisa operar o canal. |
| `totalAmount` | Obrigatório. Valor bruto da compra. |
| `items` | Obrigatório, de 1 a 500 itens. `productCode` até 50 caracteres, `quantity` de 1 a 100.000, `unitPrice` não negativo. Um código que o catálogo não conhece entra só no total e na quantidade. |
| `customerPurchaseCount` | Só na concessão, opcional. Quantidade de compras do cliente, para campanhas que exigem um mínimo. |

---

## 6. Passo a passo da venda

### 6.1 Concessão: a compra gera voucher?

Escopo `vouchers:issue`. Chame com o carrinho fechado, antes de cobrar.

```http
POST /api/v1/satellite/concessions
```

Com o corpo da seção 5. Quando a compra gera voucher:

```json
{
  "concessionId": "01a22dcb-04f2-7338-965c-e3f4648546da",
  "transactionId": "PDV-0042-20261130-0001",
  "status": "Provisional",
  "reason": null,
  "reservedUntil": "2026-11-30T16:05:09-03:00",
  "voucher": {
    "id": "01a22dcb-04f2-7f53-9579-c9ead9b22c6b",
    "code": "NFPEWWHFGA6B",
    "campaignId": "01a22dca-fb0c-7159-8f24-20ce0593056c",
    "campaignName": "Volta às aulas",
    "status": "Provisional",
    "issuedAt": "2026-11-30T15:50:09-03:00",
    "validUntil": "2026-12-30T15:50:09-03:00",
    "maxUses": 1,
    "remainingUses": 1,
    "allowUseInSamePurchase": false,
    "target": {
      "targetType": "All",
      "categoryId": null,
      "productId": null,
      "benefitType": "Percentage",
      "benefitValue": 10.0
    },
    "concessionId": "01a22dcb-04f2-7338-965c-e3f4648546da",
    "transactionId": "PDV-0042-20261130-0001"
  }
}
```

- O voucher nasce **provisório** e reserva o saldo da campanha até `reservedUntil` (15 minutos). Guarde o `concessionId` para confirmar ou desfazer.
- `target` diz onde o voucher vale e o benefício: `targetType` `All` (compra toda), `Category` ou `Product`; `benefitType` `Percentage` ou `FixedAmount`.
- Imprima ou mostre o `code` ao cliente **depois da confirmação**: antes dela o voucher ainda pode ser descartado.

Quando a compra não gera voucher, a resposta também é `200`:

```json
{
  "concessionId": "01a22dcb-07a2-7a29-8e39-6437199f7de5",
  "transactionId": "PDV-0042-20261130-0002",
  "status": "NotGranted",
  "reason": "CustomerLimitReached",
  "reservedUntil": null,
  "voucher": null
}
```

| `reason` | Significado |
|---|---|
| `NoCampaignMatched` | Nenhuma campanha vigente desta loja e canal serve para esta compra. |
| `CampaignNotActive` | A campanha que serviria não está ativa. |
| `CampaignSoldOut` | A campanha que serviria não tem mais saldo. |
| `TargetSoldOut` | O produto ou a categoria que geraria o voucher não tem mais cota. |
| `CustomerLimitReached` | O cliente já tem o máximo de vouchers da campanha. |
| `CustomerNotEligible` | O cliente não está no público restrito da campanha. |

`NotGranted` não precisa de confirmação nem de desfazimento. Confirmar ou desfazer uma concessão `NotGranted` responde `422 CONCESSION_NOT_GRANTED`.

Erros da concessão: loja inexistente na rede (`422 ISSUANCE_ESTABLISHMENT_NOT_FOUND`), loja inativa (`422 ISSUANCE_ESTABLISHMENT_INACTIVE`) e canal que a loja não opera (`422 ISSUANCE_CHANNEL_NOT_ENABLED`).

### 6.2 Verificação: quais vouchers servem nesta compra

Escopo `vouchers:redeem`. Não grava nada; pode ser chamada quantas vezes for preciso.

```http
POST /api/v1/satellite/vouchers/check
```

Com o mesmo corpo da seção 5 (sem `customerPurchaseCount`). A resposta lista os vouchers do cliente em duas listas:

```json
{
  "transactionId": "PDV-0042-20261130-0003",
  "onlyOnePerPurchase": true,
  "redemptionId": null,
  "applicable": [
    {
      "voucher": { "id": "01a22dcb-04f2-7f53-9579-c9ead9b22c6b", "code": "NFPEWWHFGA6B", "status": "Available", "...": "..." },
      "discountAmount": 30.0,
      "recommended": true
    }
  ],
  "notApplicable": []
}
```

- `applicable` vem ordenada, com o de maior desconto primeiro (`recommended: true`). `discountAmount` é o desconto previsto **nesta** compra.
- `notApplicable` traz cada voucher que não serve, com `reason` e `detail`. `detail` é um texto pronto para mostrar ao cliente, se o PDV quiser.
- `redemptionId` vem preenchido quando esta `transactionId` já teve um resgate.

| `reason` | Significado |
|---|---|
| `NotConfirmed` | Voucher provisório de outra compra, ainda não confirmada. |
| `SamePurchaseNotAllowed` | Voucher gerado nesta compra, mas a campanha não deixa usar na mesma compra. |
| `Expired` | Validade vencida. |
| `NoUsesLeft` | Todas as utilizações consumidas. |
| `Cancelled` | Voucher cancelado. |
| `CampaignCancelled` | A campanha do voucher foi cancelada. |
| `OutOfScope` | O voucher não vale nesta loja ou neste canal. |
| `OutsideRedemptionWindow` | Fora dos dias e horários de uso da campanha. |
| `AmountBelowMinimum` | Compra abaixo do valor mínimo para usar o voucher. |
| `AmountAboveMaximum` | Compra acima do valor máximo para usar o voucher. |
| `TargetNotInPurchase` | A compra não tem itens do produto ou da categoria do voucher. |
| `TransactionAlreadyRedeemed` | Esta compra já usou outro voucher. |
| `AlreadyRedeemedInThisPurchase` | Este voucher já foi usado nesta compra. |

Pausa, encerramento e esgotamento da campanha **não** impedem o uso de um voucher já emitido. Só a validade, as utilizações, o cancelamento e as restrições de uso valem.

### 6.3 Resgate: aplicar o voucher escolhido

Escopo `vouchers:redeem`. Mande o `voucherId` escolhido mais a mesma compra:

```http
POST /api/v1/satellite/redemptions

{
  "voucherId": "01a22dcb-04f2-7f53-9579-c9ead9b22c6b",
  "transactionId": "PDV-0042-20261130-0003",
  "customer": { "document": "123.456.789-09" },
  "establishmentId": "0199e3a0-0000-7000-8000-000000000201",
  "channel": "Physical",
  "totalAmount": 300.00,
  "items": [{ "productCode": "MOD-001", "quantity": 1, "unitPrice": 300.00 }]
}
```

```json
{
  "redemptionId": "01a22dcb-08ef-7034-a1a0-17b1940be61b",
  "transactionId": "PDV-0042-20261130-0003",
  "status": "Effective",
  "voucher": { "id": "01a22dcb-04f2-7f53-9579-c9ead9b22c6b", "status": "Redeemed", "remainingUses": 0, "...": "..." },
  "discountAmount": 30.0,
  "redeemedAt": "2026-11-30T15:50:10-03:00",
  "reversedAt": null
}
```

- Aplique na venda exatamente o `discountAmount` devolvido. Guarde o `redemptionId` para um eventual estorno.
- O voucher com mais de uma utilização continua `Available`, com `remainingUses` menor; ao chegar a zero, passa a `Redeemed`.
- Repetir o resgate com a mesma `transactionId` e o mesmo voucher devolve o resgate original. Com outro voucher, `422 REDEMPTION_TRANSACTION_ALREADY_REDEEMED`.
- Se o voucher não serve, a resposta é `422 REDEMPTION_<MOTIVO>`, com os motivos da seção 6.2 em maiúsculas (`REDEMPTION_EXPIRED`, `REDEMPTION_NO_USES_LEFT`, `REDEMPTION_OUT_OF_SCOPE`...) e o campo `reason`:

```json
{
  "status": 422,
  "detail": "O voucher já consumiu todas as utilizações.",
  "code": "REDEMPTION_NO_USES_LEFT",
  "reason": "NoUsesLeft"
}
```

- Loja e canal: `422 REDEMPTION_ESTABLISHMENT_NOT_FOUND`, `REDEMPTION_ESTABLISHMENT_INACTIVE` e `REDEMPTION_CHANNEL_NOT_ENABLED`. Voucher de outro CPF ou de outra rede: `404`.
- **Voucher gerado nesta mesma compra:** quando a campanha permite, ele aparece em `applicable` e pode ser resgatado antes da confirmação. Ele continua `Provisional` até a confirmação. Se a venda for desfeita ou a reserva vencer, o resgate é estornado sozinho.

### 6.4 Confirmar ou desfazer

Escopo `vouchers:issue`. Depois de cobrar:

```http
POST /api/v1/satellite/concessions/{concessionId}/confirm
```

```json
{
  "concessionId": "01a22dcb-04f2-7338-965c-e3f4648546da",
  "transactionId": "PDV-0042-20261130-0001",
  "status": "Confirmed",
  "reason": null,
  "reservedUntil": null,
  "voucher": { "id": "01a22dcb-04f2-7f53-9579-c9ead9b22c6b", "status": "Available", "...": "..." }
}
```

Se o cliente desistiu ou o pagamento falhou, desfaça: `POST /api/v1/satellite/concessions/{concessionId}/cancel` (`status: "Cancelled"`). O voucher é descartado e o saldo volta para a campanha.

- Os dois são idempotentes: confirmar duas vezes devolve a mesma resposta.
- Sem confirmação até `reservedUntil`, a reserva vence sozinha e o voucher é descartado.

| `code` (`422`) | Quando |
|---|---|
| `CONCESSION_RESERVATION_EXPIRED` | Confirmação depois de `reservedUntil`. O cliente fica sem o voucher desta compra. |
| `CONCESSION_ALREADY_CANCELLED` | Confirmação de uma concessão já desfeita. |
| `CONCESSION_ALREADY_CONFIRMED` | Desfazimento de uma concessão já confirmada. |
| `CONCESSION_CAMPAIGN_CANCELLED` | A campanha foi cancelada entre a concessão e a confirmação. |
| `CONCESSION_NOT_GRANTED` | Confirmação ou desfazimento de uma concessão `NotGranted`. |

### 6.5 Estorno do resgate (devolução)

Escopo `vouchers:redeem`. Quando a venda que usou um voucher é devolvida:

```http
POST /api/v1/satellite/redemptions/{redemptionId}/reverse
```

A resposta é o resgate com `status: "Reversed"` e `reversedAt` preenchido. A utilização volta ao voucher: o `Redeemed` volta a `Available`. Repetir o estorno devolve a mesma resposta. Se a campanha foi cancelada nesse meio-tempo, o voucher volta como `Cancelled`, não como `Available`.

---

## 7. Consultas

### 7.1 Campanhas vigentes

Escopo `campaigns:read`. `GET /api/v1/satellite/campaigns?establishmentId={loja}&channel={canal}` (os dois filtros são opcionais; loja que não existe na rede responde `404`). Lista as campanhas efetivamente ativas, sem o saldo:

```json
[
  {
    "id": "01a22dca-fb0c-7159-8f24-20ce0593056c",
    "name": "Volta às aulas",
    "startsAt": "2026-11-30T15:50:00-03:00",
    "endsAt": "2026-12-30T15:50:00-03:00",
    "items": [{ "targetType": "All", "categoryId": null, "productId": null, "benefitType": "Percentage", "benefitValue": 10.0 }],
    "conditions": [],
    "scope": { "network": false, "entries": [{ "regionId": null, "establishmentId": "0199e3a0-0000-7000-8000-000000000201", "channels": ["Physical"] }] },
    "audience": "All",
    "allowUseInSamePurchase": false,
    "minPurchaseAmount": 100.0,
    "maxPurchaseAmount": null,
    "maxUsesPerVoucher": 1,
    "requiredAttributes": [],
    "historyWindows": [],
    "redemptionTargets": [],
    "redemptionWindows": [],
    "batch": false
  }
]
```

Serve para o PDV divulgar as campanhas no caixa e saber quais dados do cliente mandar na concessão (`requiredAttributes` e `historyWindows`). O PDV **não** precisa decidir nada com essa lista: a concessão e a verificação já aplicam todas as regras.

### 7.2 Vouchers do cliente

Escopo `vouchers:issue`. Use o `POST`, com o CPF no corpo:

```http
POST /api/v1/satellite/customers/vouchers/search

{ "document": "123.456.789-09", "status": "Available" }
```

A resposta é a lista de vouchers do cliente na rede, do mais novo ao mais antigo, no mesmo formato de `voucher` da concessão. `status` é opcional: `Provisional`, `Available`, `Redeemed`, `Expired` ou `Cancelled`. Sem `status`, vêm todos menos os descartados.

A lista pode ser paginada com `page` (a partir de 1) e `pageSize` (1 a 100) no mesmo corpo, por exemplo `{ "document": "...", "page": 1, "pageSize": 20 }`. Sem os dois, vêm todos. O total vem no cabeçalho `X-Total-Count`, com ou sem página.

A rota antiga `GET /api/v1/satellite/customers/{cpf}/vouchers` **foi retirada** e responde `404`: ela deixava o CPF em logs de acesso.

### 7.3 Concessão e resgate pelo id

- `GET /api/v1/satellite/concessions/{concessionId}` (escopo `vouchers:issue`): o estado atual da concessão.
- `GET /api/v1/satellite/redemptions/{redemptionId}` (escopo `vouchers:redeem`): o estado atual do resgate.

Use essas consultas para conferir o resultado depois de uma falha de rede.

---

## 8. Falhas de rede e novas tentativas

As chamadas que gravam são idempotentes. Se a resposta não chegou (timeout, queda), repita a **mesma** chamada com a **mesma** `transactionId`, nunca com uma nova.

| Chamada | O que acontece ao repetir |
|---|---|
| `POST /concessions` | A mesma `transactionId` com a mesma compra devolve a concessão original, sem emitir outro voucher. Com outra compra (outro CPF, loja, canal, total, itens ou `customerPurchaseCount`), a resposta é `422 TRANSACTION_PAYLOAD_MISMATCH`: a `transactionId` precisa ser nova a cada venda. A ordem dos itens e os atributos do público (`birthDate`, `state`, `history` etc.) não contam. |
| `POST /concessions/{id}/confirm` e `/cancel` | Devolvem o mesmo resultado. |
| `POST /vouchers/check` | Não grava nada. |
| `POST /redemptions` | A mesma `transactionId` com o mesmo voucher e a mesma compra devolve o resgate original, sem consumir outra utilização. Com outro voucher, `422 REDEMPTION_TRANSACTION_ALREADY_REDEEMED`; com outra compra, `422 TRANSACTION_PAYLOAD_MISMATCH`. |
| `POST /redemptions/{id}/reverse` | Devolve o mesmo estorno. |

Sugestão: até 3 tentativas com espera crescente (1 s, 2 s, 4 s) para `5xx` e falhas de rede. Não repita `400`, `403`, `404` e `422`: a resposta será a mesma.

Se a plataforma ficar fora do ar, a venda segue sem voucher. Só não aplique desconto de voucher sem a resposta do resgate.

---

## 9. Campanhas em lote

Algumas campanhas não são ganhas no caixa. Na campanha **em lote**, a rede escolhe grupos de clientes e a plataforma emite os vouchers para esses CPFs quando a vigência começa.

- A compra nunca gera voucher de campanha em lote: a concessão responde `NotGranted` com `NoCampaignMatched` (ou concede outra campanha que servir).
- O voucher do lote aparece na consulta do cliente e na verificação, e é resgatado como qualquer outro.
- Esse voucher não nasceu de uma venda do PDV. O `concessionId` aponta para uma concessão criada pela própria plataforma, que já nasce confirmada, e a `transactionId` começa com `batch:`. Não use esse `concessionId` para confirmar ou desfazer: não há venda a confirmar, e o desfazimento responde `422 CONCESSION_ALREADY_CONFIRMED`.
- Em `GET /satellite/campaigns`, a campanha em lote vem com `batch: true`. Ela não pede atributos (`requiredAttributes` e `historyWindows` vazios).

---

## 10. Roteiro de homologação

Com a API local (`http://localhost:5026`) e a credencial `pdv-demo`, o PDV deve passar por todos os itens abaixo. O analista e o gestor de demonstração criam e aprovam no portal uma campanha vigente na loja usada no teste.

- [ ] Pede o token, guarda e renova antes de vencer; trata `401` pedindo um token novo uma vez.
- [ ] Venda com CPF que gera voucher: concessão `Provisional` → cobrança → confirmação `Confirmed`, voucher `Available`.
- [ ] Venda desistida: concessão → desfazimento `Cancelled`.
- [ ] Venda que não gera voucher: `NotGranted` não trava a venda.
- [ ] Verificação mostra o recomendado primeiro, e o resgate aplica o `discountAmount` devolvido.
- [ ] Repetição da concessão e do resgate com a mesma `transactionId` não duplica.
- [ ] Segundo voucher na mesma compra recusado (`REDEMPTION_TRANSACTION_ALREADY_REDEEMED`).
- [ ] Devolução estorna o resgate e o voucher volta a `Available`.
- [ ] Confirmação depois de 15 minutos tratada (`CONCESSION_RESERVATION_EXPIRED`).
- [ ] Consulta de vouchers pelo `POST /customers/vouchers/search`, sem o CPF na URL.
- [ ] Erros tratados pelo `code`, não pelo texto.

O repositório tem um roteiro automático que percorre esse fluxo: `python scripts/smoke/motor.py http://localhost:5026`.

---

## 11. Pontos a combinar com o time do PDV

- **Endereço de homologação e de produção:** ainda não definidos.
- **Loja pelo código:** hoje o PDV manda o id (Guid) da loja. Buscar a loja pelo código interno do PDV ainda não existe (issue #57).
- **CPF:** a plataforma confere só os 11 dígitos, não o dígito verificador (issue #57). O PDV deve validar o CPF antes de chamar.
- **Público restrito:** os pontos do guia do público elegível (histórico somado por janela, código IBGE do município).
