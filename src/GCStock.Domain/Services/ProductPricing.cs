using GCStock.Domain.Entities;

namespace GCStock.Domain.Services;

/// <summary>
/// Preço de venda pela margem sobre o custo (markup): preço = custo médio × (1 + margem%), arredondado PARA CIMA até o
/// próximo ",90" (preço de vitrine de açougue, sem nunca perder margem). Ex.: custo R$ 45,00 + 50% = R$ 67,50 → R$ 67,90.
/// </summary>
public static class ProductPricing
{
    /// <summary>Preço calculado. Sem custo ou sem margem, devolve 0 (não há o que calcular).</summary>
    public static decimal PriceFromMarkup(decimal cost, decimal markupPercent)
    {
        if (cost <= 0 || markupPercent <= 0) return 0m;

        // Arredonda ao centavo antes, para 67,9000001 não virar 68,90.
        var exact = Math.Round(cost * (1m + markupPercent / 100m), 2, MidpointRounding.AwayFromZero);
        var price = Math.Floor(exact) + 0.90m;
        return price < exact ? price + 1m : price;
    }

    /// <summary>
    /// Produto com margem cadastrada: recalcula o preço de venda a partir do custo médio atual. Sem margem (preço
    /// definido à mão) ou sem custo, não mexe. Devolve true se o preço mudou.
    /// </summary>
    public static bool ApplyMarkup(Product product)
    {
        if (product.MarkupPercent is not > 0 || product.CostPrice <= 0) return false;

        var price = PriceFromMarkup(product.CostPrice, product.MarkupPercent.Value);
        if (price == product.SellingPrice) return false;

        product.SellingPrice = price;
        return true;
    }
}
