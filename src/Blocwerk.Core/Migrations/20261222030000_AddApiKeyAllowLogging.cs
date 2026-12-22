// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Blocwerk.Core.Migrations
{
    /// <summary>A personal key's permission to log climbs; no existing key gets it.</summary>
    [DbContext(typeof(BlocwerkDbContext))]
    [Migration("20261222030000_AddApiKeyAllowLogging")]
    public partial class AddApiKeyAllowLogging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.AddColumn<bool>(name: "AllowLogging", table: "ApiKeys", type: "boolean", nullable: false, defaultValue: false);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.DropColumn(name: "AllowLogging", table: "ApiKeys");
    }
}
