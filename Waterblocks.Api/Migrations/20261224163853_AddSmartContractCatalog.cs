using System;
using System.Numerics;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Waterblocks.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSmartContractCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SmartContractPools",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    UnderlyingAssetId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ShareAssetId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SharePrice = table.Column<decimal>(type: "numeric(36,18)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmartContractPools", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SmartContractPools_Assets_ShareAssetId",
                        column: x => x.ShareAssetId,
                        principalTable: "Assets",
                        principalColumn: "AssetId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SmartContractPools_Assets_UnderlyingAssetId",
                        column: x => x.UnderlyingAssetId,
                        principalTable: "Assets",
                        principalColumn: "AssetId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TokenAllowances",
                columns: table => new
                {
                    VaultAccountId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    AssetId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SpenderAddress = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    Amount = table.Column<BigInteger>(type: "numeric(78,0)", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokenAllowances", x => new { x.VaultAccountId, x.AssetId, x.SpenderAddress });
                    table.ForeignKey(
                        name: "FK_TokenAllowances_VaultAccounts_VaultAccountId",
                        column: x => x.VaultAccountId,
                        principalTable: "VaultAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SmartContracts",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NativeAssetId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Address = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    PoolId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    IsPaused = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmartContracts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SmartContracts_SmartContractPools_PoolId",
                        column: x => x.PoolId,
                        principalTable: "SmartContractPools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SmartContractFunctions",
                columns: table => new
                {
                    SmartContractId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Selector = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Signature = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AmountSource = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AmountArgumentPath = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    AmountUnit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReceiverArgumentPath = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    OwnerArgumentPath = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmartContractFunctions", x => new { x.SmartContractId, x.Selector });
                    table.ForeignKey(
                        name: "FK_SmartContractFunctions_SmartContracts_SmartContractId",
                        column: x => x.SmartContractId,
                        principalTable: "SmartContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SmartContractPools_ShareAssetId",
                table: "SmartContractPools",
                column: "ShareAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_SmartContractPools_UnderlyingAssetId",
                table: "SmartContractPools",
                column: "UnderlyingAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_SmartContracts_NativeAssetId_Address",
                table: "SmartContracts",
                columns: new[] { "NativeAssetId", "Address" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SmartContracts_PoolId",
                table: "SmartContracts",
                column: "PoolId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SmartContractFunctions");

            migrationBuilder.DropTable(
                name: "TokenAllowances");

            migrationBuilder.DropTable(
                name: "SmartContracts");

            migrationBuilder.DropTable(
                name: "SmartContractPools");
        }
    }
}
