# Especificação Técnica: GH-080 - Sessão, cookie e chave do satélite

> Status: Completed
> História de Usuário Relacionada: auditoria F-01, F-14, SEC-20
> Responsável: Danilo Araujo
> Data: 2026-11-30

---

## 1. Contexto & Regras de Negócio

O login do portal devolvia o JWT no JSON e o navegador o guardava. Sair não invalidava o token. O JWT do PDV era assinado com a mesma chave do usuário.

Decisões desta fatia:

- D1. Cookie `vc_session`, HttpOnly, só o JWT do portal. Development: `SameSite=Lax`, sem `Secure`. Fora de Development: `SameSite=None` e `Secure`.
- D2. Em Development o portal usa proxy na mesma origem. Em produção, origens separadas usam CORS com credenciais na allowlist existente. Nunca `AllowCredentials` com origem `*`.
- D3. Autenticação pelo cookie exige o header `X-Requested-With: XMLHttpRequest`. Bearer no header continua válido (testes, Postman e PDV) e não exige esse header.
- D4. O `200` do login não traz `token`. Traz `expiresIn`, `message` e `profile`, e `Set-Cookie`.
- D5. `POST /api/v1/auth/logout` grava o `jti` em `revoked_tokens` até o `exp` e apaga o cookie. `jti` revogado responde `401 AUTH_UNAUTHENTICATED`.
- D6. `Auth:Satellite:SigningKey` é obrigatória, tem ao menos 32 caracteres e é diferente de `Auth:Jwt:SigningKey`. O startup recusa o contrário. O carimbo do satélite (SEC-03) não muda. O PDV continua com Bearer.

Fora: refresh token, cookie no satélite, job de lote, tags e público restrito.

---

## 2. Contratos & Schemas (DTOs / Records)

```csharp
public record SessionResponse(int ExpiresIn, string Message, UserProfileResponse? Profile);

public record AuthenticatedSession(string Token, SessionResponse Response);
```

O JSON do login é o `SessionResponse`. O `Token` só serve para o `Set-Cookie` e não é serializado.

```csharp
public interface ITokenRevocation
{
    Task RevokeAsync(string jti, DateTime expiresAtUtc, CancellationToken cancellationToken);
    Task<bool> IsRevokedAsync(string jti, CancellationToken cancellationToken);
}
```

Tabela `revoked_tokens`: `jti` (chave) e `expires_at`.

---

## 3. Especificação do Endpoint / Serviço

- `POST /api/v1/auth/login`: anônimo. 200 com cookie e sem `token` no corpo. 401 credenciais inválidas. 400 contrato inválido.
- `POST /api/v1/auth/logout`: autenticado. 204. Grava o `jti` e envia cookie com `Max-Age=0`.
- Esquema do portal lê `vc_session` só quando não há Bearer. Esquema satélite não lê esse cookie e valida com `Auth:Satellite:SigningKey`.

---

## 4. Checklist de Implementação

- [x] 1. Chave do satélite obrigatória e diferente da do usuário
- [x] 2. `jti`, tabela `revoked_tokens` e logout
- [x] 3. Cookie, CORS com credenciais e header de CSRF
- [x] 4. Testes de integração (`SessionTests`, `PortalCorsTests`, `StartupEnvironmentTests`)

---

## 5. Casos de Teste Essenciais

- [x] Login 200 sem `token` no JSON e com `Set-Cookie` HttpOnly
- [x] Logout e o mesmo Bearer depois responde 401
- [x] Token de usuário em rota de satélite, e o contrário, respondem 401
- [x] Cookie sem `X-Requested-With` responde 401; com o header, entra
- [x] Startup recusa chave de satélite vazia, curta ou igual à do usuário
- [x] Preflight da origem do portal libera `X-Requested-With` e credenciais
