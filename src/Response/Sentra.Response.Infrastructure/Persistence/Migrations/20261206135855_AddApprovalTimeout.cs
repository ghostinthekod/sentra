using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sentra.Response.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalTimeout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "approval_deadline",
                schema: "response",
                table: "response_actions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "response",
                table: "response_actions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "approval_time_limit",
                schema: "response",
                table: "guardrail_policies",
                type: "interval",
                nullable: false,
                defaultValue: new TimeSpan(0, 1, 0, 0, 0));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "approval_deadline",
                schema: "response",
                table: "response_actions");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "response",
                table: "response_actions");

            migrationBuilder.DropColumn(
                name: "approval_time_limit",
                schema: "response",
                table: "guardrail_policies");
        }
    }
}
