# Especificação Técnica: GH-082 - Timing do login e log de segurança

> Status: Completed
> História de Usuário Relacionada: auditoria SEC-10, SEC-22 (Grupo 1)
> Responsável: Danilo Araujo
> Data: 2026-12-06

---

## 1. Contexto & Regras de Negócio

O `401` do login já é o mesmo para e-mail inexistente e senha errada. O PBKDF2 só corre quando o e-mail existe, o que vaza enumeração pelo tempo (SEC-10). Não há registro de sucesso/falha/logout (SEC-22).

- **SEC-10:** `FindByCredentialsAsync` sempre chama `PasswordHasher.Verify`. Sem usuário, o hash é um dummy estático no mesmo formato `iterações.salt.hash`. Resposta HTTP inalterada.
- **SEC-22:** `ILogger` com EventId. Sucesso e falha no `JwtAuthService`; logout no `AuthController`. Campos: e-mail normalizado, resultado, `userId` se houver. Sem senha e sem JWT. Não grava `audit_entries`.

Fora: `GET /auth/me`, troca de senha, bloqueio por e-mail.

---

## 2. Contratos & Schemas (DTOs / Records)

Nenhum contrato HTTP novo.

```csharp
public static class AuthLogEvents
{
    public static readonly EventId LoginSucceeded = new(2201, nameof(LoginSucceeded));
    public static readonly EventId LoginFailed = new(2202, nameof(LoginFailed));
    public static readonly EventId Logout = new(2203, nameof(Logout));
}
```

---

## 3. Especificação do Endpoint / Serviço

- `POST /api/v1/auth/login` e `POST /api/v1/auth/logout`: mesmo contrato da GH-080.
- Autenticação: inalterada.

---

## 4. Checklist de Implementação

- [x] 1. Dummy hash + Verify sempre em `DatabaseUserCredentialStore`
- [x] 2. Logs de login e logout
- [x] 3. Testes unitários e `dotnet test` em Authentication

---

## 5. Casos de Teste Essenciais

- [x] Verify no dummy hash devolve falso para senha qualquer
- [x] Login inválido continua 401 `AUTH_INVALID_CREDENTIALS`
- [x] Login válido e logout não mudam o JSON / status
