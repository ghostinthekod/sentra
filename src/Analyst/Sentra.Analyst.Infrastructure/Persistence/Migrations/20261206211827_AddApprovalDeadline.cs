using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentra.Analyst.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalDeadline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approval_deadline",
                schema: "analyst",
                table: "held_response_actions",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "approval_deadline",
                schema: "analyst",
                table: "held_response_actions");
        }
    }
}
