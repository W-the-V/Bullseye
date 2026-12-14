using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bullseye.Web.Data.Migrations
{
    /// <summary>For finding the orders of an address whatever its case. EF cannot describe an index on an expression.</summary>
    public partial class IndexOrderEmail : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("""CREATE INDEX "IX_Orders_Email_Lower" ON "Orders" (lower("Email"));""");

        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("""DROP INDEX "IX_Orders_Email_Lower";""");
    }
}
