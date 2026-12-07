using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentra.Incidents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWhoDecided : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "decided_by",
                schema: "incidents",
                table: "incidents",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "decided_by",
                schema: "incidents",
                table: "incidents");
        }
    }
}
