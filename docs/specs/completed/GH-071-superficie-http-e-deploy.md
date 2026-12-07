# 📋 Especificação Técnica: GH-071 - Superfície HTTP e deploy (fatia 3 da fila da auditoria)

> Status: Completed
> História de Usuário Relacionada: issue #71 (endurecimento; itens de "Deploy público")
> Responsável: Gabriel Torres
> Data: 2026-11-30

---

## 1. Contexto & Regras de Negócio

A fila da auditoria que o squad alinhou em 2026-11-30 põe esta fatia depois do lote (GH-079) e da fatia de dados e motor. O recorte foi fechado com o grupo:

| Achado | Problema | O que muda |
|---|---|---|
| SEC-19 | O `docker-compose.yml` publica o PostgreSQL em todas as interfaces (`5432:5432`). | Só em `127.0.0.1`, na porta `5433` do host (`127.0.0.1:5433:5432`). |
| SEC-17 | O `Dockerfile` copia o repositório inteiro (`COPY . .`, sem `.dockerignore`) e a imagem roda como root. | `.dockerignore` (sem `.env`, bancos SQLite, `bin`/`obj`, testes, docs); restore em camada própria, só com os projetos; cópia só de `src/`; imagem final com o usuário sem privilégio da imagem base (`$APP_UID`). |
| ARQ-02 | A API aplica as migrações em toda subida, em qualquer ambiente. | Migração automática só em `Development`. Nos outros ambientes, o deploy roda `dotnet VoucherCampaigns.Api.dll --migrate` antes de subir a versão nova. |
| ARQ-03 | O `appsettings.json` tem SQLite como padrão, então produção sem configuração de banco sobe num arquivo local. | O padrão SQLite vai para o `appsettings.Development.json`. Fora de `Development`, sem `Database__Provider` e `Database__ConnectionString`, a API não sobe. |
| SEC-21 (resto) | O `.env` é procurado subindo pelas pastas (`Env.TraversePath()`): o primeiro `.env` encontrado, mesmo fora do repositório, entra na configuração. | Só o `.env` da raiz do repositório (a pasta do `VoucherCampaigns.slnx`), e só em `Development`, como já era. |

### 1.1 Decisões

| # | Ponto | Decisão |
|---|---|---|
| D-1 | Como migrar fora de `Development`. | Um modo de linha de comando da própria API: `--migrate` aplica as migrações (e a carga inicial de `users`, que roda junto) e encerra, sem abrir a porta nem iniciar os jobs. Usa a mesma configuração da API, então serve para o pipeline e para `docker run <imagem> --migrate`. O argumento é retirado antes de chegar à configuração do host. |
| D-2 | Falha rápida sem banco. | A `Program.cs` resolve `DatabaseOptions` na subida, como já faz com as outras opções. Antes, a validação acontecia por acaso na migração do boot; sem ela, a falha iria para a primeira requisição. A mensagem diz que falta `Database__Provider`. |
| D-3 | SQLite explícito fora de `Development`. | Continua aceito quando configurado por variável de ambiente (os testes de ambiente usam). O que sai é o padrão implícito. |
| D-4 | Porta do compose. | `5433` no host, como o squad pediu: não briga com um PostgreSQL instalado na máquina. Quem já tem o contêiner precisa recriá-lo (`docker compose up -d`). |
| D-5 | Usuário da imagem. | `USER $APP_UID`, o usuário sem privilégio que a imagem `aspnet` já traz. Os arquivos da aplicação continuam do root, então o processo não consegue alterá-los. A porta segue `8080`, que não exige privilégio. |
| D-7 | Onde fica o `.env`. | Na raiz do repositório, como o README já dizia. O `dotnet run --project src/VoucherCampaigns.Api` roda a API com a pasta do projeto como diretório atual, então só tirar o `TraversePath` faria o `.env` da raiz deixar de ser lido, em silêncio. `LocalEnvFile.Find` sobe a partir do diretório atual só para achar a pasta do `VoucherCampaigns.slnx`, e lê o `.env` dessa pasta e de nenhuma outra. Fora do repositório (aplicação publicada), não lê nada. |
| D-6 | CI. | O workflow só compila e testa; os testes sobem a API em `Development` (padrão do `WebApplicationFactory`), onde a migração automática continua. Não há passo de deploy no repositório para ajustar. |

