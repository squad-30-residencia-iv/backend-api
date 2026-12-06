# 📋 Especificação Técnica: GH-081 - Endurecimento, Grupo 2 (produção e dado do cliente)

> Status: In Progress (fatia 1, SEC-07 parcial, SEC-18 e SEC-05 em banco escritas, aguardando migração dupla e dotnet test; SEC-09 em spec própria e F-25 no portal)
> História de Usuário Relacionada: auditoria F-05, SEC-12, SEC-13, SEC-09, F-25, SEC-05, SEC-07, SEC-18 (continuação da GH-071)
> Responsável: @usuario
> Data: 2026-12-06

---

## 1. Contexto & Regras de Negócio

Deixar a API pronta para produção atrás de proxy e em várias instâncias, e parar de guardar o CPF em claro. Nenhuma regra de campanha, concessão ou resgate muda. O texto original dos achados não estava disponível; as descrições vêm dos títulos, do `agents.md` e do código (PA-6).

### Fatias

| # | Fatia | Itens | Estado |
|---|---|---|---|
| 1 | Borda e proxy | SEC-12, SEC-13, F-05 (API) | Escrita |
| 2 | Repositório e pipeline | SEC-07, SEC-18 | Escrita (SEC-07 parcial) |
| 3 | Limite multi-instância | SEC-05 | Escrita em banco (PA-3 decidido; falta gerar migração dupla) |
| 4 | CPF protegido | SEC-09 | Pendente (spec própria) |
| 5 | Portal e infraestrutura | F-25, F-05 (CSP no host) | Pendente (fora do repositório) |

### Regras

- **SEC-12:** `UseForwardedHeaders` só com `Hosting:ForwardedHeaders:KnownProxies` (IPs) ou `KnownNetworks` (CIDR); sem lista, `X-Forwarded-*` é ignorado. HSTS fora de Development e Testing (`Hosting:SecurityHeaders:HstsMaxAgeDays`, padrão 180). O `UseHttpsRedirection` que já existia no `Program.cs` não mudou.
  - Motivo: o limite por IP do login e do `POST /satellite/token` (`FixedWindowConfiguration.PerIp`) usa `RemoteIpAddress`; atrás de proxy, todos viram o IP do proxy.
- **SEC-13:** fora de Development e Testing, `AllowedHosts` vazio ou com `*` derruba o startup com `Configuração inválida`. O `appsettings.json` continua com `*`; produção define `AllowedHosts` por variável de ambiente.
- **F-05 (API):** `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Content-Security-Policy: default-src 'none'; frame-ancestors 'none'` (não em Development, por causa do OpenAPI) e `Cache-Control: no-store` em `/api`, inclusive nas respostas de erro. O cabeçalho `Server` do Kestrel sai.
- **F-05 (CSP do portal):** é cabeçalho do servidor que entrega o SPA. Pedido à infraestrutura em `docs/operations/endurecimento-producao.md`.
- **SEC-07:**
  - Fora de Development e Testing, qualquer valor da seção `Auth` com o marcador `nao-usar-em-producao` derruba o startup (antes só a chave JWT e a do satélite eram conferidas).
  - `appsettings.Development.json` fica fora do `dotnet publish` e do `.dockerignore` cobre `.env` e `*.db`.
  - `.gitleaks.toml` com exceção para esse arquivo (valores de demonstração).
  - Não foi feito: tirar os valores do repositório. O `ApiFactory`, o `TestAuth` e `scripts/smoke` dependem do `pdv-demo` e dos `Auth:MockUsers` do Development.
- **SEC-18:** `.github/dependabot.yml` (NuGet e actions, PRs na `staging`), `.github/workflows/security.yml` (pacotes vulneráveis de severidade alta ou crítica e gitleaks) e job `ci-postgres` no `standard.yml` (`TEST_POSTGRES_CONNECTION`, PostgreSQL 17). `permissions: contents: read` no `standard.yml`.
- **SEC-05 (pendente):** o limite nativo por IP (`PerIp`) e o bloqueio por `clientId` + IP (`SatelliteTokenRateLimiter`, `ConcurrentDictionary`) são da instância. Com N instâncias o teto é N vezes maior e o bloqueio não é compartilhado. `ISatelliteTokenRateLimiter` é síncrona; uma versão em banco exige interface assíncrona, tabela nova e migração nos dois bancos (`scripts/add-migration.sh`). Enquanto isso, limitar no proxy (PA-3).
- **SEC-09 (pendente):** HMAC do CPF com chave fora do banco, `cpf_hash` indexado, mascarado guardado à parte e fases A a D, em spec própria. Decisões: PA-1 e PA-2.
- **F-25 (pendente, portal):** MSW por import dinâmico só em `DEV`, `mockServiceWorker.js` fora do build de produção, senhas dos mocks diferentes das de `Auth:MockUsers` e checagem do bundle no CI.

