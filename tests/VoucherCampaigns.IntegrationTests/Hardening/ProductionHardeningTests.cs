using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using VoucherCampaigns.Api.Security;

namespace VoucherCampaigns.IntegrationTests.Hardening;

/// <summary>
/// Spec GH-081, fatia 1 (SEC-12, SEC-13, F-05, SEC-07). Sobe um host mínimo com o TestServer: não depende
/// do <c>ApiFactory</c> nem do banco, então roda igual em SQLite e PostgreSQL.
/// </summary>
public class ProductionHardeningTests
{
    private const string ApiHost = "api.example.com";

    private static WebApplication Build(string environment, IDictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddProductionHardening();

        return builder.Build();
    }

    private static async Task<WebApplication> StartAsync(string environment, IDictionary<string, string?> settings)
    {
        var app = Build(environment, settings);
        app.UseProductionHardening();
        app.MapGet("/api/ping", (HttpContext context) =>
        {
            context.Response.Headers["X-Seen-Ip"] = context.Connection.RemoteIpAddress?.ToString();
            context.Response.Headers["X-Seen-Scheme"] = context.Request.Scheme;
            return Results.Ok();
        });
        await app.StartAsync();

        return app;
    }

    private static async Task<HttpContext> SendAsync(
        WebApplication app,
        string path = "/api/ping",
        string remoteIp = "198.51.100.9",
        string scheme = "http",
        IDictionary<string, string>? headers = null)
    {
        return await app.GetTestServer().SendAsync(context =>
        {
            context.Request.Method = "GET";
            context.Request.Path = path;
            context.Request.Scheme = scheme;
            context.Request.Host = new HostString(ApiHost);
            context.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp);

            foreach (var header in headers ?? new Dictionary<string, string>())
            {
                context.Request.Headers[header.Key] = header.Value;
            }
        });
    }

    private static Dictionary<string, string?> ProductionSettings(params (string Key, string Value)[] extra)
    {
        var settings = new Dictionary<string, string?> { ["AllowedHosts"] = ApiHost };

        foreach (var (key, value) in extra)
        {
            settings[key] = value;
        }

        return settings;
    }

    [Fact]
    public async Task ForwardedFor_FromKnownProxy_IsUsedAsClientIp()
    {
        await using var app = await StartAsync("Production", ProductionSettings(
            ("Hosting:ForwardedHeaders:KnownProxies:0", "10.0.0.5")));

        var context = await SendAsync(app, remoteIp: "10.0.0.5", headers: new Dictionary<string, string>
        {
            ["X-Forwarded-For"] = "203.0.113.7",
            ["X-Forwarded-Proto"] = "https"
        });

        Assert.Equal("203.0.113.7", context.Response.Headers["X-Seen-Ip"].ToString());
        Assert.Equal("https", context.Response.Headers["X-Seen-Scheme"].ToString());
    }

    [Fact]
    public async Task ForwardedFor_FromKnownNetwork_IsUsedAsClientIp()
    {
        await using var app = await StartAsync("Production", ProductionSettings(
            ("Hosting:ForwardedHeaders:KnownNetworks:0", "10.0.0.0/8")));

        var context = await SendAsync(app, remoteIp: "10.20.30.40", headers: new Dictionary<string, string>
        {
            ["X-Forwarded-For"] = "203.0.113.8"
        });

        Assert.Equal("203.0.113.8", context.Response.Headers["X-Seen-Ip"].ToString());
    }

    [Fact]
    public async Task ForwardedFor_FromUnknownSource_IsIgnored()
    {
        await using var app = await StartAsync("Production", ProductionSettings(
            ("Hosting:ForwardedHeaders:KnownProxies:0", "10.0.0.5")));

        var context = await SendAsync(app, remoteIp: "198.51.100.9", headers: new Dictionary<string, string>
        {
            ["X-Forwarded-For"] = "203.0.113.7"
        });

        Assert.Equal("198.51.100.9", context.Response.Headers["X-Seen-Ip"].ToString());
    }

    [Fact]
    public async Task ForwardedFor_WithoutConfiguredProxy_IsIgnored()
    {
        await using var app = await StartAsync("Production", ProductionSettings());

        var context = await SendAsync(app, remoteIp: "127.0.0.1", headers: new Dictionary<string, string>
        {
            ["X-Forwarded-For"] = "203.0.113.7"
        });

        Assert.Equal("127.0.0.1", context.Response.Headers["X-Seen-Ip"].ToString());
    }

    [Theory]
    [InlineData("/api/ping")]
    [InlineData("/api/rota-que-nao-existe")]
    public async Task Production_AddsSecurityHeaders_OnSuccessAndErrors(string path)
    {
        await using var app = await StartAsync("Production", ProductionSettings());

        var headers = (await SendAsync(app, path: path)).Response.Headers;

        Assert.Equal("nosniff", headers["X-Content-Type-Options"].ToString());
        Assert.Equal("DENY", headers["X-Frame-Options"].ToString());
        Assert.Equal("no-referrer", headers["Referrer-Policy"].ToString());
        Assert.Equal("default-src 'none'; frame-ancestors 'none'", headers["Content-Security-Policy"].ToString());
        Assert.Equal("no-store", headers["Cache-Control"].ToString());
    }

    [Fact]
    public async Task Development_KeepsHeaders_ButSkipsContentSecurityPolicy()
    {
        await using var app = await StartAsync("Development", new Dictionary<string, string?>());

        var headers = (await SendAsync(app)).Response.Headers;

        Assert.Equal("nosniff", headers["X-Content-Type-Options"].ToString());
        Assert.False(headers.ContainsKey("Content-Security-Policy"));
    }

    [Fact]
    public async Task Production_SendsHsts_OnlyOverHttps()
    {
        await using var app = await StartAsync("Production", ProductionSettings());

        var https = await SendAsync(app, scheme: "https");
        var http = await SendAsync(app, scheme: "http");

        Assert.Contains("max-age=15552000", https.Response.Headers["Strict-Transport-Security"].ToString());
        Assert.False(http.Response.Headers.ContainsKey("Strict-Transport-Security"));
    }

    [Fact]
    public async Task Disabled_SecurityHeaders_AreNotAdded()
    {
        await using var app = await StartAsync("Production", ProductionSettings(
            ("Hosting:SecurityHeaders:Enabled", "false")));

        var headers = (await SendAsync(app)).Response.Headers;

        Assert.False(headers.ContainsKey("X-Content-Type-Options"));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("")]
    [InlineData("api.example.com;*")]
    public async Task Production_RefusesWildcardOrEmptyAllowedHosts(string allowedHosts)
    {
        await using var app = Build("Production", new Dictionary<string, string?> { ["AllowedHosts"] = allowedHosts });

        var error = Assert.Throws<InvalidOperationException>(() => app.UseProductionHardening());

        Assert.StartsWith("Configuração inválida", error.Message);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public async Task RelaxedEnvironments_AcceptWildcardAllowedHosts(string environment)
    {
        await using var app = Build(environment, new Dictionary<string, string?> { ["AllowedHosts"] = "*" });

        Assert.Null(Record.Exception(() => app.UseProductionHardening()));
    }

    [Fact]
    public async Task Production_AcceptsExplicitAllowedHosts()
    {
        await using var app = Build("Production", ProductionSettings());

        Assert.Null(Record.Exception(() => app.UseProductionHardening()));
    }

    [Theory]
    [InlineData("Hosting:ForwardedHeaders:KnownProxies:0", "nao-e-ip")]
    [InlineData("Hosting:ForwardedHeaders:KnownNetworks:0", "10.0.0.0/99")]
    [InlineData("Hosting:ForwardedHeaders:ForwardLimit", "0")]
    [InlineData("Hosting:SecurityHeaders:HstsMaxAgeDays", "0")]
    [InlineData("Hosting:SecurityHeaders:HstsMaxAgeDays", "9999")]
    public async Task InvalidSettings_StopStartup(string key, string value)
    {
        await using var app = Build("Production", ProductionSettings((key, value)));

        var error = Assert.Throws<InvalidOperationException>(() => app.UseProductionHardening());

        Assert.StartsWith("Configuração inválida", error.Message);
    }

    [Fact]
    public async Task Production_RefusesDevelopmentSecretInAuthSection()
    {
        await using var app = Build("Production", ProductionSettings(
            ("Auth:Satellite:Apps:0:ClientSecret", "segredo-local-do-pdv-demo-nao-usar-em-producao")));

        var error = Assert.Throws<InvalidOperationException>(() => app.UseProductionHardening());

        Assert.Contains("Auth:Satellite:Apps:0:ClientSecret", error.Message);
    }

    [Fact]
    public async Task Development_AcceptsDevelopmentSecretInAuthSection()
    {
        await using var app = Build("Development", new Dictionary<string, string?>
        {
            ["Auth:Satellite:Apps:0:ClientSecret"] = "segredo-local-do-pdv-demo-nao-usar-em-producao"
        });

        Assert.Null(Record.Exception(() => app.UseProductionHardening()));
    }
}
