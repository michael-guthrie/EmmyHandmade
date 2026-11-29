using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AssetManager.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BatchProduct",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BatchProduct", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MiscellaneousExpense",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DateOfExpense = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MiscellaneousExpense", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Order",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Source = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    OrderNumber = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    Link = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    Tax = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true),
                    Shipping = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true),
                    Discount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true),
                    DatePlaced = table.Column<DateTime>(type: "TEXT", nullable: false),
                    DateReceived = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Order", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OutRecord",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Date = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    TotalSale = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutRecord", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UnitOfMeasure",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    UnitType = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UnitOfMeasure", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Batch",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProductId = table.Column<int>(type: "INTEGER", nullable: false),
                    BatchDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    Cost = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true),
                    UnitsProduced = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Batch", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Batch_BatchProduct_ProductId",
                        column: x => x.ProductId,
                        principalTable: "BatchProduct",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OutRecordProduct",
                columns: table => new
                {
                    OutRecordId = table.Column<int>(type: "INTEGER", nullable: false),
                    BatchProductId = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutRecordProduct", x => new { x.OutRecordId, x.BatchProductId });
                    table.ForeignKey(
                        name: "FK_OutRecordProduct_BatchProduct_BatchProductId",
                        column: x => x.BatchProductId,
                        principalTable: "BatchProduct",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutRecordProduct_OutRecord_OutRecordId",
                        column: x => x.OutRecordId,
                        principalTable: "OutRecord",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "InventoryItem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    UnitOfMeasureId = table.Column<int>(type: "INTEGER", nullable: false),
                    AlternateUnitOfMeasureFactor = table.Column<decimal>(type: "TEXT", precision: 18, scale: 10, nullable: true),
                    AlternateUnitOfMeasureId = table.Column<int>(type: "INTEGER", nullable: true),
                    IsPercentBatchOil = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryItem_UnitOfMeasure_AlternateUnitOfMeasureId",
                        column: x => x.AlternateUnitOfMeasureId,
                        principalTable: "UnitOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InventoryItem_UnitOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UnitConversion",
                columns: table => new
                {
                    UnitFromId = table.Column<int>(type: "INTEGER", nullable: false),
                    UnitToId = table.Column<int>(type: "INTEGER", nullable: false),
                    Factor = table.Column<decimal>(type: "TEXT", precision: 18, scale: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UnitConversion", x => new { x.UnitFromId, x.UnitToId });
                    table.ForeignKey(
                        name: "FK_UnitConversion_UnitOfMeasure_UnitFromId",
                        column: x => x.UnitFromId,
                        principalTable: "UnitOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UnitConversion_UnitOfMeasure_UnitToId",
                        column: x => x.UnitToId,
                        principalTable: "UnitOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BatchItem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BatchId = table.Column<int>(type: "INTEGER", nullable: false),
                    InventoryItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 8, nullable: false),
                    UnitOfMeasureId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BatchItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BatchItem_Batch_BatchId",
                        column: x => x.BatchId,
                        principalTable: "Batch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BatchItem_InventoryItem_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BatchItem_UnitOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BatchLossItem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BatchId = table.Column<int>(type: "INTEGER", nullable: false),
                    InventoryItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 8, nullable: false),
                    UnitOfMeasureId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BatchLossItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BatchLossItem_Batch_BatchId",
                        column: x => x.BatchId,
                        principalTable: "Batch",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BatchLossItem_InventoryItem_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BatchLossItem_UnitOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrderItem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OrderId = table.Column<int>(type: "INTEGER", nullable: false),
                    InventoryItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    UnitOfMeasureId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderItem_InventoryItem_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrderItem_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrderItem_UnitOfMeasure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "UnitOfMeasure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OutRecordMaterial",
                columns: table => new
                {
                    OutRecordId = table.Column<int>(type: "INTEGER", nullable: false),
                    InventoryItemId = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutRecordMaterial", x => new { x.OutRecordId, x.InventoryItemId });
                    table.ForeignKey(
                        name: "FK_OutRecordMaterial_InventoryItem_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutRecordMaterial_OutRecord_OutRecordId",
                        column: x => x.OutRecordId,
                        principalTable: "OutRecord",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Batch_BatchDate",
                table: "Batch",
                column: "BatchDate");

            migrationBuilder.CreateIndex(
                name: "IX_Batch_ProductId",
                table: "Batch",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_BatchItem_BatchId",
                table: "BatchItem",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_BatchItem_InventoryItemId",
                table: "BatchItem",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_BatchItem_UnitOfMeasureId",
                table: "BatchItem",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_BatchLossItem_BatchId",
                table: "BatchLossItem",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_BatchLossItem_InventoryItemId",
                table: "BatchLossItem",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_BatchLossItem_UnitOfMeasureId",
                table: "BatchLossItem",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_BatchProduct_Name",
                table: "BatchProduct",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItem_AlternateUnitOfMeasureId",
                table: "InventoryItem",
                column: "AlternateUnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItem_Name",
                table: "InventoryItem",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItem_UnitOfMeasureId",
                table: "InventoryItem",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_MiscellaneousExpense_DateOfExpense",
                table: "MiscellaneousExpense",
                column: "DateOfExpense");

            migrationBuilder.CreateIndex(
                name: "IX_Order_DatePlaced",
                table: "Order",
                column: "DatePlaced");

            migrationBuilder.CreateIndex(
                name: "IX_Order_DateReceived",
                table: "Order",
                column: "DateReceived");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItem_InventoryItemId",
                table: "OrderItem",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItem_OrderId",
                table: "OrderItem",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItem_UnitOfMeasureId",
                table: "OrderItem",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_OutRecord_Date",
                table: "OutRecord",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "IX_OutRecordMaterial_InventoryItemId",
                table: "OutRecordMaterial",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_OutRecordProduct_BatchProductId",
                table: "OutRecordProduct",
                column: "BatchProductId");

            migrationBuilder.CreateIndex(
                name: "IX_UnitConversion_UnitToId",
                table: "UnitConversion",
                column: "UnitToId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BatchItem");

            migrationBuilder.DropTable(
                name: "BatchLossItem");

            migrationBuilder.DropTable(
                name: "MiscellaneousExpense");

            migrationBuilder.DropTable(
                name: "OrderItem");

            migrationBuilder.DropTable(
                name: "OutRecordMaterial");

            migrationBuilder.DropTable(
                name: "OutRecordProduct");

            migrationBuilder.DropTable(
                name: "UnitConversion");

            migrationBuilder.DropTable(
                name: "Batch");

            migrationBuilder.DropTable(
                name: "Order");

            migrationBuilder.DropTable(
                name: "InventoryItem");

            migrationBuilder.DropTable(
                name: "OutRecord");

            migrationBuilder.DropTable(
                name: "BatchProduct");

            migrationBuilder.DropTable(
                name: "UnitOfMeasure");
        }
    }
}