**Tratamento de exceções:** configuração inválida impede a inicialização, no mesmo padrão de `AuthOptions` e `PortalCorsOptions` (lida de forma preguiçosa, para valer com a configuração do `ApiFactory`).

---

## 2. Contratos & Schemas (DTOs / Records)

```csharp
public sealed record ForwardedHeadersSettings
{
    public string[] KnownProxies { get; init; } = [];   // IPs
    public string[] KnownNetworks { get; init; } = [];  // CIDR
    public int ForwardLimit { get; init; } = 1;         // 1 a 10
}

public sealed record SecurityHeadersSettings
{
    public bool Enabled { get; init; } = true;
    public string ContentSecurityPolicy { get; init; } = "default-src 'none'; frame-ancestors 'none'";
    public int HstsMaxAgeDays { get; init; } = 180;     // 1 a 730
    public bool HstsIncludeSubDomains { get; init; }
    public bool HstsPreload { get; init; }
}
```

Nenhum contrato HTTP de resposta muda.

---

## 3. Especificação do Endpoint / Serviço

- Sem rota nova. `builder.AddProductionHardening()` logo depois do `CreateBuilder` e `app.UseProductionHardening()` antes do `UseExceptionHandler`, `UseHttpsRedirection`, `UseCors` e `UseRateLimiter` (já aplicados no `Program.cs`).
- Autenticação / Autorização: inalteradas.
- Respostas: 200/201 com os cabeçalhos de segurança; `400` para host fora de `AllowedHosts` (filtro do host); `429` do login e do satélite como hoje; `500` não tratado como hoje.

---

## 4. Checklist de Implementação

- [x] 1. Records de configuração e validação no startup (`Api/Security`)
- [x] 2. Middlewares e ordem no `Program.cs`
- [x] 3. Testes de integração com `TestServer` (`Hardening/ProductionHardeningTests.cs`) e ajuste de `SeedEnvironmentTests` (`AllowedHosts=localhost`)
- [x] 4. SEC-07: marcador de desenvolvimento, publish sem `appsettings.Development.json`, `.dockerignore`, `.gitleaks.toml`
- [x] 5. SEC-18: Dependabot, `security.yml`, job PostgreSQL
- [ ] 6. **Compilar e rodar `dotnet test` (SQLite e PostgreSQL)**
- [ ] 7. Definir proxies e `AllowedHosts` de cada ambiente (PA-5)
- [x] 8. SEC-05: decidido PA-3 (tabela `satellite_token_attempts` + proxy) e implementado `DatabaseSatelliteTokenRateLimiter` (pendente gerar migração `sh scripts/add-migration.sh AddSatelliteTokenAttempts`)
- [ ] 9. SEC-09: spec própria e fases A a D
- [ ] 10. F-25 e CSP do portal: avisar frontend e infraestrutura

---

## 5. Casos de Teste Essenciais

- [x] Cenário Feliz: proxy ou rede conhecidos fazem o IP do cliente valer; cabeçalhos presentes em 200 e 404; HSTS só em HTTPS; Production sobe com `AllowedHosts` explícito.
- [x] Cenário de Validação: `AllowedHosts` com `*`, vazio ou misto recusado em Production e aceito em Development e Testing; proxy, CIDR, `ForwardLimit` e `HstsMaxAgeDays` inválidos derrubam o startup; valor com `nao-usar-em-producao` em `Auth` recusado em Production.
- [x] Cenário de Exceção: `X-Forwarded-For` de origem desconhecida, ou sem proxy configurado, é ignorado.
- [ ] Rodar a suíte existente inteira em SQLite e em PostgreSQL (pendente, item 6).

---

## 6. Pontos em Aberto

- **PA-1 (Decidido):** Hash puro (HMAC-SHA256) + CPF mascarado (`***.456.789-**`). O portal não precisa listar CPFs em claro; reduz custo (sem KMS/envelope encryption) e risco LGPD.
- **PA-2 (Decidido):** Mascarar CPF na origem para novos registros + retenção de logs (30–90 dias). Se houver legado real em produção, executar script administrativo único de saneamento (mantendo `append-only` intacto em runtime) com registro de auditoria do saneamento.
- **PA-3 (Decidido):** Tabela no banco (`satellite_token_attempts`) como estado compartilhado entre instâncias (custo zero de infra extra, compatível com SQLite e PostgreSQL) + rate limit no proxy/gateway como primeira barreira.
- **PA-4 (Decidido):** Rotação preventiva obrigatória em staging/produção; a trava `ValidateNoDevelopmentSecrets` bloqueia o startup fora de Development/Testing.
- **PA-5:** quais IPs ou redes de proxy e quais hosts em cada ambiente? Quem configura a CSP do portal?
- **PA-6:** o texto original dos achados confere com as premissas desta spec?
