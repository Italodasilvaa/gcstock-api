namespace GCStock.Domain.Services;

/// <summary>Regras do caixa do dia (gaveta do balcão).</summary>
public static class CashDrawer
{
    public static readonly string[] MovementKinds = ["sangria", "reforco"];

    /// <summary>
    /// Dinheiro que deveria estar na gaveta: troco inicial + vendas em dinheiro + fiado recebido em dinheiro + reforços
    /// − sangrias − dinheiro devolvido a clientes.
    /// </summary>
    public static decimal Expected(
        decimal openingAmount, decimal cashSales, decimal clientCashPayments, decimal reinforcements, decimal withdrawals, decimal cashRefunds) =>
        Round(openingAmount + cashSales + clientCashPayments + reinforcements - withdrawals - cashRefunds);

    /// <summary>Valida um movimento manual. Sangria não pode tirar mais do que há na gaveta.</summary>
    public static void ValidateMovement(string kind, decimal amount, decimal expectedNow)
    {
        if (!MovementKinds.Contains(kind)) throw new ArgumentException("Tipo de movimento inválido: use sangria ou reforço.");
        if (amount <= 0) throw new ArgumentException("O valor deve ser maior que zero.");
        if (kind == "sangria" && amount > expectedNow + 0.005m)
            throw new ArgumentException(
                $"A sangria passa do dinheiro que deveria estar na gaveta ({expectedNow.ToString("C", new System.Globalization.CultureInfo("pt-BR"))}).");
    }

    /// <summary>Forma de pagamento informada como texto livre ("Dinheiro", "em espécie"...) é dinheiro na gaveta?</summary>
    public static bool IsCash(string? method)
    {
        if (string.IsNullOrWhiteSpace(method)) return false;
        var name = method.Trim().ToLowerInvariant();
        return name.Contains("dinheiro") || name.Contains("especie") || name.Contains("espécie");
    }

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
