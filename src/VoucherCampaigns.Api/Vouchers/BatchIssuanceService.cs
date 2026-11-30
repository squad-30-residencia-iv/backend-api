using VoucherCampaigns.Application.Vouchers;

namespace VoucherCampaigns.Api.Vouchers;

/// <summary>
/// Emissão periódica dos lotes cuja vigência já começou (spec GH-079). Com várias instâncias, cada uma varre;
/// a trava da campanha e a recontagem por CPF impedem voucher duplicado.
/// </summary>
public class BatchIssuanceService(
    IServiceScopeFactory scopeFactory,
    VoucherOptions options,
    TimeProvider timeProvider,
    ILogger<BatchIssuanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.BatchIssuanceSeconds == 0)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.BatchIssuanceSeconds), timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    var issued = await IssueDueAsync(stoppingToken);

                    if (issued > 0)
                    {
                        logger.LogInformation("Vouchers de lote emitidos: {Issued}.", issued);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "Falha ao emitir os vouchers de lote.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Encerramento da aplicação.
        }
    }

    private async Task<int> IssueDueAsync(CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        await using var scope = scopeFactory.CreateAsyncScope();
        var issuer = scope.ServiceProvider.GetRequiredService<IBatchIssuer>();
        var due = await issuer.DueCampaignIdsAsync(utcNow, cancellationToken);
        var issued = 0;

        foreach (var campaignId in due)
        {
            try
            {
                await using var campaignScope = scopeFactory.CreateAsyncScope();
                var campaignIssuer = campaignScope.ServiceProvider.GetRequiredService<IBatchIssuer>();
                issued += await campaignIssuer.IssueCampaignAsync(campaignId, utcNow, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Falha ao emitir o lote da campanha {CampaignId}.", campaignId);
            }
        }

        return issued;
    }
}
