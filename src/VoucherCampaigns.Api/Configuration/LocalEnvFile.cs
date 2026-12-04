namespace VoucherCampaigns.Api.Configuration;

/// <summary>
/// O <c>.env</c> de desenvolvimento (spec GH-066, D-7; spec GH-071, D-7): só o da raiz do repositório, a pasta do
/// <see cref="RepositoryMarker"/>. O <c>dotnet run --project</c> roda a API com a pasta do projeto como diretório atual,
/// então a raiz é procurada a partir dela; um <c>.env</c> de qualquer outra pasta nunca é lido.
/// </summary>
public static class LocalEnvFile
{
    public const string RepositoryMarker = "VoucherCampaigns.slnx";
    public const string FileName = ".env";

    /// <summary>
    /// Caminho do <c>.env</c> da raiz do repositório que contém <paramref name="startDirectory"/>; null se a raiz não tem
    /// <c>.env</c> ou se a pasta está fora do repositório (a aplicação publicada).
    /// </summary>
    public static string? Find(string startDirectory)
    {
        for (var directory = new DirectoryInfo(startDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, RepositoryMarker)))
            {
                var envFile = Path.Combine(directory.FullName, FileName);
                return File.Exists(envFile) ? envFile : null;
            }
        }

        return null;
    }
}
