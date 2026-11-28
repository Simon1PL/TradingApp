using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TradingApp.Persistence.Migrations.InstrumentsPriceHistoryDb
{
    /// <inheritdoc />
    public partial class initPriceHistoryDB : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InstrumentsPriceHistory",
                columns: table => new
                {
                    InstrumentId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Date = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    Ticker = table.Column<string>(type: "TEXT", nullable: false),
                    Volume = table.Column<long>(type: "INTEGER", nullable: false),
                    MaxPrice = table.Column<double>(type: "REAL", nullable: false),
                    MinPrice = table.Column<double>(type: "REAL", nullable: false),
                    StartPrice = table.Column<double>(type: "REAL", nullable: false),
                    EndPrice = table.Column<double>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstrumentsPriceHistory", x => new { x.InstrumentId, x.Date });
                });

            migrationBuilder.CreateIndex(
                name: "IX_InstrumentsPriceHistory_Date",
                table: "InstrumentsPriceHistory",
                column: "Date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InstrumentsPriceHistory");
        }
    }
}
