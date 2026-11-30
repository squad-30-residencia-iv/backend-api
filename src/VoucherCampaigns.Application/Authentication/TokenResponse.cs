namespace VoucherCampaigns.Application.Authentication;

public record UserProfileResponse(Guid UserId, string Email, string Name, string Role, Guid? NetworkId);

/// <summary>Corpo do login. O JWT vai no cookie, não neste JSON.</summary>
public record SessionResponse(int ExpiresIn, string Message, UserProfileResponse? Profile);

/// <summary>Sessão emitida: o token só é usado para gravar o cookie.</summary>
public record AuthenticatedSession(string Token, SessionResponse Response);

