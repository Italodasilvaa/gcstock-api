namespace GCStock.Application.Finance;

public record CapitalContributionDto(Guid Id, DateOnly Date, string Description, string Source, decimal Amount, string CreatedBy);

public record AddCapitalContributionRequest(string Description, string? Source, decimal Amount, DateOnly? Date);

/// <summary>Uma linha do extrato do caixa: Amount é positivo (entrou) ou negativo (saiu).</summary>
/// <param name="Kind">"aporte" | "venda" | "recebimento" | "devolucao_compra" | "compra" | "equipamento" | "despesa" | "devolucao_venda".</param>
public record CashMovementDto(DateOnly Date, string Kind, string Description, decimal Amount);

/// <summary>
/// Saúde financeira do caixa. Entra: aportes, vendas recebidas na hora (dinheiro, Pix, débito) e títulos a receber
/// liquidados (cartão, fiado). Sai: TODA nota de entrada (compra) na data da entrada, paga ou não, mais equipamentos e
/// despesas quando pagos. A folha de pagamento não é lançada como paga, então não sai do caixa.
/// </summary>
public record CashSummaryDto(
    DateOnly From,
    DateOnly To,
    decimal OpeningBalance,
    decimal Contributions,
    decimal SalesReceived,
    decimal ReceivablesReceived,
    decimal TotalIn,
    decimal PurchasesPaid,
    decimal EquipmentPaid,
    decimal ExpensesPaid,
    decimal TotalOut,
    decimal ClosingBalance,
    // Foto de hoje (independe do período escolhido)
    decimal CurrentBalance,
    decimal ToReceive,
    decimal ToPay,
    decimal OverduePayable,
    /// <summary>Parte do "a pagar" que é de compras: já saiu do caixa na entrada, então não deve ser descontada de novo.</summary>
    decimal PurchasesUnpaid,
    decimal StockValue,
    decimal MonthlyPayroll,
    List<CashMovementDto> Movements);

/// <summary>
/// Dinheiro de um mês (regime de caixa), separado pelo destino de cada saída.
/// MoneyIn: aportes, vendas recebidas, títulos recebidos e devoluções de fornecedor.
/// StockOut: compras de mercadoria (viram estoque). InvestmentOut: investimentos na loja (equipamentos, montagem).
/// ExpensesOut: despesas do dia a dia pagas e dinheiro devolvido a clientes. Balance = MoneyIn − saídas.
/// ClosingBalance: saldo do caixa no último dia do mês.
/// </summary>
public record MonthlyCashDto(
    int Month,
    decimal MoneyIn,
    decimal StockOut,
    decimal InvestmentOut,
    decimal ExpensesOut,
    decimal Balance,
    decimal ClosingBalance);

/// <summary>
/// Visão da empresa desde o início (Since = primeiro movimento): um caixa único e, separados, os produtos (giro) e o
/// investimento na loja.
/// </summary>
/// <param name="Cash">Saldo do caixa hoje (único).</param>
/// <param name="ToReceive">Cartão e fiado ainda não recebidos.</param>
/// <param name="ToPay">Despesas e investimentos ainda não pagos (compras a prazo já saíram do caixa na entrada).</param>
/// <param name="Contributions">Soma dos aportes de capital.</param>
/// <param name="ProductPurchases">Tudo o que foi comprado em produtos (com frete).</param>
/// <param name="ProductSales">Vendas já sem descontos e taxas de cartão.</param>
/// <param name="CostOfGoodsSold">Custo dos produtos que foram vendidos.</param>
/// <param name="ProductProfit">Lucro dos produtos: vendas − custo do que foi vendido.</param>
/// <param name="StockValue">Estoque hoje, a preço de custo.</param>
/// <param name="OperatingCosts">Despesas do dia a dia, folha, perdas e taxas de antecipação.</param>
/// <param name="NetProfit">Lucro da loja: lucro dos produtos − OperatingCosts.</param>
/// <param name="Investments">Total investido na loja (montagem, móveis, máquinas), pago ou não.</param>
public record CapitalOverviewDto(
    DateOnly Since,
    decimal Cash,
    decimal ToReceive,
    decimal ToPay,
    decimal Contributions,
    decimal ProductPurchases,
    decimal ProductSales,
    decimal CostOfGoodsSold,
    decimal ProductProfit,
    decimal StockValue,
    decimal OperatingCosts,
    decimal NetProfit,
    decimal Investments,
    /// <summary>Compras a prazo ainda não pagas ao fornecedor: já saíram do caixa na entrada e estão dentro de ToPay.</summary>
    decimal PurchasesUnpaid = 0m);

public interface ICashService
{
    Task<CashSummaryDto> GetAsync(DateOnly from, DateOnly to, CancellationToken ct);
    Task<List<MonthlyCashDto>> GetMonthlyAsync(int year, CancellationToken ct);
    Task<CapitalOverviewDto> GetCapitalOverviewAsync(CancellationToken ct);
    Task<List<CapitalContributionDto>> GetContributionsAsync(CancellationToken ct);
    Task<CapitalContributionDto> AddContributionAsync(AddCapitalContributionRequest request, CancellationToken ct);
    Task<bool> DeleteContributionAsync(Guid id, CancellationToken ct);
    Task<CapitalContributionDto?> UpdateContributionAsync(Guid id, AddCapitalContributionRequest request, CancellationToken ct);
}
