using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using VoucherCampaigns.Domain.Common;
using VoucherCampaigns.Domain.Vouchers;

namespace VoucherCampaigns.Application.Vouchers;

/// <summary>
/// Impressão do pedido da concessão e do resgate (spec GH-097, SEC-23): SHA-256 do pedido em forma canônica, já validado.
/// Os itens entram ordenados e com o código em maiúsculas, e a ordem das linhas do carrinho não muda a compra. Os atributos
/// do público ficam fora: a repetição devolve a decisão original mesmo com outros atributos (GH-047).
/// </summary>
public static class PurchaseFingerprint
{
    public static string ForConcession(ParsedPurchase purchase, int? customerPurchaseCount) =>
        Hash(Canonical(purchase).Append("purchases=").Append(customerPurchaseCount?.ToString(CultureInfo.InvariantCulture) ?? "-").Append('\n'));

    public static string ForRedemption(ParsedPurchase purchase, Guid voucherId) =>
        Hash(Canonical(purchase).Append("voucher=").Append(voucherId.ToString("D")).Append('\n'));

    /// <summary>A repetição só vale com o mesmo pedido; gravações antigas, sem impressão, não são comparadas.</summary>
    public static void EnsureSame(string? stored, string current)
    {
        if (stored is not null && !string.Equals(stored, current, StringComparison.Ordinal))
        {
            throw new BusinessRuleException(ConcessionErrors.PayloadMismatchCode, ConcessionErrors.PayloadMismatchMessage);
        }
    }

    private static StringBuilder Canonical(ParsedPurchase purchase)
    {
        var text = new StringBuilder()
            .Append("document=").Append(purchase.Document).Append('\n')
            .Append("establishment=").Append(purchase.EstablishmentId.ToString("D")).Append('\n')
            .Append("channel=").Append(purchase.Channel.ToString()).Append('\n')
            .Append("total=").Append(purchase.TotalAmount.ToString("0.00", CultureInfo.InvariantCulture)).Append('\n');

        var items = purchase.Items
            .Select(item => (Code: item.ProductCode.ToUpperInvariant(), item.Quantity, Price: item.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture)))
            .OrderBy(item => item.Code, StringComparer.Ordinal)
            .ThenBy(item => item.Quantity)
            .ThenBy(item => item.Price, StringComparer.Ordinal);

        foreach (var item in items)
        {
            text.Append("item=").Append(item.Code).Append('|').Append(item.Quantity.ToString(CultureInfo.InvariantCulture))
                .Append('|').Append(item.Price).Append('\n');
        }

        return text;
    }

    private static string Hash(StringBuilder text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
}
