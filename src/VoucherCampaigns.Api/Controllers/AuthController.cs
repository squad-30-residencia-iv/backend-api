using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.JsonWebTokens;
using VoucherCampaigns.Api.Authentication;
using VoucherCampaigns.Api.Errors;
using VoucherCampaigns.Application.Authentication;
using VoucherCampaigns.Infrastructure.Authentication;

namespace VoucherCampaigns.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController(
    IAuthService authService,
    ITokenRevocation revocation,
    IWebHostEnvironment environment,
    ILogger<AuthController> logger) : ControllerBase
{
    /// <summary>Valida e-mail e senha contra a tabela users e grava a sessão no cookie.</summary>
    [AllowAnonymous]
    [EnableRateLimiting(LoginRateLimitOptions.PolicyName)]
    [HttpPost("login")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<SessionResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var session = await authService.AuthenticateAsync(request, cancellationToken);

        if (session is null)
        {
            return ApiProblems.Result(
                HttpContext, StatusCodes.Status401Unauthorized, ErrorCodes.InvalidCredentials, ApiProblems.InvalidCredentialsDetail);
        }

        SessionCookie.Append(Response, environment, session.Token, TimeSpan.FromSeconds(session.Response.ExpiresIn));
        return Ok(session.Response);
    }

    /// <summary>Revoga o JWT atual e apaga o cookie da sessão.</summary>
    [Authorize]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var jti = User.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
        if (!string.IsNullOrEmpty(jti))
        {
            await revocation.RevokeAsync(jti, ReadExpiry(), cancellationToken);
        }

        SessionCookie.Clear(Response, environment);
        logger.LogInformation(AuthLogEvents.Logout, "Logout {UserId}", User.FindFirst(AuthClaimTypes.UserId)?.Value);
        return NoContent();
    }

    private DateTime ReadExpiry()
    {
        var exp = User.FindFirst(JwtRegisteredClaimNames.Exp)?.Value;
        return long.TryParse(exp, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unix)
            ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
            : DateTime.UtcNow.AddHours(2);
    }
}
