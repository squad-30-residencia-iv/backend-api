using Microsoft.Extensions.Logging;

namespace VoucherCampaigns.Infrastructure.Authentication;

public static class AuthLogEvents
{
    public static readonly EventId LoginSucceeded = new(2201, nameof(LoginSucceeded));
    public static readonly EventId LoginFailed = new(2202, nameof(LoginFailed));
    public static readonly EventId Logout = new(2203, nameof(Logout));
}
