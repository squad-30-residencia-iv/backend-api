using VoucherCampaigns.Api.Configuration;

namespace VoucherCampaigns.IntegrationTests;

/// <summary>Só o .env da raiz do repositório entra na configuração de Development (spec GH-071, D-7; SEC-21).</summary>
public sealed class LocalEnvFileTests : IDisposable
{
    private readonly string _outside = Path.Combine(Path.GetTempPath(), $"vc-env-{Guid.NewGuid():N}");
    private readonly string _repository;
    private readonly string _project;

    public LocalEnvFileTests()
    {
        // .env fora do repositório (o que o TraversePath acharia) / repositório com o .slnx / pasta do projeto.
        _repository = Path.Combine(_outside, "repo");
        _project = Path.Combine(_repository, "src", "VoucherCampaigns.Api");
        Directory.CreateDirectory(_project);
        File.WriteAllText(Path.Combine(_outside, LocalEnvFile.FileName), "Database__Provider=Postgres");
        File.WriteAllText(Path.Combine(_repository, LocalEnvFile.RepositoryMarker), string.Empty);
    }

    [Fact]
    public void Find_FromTheProjectFolder_ReturnsTheEnvAtTheRepositoryRoot()
    {
        var envFile = Path.Combine(_repository, LocalEnvFile.FileName);
        File.WriteAllText(envFile, "Database__Provider=Sqlite");

        Assert.Equal(envFile, LocalEnvFile.Find(_project));
        Assert.Equal(envFile, LocalEnvFile.Find(_repository));
    }

    [Fact]
    public void Find_WithoutEnvAtTheRepositoryRoot_DoesNotUseOneFromAParentFolder()
    {
        Assert.Null(LocalEnvFile.Find(_project));
    }

    [Fact]
    public void Find_OutsideTheRepository_ReturnsNull()
    {
        Assert.Null(LocalEnvFile.Find(_outside));
    }

    public void Dispose() => Directory.Delete(_outside, recursive: true);
}
