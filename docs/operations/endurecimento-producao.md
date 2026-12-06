# Endurecimento de produção (Grupo 2): operação

Spec: `docs/specs/in-progress/GH-081-endurecimento-grupo-2-producao.md`.

## 1. Configuração por ambiente

| Variável | Exemplo | Efeito |
|---|---|---|
| `AllowedHosts` | `api.suaempresa.com.br` | Obrigatório fora de Development e Testing. `*` ou vazio derruba o startup. Vários hosts separados por `;`. |
| `Hosting__ForwardedHeaders__KnownProxies__0` | `10.0.0.5` | IP do proxy reverso. |
| `Hosting__ForwardedHeaders__KnownNetworks__0` | `10.0.0.0/8` | Rede do proxy (CIDR). Sem proxy ou rede, `X-Forwarded-*` é ignorado e o limite por IP enxerga o IP do proxy. |
| `Hosting__SecurityHeaders__HstsMaxAgeDays` | `180` | 1 a 730. |
| `Hosting__SecurityHeaders__Enabled` | `true` | Desliga os cabeçalhos de segurança da API se preciso. |

O health check do orquestrador também chama a API com um `Host`; inclua esse host em `AllowedHosts` ou use o mesmo nome público.

## 2. CSP do portal (F-05, parte do host)

A CSP do SPA é cabeçalho do servidor que entrega o portal. Pedir à infraestrutura, primeiro como `Content-Security-Policy-Report-Only`:

```
default-src 'self'; script-src 'self'; connect-src 'self' https://<origem da API>;
object-src 'none'; base-uri 'self'; frame-ancestors 'none'
```

`<origem da API>` é a mesma origem do ambiente. Trocar para `Content-Security-Policy` depois de uma semana sem violações.

## 3. SEC-05: limite do satélite com mais de uma instância

O bloqueio por `clientId` + IP em `POST /api/v1/satellite/token` agora é persistido na tabela `satellite_token_attempts` (compartilhado entre instâncias, PA-3). Ainda assim, manter limite por IP no proxy/gateway em `POST /api/v1/satellite/token` e `POST /api/v1/auth/login` como primeira barreira contra flood.

## 4. SEC-07: segredos de desenvolvimento

- A API recusa, fora de Development e Testing, qualquer valor de `Auth` com `nao-usar-em-producao`.
- `appsettings.Development.json` não entra no `dotnet publish` nem, por consequência, na imagem; `.env` e `*.db` ficam fora do contexto do Docker.
- Se algum desses valores já foi usado em staging ou produção, rotacionar (`POST /api/v1/satellite/apps/{id}/rotate-secret`, nova chave JWT, troca de senhas).

## 5. F-25: MSW no portal (repositório do frontend)

- Carregar o MSW por import dinâmico só quando `import.meta.env.DEV` e uma flag explícita estiverem ligados.
- Excluir `mockServiceWorker.js` do build de produção.
- Senhas dos mocks diferentes das de `Auth:MockUsers` e de qualquer ambiente real.
- No CI do portal, falhar se o bundle de produção contiver `msw` ou as senhas dos mocks.
