using GCStock.Infra.Database;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GCStock.Infra.Database.Migrations
{
    /// <summary>
    /// Só dados: o frete passa a fazer parte do valor da compra. A conta a pagar de cada compra com frete já lançada
    /// passa a valer itens + frete (o modelo não muda, por isso não há alteração no snapshot).
    /// </summary>
    [DbContext(typeof(GCStockDbContext))]
    [Migration("20261203120000_IncludeShippingInPurchasePayables")]
    public partial class IncludeShippingInPurchasePayables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE ""AccountsPayables"" AS ap
                SET ""Amount"" = p.""TotalAmount"" + p.""ShippingCost""
                FROM ""PurchaseEntries"" AS p
                WHERE ap.""PurchaseEntryId"" = p.""Id"" AND p.""ShippingCost"" > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                UPDATE ""AccountsPayables"" AS ap
                SET ""Amount"" = p.""TotalAmount""
                FROM ""PurchaseEntries"" AS p
                WHERE ap.""PurchaseEntryId"" = p.""Id"" AND p.""ShippingCost"" > 0;");
        }
    }
}
