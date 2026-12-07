using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookKiosk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPromotionV9ConditionalStacking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OrderAppliedPromotions",
                columns: table => new
                {
                    OrderAppliedPromotionId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    PromotionId = table.Column<int>(type: "int", nullable: true),
                    PromotionTypeAtTime = table.Column<int>(type: "int", nullable: false),
                    PromotionNameAtTime = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TierLevelAtTime = table.Column<int>(type: "int", nullable: true),
                    MinOrderValueAtTime = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    VoucherCodeAtTime = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderAppliedPromotions", x => x.OrderAppliedPromotionId);
                    table.ForeignKey(
                        name: "FK_OrderAppliedPromotions_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "OrderId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OrderAppliedPromotions_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "PromotionId",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderAppliedPromotions_OrderId_PromotionTypeAtTime",
                table: "OrderAppliedPromotions",
                columns: new[] { "OrderId", "PromotionTypeAtTime" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderAppliedPromotions_PromotionId",
                table: "OrderAppliedPromotions",
                column: "PromotionId");

            // Backfill only immutable values that were actually captured on the order.
            // Older rows missing type/name snapshots remain readable through legacy fields;
            // current promotion configuration is deliberately never used to invent history.
            migrationBuilder.Sql(
                """
                INSERT INTO [OrderAppliedPromotions]
                    ([OrderId], [PromotionId], [PromotionTypeAtTime], [PromotionNameAtTime],
                     [DiscountAmount], [TierLevelAtTime], [MinOrderValueAtTime], [VoucherCodeAtTime])
                SELECT o.[OrderId], o.[PromotionId], o.[PromotionTypeAtTime], o.[PromotionNameAtTime],
                       o.[DiscountAmount], o.[PromotionTierLevelAtTime], o.[PromotionMinOrderValueAtTime], o.[VoucherCodeAtTime]
                FROM [Orders] o
                WHERE o.[DiscountAmount] > 0
                  AND o.[PromotionTypeAtTime] IS NOT NULL
                  AND o.[PromotionNameAtTime] IS NOT NULL
                  AND NOT EXISTS (
                      SELECT 1 FROM [OrderAppliedPromotions] a
                      WHERE a.[OrderId] = o.[OrderId]
                        AND a.[PromotionTypeAtTime] = o.[PromotionTypeAtTime]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderAppliedPromotions");
        }
    }
}
