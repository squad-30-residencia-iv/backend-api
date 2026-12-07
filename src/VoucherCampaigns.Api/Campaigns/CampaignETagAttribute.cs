using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using VoucherCampaigns.Application.Campaigns;

namespace VoucherCampaigns.Api.Campaigns;

/// <summary>
/// Põe o <c>ETag</c> com a versão em toda resposta que traz uma campanha (spec GH-097, ARQ-01): a leitura e cada escrita
/// devolvem a versão que o portal manda no <c>If-Match</c> da próxima edição.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class CampaignETagAttribute : ResultFilterAttribute
{
    public override void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is ObjectResult { Value: CampaignResponse campaign })
        {
            context.HttpContext.Response.Headers.ETag = HttpCampaignVersionPrecondition.ETagOf(campaign.Version);
        }
    }
}
