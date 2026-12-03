using GCStock.Domain.Services;
using Xunit;

namespace GCStock.UnitTests.Domain;

public class CashDrawerTests
{
    [Fact]
    public void Expected_soma_entradas_e_tira_saidas()
    {
        // troco 100 + vendas 250,50 + fiado 40 + reforço 50 − sangria 200 − devolução 10,25
        var expected = CashDrawer.Expected(100m, 250.50m, 40m, 50m, 200m, 10.25m);
        Assert.Equal(230.25m, expected);
    }

    [Fact]
    public void Expected_sem_movimento_e_o_troco_inicial()
    {
        Assert.Equal(80m, CashDrawer.Expected(80m, 0m, 0m, 0m, 0m, 0m));
    }

    [Theory]
    [InlineData("sangria", 50, 100)]
    [InlineData("sangria", 100, 100)]
    [InlineData("reforco", 500, 0)]
    public void ValidateMovement_aceita_movimentos_validos(string kind, decimal amount, decimal expectedNow)
    {
        CashDrawer.ValidateMovement(kind, amount, expectedNow);
    }

    [Fact]
    public void ValidateMovement_recusa_sangria_maior_que_a_gaveta()
    {
        var ex = Assert.Throws<ArgumentException>(() => CashDrawer.ValidateMovement("sangria", 150m, 100m));
        Assert.Contains("passa do dinheiro", ex.Message);
    }

    [Theory]
    [InlineData("sangria", 0)]
    [InlineData("reforco", -5)]
    public void ValidateMovement_recusa_valor_zero_ou_negativo(string kind, decimal amount)
    {
        Assert.Throws<ArgumentException>(() => CashDrawer.ValidateMovement(kind, amount, 1000m));
    }

    [Fact]
    public void ValidateMovement_recusa_tipo_desconhecido()
    {
        Assert.Throws<ArgumentException>(() => CashDrawer.ValidateMovement("saque", 10m, 1000m));
    }

    [Theory]
    [InlineData("Dinheiro", true)]
    [InlineData("  dinheiro ", true)]
    [InlineData("Em espécie", true)]
    [InlineData("especie", true)]
    [InlineData("Pix", false)]
    [InlineData("Cartão de débito", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsCash_reconhece_dinheiro(string? method, bool expected)
    {
        Assert.Equal(expected, CashDrawer.IsCash(method));
    }
}
