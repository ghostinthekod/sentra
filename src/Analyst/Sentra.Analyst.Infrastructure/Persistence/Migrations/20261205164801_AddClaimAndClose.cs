using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentra.Analyst.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClaimAndClose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "claimed_at",
                schema: "analyst",
                table: "escalations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "claimed_by",
                schema: "analyst",
                table: "escalations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "closed_at",
                schema: "analyst",
                table: "escalations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "outcome",
                schema: "analyst",
                table: "escalations",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "analyst",
                table: "escalations",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "claimed_at",
                schema: "analyst",
                table: "escalations");

            migrationBuilder.DropColumn(
                name: "claimed_by",
                schema: "analyst",
                table: "escalations");

            migrationBuilder.DropColumn(
                name: "closed_at",
                schema: "analyst",
                table: "escalations");

            migrationBuilder.DropColumn(
                name: "outcome",
                schema: "analyst",
                table: "escalations");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "analyst",
                table: "escalations");
        }
    }
}
