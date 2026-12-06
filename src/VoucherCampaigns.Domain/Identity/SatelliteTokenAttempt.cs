namespace VoucherCampaigns.Domain.Identity;

/// <summary>
/// Controle compartilhado de tentativas falhas no <c>POST /satellite/token</c> por <c>clientId</c> + origem
/// (spec GH-081, SEC-05, PA-3).
/// </summary>
public class SatelliteTokenAttempt
{
    public string Key { get; set; } = string.Empty;

    public int FailedCount { get; set; }

    public DateTime FirstAttemptAt { get; set; }

    public DateTime? LockedUntil { get; set; }

    public DateTime UpdatedAt { get; set; }
}
