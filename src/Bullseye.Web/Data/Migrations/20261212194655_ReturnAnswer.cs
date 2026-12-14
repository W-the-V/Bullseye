using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bullseye.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReturnAnswer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Answer",
                table: "ReturnRequests",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Answer",
                table: "ReturnRequests");
        }
    }
}
