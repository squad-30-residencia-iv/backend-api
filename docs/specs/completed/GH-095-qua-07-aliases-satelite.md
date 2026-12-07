# Especificação Técnica: GH-095 QUA-07 - Aliases das aplicações satélite

> Status: Completed
> História de Usuário Relacionada: issue #95, PA-1 da GH-095 (Grupo 5 da auditoria)
> Responsável: Danilo Araujo
> Data: 2026-12-06

---

## 1. Contexto & Regras de Negócio

A resposta das aplicações satélite serializa o mesmo dado duas vezes: `isActive` e `active`, `clientSecret` e `newSecret`. O QUA-07 da GH-095 ficou para o portal confirmar o contrato. O portal usa `clientSecret` e mapeia `isActive` para o campo de tela.

Esta fatia remove os aliases. O JSON canônico (camelCase) fica:

- app: `id`, `name`, `clientId`, `networkId`, `scopes`, `isActive`, `createdAt`
- criação: `{ app, clientSecret }`
- rotação: `{ clientSecret }`

Sem `active` e sem `newSecret`. Sem migração. Rotas e códigos HTTP não mudam.

---

## 2. Contratos & Schemas (DTOs / Records)

```csharp
public record SatelliteAppItemResponse(
    Guid Id,
    string Name,
    string ClientId,
    Guid NetworkId,
    IReadOnlyList<string> Scopes,
    bool IsActive,
    DateTime CreatedAt);

public record CreateSatelliteAppResponse(SatelliteAppItemResponse App, string ClientSecret);

public record RotateSecretResponse(string ClientSecret);
```

Sem propriedades `Active` nem `NewSecret`.

---

## 3. Especificação do Endpoint / Serviço

Rotas inalteradas: `POST/GET/PATCH /api/v1/satellite/apps`, `POST .../rotate-secret`. Só administrador. Status iguais aos atuais.

---

## 4. Checklist de Implementação

- [x] 1. Remover `Active` e `NewSecret` de `SatelliteAppModels.cs`
- [x] 2. Ajustar testes que leem `.Active`
- [x] 3. Teste de integração no JSON cru: há `isActive` e `clientSecret`; não há `active` nem `newSecret`
- [x] 4. `dotnet test` (filtro SatelliteApp + StartupEnvironmentTests)

---

## 5. Casos de Teste Essenciais

- [x] Criação 201 com `isActive` e `clientSecret` no JSON, sem `active` nem `newSecret`
- [x] Rotação 200 só com `clientSecret`
- [x] GET da app só com `isActive`
