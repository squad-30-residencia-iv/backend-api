using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using VoucherCampaigns.Application.Common;

namespace VoucherCampaigns.Api.Controllers;

/// <summary>Cabeçalhos da paginação opcional das listagens (spec GH-071, D-5; spec GH-097, PERF-03).</summary>
public static class PagingHeaders
{
    /// <summary>Total de itens da consulta filtrada inteira, com ou sem página.</summary>
    public const string TotalCount = "X-Total-Count";

    /// <summary>O corpo continua uma lista; o total vai no <see cref="TotalCount"/>.</summary>
    public static OkObjectResult OkPage<T>(this ControllerBase controller, PagedResult<T> result)
    {
        controller.Response.Headers[TotalCount] = result.Total.ToString(CultureInfo.InvariantCulture);

        return controller.Ok(result.Items);
    }
}
