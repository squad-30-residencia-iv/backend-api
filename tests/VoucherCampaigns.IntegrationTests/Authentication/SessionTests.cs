using System.Net;
using System.Net.Http.Json;
using VoucherCampaigns.Api.Authentication;
using VoucherCampaigns.Application.Authentication;

namespace VoucherCampaigns.IntegrationTests.Authentication;

public class SessionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Login_SetsHttpOnlyCookie_AndOmitsTheTokenFromJson()
    {
        var response = await factory.CreateClient()
            .PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(TestAuth.AnalistaEmail, TestAuth.Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("\"token\"", raw, StringComparison.OrdinalIgnoreCase);

        var cookie = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("vc_session=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Logout_RevokesTheBearer_AndTheNextCallIsUnauthorized()
    {
        var client = factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, TestAuth.AnalistaEmail);
        client.WithBearer(token);

        var logout = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var again = await client.GetAsync("/test/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
    }

    [Fact]
    public async Task Cookie_WithoutCsrfHeader_IsRejected_AndWithTheHeader_IsAccepted()
    {
        var token = await TestAuth.LoginAsync(factory.CreateClient(), TestAuth.GestorEmail);

        using var denied = new HttpRequestMessage(HttpMethod.Get, "/test/auth/me");
        denied.Headers.Add("Cookie", $"{SessionCookie.Name}={token}");
        var withoutHeader = await factory.CreateClient().SendAsync(denied);
        Assert.Equal(HttpStatusCode.Unauthorized, withoutHeader.StatusCode);

        using var allowed = new HttpRequestMessage(HttpMethod.Get, "/test/auth/me");
        allowed.Headers.Add("Cookie", $"{SessionCookie.Name}={token}");
        allowed.Headers.Add(SessionCookie.CsrfHeader, SessionCookie.CsrfValue);
        var withHeader = await factory.CreateClient().SendAsync(allowed);
        Assert.Equal(HttpStatusCode.OK, withHeader.StatusCode);
    }

    [Fact]
    public async Task UserToken_DoesNotAuthenticateSatellite_AndSatelliteToken_DoesNotAuthenticateUser()
    {
        var user = await TestAuth.LoginAsync(factory.CreateClient(), TestAuth.AnalistaEmail);
        var satellite = TestAuth.CreateSatelliteToken(factory);

        var userOnSatellite = await factory.CreateClient().WithBearer(user).PostAsync("/test/satellite/issue", null);
        Assert.Equal(HttpStatusCode.Unauthorized, userOnSatellite.StatusCode);

        var satelliteOnUser = await factory.CreateClient().WithBearer(satellite).GetAsync("/test/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, satelliteOnUser.StatusCode);
    }
}
