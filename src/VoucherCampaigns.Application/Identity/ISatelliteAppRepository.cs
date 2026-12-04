using VoucherCampaigns.Application.Common;
using VoucherCampaigns.Domain.Identity;

namespace VoucherCampaigns.Application.Identity;

/// <summary>Persistência das aplicações satélite (spec GH-095, QUA-04).</summary>
public interface ISatelliteAppRepository
{
    /// <summary><c>null</c> se a rede não existe; senão, se está ativa.</summary>
    Task<bool?> GetNetworkActiveAsync(Guid networkId, CancellationToken cancellationToken);

    /// <summary>
    /// Grava a aplicação nova. O <c>clientId</c> repetido é decidido pelo índice único (spec GH-071, QUA-01) e vira
    /// <c>422</c> <see cref="SatelliteAppErrors.ClientIdTakenCode"/>.
    /// </summary>
    Task AddAsync(SatelliteApp app, CancellationToken cancellationToken);

    /// <summary>Sem rastreamento, para leitura.</summary>
    Task<SatelliteApp?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Rastreada, para alteração com <see cref="SaveChangesAsync"/>.</summary>
    Task<SatelliteApp?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<SatelliteApp>> ListByNetworkAsync(Guid networkId, PageRequest? paging, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Segredo da aplicação: gerado aqui, guardado só como hash (spec GH-095, QUA-04).</summary>
public interface ISatelliteSecretGenerator
{
    /// <summary>Segredo novo, mostrado uma única vez, e o hash que vai para o banco.</summary>
    (string Secret, string Hash) Generate();
}
