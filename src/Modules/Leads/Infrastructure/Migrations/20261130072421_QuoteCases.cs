using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GardenBuilder.Modules.Leads.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class QuoteCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "leads");

            migrationBuilder.CreateTable(
                name: "quote_cases",
                schema: "leads",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    garden_id = table.Column<Guid>(type: "uuid", nullable: false),
                    design_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    contact = table.Column<string>(type: "jsonb", nullable: false),
                    seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_cases", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "quote_case_events",
                schema: "leads",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    staff_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_number = table.Column<int>(type: "integer", nullable: true),
                    from = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    to = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_case_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_quote_case_events_quote_cases_case_id",
                        column: x => x.case_id,
                        principalSchema: "leads",
                        principalTable: "quote_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quote_requests",
                schema: "leads",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    design_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    design_version_number = table.Column<int>(type: "integer", nullable: false),
                    design_revision = table.Column<int>(type: "integer", nullable: false),
                    price = table.Column<string>(type: "jsonb", nullable: false),
                    contact = table.Column<string>(type: "jsonb", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_requests", x => x.id);
                    table.ForeignKey(
                        name: "fk_quote_requests_quote_cases_case_id",
                        column: x => x.case_id,
                        principalSchema: "leads",
                        principalTable: "quote_cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_quote_case_events_case_id",
                schema: "leads",
                table: "quote_case_events",
                column: "case_id");

            migrationBuilder.CreateIndex(
                name: "ix_quote_cases_customer_id",
                schema: "leads",
                table: "quote_cases",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_quote_cases_design_id",
                schema: "leads",
                table: "quote_cases",
                column: "design_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quote_cases_updated_at",
                schema: "leads",
                table: "quote_cases",
                column: "updated_at");

            migrationBuilder.CreateIndex(
                name: "ix_quote_requests_case_id_number",
                schema: "leads",
                table: "quote_requests",
                columns: new[] { "case_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quote_requests_submitted_at",
                schema: "leads",
                table: "quote_requests",
                column: "submitted_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "quote_case_events",
                schema: "leads");

            migrationBuilder.DropTable(
                name: "quote_requests",
                schema: "leads");

            migrationBuilder.DropTable(
                name: "quote_cases",
                schema: "leads");
        }
    }
}
