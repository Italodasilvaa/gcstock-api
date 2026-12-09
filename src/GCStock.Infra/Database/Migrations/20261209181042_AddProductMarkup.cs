using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GCStock.Infra.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddProductMarkup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "MarkupPercent",
                table: "Products",
                type: "numeric(7,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "NewSellingPrice",
                table: "ProductCostHistories",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PreviousSellingPrice",
                table: "ProductCostHistories",
                type: "numeric(18,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MarkupPercent",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "NewSellingPrice",
                table: "ProductCostHistories");

            migrationBuilder.DropColumn(
                name: "PreviousSellingPrice",
                table: "ProductCostHistories");
        }
    }
}
