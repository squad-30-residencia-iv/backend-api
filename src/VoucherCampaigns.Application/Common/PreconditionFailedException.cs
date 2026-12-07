namespace VoucherCampaigns.Application.Common;

/// <summary>Precondição do HTTP que falhou (<c>If-Match</c>); responde 412 com o código (spec GH-097, ARQ-01).</summary>
public class PreconditionFailedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
