using GCStock.Application.Abstractions;
using GCStock.Application.Audit;
using GCStock.Application.Finance;
using GCStock.Domain.Entities;
using GCStock.Infra.Database;
using Microsoft.EntityFrameworkCore;

namespace GCStock.Infra.Services;

public class CashService(GCStockDbContext db, ICurrentUserContext currentUser, IAuditRecorder audit) : ICashService
{
    // Horário de Brasília (UTC-3): o dia da venda é o dia local.
    private static readonly TimeSpan BrazilOffset = TimeSpan.FromHours(-3);
    private static readonly System.Globalization.CultureInfo PtBr = new("pt-BR");
    private static readonly string[] CardOrCreditModes = ["credito_vista", "parcelado", "a_prazo"];

    private static DateOnly Today() => DateOnly.FromDateTime(DateTime.UtcNow + BrazilOffset);

    /// <summary>Equipamentos e investimentos na loja: saem do caixa, mas não são despesa do dia a dia.</summary>
    private static bool IsInvestment(string category) => category is "equipamento" or "investimento";

    private static readonly string[] InKinds = ["aporte", "venda", "recebimento", "devolucao_compra"];

    public async Task<CashSummaryDto> GetAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from) (from, to) = (to, from);
        var companyId = currentUser.CompanyId;
        var today = Today();

        var (movements, payables) = await LoadMovementsAsync(companyId, ct);

        decimal Sum(Func<CashMovementDto, bool> filter) => movements.Where(filter).Sum(m => m.Amount);
        bool InPeriod(CashMovementDto m) => m.Date >= from && m.Date <= to;

        var openingBalance = Sum(m => m.Date < from);
        var contributionsIn = Sum(m => InPeriod(m) && m.Kind == "aporte");
        var salesIn = Sum(m => InPeriod(m) && m.Kind == "venda");
        var receivedIn = Sum(m => InPeriod(m) && m.Kind == "recebimento");
        var supplierRefundsIn = Sum(m => InPeriod(m) && m.Kind == "devolucao_compra");
        var customerRefundsOut = -Sum(m => InPeriod(m) && m.Kind == "devolucao_venda");
        var purchasesOut = -Sum(m => InPeriod(m) && m.Kind == "compra");
        var equipmentOut = -Sum(m => InPeriod(m) && m.Kind == "equipamento");
        var expensesOut = -Sum(m => InPeriod(m) && m.Kind == "despesa");

        var toReceive = await db.AccountsReceivables
            .Where(r => r.CompanyId == companyId && r.Status != "recebido")
            .SumAsync(r => (decimal?)r.NetAmount, ct) ?? 0m;
        var open = payables.Where(p => p.Status != "pago").ToList();
        var stockValue = await StockValueAsync(companyId, ct);
        var payroll = await Payroll.CurrentMonthlyAsync(db, companyId, today, ct);

        return new CashSummaryDto(
            from, to,
            openingBalance,
            contributionsIn, salesIn, receivedIn, contributionsIn + salesIn + receivedIn + supplierRefundsIn,
            purchasesOut, equipmentOut, expensesOut, purchasesOut + equipmentOut + expensesOut + customerRefundsOut,
            openingBalance + contributionsIn + salesIn + receivedIn + supplierRefundsIn - purchasesOut - equipmentOut - expensesOut - customerRefundsOut,
            Sum(m => m.Date <= today),
            toReceive,
            open.Sum(p => p.Amount),
            open.Where(p => p.Status == "vencido" || p.DueDate < today).Sum(p => p.Amount),
            open.Where(p => p.Category == "compras").Sum(p => p.Amount),
            stockValue,
            payroll,
            [.. movements.Where(InPeriod).OrderByDescending(m => m.Date).ThenBy(m => m.Kind)]);
    }

    public async Task<List<MonthlyCashDto>> GetMonthlyAsync(int year, CancellationToken ct)
    {
        var (movements, _) = await LoadMovementsAsync(currentUser.CompanyId, ct);
        var balance = movements.Where(m => m.Date.Year < year).Sum(m => m.Amount);

        var months = new List<MonthlyCashDto>();
        for (var month = 1; month <= 12; month++)
        {
            var inMonth = movements.Where(m => m.Date.Year == year && m.Date.Month == month).ToList();
            decimal Out(params string[] kinds) => -inMonth.Where(m => kinds.Contains(m.Kind)).Sum(m => m.Amount);

            var moneyIn = inMonth.Where(m => InKinds.Contains(m.Kind)).Sum(m => m.Amount);
            var stockOut = Out("compra");
            var investmentOut = Out("equipamento");
            var expensesOut = Out("despesa", "devolucao_venda");
            var monthBalance = moneyIn - stockOut - investmentOut - expensesOut;
            balance += monthBalance;
            months.Add(new MonthlyCashDto(month, moneyIn, stockOut, investmentOut, expensesOut, monthBalance, balance));
        }
        return months;
    }

    public async Task<CapitalOverviewDto> GetCapitalOverviewAsync(CancellationToken ct)
    {
        var companyId = currentUser.CompanyId;
        var today = Today();
        var (movements, payables) = await LoadMovementsAsync(companyId, ct);

        // Desde o primeiro movimento da empresa (vendas a prazo contam pela venda, então olha também as vendas).
        var firstSale = await db.SaleRecords.Where(s => s.CompanyId == companyId)
            .MinAsync(s => (DateTime?)s.Timestamp, ct);
        var since = movements.Count > 0 ? movements.Min(m => m.Date) : today;
        if (firstSale is { } fs && DateOnly.FromDateTime(fs + BrazilOffset) < since) since = DateOnly.FromDateTime(fs + BrazilOffset);
        if (since > today) since = today;
        // Mesmo cálculo da tela Resultado, do primeiro movimento até hoje.
        var result = await new FinancialSummaryService(db, currentUser).GetAsync(since, today, ct);

        var contributions = movements.Where(m => m.Kind == "aporte").Sum(m => m.Amount);
        var cash = movements.Where(m => m.Date <= today).Sum(m => m.Amount);
        var toReceive = await db.AccountsReceivables
            .Where(r => r.CompanyId == companyId && r.Status != "recebido")
            .SumAsync(r => (decimal?)r.NetAmount, ct) ?? 0m;
        // Tudo o que a loja ainda deve (igual ao painel). As compras a prazo já saíram do caixa na entrada: vão
        // separadas em PurchasesUnpaid para a tela não descontar de novo do caixa.
        var openPayables = payables.Where(p => p.Status != "pago").ToList();
        var toPay = openPayables.Sum(p => p.Amount);
        var purchasesUnpaid = openPayables.Where(p => p.Category == "compras").Sum(p => p.Amount);
        // Tudo o que foi lançado como investimento na loja (pago ou não), pelo valor de compra.
        var investments = payables.Where(p => IsInvestment(p.Category)).Sum(p => p.Amount);

        return new CapitalOverviewDto(
            since, cash, toReceive, toPay, contributions,
            result.PurchasesTotal, result.NetRevenue, result.CostOfGoodsSold, result.GrossProfit, result.StockValue,
            result.GrossProfit - result.NetResult, result.NetResult,
            investments, purchasesUnpaid);
    }

    private async Task<decimal> StockValueAsync(Guid companyId, CancellationToken ct) =>
        await db.Products
            .Where(p => p.CompanyId == companyId && p.Stock > 0)
            .SumAsync(p => (decimal?)(p.Stock * p.CostPrice), ct) ?? 0m;

    /// <summary>Todas as movimentações de caixa da empresa (sem filtro de data) e as contas a pagar.</summary>
    private async Task<(List<CashMovementDto> Movements, List<AccountsPayable> Payables)> LoadMovementsAsync(Guid companyId, CancellationToken ct)
    {
        var movements = new List<CashMovementDto>();

        // Entradas: aportes
        var contributions = await db.CapitalContributions.Where(c => c.CompanyId == companyId).ToListAsync(ct);
        movements.AddRange(contributions.Select(c =>
            new CashMovementDto(c.Date, "aporte", string.IsNullOrWhiteSpace(c.Source) ? c.Description : $"{c.Description} ({c.Source})", c.Amount)));

        // Entradas: vendas recebidas na hora (cartão de crédito e fiado entram quando o título é liquidado)
        var sales = await db.SaleRecords
            .Where(s => s.CompanyId == companyId && s.Status != "cancelada" && !CardOrCreditModes.Contains(s.PaymentMode))
            .Select(s => new { s.Timestamp, s.ReceiptNumber, s.PaymentMode, s.NetAmount })
            .ToListAsync(ct);
        movements.AddRange(sales.Select(s =>
            new CashMovementDto(DateOnly.FromDateTime(s.Timestamp + BrazilOffset), "venda", $"Venda {s.ReceiptNumber} ({s.PaymentMode})", s.NetAmount)));

        // Entradas: títulos a receber liquidados
        var received = await db.AccountsReceivables
            .Where(r => r.CompanyId == companyId && r.Status == "recebido")
            .Select(r => new { r.ReceivedDate, r.DueDate, r.ClientOrOrigin, r.Reference, r.NetAmount, r.AnticipationFee })
            .ToListAsync(ct);
        // Título antecipado entra no caixa já sem o custo da antecipação (esse custo também é despesa financeira na DRE).
        movements.AddRange(received.Select(r =>
            new CashMovementDto(
                r.ReceivedDate ?? r.DueDate, "recebimento",
                $"Recebido: {r.ClientOrOrigin} ({r.Reference})" + (r.AnticipationFee > 0 ? $" — antecipado, taxa {r.AnticipationFee:C}" : ""),
                r.NetAmount - r.AnticipationFee)));

        // Saídas: toda nota de entrada (compra) sai do caixa na data da entrada, mesmo a prazo ou ainda não paga.
        // Compra cancelada que nunca foi paga não saiu do caixa; a já paga continua como saída (o dinheiro saiu) e só
        // é compensada pela devolução do fornecedor, lançada à parte abaixo.
        var purchases = await db.PurchaseEntries
            .Where(p => p.CompanyId == companyId && (!p.IsDeleted || p.PaymentStatus == "pago"))
            .Select(p => new { p.EntryDate, p.OrderCode, p.SupplierName, p.TotalAmount, p.ShippingCost, p.PaymentStatus, p.IsDeleted })
            .ToListAsync(ct);
        movements.AddRange(purchases.Select(p =>
            new CashMovementDto(
                p.EntryDate, "compra",
                $"Compra {p.OrderCode} ({p.SupplierName})"
                    + (p.ShippingCost > 0 ? $" — inclui frete {p.ShippingCost.ToString("C", PtBr)}" : "")
                    + (p.IsDeleted ? " — cancelada" : p.PaymentStatus == "pago" ? "" : " — a pagar"),
                // O frete faz parte do valor da compra: sai do caixa junto com os itens.
                -(p.TotalAmount + p.ShippingCost))));

        // Entradas: dinheiro devolvido pelo fornecedor por compras pagas e canceladas
        var refunds = await db.PurchaseRefunds
            .Where(r => r.CompanyId == companyId)
            .Select(r => new { r.Date, r.Amount, r.PurchaseEntry!.OrderCode, r.PurchaseEntry.SupplierName })
            .ToListAsync(ct);
        movements.AddRange(refunds.Select(r =>
            new CashMovementDto(r.Date, "devolucao_compra", $"Devolução do fornecedor: {r.SupplierName} (Compra {r.OrderCode})", r.Amount)));

        // Saídas: dinheiro devolvido a clientes (só a parte que já tinha sido recebida; o resto abateu títulos em aberto)
        var saleReturns = await db.SaleReturns
            .Where(r => r.CompanyId == companyId && r.CashRefundAmount > 0)
            .Select(r => new { r.Date, r.ReceiptNumber, r.CashRefundAmount })
            .ToListAsync(ct);
        movements.AddRange(saleReturns.Select(r =>
            new CashMovementDto(r.Date, "devolucao_venda", $"Devolução ao cliente (Venda {r.ReceiptNumber})", -r.CashRefundAmount)));

        // Saídas: investimentos na loja e despesas quando pagos (as compras já saíram acima, na entrada)
        var payables = await db.AccountsPayables.Where(p => p.CompanyId == companyId).ToListAsync(ct);
        movements.AddRange(payables.Where(p => p.Status == "pago" && p.Category != "compras").Select(p =>
            new CashMovementDto(
                p.PaidDate ?? p.IssueDate,
                IsInvestment(p.Category) ? "equipamento" : "despesa",
                string.IsNullOrWhiteSpace(p.Supplier) ? p.Description : $"{p.Description} ({p.Supplier})",
                -p.Amount)));

        return (movements, payables);
    }

    public async Task<List<CapitalContributionDto>> GetContributionsAsync(CancellationToken ct) =>
        await db.CapitalContributions
            .Where(c => c.CompanyId == currentUser.CompanyId)
            .OrderByDescending(c => c.Date).ThenByDescending(c => c.CreatedAt)
            .Select(c => new CapitalContributionDto(c.Id, c.Date, c.Description, c.Source, c.Amount, c.CreatedBy))
            .ToListAsync(ct);

    public async Task<CapitalContributionDto> AddContributionAsync(AddCapitalContributionRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Description)) throw new ArgumentException("Informe uma descrição para o aporte.");
        if (request.Amount <= 0) throw new ArgumentException("O valor do aporte deve ser maior que zero.");
        var date = request.Date ?? Today();
        if (date > Today()) throw new ArgumentException("A data do aporte não pode ser no futuro.");

        var saved = new CapitalContribution
        {
            CompanyId = currentUser.CompanyId,
            Date = date,
            Description = request.Description.Trim(),
            Source = request.Source?.Trim() ?? string.Empty,
            Amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero),
            CreatedBy = currentUser.UserName,
        };
        db.CapitalContributions.Add(saved);
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("criou", "Aporte de capital", $"{saved.Description} • {saved.Amount:0.00}", saved.Source, ct);
        return new CapitalContributionDto(saved.Id, saved.Date, saved.Description, saved.Source, saved.Amount, saved.CreatedBy);
    }

    public async Task<CapitalContributionDto?> UpdateContributionAsync(Guid id, AddCapitalContributionRequest request, CancellationToken ct)
    {
        var item = await db.CapitalContributions.FirstOrDefaultAsync(c => c.Id == id && c.CompanyId == currentUser.CompanyId, ct);
        if (item is null) return null;
        if (string.IsNullOrWhiteSpace(request.Description)) throw new ArgumentException("Informe uma descrição para o aporte.");
        if (request.Amount <= 0) throw new ArgumentException("O valor do aporte deve ser maior que zero.");
        var date = request.Date ?? item.Date;
        if (date > Today()) throw new ArgumentException("A data do aporte não pode ser no futuro.");

        item.Description = request.Description.Trim();
        item.Source = request.Source?.Trim() ?? string.Empty;
        item.Amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero);
        item.Date = date;
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("editou", "Aporte de capital", $"{item.Description} • {item.Amount:0.00}", item.Source, ct);
        return new CapitalContributionDto(item.Id, item.Date, item.Description, item.Source, item.Amount, item.CreatedBy);
    }

    public async Task<bool> DeleteContributionAsync(Guid id, CancellationToken ct)
    {
        var item = await db.CapitalContributions.FirstOrDefaultAsync(c => c.Id == id && c.CompanyId == currentUser.CompanyId, ct);
        if (item is null) return false;
        db.CapitalContributions.Remove(item);
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("excluiu", "Aporte de capital", $"{item.Description} • {item.Amount:0.00}", item.Source, ct);
        return true;
    }
}
