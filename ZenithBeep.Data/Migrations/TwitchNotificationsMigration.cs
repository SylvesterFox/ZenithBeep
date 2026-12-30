using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace ZenithBeep.Data.Migrations;
[DbContext(typeof(BotDbContext))]
[Migration("20261227100000_TwitchNotifications")]
public sealed class TwitchNotificationsMigration : Migration
{
 protected override void BuildTargetModel(ModelBuilder b){ GuildAppearanceMigration.Build(b); b.Entity("ZenithBeep.Data.TwitchSettings",e=>{e.Property<decimal>("GuildId").HasPrecision(20,0).HasColumnType("numeric(20,0)").ValueGeneratedNever();e.Property<bool>("Enabled").HasColumnType("boolean");e.Property<string>("ChannelsJson").IsRequired().HasColumnType("text");e.Property<decimal>("PublishChannelId").HasPrecision(20,0).HasColumnType("numeric(20,0)");e.Property<decimal?>("PingRoleId").HasPrecision(20,0).HasColumnType("numeric(20,0)");e.Property<string>("MessageTemplate").IsRequired().HasColumnType("text");e.HasKey("GuildId");e.ToTable("TwitchSettings");}); b.Entity("ZenithBeep.Data.TwitchStreamState",e=>{e.Property<string>("Channel").IsRequired().HasColumnType("text");e.Property<bool>("IsLive").HasColumnType("boolean");e.Property<string>("StreamId").HasColumnType("text");e.Property<DateTimeOffset>("LastCheckedAt").HasColumnType("timestamp with time zone");e.HasKey("Channel");e.ToTable("TwitchStreamStates");}); }
 protected override void Up(MigrationBuilder m)=>m.Sql("""CREATE TABLE \"TwitchSettings\" (\"GuildId\" numeric(20,0) PRIMARY KEY, \"Enabled\" boolean NOT NULL, \"ChannelsJson\" text NOT NULL, \"PublishChannelId\" numeric(20,0) NOT NULL, \"PingRoleId\" numeric(20,0), \"MessageTemplate\" text NOT NULL); CREATE TABLE \"TwitchStreamStates\" (\"Channel\" text PRIMARY KEY, \"IsLive\" boolean NOT NULL, \"StreamId\" text, \"LastCheckedAt\" timestamptz NOT NULL);""");
 protected override void Down(MigrationBuilder m)=>m.Sql("DROP TABLE \"TwitchStreamStates\", \"TwitchSettings\";");
}
