using Microsoft.EntityFrameworkCore;
using VoucherCampaigns.Application.Common;

namespace VoucherCampaigns.Infrastructure.Persistence.Repositories;

/// <summary>
/// Página opcional das listagens no banco (spec GH-097, PERF-03). A consulta chega já ordenada, com o id no desempate (D-5):
/// sem isso, duas páginas podem repetir ou pular uma linha. Sem página, carrega tudo e o total é o tamanho da lista.
/// </summary>
internal static class QueryPaging
{
    public static async Task<PagedResult<T>> ToPagedAsync<T>(
        this IQueryable<T> ordered, PageRequest? paging, CancellationToken cancellationToken)
    {
        if (paging is not { } page)
        {
            var all = await ordered.ToListAsync(cancellationToken);
            return new PagedResult<T>(all, all.Count);
        }

        var total = await ordered.CountAsync(cancellationToken);
        var items = await ordered.Skip(page.Skip).Take(page.Take).ToListAsync(cancellationToken);

        return new PagedResult<T>(items, total);
    }
}
