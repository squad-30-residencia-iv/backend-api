using Microsoft.EntityFrameworkCore;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Domain.Identity;
using VoucherCampaigns.Infrastructure.Persistence;

namespace VoucherCampaigns.Infrastructure.Authentication;

/// <summary>
/// Implementação multi-instância de <see cref="ISatelliteTokenRateLimiter"/> persistida no banco (spec GH-081, SEC-05, PA-3).
/// </summary>
public class DatabaseSatelliteTokenRateLimiter(AppDbContext dbContext, TimeProvider timeProvider)
    : ISatelliteTokenRateLimiter
{
    public const int MaxFailedAttempts = SatelliteTokenRateLimiter.MaxFailedAttempts;
    public static readonly TimeSpan LockoutWindow = SatelliteTokenRateLimiter.LockoutWindow;

    public async Task<TimeSpan?> LockoutRemainingAsync(
        string clientId, string? origin = null, CancellationToken cancellationToken = default)
    {
        if (BuildKey(clientId, origin) is not { } key)
        {
            return null;
        }

        var attempt = await dbContext.SatelliteTokenAttempts
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Key == key, cancellationToken);

        if (attempt is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        return attempt.LockedUntil is { } lockedUntil && now < lockedUntil
            ? lockedUntil - now
            : null;
    }

    public async Task RecordFailureAsync(string clientId, string? origin = null, CancellationToken cancellationToken = default)
    {
        if (BuildKey(clientId, origin) is not { } key)
        {
            return;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var attempt = await dbContext.SatelliteTokenAttempts
            .FirstOrDefaultAsync(x => x.Key == key, cancellationToken);

        if (attempt is null)
        {
            attempt = new SatelliteTokenAttempt
            {
                Key = key,
                FailedCount = 1,
                FirstAttemptAt = now,
                LockedUntil = null,
                UpdatedAt = now
            };
            dbContext.SatelliteTokenAttempts.Add(attempt);
        }
        else
        {
            if ((attempt.LockedUntil is { } lockedUntil && now >= lockedUntil)
                || (attempt.LockedUntil is null && now - attempt.FirstAttemptAt > LockoutWindow))
            {
                attempt.FailedCount = 0;
                attempt.LockedUntil = null;
                attempt.FirstAttemptAt = now;
            }

            attempt.FailedCount++;
            if (attempt.FailedCount >= MaxFailedAttempts)
            {
                attempt.LockedUntil = now.Add(LockoutWindow);
            }

            attempt.UpdatedAt = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task ResetAsync(string clientId, string? origin = null, CancellationToken cancellationToken = default)
    {
        if (BuildKey(clientId, origin) is not { } key)
        {
            return;
        }

        await dbContext.SatelliteTokenAttempts
            .Where(x => x.Key == key)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static string? BuildKey(string clientId, string? origin)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return null;
        }

        var normalized = $"{clientId.Trim().ToLowerInvariant()}|{origin ?? "unknown"}";
        return normalized.Length <= 160 ? normalized : normalized[..160];
    }
}
