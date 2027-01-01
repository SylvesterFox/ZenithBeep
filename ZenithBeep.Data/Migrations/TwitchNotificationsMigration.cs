using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ZenithBeep.Data.Migrations;

[DbContext(typeof(BotDbContext))]
[Migration("20261227100000_TwitchNotifications")]
public sealed class TwitchNotificationsMigration : Migration
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        GuildAppearanceMigration.Build(modelBuilder);

        modelBuilder.Entity("ZenithBeep.Data.TwitchSettings", entityBuilder =>
        {
            entityBuilder.Property<decimal>("GuildId")
                .HasPrecision(20, 0)
                .HasColumnType("numeric(20,0)")
                .ValueGeneratedNever();
            entityBuilder.Property<bool>("Enabled")
                .HasColumnType("boolean");
            entityBuilder.Property<string>("ChannelsJson")
                .IsRequired()
                .HasColumnType("text");
            entityBuilder.Property<decimal>("PublishChannelId")
                .HasPrecision(20, 0)
                .HasColumnType("numeric(20,0)");
            entityBuilder.Property<decimal?>("PingRoleId")
                .HasPrecision(20, 0)
                .HasColumnType("numeric(20,0)");
            entityBuilder.Property<string>("MessageTemplate")
                .IsRequired()
                .HasColumnType("text");
            entityBuilder.HasKey("GuildId");
            entityBuilder.ToTable("TwitchSettings");
        });

        modelBuilder.Entity("ZenithBeep.Data.TwitchStreamState", entityBuilder =>
        {
            entityBuilder.Property<string>("Channel")
                .IsRequired()
                .HasColumnType("text");
            entityBuilder.Property<bool>("IsLive")
                .HasColumnType("boolean");
            entityBuilder.Property<string>("StreamId")
                .HasColumnType("text");
            entityBuilder.Property<DateTimeOffset>("LastCheckedAt")
                .HasColumnType("timestamp with time zone");
            entityBuilder.HasKey("Channel");
            entityBuilder.ToTable("TwitchStreamStates");
        });
    }

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TwitchSettings",
            columns: table => new
            {
                GuildId = table.Column<decimal>(
                    type: "numeric(20,0)",
                    precision: 20,
                    scale: 0,
                    nullable: false),
                Enabled = table.Column<bool>(
                    type: "boolean",
                    nullable: false),
                ChannelsJson = table.Column<string>(
                    type: "text",
                    nullable: false),
                PublishChannelId = table.Column<decimal>(
                    type: "numeric(20,0)",
                    precision: 20,
                    scale: 0,
                    nullable: false),
                PingRoleId = table.Column<decimal>(
                    type: "numeric(20,0)",
                    precision: 20,
                    scale: 0,
                    nullable: true),
                MessageTemplate = table.Column<string>(
                    type: "text",
                    nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TwitchSettings", x => x.GuildId);
            });

        migrationBuilder.CreateTable(
            name: "TwitchStreamStates",
            columns: table => new
            {
                Channel = table.Column<string>(
                    type: "text",
                    nullable: false),
                IsLive = table.Column<bool>(
                    type: "boolean",
                    nullable: false),
                StreamId = table.Column<string>(
                    type: "text",
                    nullable: true),
                LastCheckedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TwitchStreamStates", x => x.Channel);
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TwitchStreamStates");

        migrationBuilder.DropTable(
            name: "TwitchSettings");
    }
}
