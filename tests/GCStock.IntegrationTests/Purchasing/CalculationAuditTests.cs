using GCStock.Application.Abstractions;
using GCStock.Application.Inventory;
using GCStock.Application.Pdv;
using GCStock.Application.Purchasing;
using GCStock.Application.Sales;
using GCStock.Domain.Entities;
using GCStock.Infra.Database;
using GCStock.Infra.Services;
using GCStock.IntegrationTests.TenantIsolation;
using Microsoft.EntityFrameworkCore;

namespace GCStock.IntegrationTests.Purchasing;

/// <summary>
/// Cenários da auditoria de cálculos (dez/2026): cancelamento e edição de compra com custo médio e margem, centavos dos
/// itens, devolução em partes, perda por vencimento, folha pela admissão e frete no resultado.
/// Rodam contra PostgreSQL real (Testcontainers) e são ignorados quando o Docker não está disponível.
/// </summary>
public class CalculationAuditTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private sealed class TestUser(Guid companyId, Guid administratorId) : ICurrentUserContext
    {
        public bool IsAuthenticated => true;
        public Guid UserId { get; } = administratorId;
        public string UserName => "Teste";
        public string UserEmail => "teste@gcstock.test";
        public string Role => "admin";
        public Guid CompanyId { get; } = companyId;
        public Guid? AdministratorId { get; } = administratorId;
        public Guid? EmployeeId => null;
        public bool IsOwner => true;
    }

    private sealed class AllowAllPermissions : IPermissionChecker
    {
        public Task<bool> HasAsync(string permission, CancellationToken ct) => Task.FromResult(true);
        public Task<List<string>> GetCurrentAsync(CancellationToken ct) => Task.FromResult(new List<string>());
    }

    private sealed record World(TestUser User, Product Product);

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));

    private async Task<World> SeedAsync(decimal stock = 0, decimal cost = 0, decimal? markup = null, decimal price = 40)
    {
        await using var db = fixture.CreateContext();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var admin = new Administrator { Name = "Dono", Email = $"dono-{suffix}@gcstock.test", PasswordHash = "x" };
        db.Administrators.Add(admin);
        await db.SaveChangesAsync();
        var company = new Company { CorporateName = $"Empresa {suffix}", TradeName = $"Empresa {suffix}", Document = "00.000.000/0001-00", OwnerId = admin.Id };
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        var product = new Product
        {
            CompanyId = company.Id, Name = "Picanha", Sku = $"SKU-{suffix}", Code = $"C-{suffix}",
            Unit = "kg", Stock = stock, CostPrice = cost, SellingPrice = price, AlertDays = 5, MarkupPercent = markup,
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return new World(new TestUser(company.Id, admin.Id), product);
    }

    private static PurchaseService Purchases(GCStockDbContext db, ICurrentUserContext user) => new(db, user, new AuditRecorder(db, user));

    private static PurchaseItemDto Item(World world, decimal quantity, decimal unitCost, string lot, decimal? subtotal = null, int expiryDays = 60) =>
        new(world.Product.Name, world.Product.Code, quantity, "kg", unitCost, subtotal ?? quantity * unitCost,
            Today.AddDays(expiryDays), lot, true, null, world.Product.Id);

    private static SavePurchaseRequest Request(string nfe, List<PurchaseItemDto> items, string mode = "a_prazo", decimal shipping = 0) =>
        new(nfe, "1", Today, "Fornecedor", null, null, null, null, null, null, shipping, "30 dias", mode, items);

    private async Task<PurchaseEntryDto> BuyAsync(World world, decimal quantity, decimal unitCost, string nfe, int expiryDays = 60)
    {
        await using var db = fixture.CreateContext();
        return await Purchases(db, world.User).SaveAsync(Request(nfe, [Item(world, quantity, unitCost, "L-" + nfe, expiryDays: expiryDays)]), CancellationToken.None);
    }

    private async Task CancelAsync(World world, Guid purchaseId)
    {
        await using var db = fixture.CreateContext();
        await Purchases(db, world.User).CancelAsync(purchaseId, "lançada errada", CancellationToken.None);
    }

    private async Task<Product> ProductAsync(World world)
    {
        await using var db = fixture.CreateContext();
        return await db.Products.AsNoTracking().SingleAsync(p => p.Id == world.Product.Id);
    }

    private async Task<FinalizeSaleResult> SellAsync(World world, decimal quantity, decimal price = 100m, Guid? lotId = null)
    {
        await using var db = fixture.CreateContext();
        var total = Math.Round(quantity * price, 2, MidpointRounding.AwayFromZero);
        var request = new FinalizeSaleRequest(
            total, "dinheiro", null, null, null, null, 0m, total,
            [new PosSaleItem(world.Product.Name, quantity, "kg", price, ProductId: world.Product.Id, StockBatchId: lotId)]);
        return await new PosService(db, world.User, new AuditRecorder(db, world.User), new AllowAllPermissions())
            .FinalizeSaleAsync(request, CancellationToken.None);
    }

    // ---------------------------------------------------------------- Compras

    [DockerFact]
    public async Task Cancelar_compra_lancada_com_estoque_zerado_volta_o_custo_e_o_preco_de_margem()
    {
        var world = await SeedAsync(stock: 0, cost: 20, markup: 50, price: 30.90m);

        var wrong = await BuyAsync(world, 10m, 300m, "7001");
        Assert.Equal(300m, (await ProductAsync(world)).CostPrice);
        Assert.Equal(450.90m, (await ProductAsync(world)).SellingPrice);

        await CancelAsync(world, wrong.Id);

        var product = await ProductAsync(world);
        Assert.Equal(0m, product.Stock);
        Assert.Equal(20m, product.CostPrice);
        Assert.Equal(30.90m, product.SellingPrice);
    }

    [DockerFact]
    public async Task Cancelar_compra_errada_depois_de_vender_outro_lote_nao_zera_o_custo()
    {
        // 10 kg sem lote a 50 + compra A (10 kg a 50, vence antes) + compra P errada (10 kg a 200): custo 100.
        var world = await SeedAsync(stock: 10, cost: 50, markup: 50, price: 75.90m);
        await BuyAsync(world, 10m, 50m, "7101", expiryDays: 10);
        var wrong = await BuyAsync(world, 10m, 200m, "7102", expiryDays: 90);
        Assert.Equal(100m, (await ProductAsync(world)).CostPrice);

        await SellAsync(world, 10m); // sai do lote A (vence antes)
        await CancelAsync(world, wrong.Id);

        // 20 × 100 − 10 × 200 = 0: antes o custo ia a zero e o preço ficava 150,90. Agora volta ao custo de antes da compra.
        var product = await ProductAsync(world);
        Assert.Equal(10m, product.Stock);
        Assert.Equal(50m, product.CostPrice);
        Assert.Equal(75.90m, product.SellingPrice);
    }

    [DockerFact]
    public async Task Editar_a_compra_da_o_mesmo_custo_que_cancelar_e_lancar_de_novo()
    {
        async Task<decimal> Scenario(bool edit)
        {
            var world = await SeedAsync();
            await BuyAsync(world, 10m, 50m, edit ? "7201" : "7211", expiryDays: 10);
            var p = await BuyAsync(world, 10m, 80m, edit ? "7202" : "7212", expiryDays: 90);
            await SellAsync(world, 5m);

            if (edit)
            {
                await using var db = fixture.CreateContext();
                await Purchases(db, world.User).UpdateAsync(p.Id, Request("7202", [Item(world, 10m, 8m, "L-7202", expiryDays: 90)]), CancellationToken.None);
            }
            else
            {
                await CancelAsync(world, p.Id);
                await BuyAsync(world, 10m, 8m, "7213", expiryDays: 90);
            }
            return (await ProductAsync(world)).CostPrice;
        }

        Assert.Equal(await Scenario(edit: false), await Scenario(edit: true));
    }

    [DockerFact]
    public async Task Subtotal_dos_itens_e_calculado_no_servidor_e_o_total_bate_com_a_soma_das_linhas()
    {
        var world = await SeedAsync();
        await using var db = fixture.CreateContext();
        // A tela mandava subtotais sem arredondar (37,2855 e 26,6485): o total gravado ficava 63,93 e as linhas 63,94.
        var saved = await Purchases(db, world.User).SaveAsync(
            Request("7301", [Item(world, 2.345m, 15.90m, "A", 37.2855m), Item(world, 1.115m, 23.90m, "B", 26.6485m)]),
            CancellationToken.None);

        await using var check = fixture.CreateContext();
        var entry = await check.PurchaseEntries.Include(p => p.Items).SingleAsync(p => p.Id == saved.Id);
        Assert.Equal(new[] { 26.65m, 37.29m }, entry.Items.Select(i => i.Subtotal).OrderBy(x => x));
        Assert.Equal(63.94m, entry.TotalAmount);
        Assert.Equal(63.94m, (await check.AccountsPayables.SingleAsync(p => p.PurchaseEntryId == saved.Id)).Amount);
    }

    [DockerFact]
    public async Task Compra_paga_com_kg_quebrado_aceita_corrigir_so_a_nota()
    {
        var world = await SeedAsync();
        PurchaseEntryDto saved;
        await using (var db = fixture.CreateContext())
        {
            saved = await Purchases(db, world.User).SaveAsync(
                Request("7401", [Item(world, 1.5m, 39.90m, "A", 59.849999999999994m)], mode: "pix"), CancellationToken.None);
        }

        await using (var db = fixture.CreateContext())
        {
            // Mesmos itens, com o subtotal em ponto flutuante que a tela mandava: antes era recusado como "itens alterados".
            var updated = await Purchases(db, world.User).UpdateAsync(
                saved.Id, Request("7499", [Item(world, 1.5m, 39.90m, "A", 59.849999999999994m)], mode: "pix"), CancellationToken.None);
            Assert.Equal("7499", updated!.NfeNumber);
        }

        Assert.Equal(1.5m, (await ProductAsync(world)).Stock);
    }

    // ---------------------------------------------------------------- Vendas, devolução e perda

    [DockerFact]
    public async Task Venda_com_lote_escolhido_sai_pelo_custo_medio()
    {
        var world = await SeedAsync();
        await BuyAsync(world, 10m, 30m, "7501", expiryDays: 10);
        await BuyAsync(world, 10m, 40m, "7502", expiryDays: 90);

        Guid lotA;
        await using (var db = fixture.CreateContext())
        {
            lotA = await db.StockBatches.Where(b => b.ProductId == world.Product.Id && b.UnitCost == 30m).Select(b => b.Id).SingleAsync();
        }
        var sale = await SellAsync(world, 10m, lotId: lotA);

        await using var check = fixture.CreateContext();
        var item = await check.SaleItems.SingleAsync(i => i.SaleRecord!.SaleId == sale.SaleId);
        Assert.Equal(35m, item.UnitCost);
        Assert.Equal(0m, (await check.StockBatches.SingleAsync(b => b.Id == lotA)).AvailableKg);
    }

    [DockerFact]
    public async Task Devolucao_em_tres_partes_fecha_exatamente_o_valor_pago()
    {
        var world = await SeedAsync(stock: 10, cost: 20, price: 39.90m);
        // 1,5 kg × 39,90 = 59,85, desconto 0,85 → total 59,00. Cada terço arredondado dá 19,67 (3 × 19,67 = 59,01).
        FinalizeSaleResult sale;
        await using (var db = fixture.CreateContext())
        {
            var request = new FinalizeSaleRequest(
                59.00m, "dinheiro", null, null, null, null, 0m, 59.00m,
                [new PosSaleItem(world.Product.Name, 1.5m, "kg", 39.90m, ProductId: world.Product.Id)], Discount: 0.85m);
            sale = await new PosService(db, world.User, new AuditRecorder(db, world.User), new AllowAllPermissions())
                .FinalizeSaleAsync(request, CancellationToken.None);
        }

        Guid itemId;
        await using (var db = fixture.CreateContext())
        {
            itemId = await db.SaleItems.Where(i => i.SaleRecord!.SaleId == sale.SaleId).Select(i => i.Id).SingleAsync();
        }

        for (var i = 0; i < 3; i++)
        {
            await using var db = fixture.CreateContext();
            await new SaleService(db, world.User, new AuditRecorder(db, world.User)).ReturnItemsAsync(
                sale.SaleId, new ReturnSaleRequest("cliente desistiu", [new ReturnSaleLine(itemId, 0.5m, true)], null), CancellationToken.None);
        }

        await using var check = fixture.CreateContext();
        var record = await check.SaleRecords.SingleAsync(s => s.SaleId == sale.SaleId);
        var returns = await check.SaleReturns.Where(r => r.SaleRecordId == record.Id).ToListAsync();
        Assert.Equal(3, returns.Count);
        Assert.Equal(59.00m, returns.Sum(r => r.RefundAmount));
        Assert.Equal(record.NetAmount, returns.Sum(r => r.NetRevenueReturned));
    }

    [DockerFact]
    public async Task Perda_sem_lote_escolhido_sai_primeiro_do_lote_vencido()
    {
        var world = await SeedAsync();
        await using (var db = fixture.CreateContext())
        {
            db.StockBatches.AddRange(
                new StockBatch
                {
                    CompanyId = world.User.CompanyId, ProductId = world.Product.Id, ProductName = "Picanha", Sku = "x", LotNumber = "VENCIDO",
                    AvailableKg = 4, UnitCost = 40, Unit = "kg", EntryDate = Today.AddDays(-20), ExpiryDate = Today.AddDays(-2), Status = "vencido",
                },
                new StockBatch
                {
                    CompanyId = world.User.CompanyId, ProductId = world.Product.Id, ProductName = "Picanha", Sku = "x", LotNumber = "BOM",
                    AvailableKg = 6, UnitCost = 40, Unit = "kg", EntryDate = Today.AddDays(-1), ExpiryDate = Today.AddDays(30), Status = "novo",
                });
            var product = await db.Products.SingleAsync(p => p.Id == world.Product.Id);
            product.Stock = 10;
            product.CostPrice = 40;
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext())
        {
            await new StockLossService(db, world.User, new AuditRecorder(db, world.User)).CreateAsync(
                new CreateStockLossRequest(world.Product.Id, 4m, null, "vencimento", null, Today, null), CancellationToken.None);
        }

        await using var check = fixture.CreateContext();
        var lots = await check.StockBatches.Where(b => b.ProductId == world.Product.Id).ToDictionaryAsync(b => b.LotNumber, b => b.AvailableKg);
        Assert.Equal(0m, lots["VENCIDO"]);
        Assert.Equal(6m, lots["BOM"]);
    }

    // ---------------------------------------------------------------- Resultado

    [DockerFact]
    public async Task Folha_so_entra_nos_meses_entre_admissao_e_saida()
    {
        var world = await SeedAsync();
        var thisMonth = new DateOnly(Today.Year, Today.Month, 1);
        await using (var db = fixture.CreateContext())
        {
            db.Employees.AddRange(
                new Employee
                {
                    CompanyId = world.User.CompanyId, Name = "Novo", Email = $"novo-{Guid.NewGuid():N}@gcstock.test", PasswordHash = "x",
                    Salary = 2000, HiredAt = thisMonth.AddMonths(-1),
                },
                new Employee
                {
                    CompanyId = world.User.CompanyId, Name = "Saiu", Email = $"saiu-{Guid.NewGuid():N}@gcstock.test", PasswordHash = "x",
                    Salary = 1000, HiredAt = thisMonth.AddMonths(-6), TerminatedAt = thisMonth.AddMonths(-4).AddDays(10), Active = false,
                });
            await db.SaveChangesAsync();
        }

        await using var check = fixture.CreateContext();
        var service = new FinancialSummaryService(check, world.User);
        async Task<decimal> PayrollOf(DateOnly month) => (await service.GetAsync(month, month.AddMonths(1).AddDays(-1), CancellationToken.None)).Payroll;

        Assert.Equal(0m, await PayrollOf(thisMonth.AddMonths(-7)));    // antes de todos
        Assert.Equal(1000m, await PayrollOf(thisMonth.AddMonths(-5)));  // só quem saiu depois
        Assert.Equal(1000m, await PayrollOf(thisMonth.AddMonths(-4)));  // mês da saída ainda conta
        Assert.Equal(0m, await PayrollOf(thisMonth.AddMonths(-3)));
        Assert.Equal(2000m, await PayrollOf(thisMonth.AddMonths(-1)));  // mês da admissão
        Assert.Equal(0m, await PayrollOf(thisMonth.AddMonths(1)));      // mês futuro ainda não aconteceu
    }

    [DockerFact]
    public async Task Frete_da_compra_entra_como_despesa_no_resultado()
    {
        var world = await SeedAsync();
        await using (var db = fixture.CreateContext())
        {
            await Purchases(db, world.User).SaveAsync(Request("7601", [Item(world, 10m, 20m, "A")], shipping: 150m), CancellationToken.None);
        }

        await using var check = fixture.CreateContext();
        var summary = await new FinancialSummaryService(check, world.User).GetAsync(Today, Today, CancellationToken.None);
        Assert.Equal(150m, summary.OperatingExpenses);
        Assert.Equal(-150m - summary.Payroll, summary.NetResult);
    }
}
