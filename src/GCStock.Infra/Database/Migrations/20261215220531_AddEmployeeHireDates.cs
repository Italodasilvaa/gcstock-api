using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GCStock.Infra.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeHireDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "HiredAt",
                table: "Employees",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<DateOnly>(
                name: "TerminatedAt",
                table: "Employees",
                type: "date",
                nullable: true);

            // Quem já existe: admissão = dia (Brasília) em que foi cadastrado. Quem está sem acesso entra como desligado no
            // mesmo dia (antes ninguém inativo contava na folha; o dono confere e ajusta as datas no cadastro).
            migrationBuilder.Sql(
                "UPDATE \"Employees\" SET \"HiredAt\" = (\"CreatedAt\" - interval '3 hours')::date;");
            migrationBuilder.Sql(
                "UPDATE \"Employees\" SET \"TerminatedAt\" = \"HiredAt\" WHERE NOT \"Active\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HiredAt",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "TerminatedAt",
                table: "Employees");
        }
    }
}
