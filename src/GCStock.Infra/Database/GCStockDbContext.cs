using GCStock.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace GCStock.Infra.Database;

public class GCStockDbContext(DbContextOptions<GCStockDbContext> options) : DbContext(options)
{
    public DbSet<Administrator> Administrators => Set<Administrator>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<Kit> Kits => Set<Kit>();
    public DbSet<KitComponent> KitComponents => Set<KitComponent>();

    public DbSet<StockBatch> StockBatches => Set<StockBatch>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<StockLoss> StockLosses => Set<StockLoss>();
    public DbSet<StockLossLot> StockLossLots => Set<StockLossLot>();

    public DbSet<PurchaseEntry> PurchaseEntries => Set<PurchaseEntry>();
    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();
    public DbSet<PurchaseRefund> PurchaseRefunds => Set<PurchaseRefund>();
    public DbSet<ProductCostHistory> ProductCostHistories => Set<ProductCostHistory>();
    public DbSet<KitCostHistory> KitCostHistories => Set<KitCostHistory>();

    public DbSet<AccountsPayable> AccountsPayables => Set<AccountsPayable>();
    public DbSet<CapitalContribution> CapitalContributions => Set<CapitalContribution>();
    public DbSet<CashRegister> CashRegisters => Set<CashRegister>();
    public DbSet<CashRegisterSession> CashRegisterSessions => Set<CashRegisterSession>();
    public DbSet<CashRegisterMovement> CashRegisterMovements => Set<CashRegisterMovement>();
    public DbSet<AccountsReceivable> AccountsReceivables => Set<AccountsReceivable>();
    public DbSet<PaymentFeeSetting> PaymentFeeSettings => Set<PaymentFeeSetting>();
    public DbSet<CardSettlement> CardSettlements => Set<CardSettlement>();
    public DbSet<AlertSetting> AlertSettings => Set<AlertSetting>();

    public DbSet<Client> Clients => Set<Client>();
    public DbSet<SaleRecord> SaleRecords => Set<SaleRecord>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();
    public DbSet<SaleItemLot> SaleItemLots => Set<SaleItemLot>();
    public DbSet<SaleReturn> SaleReturns => Set<SaleReturn>();
    public DbSet<SaleReturnItem> SaleReturnItems => Set<SaleReturnItem>();

    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // O PostgreSQL (timestamptz) só aceita DateTime com Kind=Utc. Datas vindas do front sem fuso
        // (Kind=Unspecified) são tratadas como UTC; as locais são convertidas.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        const string moneyType = "decimal(18,2)";
        // Custo unitário (por kg/un): 4 casas, para o custo médio não acumular erro de arredondamento a cada compra.
        const string unitCostType = "decimal(18,4)";
        const string qtyType = "decimal(18,3)";
        const string percentType = "decimal(9,4)";

