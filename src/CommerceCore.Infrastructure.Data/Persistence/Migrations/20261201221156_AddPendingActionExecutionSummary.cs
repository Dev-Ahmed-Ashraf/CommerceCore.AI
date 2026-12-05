using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommerceCore.Infrastructure.Data.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPendingActionExecutionSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExecutionSummary",
                table: "PendingAgentActions",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExecutionSummary",
                table: "PendingAgentActions");
        }
    }
}
