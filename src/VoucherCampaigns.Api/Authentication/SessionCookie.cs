using Microsoft.AspNetCore.Hosting;

namespace VoucherCampaigns.Api.Authentication;

public static class SessionCookie
{
    public const string Name = "vc_session";
    public const string CsrfHeader = "X-Requested-With";
    public const string CsrfValue = "XMLHttpRequest";
    public const string FromCookieItem = "vc-session-from-cookie";

    public static void Append(HttpResponse response, IWebHostEnvironment environment, string token, TimeSpan lifetime)
    {
        response.Cookies.Append(Name, token, Options(environment, lifetime));
    }

    public static void Clear(HttpResponse response, IWebHostEnvironment environment)
    {
        response.Cookies.Delete(Name, Options(environment, TimeSpan.Zero));
    }

    private static CookieOptions Options(IWebHostEnvironment environment, TimeSpan lifetime)
    {
        var development = environment.IsDevelopment();
        return new CookieOptions
        {
            HttpOnly = true,
            Secure = !development,
            SameSite = development ? SameSiteMode.Lax : SameSiteMode.None,
            Path = "/",
            MaxAge = lifetime
        };
    }
}