### 1.2 Fora desta fatia

SEC-13 (`AllowedHosts` com o domínio real) e SEC-12 (HSTS e `ForwardedHeaders`) dependem do hostname e do proxy reais. SEC-14 (404 no lugar de 403 em id de outra rede) muda contrato e depende do PO.

---

## 2. Contratos & Schemas

Sem mudança de contrato HTTP. Linha de comando nova:

```
dotnet VoucherCampaigns.Api.dll --migrate
```

Configuração: `appsettings.json` deixa de ter a seção `Database`; `appsettings.Development.json` passa a ter `Database:Provider = Sqlite` e `Database:ConnectionString = Data Source=vouchercampaigns.db`.

---

## 3. Especificação do Serviço

- `Program.cs`: retira `--migrate` dos argumentos; depois do `Build`, resolve `DatabaseOptions`; com `--migrate`, aplica as migrações e encerra; sem ele, migra só se `IsDevelopment()`.
- `.env`: `Env.NoClobber().Load(LocalEnvFile.Find(...))` (sem `TraversePath`), só em `Development` (D-7).
- `DatabaseOptions.Validate`: provider vazio tem mensagem própria, pedindo `Database__Provider` e `Database__ConnectionString`.

---

## 4. Checklist de Implementação

- [x] 1. `docker-compose.yml` em `127.0.0.1:5433:5432`; `.env.example`, README e `TEST_POSTGRES_CONNECTION` na porta nova
- [x] 2. `.dockerignore` e `Dockerfile` (restore em camada, cópia de `src/`, `USER $APP_UID`)
- [x] 3. `Program.cs`: `--migrate`, migração automática só em `Development`, `DatabaseOptions` na subida, sem `TraversePath`
- [x] 4. Seção `Database` do `appsettings.json` para o `appsettings.Development.json`; mensagem do provider vazio
- [x] 5. Testes de ambiente (produção não migra, produção sem banco não sobe, teste de seed em produção com o banco migrado antes)
- [x] 6. `dotnet test`, build da imagem e smoke do `--migrate`

---

## 5. Casos de Teste Essenciais

- [x] Em `Production`, a API sobe sem aplicar migrações (nenhuma migração aplicada num banco novo).
- [x] Em `Production`, sem `Database:Provider` e `Database:ConnectionString`, a API não sobe e a mensagem cita `Database__Provider`.
- [x] Em `Production`, com o banco já migrado e sem `SeedDemoData`, não há dados de demonstração.
- [x] Em `Development`, a suíte inteira continua migrando na subida.
- [x] `--migrate` aplica as migrações e encerra (smoke manual e na imagem).
- [x] A imagem roda com um usuário que não é root.

Testes em `IntegrationTests/StartupEnvironmentTests.cs`, `IntegrationTests/LocalEnvFileTests.cs`, `IntegrationTests/SeedEnvironmentTests.cs` e `UnitTests/Persistence/DatabaseOptionsTests.cs`.

**Validação (2026-11-30):**
- Imagem construída do zero (`docker build`). Ela roda como `app` (uid 1654) e não tem `.env`, banco SQLite nem testes.
- Sem `Database__Provider`, a imagem encerra com "Configuração ausente: 'Database:Provider'".
- `--migrate` num PostgreSQL novo aplicou as 24 migrações e encerrou. A API em `Production` subiu nesse banco: `/health` respondeu `Healthy` e o login, `401`.
- Num banco novo sem `--migrate`, a API subiu e o banco continuou sem nenhuma tabela.
- `docker compose config` publica a porta `5433` só em `127.0.0.1`.
- `dotnet run --project src/VoucherCampaigns.Api` sem variáveis: sobe em `Development` no SQLite padrão e migra.
