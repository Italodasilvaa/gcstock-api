using GCStock.Application.Abstractions;
using GCStock.Application.Finance;
using GCStock.Application.Inventory;
using GCStock.Infra.Database;
using Microsoft.EntityFrameworkCore;

namespace GCStock.Infra.Services;

public class FinancialSummaryService(GCStockDbContext db, ICurrentUserContext currentUser) : IFinancialSummaryService
{
    // Horário de Brasília (UTC-3, sem horário de verão): o dia da venda é o dia local, não o do servidor (UTC).
    private static readonly TimeSpan BrazilOffset = TimeSpan.FromHours(-3);

    public async Task<List<MonthlyBalanceDto>> GetMonthlyAsync(int year, CancellationToken ct)
    {
        var months = new List<MonthlyBalanceDto>();
        for (var month = 1; month <= 12; month++)
        {
            var first = new DateOnly(year, month, 1);
            var s = await GetAsync(first, first.AddMonths(1).AddDays(-1), ct);
            months.Add(new MonthlyBalanceDto(
                month, s.SalesCount, s.NetRevenue, s.CostOfGoodsSold, s.GrossProfit, s.OperatingExpenses,
                s.Payroll, s.Losses, s.NetResult, s.PurchasesTotal, s.CapitalExpenses, s.FinancialExpenses));
        }
        return months;
    }

