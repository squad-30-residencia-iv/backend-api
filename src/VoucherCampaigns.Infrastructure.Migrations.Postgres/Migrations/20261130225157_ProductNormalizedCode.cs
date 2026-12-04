using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VoucherCampaigns.Infrastructure.Migrations.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class ProductNormalizedCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "normalized_code",
                table: "products",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            // Produtos já cadastrados (spec GH-071, PERF-04, D-4); os novos são preenchidos pela entidade.
            migrationBuilder.Sql("UPDATE products SET normalized_code = UPPER(code);");

            migrationBuilder.CreateIndex(
                name: "ix_products_normalized_code",
                table: "products",
                column: "normalized_code");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_products_normalized_code",
                table: "products");

            migrationBuilder.DropColumn(
                name: "normalized_code",
                table: "products");
        }
    }
}
