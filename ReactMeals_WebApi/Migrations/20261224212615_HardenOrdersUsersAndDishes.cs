using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReactMeals_WebApi.Migrations
{
    /// <inheritdoc />
    public partial class HardenOrdersUsersAndDishes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Tokens");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "Users",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "IdempotencyKey",
                table: "Orders",
                type: "uniqueidentifier",
                nullable: true);

            // From now on every dish needs its own name. Clean up the names first.
            // If two are still the same, stop here and change nothing.
            migrationBuilder.Sql("UPDATE Dishes SET Dish_name = LTRIM(RTRIM(Dish_name));");
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM Dishes WHERE Dish_name IS NOT NULL GROUP BY Dish_name HAVING COUNT(*) > 1)
                    THROW 50001, 'Two or more dishes have the same name. Rename or delete them, then run the migration again.', 1;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Dish_name",
                table: "Dishes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            // We need EXEC for generated scripts. The new column is added in the same batch,
            // and without EXEC SQL Server can't see it yet.
            migrationBuilder.Sql("""
                EXEC(N'CREATE UNIQUE INDEX [IX_Orders_UserId_IdempotencyKey] ON [Orders] ([UserId], [IdempotencyKey])
                    WHERE [UserId] IS NOT NULL AND [IdempotencyKey] IS NOT NULL;');
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Dishes_Dish_name",
                table: "Dishes",
                column: "Dish_name",
                unique: true,
                filter: "[Dish_name] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_UserId_IdempotencyKey",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Dishes_Dish_name",
                table: "Dishes");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "Orders");

            migrationBuilder.AlterColumn<string>(
                name: "Dish_name",
                table: "Dishes",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "Tokens",
                columns: table => new
                {
                    TokenId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExpiryDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TokenType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TokenValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tokens", x => x.TokenId);
                });
        }
    }
}
