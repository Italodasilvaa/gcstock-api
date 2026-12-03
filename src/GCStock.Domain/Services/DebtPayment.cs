namespace GCStock.Domain.Services;

/// <summary>
/// Regra do pagamento avulso do cliente: o valor pago abate a dívida a partir do título que vence primeiro.
/// Um título coberto por inteiro é baixado; o último, coberto só em parte, é dividido (a parte paga vira recebida).
/// </summary>
public static class DebtPayment
{
    private static readonly System.Globalization.CultureInfo PtBr = new("pt-BR");

    /// <summary>Título em aberto, já na ordem de abatimento (vencimento mais antigo primeiro).</summary>
    public sealed record OpenTitle(Guid Id, decimal OpenAmount);

    /// <summary>Quanto do pagamento vai para cada título. <c>FullySettled</c> = o título inteiro foi pago.</summary>
    public sealed record Allocation(Guid Id, decimal Amount, bool FullySettled);

    /// <summary>
    /// Distribui <paramref name="amount"/> pelos títulos na ordem recebida. Lança ArgumentException quando o valor é zero/negativo
    /// ou passa da dívida total (não existe crédito a favor do cliente).
    /// </summary>
    public static List<Allocation> Allocate(IReadOnlyList<OpenTitle> titles, decimal amount)
    {
        var value = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (value <= 0) throw new ArgumentException("Informe um valor maior que zero.");

        var debt = titles.Sum(t => t.OpenAmount);
        if (debt <= 0) throw new ArgumentException("Este cliente não tem dívida em aberto.");
        if (value > debt) throw new ArgumentException($"O valor passa da dívida do cliente ({debt.ToString("C", PtBr)}).");

        var result = new List<Allocation>();
        var remaining = value;
        foreach (var title in titles)
        {
            if (remaining <= 0) break;
            if (title.OpenAmount <= 0) continue;

            var take = Math.Min(remaining, title.OpenAmount);
            result.Add(new Allocation(title.Id, take, take == title.OpenAmount));
            remaining -= take;
        }
        return result;
    }
}
