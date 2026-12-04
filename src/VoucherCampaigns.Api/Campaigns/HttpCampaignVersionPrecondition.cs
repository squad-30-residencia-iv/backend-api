using System.Globalization;
using VoucherCampaigns.Application.Campaigns;
using VoucherCampaigns.Application.Common;

namespace VoucherCampaigns.Api.Campaigns;

/// <summary>
/// Lê o <c>If-Match</c> da requisição atual (spec GH-097, ARQ-01). Aceita <c>"3"</c>, <c>3</c> e <c>W/"3"</c>; o <c>*</c> e a
/// ausência do cabeçalho não conferem nada. Qualquer outra coisa é 400 no campo <c>If-Match</c>.
/// </summary>
public class HttpCampaignVersionPrecondition(IHttpContextAccessor httpContextAccessor) : ICampaignVersionPrecondition
{
    public const string HeaderName = "If-Match";

    public const string InvalidMessage = "Informe no If-Match a versão da campanha, como devolvida no ETag (ex.: \"3\").";

    public int? ExpectedVersion
    {
        get
        {
            var values = httpContextAccessor.HttpContext?.Request.Headers.IfMatch ?? default;

            if (values.Count == 0)
            {
                return null;
            }

            var raw = string.Join(',', values.Select(value => value ?? string.Empty)).Trim();

            if (raw == "*")
            {
                return null;
            }

            return Parse(raw) ?? throw new RequestValidationException(HeaderName, InvalidMessage);
        }
    }

    public static string ETagOf(int version) => $"\"{version.ToString(CultureInfo.InvariantCulture)}\"";

    private static int? Parse(string raw)
    {
        var value = raw.StartsWith("W/", StringComparison.Ordinal) ? raw[2..] : raw;

        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            value = value[1..^1];
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var version) && version > 0 ? version : null;
    }
}
