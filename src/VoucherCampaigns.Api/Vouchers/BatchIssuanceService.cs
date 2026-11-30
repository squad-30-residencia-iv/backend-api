using VoucherCampaigns.Application.Vouchers;

namespace VoucherCampaigns.Api.Vouchers;

/// <summary>
/// Emissão periódica do lote na virada da vigência (spec GH-079). Com várias instâncias da API, cada uma procura;
/// a emissão trava a campanha e reconta por CPF, então a repetição não duplica voucher, só trabalho.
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
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var issuer = scope.ServiceProvider.GetRequiredService<IBatchIssuer>();
                    var issued = await issuer.IssueDueAsync(timeProvider.GetUtcNow().UtcDateTime, stoppingToken);

                    if (issued > 0)
                    {
                        logger.LogInformation("Vouchers emitidos em lote: {Issued}.", issued);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "Falha ao emitir os vouchers das campanhas em lote.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Encerramento da aplicação.
        }
    }
}
