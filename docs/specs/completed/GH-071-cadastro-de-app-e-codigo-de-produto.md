# 📋 Especificação Técnica: GH-071 - Cadastro de aplicação satélite e busca por código de produto (QUA-01 e PERF-04)

> Status: Completed
> História de Usuário Relacionada: issue #71 (endurecimento; "Autorização e integridade" e "Desempenho")
> Responsável: Gabriel Torres
> Data: 2026-11-30

---

## 1. Contexto & Regras de Negócio

Fatia 4 da fila da auditoria alinhada em 2026-11-30, parte do back que não depende da fatia 2. SEC-10 e SEC-22 ficam para depois da fatia 2, porque mexem no login e na senha, as mesmas áreas dela.

### QUA-01: cadastro de aplicação satélite

- **Unicidade do `clientId`:** o serviço conferia se o `clientId` já existia (`AnyAsync`) e só depois gravava. Dois cadastros simultâneos com o mesmo `clientId` passavam na conferência, e o segundo estourava o índice único como `500`. Passa a valer só o índice único: a violação vira `422 SATELLITE_CLIENT_ID_TAKEN` (`ConstraintSave.SaveAsync`, como nos outros cadastros), sem janela entre conferir e gravar.
- **Rede:** não era validada. Uma rede inexistente ou inativa ficava gravada na aplicação. Passa a ser:
  - rede inexistente → `422 SATELLITE_APP_NETWORK_NOT_FOUND`, "Rede informada não encontrada";
  - rede inativa → `422 SATELLITE_APP_NETWORK_INACTIVE`, "Rede informada está inativa".

  É o mesmo padrão de `REGION_NETWORK_NOT_FOUND` e `REGION_NETWORK_INACTIVE`.

### PERF-04: código do produto no SQL

- `GetProductsByCodesAsync` resolve os itens da compra em toda concessão, verificação e resgate, e também os alvos e o público por código. A consulta fazia `UPPER(code)` no SQL, o que impede o uso do índice e varre `products`. O comentário logo acima dizia o contrário.
- Passa a existir `products.normalized_code`: o código em maiúsculas (`ToUpperInvariant`), indexado. A entidade o mantém sozinha: atribuir `Code` atualiza `NormalizedCode`, então criação, edição, importação e carga de demonstração não mudam. A busca compara `normalized_code` com os códigos pedidos já normalizados.
- A migração `ProductNormalizedCode` cria a coluna, preenche as linhas existentes com `UPPER(code)` e cria o índice (D-4).
- A unicidade do cadastro não muda: continua sendo de `code`, com igualdade exata, como decidido na GH-066 (D-3). Só a busca deixa de usar `UPPER` no SQL.

### 1.1 Decisões

| # | Ponto | Decisão |
|---|---|---|
| D-1 | Conferência prévia do `clientId`. | Sai. O índice único é a única fonte da regra; o caso comum (duplicado em série) devolve o mesmo `422`. |
| D-2 | Rede inativada depois do cadastro. | Fora desta fatia. A inativação da rede não alcança as aplicações hoje, e o token não olha a rede. A validação vale no cadastro. |
| D-4 | Preenchimento das linhas existentes. | `UPPER(code)` no banco. No PostgreSQL (produção), o `UPPER` trata letras acentuadas como o `ToUpperInvariant`. No SQLite, que agora só existe em `Development`, ele mexe só no ASCII: um produto já gravado com letra acentuada minúscula no código fica com a forma do SQLite até ser regravado. A consulta antiga tinha a mesma limitação no SQLite, porque também usava `UPPER` no banco. |
| D-3 | Índice de `normalized_code`. | Não único: a unicidade continua em `code`. Dois produtos que só diferem por maiúsculas, se existirem, continuam sendo devolvidos pela busca, como antes. |

---

## 2. Contratos & Schemas

Códigos novos de `422`: `SATELLITE_APP_NETWORK_NOT_FOUND` e `SATELLITE_APP_NETWORK_INACTIVE` em `POST /api/v1/satellite/apps`. Coluna nova `products.normalized_code` (não exposta na API).

---

## 3. Especificação do Serviço

- `SatelliteAppManagementService.CreateAsync`: valida a rede; grava com `ConstraintSave.SaveAsync(..., ClientIdTakenCode, ClientIdTakenMessage)`.
- `Product.Code` com campo de apoio; `Product.NormalizedCode` (setter privado); `Product.Normalize(code)`.
- `CatalogRepository.GetProductsByCodesAsync`: `Where(product => wanted.Contains(product.NormalizedCode))`.

---

## 4. Checklist de Implementação

- [x] 1. Validação da rede e unicidade pelo índice no cadastro de aplicação
- [x] 2. `NormalizedCode` na entidade, configuração, índice e migração nos dois bancos (com o preenchimento)
- [x] 3. Busca por código pela coluna normalizada
- [x] 4. Testes e `dotnet test`; migração conferida num banco existente

---

## 5. Casos de Teste Essenciais

- [x] Cadastro com rede inexistente → `422 SATELLITE_APP_NETWORK_NOT_FOUND`; com rede inativa → `422 SATELLITE_APP_NETWORK_INACTIVE`.
- [x] `clientId` repetido (em série e em pedidos simultâneos) → `422 SATELLITE_CLIENT_ID_TAKEN`, nunca `500`.
- [x] Busca por código sem diferenciar maiúsculas continua achando o produto; depois de trocar o código, acha pelo novo.
- [x] A migração preenche `normalized_code` dos produtos já existentes.

Testes em:
- `UnitTests/Identity/SatelliteAppManagementServiceTests.cs`: rede inexistente, rede inativa e `clientId` repetido, este agora pelo índice;
- `IntegrationTests/SatelliteApps/SatelliteAppsEndpointTests.cs`: 6 cadastros simultâneos com o mesmo `clientId` dão um `201` e cinco `422`, e a rede inexistente dá `422`;
- `IntegrationTests/Organization/ProductCodeLookupTests.cs`: busca sem diferenciar maiúsculas, código trocado e preenchimento da migração num SQLite migrado até a `CampaignTags`.

**Validação (2026-11-30):**
- 339 testes unitários.
- Os testes relacionados passaram em SQLite e em PostgreSQL 17 (128 no PostgreSQL). O `dotnet test` completo roda no hook do push.
- Numa cópia do banco PostgreSQL de desenvolvimento, a subida aplicou a `ProductNormalizedCode`, preencheu os 3 produtos existentes (`normalized_code = upper(code)`) e criou o índice `ix_products_normalized_code`.
