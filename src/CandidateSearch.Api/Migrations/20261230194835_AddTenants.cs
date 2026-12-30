using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CandidateSearch.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTenants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    slug = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenants", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_tenants_slug",
                table: "tenants",
                column: "slug",
                unique: true);

            // The two tenants the data already uses (seed, benchmark generator):
            // ids 1 and 2 existed as plain numbers before this table did.
            migrationBuilder.InsertData(
                table: "tenants",
                columns: new[] { "id", "slug", "name" },
                values: new object[,] { { 1, "alpha", "Alpha" }, { 2, "beta", "Beta" } });

            // Any other tenant_id already present gets a placeholder tenant, so
            // the foreign key below can never fail on existing data.
            migrationBuilder.Sql("""
                INSERT INTO tenants (id, slug, name)
                SELECT DISTINCT tenant_id, 'tenant-' || tenant_id, 'Tenant ' || tenant_id
                FROM candidates
                ON CONFLICT (id) DO NOTHING;
                """);

            migrationBuilder.AddForeignKey(
                name: "fk_candidates_tenants",
                table: "candidates",
                column: "tenant_id",
                principalTable: "tenants",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_candidates_tenants",
                table: "candidates");

            migrationBuilder.DropTable(
                name: "tenants");
        }
    }
}
