using GCStock.Domain.Entities;
using GCStock.Domain.Services;

namespace GCStock.UnitTests.Domain;

public class ProductPricingTests
{
    [Theory]
    [InlineData(45.00, 50, 67.90)]  // 67,50 sobe para 67,90
    [InlineData(40.00, 50, 60.90)]  // conta redonda (60,00) também vai para o ,90
    [InlineData(45.40, 50, 68.90)]  // 68,10 → 68,90
    [InlineData(45.60, 50, 68.90)]  // 68,40 → 68,90
    [InlineData(46.60, 50, 69.90)]  // 69,90 exato fica 69,90
    [InlineData(46.62, 50, 70.90)]  // 69,93 passou do ,90 → próximo real
    [InlineData(10.00, 30, 13.90)]  // kit de churrasco: custo + 30%
    public void Preco_e_custo_mais_margem_arredondado_para_cima_ate_o_90(decimal cost, decimal markup, decimal expected)
    {
        Assert.Equal(expected, ProductPricing.PriceFromMarkup(cost, markup));
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(45, 0)]
    public void Sem_custo_ou_sem_margem_nao_ha_preco_calculado(decimal cost, decimal markup)
    {
        Assert.Equal(0m, ProductPricing.PriceFromMarkup(cost, markup));
    }

    [Fact]
    public void Preco_nunca_fica_abaixo_da_conta_exata()
    {
        for (var cost = 1m; cost < 120m; cost += 0.37m)
        {
            var exact = cost * 1.5m;
            Assert.True(ProductPricing.PriceFromMarkup(cost, 50m) >= Math.Round(exact, 2));
        }
    }

    [Fact]
    public void Produto_com_margem_tem_o_preco_recalculado_pelo_custo_medio()
    {
        var product = new Product { CostPrice = 45m, SellingPrice = 59.90m, MarkupPercent = 50m };

        Assert.True(ProductPricing.ApplyMarkup(product));
        Assert.Equal(67.90m, product.SellingPrice);
        Assert.False(ProductPricing.ApplyMarkup(product)); // de novo: nada muda
    }

    [Fact]
    public void Produto_com_preco_a_mao_nao_e_alterado()
    {
        var product = new Product { CostPrice = 45m, SellingPrice = 59.90m, MarkupPercent = null };

        Assert.False(ProductPricing.ApplyMarkup(product));
        Assert.Equal(59.90m, product.SellingPrice);
    }
}