    public async Task<List<LotProfitDto>> GetLotProfitsAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from) (from, to) = (to, from);
        var companyId = currentUser.CompanyId;
        var fromUtc = DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue) - BrazilOffset, DateTimeKind.Utc);
        var toUtc = DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue) - BrazilOffset, DateTimeKind.Utc);

        var lots = await db.StockBatches.Where(b => b.CompanyId == companyId).ToListAsync(ct);
        var lotsById = lots.ToDictionary(l => l.Id);

        var sales = await db.SaleRecords
            .Include(s => s.Items).ThenInclude(i => i.Lots)
            .Where(s => s.CompanyId == companyId && s.Status != "cancelada" && s.Timestamp >= fromUtc && s.Timestamp < toUtc)
            .ToListAsync(ct);

        // Receita e quantidade vendida por lote. A receita é a líquida da venda (já sem desconto e taxa), repartida
        // pelos itens e depois pelos lotes de onde cada item saiu. Kit entra pelos lotes dos componentes.
        var soldQty = new Dictionary<Guid, decimal>();
        var revenue = new Dictionary<Guid, decimal>();
        var estimatedCost = new Dictionary<Guid, decimal>();
        void Add(Dictionary<Guid, decimal> target, Dictionary<Guid, decimal> values, decimal sign)
        {
            foreach (var (lotId, value) in values) target[lotId] = target.GetValueOrDefault(lotId) + sign * value;
        }
        foreach (var sale in sales)
        {
            var itemRevenue = ProfitShares.NetRevenueByItem(sale);
            foreach (var item in sale.Items.Where(i => i.Qty > 0 && i.Lots.Count > 0))
            {
                foreach (var consumed in item.Lots)
                {
                    soldQty[consumed.StockBatchId] = soldQty.GetValueOrDefault(consumed.StockBatchId) + consumed.Qty;
                }
                Add(revenue, ProfitShares.ByLot(item, itemRevenue[item.Id], lotsById), 1);
                Add(estimatedCost, ProfitShares.ByLot(item, item.TotalCost, lotsById), 1);
            }
        }

        // Devoluções do período saem do lote de onde o item tinha saído, na proporção devolvida.
        foreach (var line in await ProfitShares.ReturnedLinesAsync(db, companyId, from, to, ct))
        {
            if (line.Item.Qty <= 0 || line.Item.Lots.Count == 0) continue;
            var fraction = Math.Min(1m, line.Qty / line.Item.Qty);
            foreach (var consumed in line.Item.Lots)
            {
                soldQty[consumed.StockBatchId] = soldQty.GetValueOrDefault(consumed.StockBatchId) - consumed.Qty * fraction;
            }
            Add(revenue, ProfitShares.ByLot(line.Item, line.NetRevenue, lotsById), -1);
            Add(estimatedCost, ProfitShares.ByLot(line.Item, line.Cost, lotsById), -1);
        }

        var lossLots = await db.StockLossLots
            .Where(l => l.StockLoss!.CompanyId == companyId && l.StockLoss.Status == "ativa" && l.StockLoss.Date >= from && l.StockLoss.Date <= to)
            .Select(l => new { l.StockBatchId, l.Qty, l.StockLoss!.UnitCost })
            .ToListAsync(ct);
        var lostQty = lossLots.GroupBy(l => l.StockBatchId).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
        var lostCost = lossLots.GroupBy(l => l.StockBatchId).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty * x.UnitCost));

        var result = new List<LotProfitDto>();
        foreach (var lot in lots)
        {
            // Devolução em parte reparte a quantidade pelos lotes em frações: arredonda ao grama como o resto do estoque.
            var sold = Math.Round(soldQty.GetValueOrDefault(lot.Id), 3, MidpointRounding.AwayFromZero);
            var lost = lostQty.GetValueOrDefault(lot.Id);
            if (sold == 0 && lost == 0 && lot.AvailableKg <= 0) continue;

            var rev = Math.Round(revenue.GetValueOrDefault(lot.Id), 2, MidpointRounding.AwayFromZero);
            // Custo do lote (o que foi pago); lote antigo sem custo registrado usa o custo guardado nas vendas.
            var cost = Math.Round(lot.UnitCost > 0 ? sold * lot.UnitCost : estimatedCost.GetValueOrDefault(lot.Id), 2, MidpointRounding.AwayFromZero);
            var lossCost = Math.Round(lostCost.GetValueOrDefault(lot.Id), 2, MidpointRounding.AwayFromZero);
            var profit = rev - cost - lossCost;
            result.Add(new LotProfitDto(
                lot.Id, lot.LotNumber, lot.ProductId, lot.ProductName, lot.Supplier, lot.Unit, lot.EntryDate, lot.ExpiryDate,
                lot.UnitCost, lot.AvailableKg + sold + lost, sold, lost, lot.AvailableKg,
                rev, cost, lossCost, profit,
                rev > 0 ? Math.Round(profit / rev * 100, 1) : 0,
                Math.Round(lot.AvailableKg * lot.UnitCost, 2, MidpointRounding.AwayFromZero)));
        }

        return result.OrderByDescending(l => l.EntryDate).ThenBy(l => l.ProductName).ToList();
    }

    public async Task<FinancialSummaryDto> GetAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from) (from, to) = (to, from);

        var companyId = currentUser.CompanyId;
        var fromUtc = DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue) - BrazilOffset, DateTimeKind.Utc);
        var toUtc = DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue) - BrazilOffset, DateTimeKind.Utc);

        // ---------- Vendas (canceladas não contam)
        var sales = await db.SaleRecords
            .Include(s => s.Items)
            .Where(s => s.CompanyId == companyId && s.Timestamp >= fromUtc && s.Timestamp < toUtc)
            .ToListAsync(ct);
        var completed = sales.Where(s => s.Status != "cancelada").ToList();

        // Devoluções do período (pela data da devolução) saem da receita e do custo das mercadorias vendidas. O que foi
        // devolvido sem condição de revenda não volta ao estoque: o custo dele aparece na linha de perdas, não aqui.
        var returns = await db.SaleReturns
            .Where(r => r.CompanyId == companyId && r.Date >= from && r.Date <= to)
            .ToListAsync(ct);
        var returnedLines = await ProfitShares.ReturnedLinesAsync(db, companyId, from, to, ct);

        var grossRevenue = completed.Sum(s => s.Total) - returns.Sum(r => r.RefundAmount);
        var fees = completed.Sum(s => s.FeeAmount);
        var discounts = completed.Sum(s => s.DiscountAmount);
        var netRevenue = completed.Sum(s => s.NetAmount) - returns.Sum(r => r.NetRevenueReturned);
        var costOfGoodsSold = completed.Sum(s => s.Items.Sum(i => i.TotalCost)) - returns.Sum(r => r.CostReturned);
        var grossProfit = netRevenue - costOfGoodsSold;

        // ---------- Entradas (compras)
        var purchases = await db.PurchaseEntries
            .Where(p => p.CompanyId == companyId && !p.IsDeleted && p.EntryDate >= from && p.EntryDate <= to)
            .Select(p => new { p.SupplierName, p.TotalAmount, p.ShippingCost, p.PaymentStatus })
            .ToListAsync(ct);

        var topSuppliers = purchases
            .GroupBy(p => string.IsNullOrWhiteSpace(p.SupplierName) ? "(sem fornecedor)" : p.SupplierName)
            .Select(g => new SupplierSpendDto(g.Key, g.Count(), g.Sum(p => p.TotalAmount + p.ShippingCost)))
            .OrderByDescending(x => x.Amount)
            .Take(5)
            .ToList();

        // ---------- Despesas (contas a pagar que não são compras de mercadoria) e folha
        var payables = await db.AccountsPayables
            .Where(p => p.CompanyId == companyId && p.Category != "compras" && p.IssueDate >= from && p.IssueDate <= to)
            .Select(p => new { p.Category, p.Amount })
            .ToListAsync(ct);

        var expenses = payables
            .GroupBy(p => p.Category)
            .Select(g => new ExpenseCategoryDto(g.Key, g.Sum(p => p.Amount)))
            .OrderByDescending(x => x.Amount)
            .ToList();
        // Frete das compras é despesa do período (pela data de entrada): sai do caixa e não entra no custo dos produtos.
        var operatingExpenses = payables.Where(p => p.Category == "outros").Sum(p => p.Amount) + purchases.Sum(p => p.ShippingCost);
        var capitalExpenses = payables.Where(p => p.Category is "equipamento" or "investimento").Sum(p => p.Amount);

        var payroll = await Payroll.ForPeriodAsync(
            db, companyId, from, to, DateOnly.FromDateTime(DateTime.UtcNow + BrazilOffset), ct);

        // ---------- Perdas de estoque (desfeitas não contam)
        var losses = await db.StockLosses
            .Where(l => l.CompanyId == companyId && l.Status == "ativa" && l.Date >= from && l.Date <= to)
            .Select(l => new { l.Reason, l.TotalCost })
            .ToListAsync(ct);
        var lossesTotal = losses.Sum(l => l.TotalCost);
        var lossesByReason = losses
            .GroupBy(l => l.Reason)
            .Select(g => new LossReasonDto(g.Key, LossReasons.Label(g.Key), g.Count(), g.Sum(x => x.TotalCost)))
            .OrderByDescending(x => x.Amount)
            .ToList();

        // ---------- Valor do estoque ao custo médio atual
        var stockValue = await db.Products
            .Where(p => p.CompanyId == companyId && p.Stock > 0)
            .SumAsync(p => (decimal?)(p.Stock * p.CostPrice), ct) ?? 0m;

        // ---------- Lucro por produto: mesma base do lucro bruto (receita líquida, sem desconto e taxa do cartão, menos
        // as devoluções do período). Somando todos os produtos dá exatamente o lucro bruto.
        var productLines = completed
            .SelectMany(s =>
            {
                var itemRevenue = ProfitShares.NetRevenueByItem(s);
                return s.Items.Select(i => (Item: i, i.Qty, Revenue: itemRevenue[i.Id], Cost: i.TotalCost));
            })
            .Concat(returnedLines.Select(l => (l.Item, Qty: -l.Qty, Revenue: -l.NetRevenue, Cost: -l.Cost)))
            .ToList();
        var productProfits = productLines
            .GroupBy(l => (Key: l.Item.ProductId ?? l.Item.KitId ?? Guid.Empty, l.Item.Name))
            .Select(g =>
            {
                var revenue = g.Sum(l => l.Revenue);
                var cost = g.Sum(l => l.Cost);
                return new ProductProfitDto(
                    g.Key.Name, g.First().Item.Unit, g.Sum(l => l.Qty), revenue, cost, revenue - cost,
                    revenue > 0 ? Math.Round((revenue - cost) / revenue * 100, 1) : 0,
                    g.Any(l => l.Item.CostEstimated));
            })
            .Where(p => p.Qty != 0 || p.Revenue != 0 || p.Cost != 0)
            .OrderByDescending(x => x.Profit)
            .ToList();

        // ---------- Despesas financeiras: custo de antecipar recebíveis de cartão, na data em que a antecipação aconteceu.
        // Não é desconto de venda (a taxa do cartão já saiu da receita líquida) nem despesa operacional.
        var financialExpenses = await db.AccountsReceivables
            .Where(r => r.CompanyId == companyId && r.AnticipationFee > 0 && r.AnticipatedAt >= from && r.AnticipatedAt <= to)
            .SumAsync(r => (decimal?)r.AnticipationFee, ct) ?? 0m;

        var netResult = grossProfit - operatingExpenses - payroll - lossesTotal - financialExpenses;

        return new FinancialSummaryDto(
            from, to,
            purchases.Count,
            // Valores de compra já com o frete (o frete faz parte do que se paga ao fornecedor/transportadora).
            purchases.Sum(p => p.TotalAmount + p.ShippingCost),
            purchases.Where(p => p.PaymentStatus == "pago").Sum(p => p.TotalAmount + p.ShippingCost),
            purchases.Where(p => p.PaymentStatus != "pago").Sum(p => p.TotalAmount + p.ShippingCost),
            purchases.Sum(p => p.ShippingCost),
            topSuppliers,
            completed.Count,
            sales.Count - completed.Count,
            grossRevenue,
            discounts,
            fees,
            netRevenue,
            costOfGoodsSold,
            grossProfit,
            netRevenue > 0 ? Math.Round(grossProfit / netRevenue * 100, 1) : 0,
            operatingExpenses,
            payroll,
            lossesTotal,
            losses.Count,
            lossesByReason,
            netResult,
            capitalExpenses,
            expenses,
            stockValue,
            productProfits,
            completed.SelectMany(s => s.Items).Count(i => i.CostEstimated),
            financialExpenses);
    }
}
