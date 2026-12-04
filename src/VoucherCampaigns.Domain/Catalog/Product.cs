namespace VoucherCampaigns.Domain.Catalog;

public class Product
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid CategoryId { get; set; }

    public Category? Category { get; set; }

    private string _code = string.Empty;

    /// <summary>Código como foi informado; a unicidade é por igualdade exata (spec GH-066, D-3).</summary>
    public string Code
    {
        get => _code;
        set
        {
            _code = value;
            NormalizedCode = Normalize(value);
        }
    }

    /// <summary>
    /// Código em maiúsculas, indexado, para a busca sem diferenciar maiúsculas (spec GH-071, PERF-04). Acompanha
    /// <see cref="Code"/> sozinho: quem cria ou edita o produto não precisa preenchê-lo.
    /// </summary>
    public string NormalizedCode { get; private set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public static string Normalize(string code) => code.ToUpperInvariant();
}
