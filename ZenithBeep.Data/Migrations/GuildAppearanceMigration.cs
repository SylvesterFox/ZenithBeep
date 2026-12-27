using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ZenithBeep.Data.Migrations;

[DbContext(typeof(BotDbContext))]
[Migration("20261227040000_GuildAppearance")]
public sealed class GuildAppearanceMigration : Migration
{
    protected override void BuildTargetModel(ModelBuilder builder) => Build(builder);

    internal static void Build(ModelBuilder builder)
    {
        InitialPostgresModel.Build(builder);
        builder.Entity("ZenithBeep.Data.GuildAppearance", b =>
        {
            b.Property<decimal>("GuildId").HasPrecision(20, 0).HasColumnType("numeric(20,0)").ValueGeneratedNever();
            b.Property<int>("EmbedColor").HasColumnType("integer");
            b.HasKey("GuildId");
            b.ToTable("GuildAppearances");
        });
    }

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "GuildAppearances" (
            "GuildId" numeric(20,0) PRIMARY KEY,
            "EmbedColor" integer NOT NULL CHECK ("EmbedColor" BETWEEN 0 AND 16777215)
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("GuildAppearances");
}
