using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Waterblocks.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddYieldProvider : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "YieldProducts",
                columns: table => new
                {
                    YieldId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PoolId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Network = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ChainId = table.Column<long>(type: "bigint", nullable: false),
                    ProviderId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    LogoUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RewardRate = table.Column<decimal>(type: "numeric(36,18)", nullable: false),
                    TvlUsd = table.Column<decimal>(type: "numeric(36,18)", nullable: true),
                    EnterEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    ExitEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    IsListed = table.Column<bool>(type: "boolean", nullable: false),
                    EnterContractAddress = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    EnterCalldataTemplate = table.Column<string>(type: "text", nullable: false),
                    EnterStepType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EnterExecutionContracts = table.Column<List<string>>(type: "text[]", nullable: false),
                    ExitContractAddress = table.Column<string>(type: "character varying(42)", maxLength: 42, nullable: false),
                    ExitCalldataTemplate = table.Column<string>(type: "text", nullable: false),
                    ExitStepType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ExitExecutionContracts = table.Column<List<string>>(type: "text[]", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_YieldProducts", x => x.YieldId);
                    table.ForeignKey(
                        name: "FK_YieldProducts_SmartContractPools_PoolId",
                        column: x => x.PoolId,
                        principalTable: "SmartContractPools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "YieldProviderFaults",
                columns: table => new
                {
                    WorkspaceId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    YieldId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DelaySeconds = table.Column<int>(type: "integer", nullable: true),
                    RemainingCalls = table.Column<int>(type: "integer", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_YieldProviderFaults", x => new { x.WorkspaceId, x.YieldId });
                    table.ForeignKey(
                        name: "FK_YieldProviderFaults_Workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "Workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_YieldProviderFaults_YieldProducts_YieldId",
                        column: x => x.YieldId,
                        principalTable: "YieldProducts",
                        principalColumn: "YieldId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_YieldProducts_PoolId",
                table: "YieldProducts",
                column: "PoolId");

            migrationBuilder.CreateIndex(
                name: "IX_YieldProviderFaults_YieldId",
                table: "YieldProviderFaults",
                column: "YieldId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "YieldProviderFaults");

            migrationBuilder.DropTable(
                name: "YieldProducts");
        }
    }
}
