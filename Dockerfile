# Imagem da API (spec GH-071, superfície HTTP e deploy; SEC-17).
# Fora de Development a API não migra na subida: rode a imagem com --migrate antes de subir a versão nova.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore numa camada própria: só muda quando um projeto ou a versão de um pacote muda.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/VoucherCampaigns.Domain/VoucherCampaigns.Domain.csproj src/VoucherCampaigns.Domain/
COPY src/VoucherCampaigns.Application/VoucherCampaigns.Application.csproj src/VoucherCampaigns.Application/
COPY src/VoucherCampaigns.Infrastructure/VoucherCampaigns.Infrastructure.csproj src/VoucherCampaigns.Infrastructure/
COPY src/VoucherCampaigns.Infrastructure.Migrations.Sqlite/VoucherCampaigns.Infrastructure.Migrations.Sqlite.csproj src/VoucherCampaigns.Infrastructure.Migrations.Sqlite/
COPY src/VoucherCampaigns.Infrastructure.Migrations.Postgres/VoucherCampaigns.Infrastructure.Migrations.Postgres.csproj src/VoucherCampaigns.Infrastructure.Migrations.Postgres/
COPY src/VoucherCampaigns.Api/VoucherCampaigns.Api.csproj src/VoucherCampaigns.Api/
RUN dotnet restore src/VoucherCampaigns.Api/VoucherCampaigns.Api.csproj

# Só o código da aplicação; testes, docs e scripts ficam fora (e fora do contexto, pelo .dockerignore).
COPY src/ src/
RUN dotnet publish src/VoucherCampaigns.Api/VoucherCampaigns.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
# Os arquivos ficam do root; o processo roda com o usuário sem privilégio da imagem base e não consegue alterá-los.
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "VoucherCampaigns.Api.dll"]
