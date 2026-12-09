using GCStock.Application.Audit;
using GCStock.Application.Abstractions;
using GCStock.Application.Catalog;
using GCStock.Domain.Entities;
using GCStock.Domain.Services;
using GCStock.Infra.Database;
using Microsoft.EntityFrameworkCore;

namespace GCStock.Infra.Services;

public class ProductService(GCStockDbContext db, ICurrentUserContext currentUser, IAuditRecorder audit, ICategoryService categories) : IProductService
{
    public async Task<List<ProductDto>> GetAllAsync(CancellationToken ct)
    {
        var products = await db.Products
            .Where(p => p.CompanyId == currentUser.CompanyId)
            .ToListAsync(ct);

        // Validade mais próxima = a do lote com saldo que vence antes, calculada agora. O valor gravado no produto só
        // vale para estoque sem lote (cadastro manual), porque ele não acompanha as vendas nem a passagem dos dias.
        var today = ExpiryRules.Today(DateTime.UtcNow);
        var nearestByProduct = (await db.StockBatches
                .Where(b => b.CompanyId == currentUser.CompanyId && b.AvailableKg > 0)
                .Select(b => new { b.ProductId, b.ExpiryDate })
                .ToListAsync(ct))
            .GroupBy(b => b.ProductId)
            .ToDictionary(g => g.Key, g => g.Min(b => b.ExpiryDate));

        return products.Select(p =>
        {
            if (!nearestByProduct.TryGetValue(p.Id, out var nearest)) return ToDto(p);

            var days = ExpiryRules.DaysRemaining(nearest, today);
            return ToDto(p) with
            {
                NearestExpiry = nearest,
                ExpiryDaysRemaining = days,
                ExpiryStatus = ExpiryRules.ProductStatus(days, p.AlertDays),
            };
        }).ToList();
    }

