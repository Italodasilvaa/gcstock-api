using GCStock.Domain.Entities;
using GCStock.Infra.Database;
using Microsoft.EntityFrameworkCore;

namespace GCStock.Infra.Services;

/// <summary>
/// Reparte valores de venda e de devolução pelos itens e pelos lotes, para que o lucro por produto e por lote
/// some exatamente o lucro bruto do período (receita líquida − custo, já descontadas as devoluções).
/// </summary>
internal static class ProfitShares
{
    /// <summary>Divide <paramref name="total"/> pelos pesos, em centavos; a sobra do arredondamento vai para a parte maior.</summary>
    public static Dictionary<Guid, decimal> Split(decimal total, IReadOnlyList<(Guid Id, decimal Weight)> parts)
    {
        var result = new Dictionary<Guid, decimal>();
        if (parts.Count == 0) return result;
        var weightSum = parts.Sum(p => p.Weight);
        foreach (var (id, weight) in parts)
        {
            var share = weightSum > 0 ? total * weight / weightSum : total / parts.Count;
            result[id] = result.GetValueOrDefault(id) + Math.Round(share, 2, MidpointRounding.AwayFromZero);
        }
        var diff = total - result.Values.Sum();
        if (diff != 0) result[parts.MaxBy(p => p.Weight).Id] += diff;
        return result;
    }

    /// <summary>Receita líquida da venda (sem desconto e taxa) por item, proporcional ao subtotal. Soma = NetAmount.</summary>
    public static Dictionary<Guid, decimal> NetRevenueByItem(SaleRecord sale) =>
        Split(sale.NetAmount, [.. sale.Items.Select(i => (i.Id, i.Subtotal))]);

    /// <summary>Uma linha devolvida com a receita líquida e o custo que ela tirou do resultado.</summary>
    public sealed record ReturnedLine(SaleItem Item, decimal Qty, decimal NetRevenue, decimal Cost);

    /// <summary>
    /// Linhas das devoluções feitas no período (pela data da devolução, igual ao resultado). A receita líquida de cada
    /// devolução é repartida pelos itens; o custo é o mesmo que a devolução tirou do custo das mercadorias vendidas.
    /// </summary>
    public static async Task<List<ReturnedLine>> ReturnedLinesAsync(
        GCStockDbContext db, Guid companyId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var returns = await db.SaleReturns
            .Include(r => r.Items)
            .Where(r => r.CompanyId == companyId && r.Date >= from && r.Date <= to)
            .ToListAsync(ct);
        var itemIds = returns.SelectMany(r => r.Items).Select(i => i.SaleItemId).Distinct().ToList();
        var saleItems = await db.SaleItems
            .Include(i => i.Lots)
            .Where(i => itemIds.Contains(i.Id) && i.SaleRecord!.CompanyId == companyId)
            .ToDictionaryAsync(i => i.Id, ct);

        var lines = new List<ReturnedLine>();
        foreach (var saleReturn in returns)
        {
            var known = saleReturn.Items.Where(i => saleItems.ContainsKey(i.SaleItemId)).ToList();
            var revenue = Split(saleReturn.NetRevenueReturned, [.. known.Select(i => (i.Id, i.Qty * saleItems[i.SaleItemId].UnitPrice))]);
            foreach (var returned in known)
            {
                var item = saleItems[returned.SaleItemId];
                lines.Add(new ReturnedLine(
                    item, returned.Qty, revenue[returned.Id],
                    Math.Round(returned.Qty * item.UnitCost, 2, MidpointRounding.AwayFromZero)));
            }
        }
        return lines;
    }

    /// <summary>
    /// Parte de um valor do item que cabe a cada lote de onde ele saiu. Item de produto: pela quantidade. Kit: pelo
    /// custo de cada componente (quantidade × custo do lote), para a carne cara levar a maior parte do preço do kit.
    /// </summary>
    public static Dictionary<Guid, decimal> ByLot(SaleItem item, decimal value, IReadOnlyDictionary<Guid, StockBatch> lots)
    {
        decimal LotCost(SaleItemLot l) => lots.TryGetValue(l.StockBatchId, out var lot) ? lot.UnitCost : 0m;
        var byCost = item.KitId.HasValue && item.Lots.All(l => LotCost(l) > 0);
        var weights = item.Lots.Select(l => (l.Id, Weight: byCost ? l.Qty * LotCost(l) : l.Qty)).ToList();
        var byLine = Split(value, weights);
        return item.Lots
            .GroupBy(l => l.StockBatchId)
            .ToDictionary(g => g.Key, g => g.Sum(l => byLine[l.Id]));
    }
}