        modelBuilder.Entity<Administrator>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
        });

        modelBuilder.Entity<Company>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Owner).WithMany(a => a.Companies).HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.CorporateName).HasMaxLength(250).IsRequired();
            e.Property(x => x.TradeName).HasMaxLength(250).IsRequired();
        });

        modelBuilder.Entity<Employee>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Email).IsUnique();
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.Salary).HasColumnType(moneyType);
            e.Property(x => x.Permissions).HasColumnType("text[]").HasDefaultValueSql("'{}'");
        });

        modelBuilder.Entity<Branch>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.HasIndex(x => new { x.CompanyId, x.Sku });
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.Stock).HasColumnType(qtyType);
            e.Property(x => x.MinStock).HasColumnType(qtyType);
            e.Property(x => x.CostPrice).HasColumnType(unitCostType);
            e.Property(x => x.MarkupPercent).HasColumnType("decimal(7,2)");
            e.Property(x => x.SellingPrice).HasColumnType(moneyType);
        });

        modelBuilder.Entity<ProductCategory>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Icon).HasMaxLength(60);
            e.HasIndex(x => new { x.CompanyId, x.Name }).IsUnique();
        });

        modelBuilder.Entity<Kit>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.HasMany(x => x.Components).WithOne(c => c.Kit).HasForeignKey(c => c.KitId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.SuggestedPrice).HasColumnType(moneyType);
            e.Property(x => x.CostPrice).HasColumnType(moneyType);
            e.Property(x => x.MarginPercent).HasColumnType(percentType);
            e.Property(x => x.MinMarginPercent).HasColumnType(percentType);
            e.Property(x => x.TotalWeightKg).HasColumnType(qtyType);
            e.Property(x => x.StockAvailable).HasColumnType(qtyType);
        });

        modelBuilder.Entity<KitComponent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Quantity).HasColumnType(qtyType);
            e.Property(x => x.UnitCost).HasColumnType(unitCostType);
            e.Property(x => x.Subtotal).HasColumnType(moneyType);
            e.Property(x => x.AvailableStock).HasColumnType(qtyType);
        });

        modelBuilder.Entity<StockBatch>(e =>
        {
            e.HasIndex(x => new { x.CompanyId, x.ProductId });
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.AvailableKg).HasColumnType(qtyType);
            e.Property(x => x.UnitCost).HasColumnType(unitCostType);
        });

        modelBuilder.Entity<StockMovement>(e =>
        {
            e.HasIndex(x => new { x.CompanyId, x.Timestamp });
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.AmountKg).HasColumnType(qtyType);
        });

        modelBuilder.Entity<CashRegister>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.Name).HasMaxLength(60);
            e.HasMany(x => x.Sessions).WithOne(s => s.CashRegister).HasForeignKey(s => s.CashRegisterId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CashRegisterSession>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.CompanyId, x.OpenedAt });
            // Um turno aberto por caixa (gaveta).
            e.HasIndex(x => x.CashRegisterId).IsUnique().HasFilter("\"Status\" = 'aberto'").HasDatabaseName("IX_CashRegisterSessions_OneOpenPerRegister");
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.OpenedBy).HasMaxLength(200);
            e.Property(x => x.ClosedBy).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.Property(x => x.OpeningAmount).HasColumnType(moneyType);
            e.Property(x => x.ExpectedAmount).HasColumnType(moneyType);
            e.Property(x => x.CountedAmount).HasColumnType(moneyType);
            e.HasMany(x => x.Movements).WithOne(m => m.Session).HasForeignKey(m => m.SessionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CashRegisterMovement>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SessionId);
            e.Property(x => x.Kind).HasMaxLength(30);
            e.Property(x => x.Reason).HasMaxLength(300);
            e.Property(x => x.CreatedBy).HasMaxLength(200);
            e.Property(x => x.Amount).HasColumnType(moneyType);
        });

        modelBuilder.Entity<CapitalContribution>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.CompanyId, x.Date });
            e.Property(x => x.Amount).HasColumnType(moneyType);
        });

        modelBuilder.Entity<StockLoss>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.CompanyId, x.Date });
            e.Property(x => x.Qty).HasColumnType(qtyType);
            e.Property(x => x.UnitCost).HasColumnType(unitCostType);
            e.Property(x => x.TotalCost).HasColumnType(moneyType);
            e.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("ativa");
        });

        modelBuilder.Entity<StockLossLot>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.StockLoss).WithMany(l => l.Lots).HasForeignKey(x => x.StockLossId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.StockLossId);
            e.Property(x => x.Qty).HasColumnType(qtyType);
        });

        modelBuilder.Entity<PurchaseEntry>(e =>
        {
            e.HasIndex(x => new { x.CompanyId, x.EntryDate });
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            // Apoia a checagem de nota duplicada (empresa + número da nota); a unicidade em si é garantida no serviço.
            e.HasIndex(x => new { x.CompanyId, x.NfeNumber });
            e.HasMany(x => x.Items).WithOne(i => i.PurchaseEntry).HasForeignKey(i => i.PurchaseEntryId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Refunds).WithOne(r => r.PurchaseEntry).HasForeignKey(r => r.PurchaseEntryId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.TotalWeightKg).HasColumnType(qtyType);
            e.Property(x => x.TotalAmount).HasColumnType(moneyType);
            e.Property(x => x.ShippingCost).HasColumnType(moneyType);
            // Compras anteriores à coluna ficam como não canceladas.
            e.Property(x => x.IsDeleted).HasDefaultValue(false);
        });

        modelBuilder.Entity<PurchaseRefund>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.Amount).HasColumnType(moneyType);
        });

        modelBuilder.Entity<SaleReturn>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CompanyId, x.Date });
            e.HasIndex(x => x.CashRegisterSessionId);
            e.HasOne(x => x.SaleRecord).WithMany().HasForeignKey(x => x.SaleRecordId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Items).WithOne(i => i.SaleReturn).HasForeignKey(i => i.SaleReturnId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.RefundAmount).HasColumnType(moneyType);
            e.Property(x => x.ReceivableAbated).HasColumnType(moneyType);
            e.Property(x => x.CashRefundAmount).HasColumnType(moneyType);
            e.Property(x => x.NetRevenueReturned).HasColumnType(moneyType);
            e.Property(x => x.CostReturned).HasColumnType(moneyType);
        });

        modelBuilder.Entity<SaleReturnItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SaleItemId);
            e.Property(x => x.Qty).HasColumnType(qtyType);
            e.Property(x => x.RefundAmount).HasColumnType(moneyType);
        });

        modelBuilder.Entity<KitCostHistory>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CompanyId, x.KitId, x.CreatedAt });
            e.Property(x => x.PreviousCost).HasColumnType(moneyType);
            e.Property(x => x.NewCost).HasColumnType(moneyType);
            e.Property(x => x.SuggestedPrice).HasColumnType(moneyType);
            e.Property(x => x.PreviousMarginPercent).HasColumnType(percentType);
            e.Property(x => x.NewMarginPercent).HasColumnType(percentType);
        });

        modelBuilder.Entity<ProductCostHistory>(e =>
        {
            e.Property(x => x.PreviousSellingPrice).HasColumnType(moneyType);
            e.Property(x => x.NewSellingPrice).HasColumnType(moneyType);
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CompanyId, x.ProductId, x.CreatedAt });
            e.Property(x => x.PreviousCost).HasColumnType(unitCostType);
            e.Property(x => x.NewCost).HasColumnType(unitCostType);
        });

        modelBuilder.Entity<PurchaseItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Quantity).HasColumnType(qtyType);
            e.Property(x => x.UnitCost).HasColumnType(unitCostType);
            e.Property(x => x.Subtotal).HasColumnType(moneyType);
        });

        modelBuilder.Entity<AccountsPayable>(e =>
        {
            e.HasIndex(x => new { x.CompanyId, x.Status });
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.Amount).HasColumnType(moneyType);
        });

        modelBuilder.Entity<AccountsReceivable>(e =>
        {
            e.HasIndex(x => new { x.CompanyId, x.Status });
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.GrossAmount).HasColumnType(moneyType);
            e.Property(x => x.FeeRetention).HasColumnType(moneyType);
            e.Property(x => x.NetAmount).HasColumnType(moneyType);
            e.HasIndex(x => new { x.CompanyId, x.SaleId });
            e.Property(x => x.AnticipationFee).HasColumnType(moneyType).HasDefaultValue(0m);
            // Títulos anteriores ao parcelamento contam como parcela única.
            e.Property(x => x.InstallmentNumber).HasDefaultValue(1);
            e.Property(x => x.InstallmentCount).HasDefaultValue(1);
        });

        modelBuilder.Entity<PaymentFeeSetting>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.FeePercent).HasColumnType(percentType);
            e.Property(x => x.FixedFee).HasColumnType(moneyType);
            e.Property(x => x.AnticipationFeePercent).HasColumnType(percentType).HasDefaultValue(2.5m);
        });

        modelBuilder.Entity<CardSettlement>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.GrossAmount).HasColumnType(moneyType);
            e.Property(x => x.MdrFeeAmount).HasColumnType(moneyType);
            e.Property(x => x.NetAmount).HasColumnType(moneyType);
            e.Property(x => x.AnticipatedFee).HasColumnType(moneyType);
        });

        modelBuilder.Entity<AlertSetting>(e =>
        {
            e.HasKey(x => x.CompanyId);
            e.Property(x => x.MinKitMarginPercent).HasColumnType(percentType).HasDefaultValue(30m);
            e.Property(x => x.MonthlyRevenueGoal).HasColumnType(moneyType).HasDefaultValue(3000m);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Recipients)
                .HasConversion(
                    v => string.Join('|', v),
                    v => v.Length == 0 ? new List<string>() : v.Split('|', StringSplitOptions.RemoveEmptyEntries).ToList(),
                    new ValueComparer<List<string>>(
                        (a, b) => (a ?? new()).SequenceEqual(b ?? new()),
                        v => v.Aggregate(0, (hash, s) => HashCode.Combine(hash, s.GetHashCode())),
                        v => v.ToList()))
                .HasColumnType("text");
        });

        modelBuilder.Entity<Client>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.CreditLimit).HasColumnType(moneyType);
            e.Property(x => x.TotalSpent).HasColumnType(moneyType);
        });

        modelBuilder.Entity<SaleRecord>(e =>
        {
            // Consultas por período (histórico, caixa, DRE, painel) e número da venda único por empresa (só os gerados pelo sistema, VEN-...;
            // os antigos eram aleatórios e podem se repetir).
            e.HasIndex(x => new { x.CompanyId, x.Timestamp });
            // Vendas e cancelamentos de cada caixa do dia.
            e.HasIndex(x => x.CashRegisterSessionId);
            e.HasIndex(x => x.CancelCashRegisterSessionId);
            e.HasIndex(x => new { x.CompanyId, x.ReceiptNumber }).IsUnique().HasFilter("\"ReceiptNumber\" LIKE 'VEN-%'");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
            e.Property(x => x.Total).HasColumnType(moneyType);
            e.Property(x => x.NetAmount).HasColumnType(moneyType);
            e.Property(x => x.FeeAmount).HasColumnType(moneyType);
            e.Property(x => x.DiscountAmount).HasColumnType(moneyType);
            e.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("concluida");
            e.HasIndex(x => x.SaleId);
        });

        modelBuilder.Entity<SaleItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.SaleRecord).WithMany(r => r.Items).HasForeignKey(x => x.SaleRecordId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.SaleRecordId);
            e.Property(x => x.Qty).HasColumnType(qtyType);
            e.Property(x => x.UnitPrice).HasColumnType(moneyType);
            e.Property(x => x.Subtotal).HasColumnType(moneyType);
            e.Property(x => x.UnitCost).HasColumnType(unitCostType);
            e.Property(x => x.TotalCost).HasColumnType(moneyType);
        });

        modelBuilder.Entity<SaleItemLot>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.SaleItem).WithMany(i => i.Lots).HasForeignKey(x => x.SaleItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.SaleItemId);
            e.Property(x => x.Qty).HasColumnType(qtyType);
        });

        modelBuilder.Entity<AuditLogEntry>(e =>
        {
            e.HasIndex(x => new { x.CompanyId, x.Timestamp });
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.CompanyId);
        });
    }
}

internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
