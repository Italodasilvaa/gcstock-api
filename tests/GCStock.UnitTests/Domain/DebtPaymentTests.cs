using GCStock.Domain.Services;

namespace GCStock.UnitTests.Domain;

public class DebtPaymentTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    private static List<DebtPayment.OpenTitle> Titles() => [new(A, 100m), new(B, 50m), new(C, 80m)];

    [Fact]
    public void Pagamento_abate_do_titulo_mais_antigo_e_divide_o_ultimo()
    {
        var result = DebtPayment.Allocate(Titles(), 120m);

        Assert.Equal(2, result.Count);
        Assert.Equal(new DebtPayment.Allocation(A, 100m, true), result[0]);
        Assert.Equal(new DebtPayment.Allocation(B, 20m, false), result[1]);
    }

    [Fact]
    public void Pagamento_exato_quita_tudo()
    {
        var result = DebtPayment.Allocate(Titles(), 230m);

        Assert.All(result, a => Assert.True(a.FullySettled));
        Assert.Equal(230m, result.Sum(a => a.Amount));
    }

    [Fact]
    public void Pagamento_menor_que_o_primeiro_titulo_so_abate_parte_dele()
    {
        var result = DebtPayment.Allocate(Titles(), 30.555m);

        var single = Assert.Single(result);
        Assert.Equal(new DebtPayment.Allocation(A, 30.56m, false), single);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(230.01)]
    public void Recusa_valor_zero_negativo_ou_acima_da_divida(decimal amount)
    {
        Assert.Throws<ArgumentException>(() => DebtPayment.Allocate(Titles(), amount));
    }

    [Fact]
    public void Mensagem_de_valor_acima_da_divida_mostra_o_total_em_reais()
    {
        var ex = Assert.Throws<ArgumentException>(() => DebtPayment.Allocate(Titles(), 500m));
        Assert.Contains("R$", ex.Message);
        Assert.Contains("230,00", ex.Message);
    }

    [Fact]
    public void Recusa_cliente_sem_divida()
    {
        Assert.Throws<ArgumentException>(() => DebtPayment.Allocate([], 10m));
    }
}
