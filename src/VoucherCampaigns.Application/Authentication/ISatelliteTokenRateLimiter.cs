namespace VoucherCampaigns.Application.Authentication;

/// <summary>
/// Bloqueio do <c>POST /satellite/token</c> depois de segredos errados, por <c>clientId</c> + origem
/// (spec GH-071, D-2; spec GH-081, SEC-05): a mesma credencial errada vinda de outro endereço não bloqueia o PDV legítimo.
/// Em produção a implementação é persistida (várias instâncias); em memória fica o teste unitário.
/// </summary>
public interface ISatelliteTokenRateLimiter
{
    /// <summary>Quanto falta do bloqueio; <c>null</c> sem bloqueio (spec GH-095, QUA-05: vai no <c>Retry-After</c>).</summary>
    Task<TimeSpan?> LockoutRemainingAsync(string clientId, string? origin = null, CancellationToken cancellationToken = default);

    Task RecordFailureAsync(string clientId, string? origin = null, CancellationToken cancellationToken = default);

    Task ResetAsync(string clientId, string? origin = null, CancellationToken cancellationToken = default);
}