    public async Task<ProductDto> SaveAsync(SaveProductRequest request, CancellationToken ct)
    {
        if (request.Id.HasValue)
        {
            var existing = await db.Products.FirstOrDefaultAsync(p => p.Id == request.Id && p.CompanyId == currentUser.CompanyId, ct);
            if (existing is not null)
            {
                if (request.Sku is not null && request.Sku != existing.Sku)
                {
                    await EnsureSkuAvailableAsync(request.Sku, existing.Id, ct);
                    existing.Sku = request.Sku;
                }
                if (request.Name is not null) existing.Name = request.Name;
                if (request.Category is not null) existing.Category = request.Category;
                if (request.Unit is not null) existing.Unit = request.Unit;
                var stockBefore = existing.Stock;
                if (request.Stock is not null) existing.Stock = request.Stock.Value;
                // Todo ajuste de saldo deixa rastro: quanto era, quanto ficou, quem fez.
                AddAdjustmentMovement(existing, stockBefore, existing.Stock);
                if (request.MinStock is not null) existing.MinStock = request.MinStock.Value;
                if (request.MarkupPercent is not null) existing.MarkupPercent = ValidMarkup(request.MarkupPercent.Value);
                var costBefore = CostHistory.Snapshot([existing]);
                if (request.CostPrice is not null) existing.CostPrice = request.CostPrice.Value;
                // Custo mudou à mão: os kits que usam o produto são recalculados na mesma gravação.
                await KitCostRecalculator.RecalculateForProductsAsync(
                    db, currentUser.CompanyId, currentUser.UserName,
                    CostHistory.RecordChanges(db, currentUser.CompanyId, currentUser.UserName, costBefore, [existing], "ajuste_manual", null), ct);
                // Com margem, o preço é calculado do custo; o digitado só vale para produto com preço à mão.
                if (request.SellingPrice is not null && existing.MarkupPercent is null) existing.SellingPrice = request.SellingPrice.Value;
                ProductPricing.ApplyMarkup(existing);
                if (request.IsPerishable is not null) existing.IsPerishable = request.IsPerishable.Value;
                if (request.AlertDays is not null) existing.AlertDays = request.AlertDays.Value;
                if (request.StorageTemp is not null) existing.StorageTemp = request.StorageTemp;
                if (request.NearestExpiry is not null) existing.NearestExpiry = request.NearestExpiry.Value;
                if (request.ExpiryDaysRemaining is not null) existing.ExpiryDaysRemaining = request.ExpiryDaysRemaining.Value;
                if (request.ExpiryStatus is not null) existing.ExpiryStatus = request.ExpiryStatus;
                if (request.LotNumber is not null) existing.LotNumber = request.LotNumber;
                if (request.Supplier is not null) existing.Supplier = request.Supplier;
                if (request.ImageUrl is not null) existing.ImageUrl = request.ImageUrl;
                if (request.SubLocation is not null) existing.SubLocation = request.SubLocation;
                if (request.IsPromo is not null) existing.IsPromo = request.IsPromo.Value;

                // Ajuste manual do estoque: os lotes não podem somar mais que o novo estoque do produto.
                await StockLots.ReconcileAsync(db, currentUser.CompanyId, [existing], ct);
                await db.SaveChangesAsync(ct);
                await categories.EnsureExistsAsync(existing.Category, ct);
                await audit.RecordAsync("editou", "Produto", existing.Name, null, ct);
                return ToDto(existing);
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Sku)) await EnsureSkuAvailableAsync(request.Sku, null, ct);

        var rnd = Random.Shared;
        var skuSeed = "CAR-" + rnd.Next(100, 1000);
        var saved = new Product
        {
            CompanyId = currentUser.CompanyId,
            Sku = request.Sku ?? skuSeed,
            Code = "#" + (request.Sku ?? skuSeed),
            Ean = request.Ean ?? "7898912" + rnd.Next(100000, 999999),
            Name = request.Name ?? "Novo Produto Frigorífico",
            Category = request.Category ?? "Carnes Bovinas",
            Unit = request.Unit ?? "kg",
            Stock = request.Stock ?? 0,
            MinStock = request.MinStock ?? 15,
            CostPrice = request.CostPrice ?? 0,
            SellingPrice = request.SellingPrice ?? 0,
            IsPerishable = request.IsPerishable ?? true,
            AlertDays = request.AlertDays ?? 3,
            StorageTemp = request.StorageTemp ?? "-2°C a 2°C",
            // Sem validade informada: mesmo estado de "produto sem lote" usado pelo PurchaseService.
            // A validade real passa a vir dos lotes lançados em Compras.
            NearestExpiry = request.NearestExpiry ?? DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1),
            ExpiryDaysRemaining = request.ExpiryDaysRemaining ?? 365,
            ExpiryStatus = request.ExpiryStatus ?? "longo",
            LotNumber = request.LotNumber ?? string.Empty,
            Supplier = request.Supplier ?? "Minerva Foods S.A.",
            ImageUrl = request.ImageUrl ?? string.Empty,
            SubLocation = request.SubLocation,
            IsPromo = request.IsPromo ?? false,
            MarkupPercent = request.MarkupPercent is { } markup ? ValidMarkup(markup) : null,
        };
        ProductPricing.ApplyMarkup(saved);
        db.Products.Add(saved);
        AddAdjustmentMovement(saved, 0m, saved.Stock);
        // Custo informado no cadastro é o primeiro ponto do histórico (de zero para o custo inicial).
        CostHistory.RecordChanges(
            db, currentUser.CompanyId, currentUser.UserName, new Dictionary<Guid, decimal> { [saved.Id] = 0m }, [saved], "ajuste_manual", null);
        await db.SaveChangesAsync(ct);
        await categories.EnsureExistsAsync(saved.Category, ct);
        await audit.RecordAsync("criou", "Produto", saved.Name, null, ct);
        return ToDto(saved);
    }

    public async Task<List<ProductCostHistoryDto>> GetCostHistoryAsync(Guid productId, CancellationToken ct)
    {
        var rows = await db.ProductCostHistories
            .Where(h => h.CompanyId == currentUser.CompanyId && h.ProductId == productId)
            .OrderByDescending(h => h.CreatedAt)
            .ToListAsync(ct);
        return rows.Select(h => new ProductCostHistoryDto(
            h.Id, h.PreviousCost, h.NewCost, h.Source, h.PurchaseCode, h.CreatedAt, h.CreatedBy,
            h.PreviousSellingPrice, h.NewSellingPrice)).ToList();
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var target = await db.Products.FirstOrDefaultAsync(p => p.Id == id && p.CompanyId == currentUser.CompanyId, ct);
        if (target is null) return;

        // Sem o produto, os lotes dele não podem continuar aparecendo no Estoque.
        db.StockBatches.RemoveRange(await db.StockBatches.Where(x => x.ProductId == id && x.CompanyId == currentUser.CompanyId).ToListAsync(ct));
        db.Products.Remove(target);
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("excluiu", "Produto", target.Name, null, ct);
    }

    /// <summary>SKU único por empresa (sem diferenciar maiúsculas). Produtos antigos que já repetem SKU continuam como estão até serem editados.</summary>
    private async Task EnsureSkuAvailableAsync(string sku, Guid? ignoreId, CancellationToken ct)
    {
        var normalized = sku.Trim().ToLower();
        var taken = await db.Products
            .Where(p => p.CompanyId == currentUser.CompanyId && (ignoreId == null || p.Id != ignoreId) && p.Sku.ToLower() == normalized)
            .Select(p => p.Name)
            .FirstOrDefaultAsync(ct);
        if (taken is not null)
        {
            throw new ArgumentException($"O SKU \"{sku.Trim()}\" já é usado pelo produto \"{taken}\". Use um SKU diferente.");
        }
    }

    /// <summary>Movimentação "ajuste_estoque" quando o saldo do produto é digitado à mão (cadastro ou edição).</summary>
    private void AddAdjustmentMovement(Product product, decimal before, decimal after)
    {
        var delta = after - before;
        if (delta == 0) return;

        db.StockMovements.Add(new StockMovement
        {
            CompanyId = currentUser.CompanyId,
            Timestamp = DateTime.UtcNow,
            Type = "ajuste_estoque",
            Title = $"Ajuste de estoque: {product.Name}",
            DocInfo = "Cadastro do produto",
            AmountKg = delta,
            Unit = product.Unit,
            Description = $"Saldo ajustado de {before:0.###} para {after:0.###} {product.Unit} por {currentUser.UserName}",
            BadgeLabel = "Ajuste",
            AuditLink = product.Sku,
        });
    }

    private static ProductDto ToDto(Product p) => new(
        p.Id, p.Sku, p.Code, p.Ean, p.Name, p.Category, p.Unit, p.Stock, p.MinStock, p.CostPrice, p.SellingPrice,
        p.IsPerishable, p.AlertDays, p.StorageTemp, p.NearestExpiry, p.ExpiryDaysRemaining, p.ExpiryStatus,
        p.LotNumber, p.Supplier, p.ImageUrl, p.SubLocation, p.IsPromo, p.MarkupPercent);

    /// <summary>0 (ou menos) = volta para o preço à mão; acima disso, entre 0,01% e 1000%.</summary>
    private static decimal? ValidMarkup(decimal value)
    {
        if (value <= 0) return null;
        if (value > 1000) throw new ArgumentException("A margem sobre o custo pode ser de no máximo 1000%.");
        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}
