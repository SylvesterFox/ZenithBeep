using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ZenithBeep.Data.Migrations;

[DbContext(typeof(BotDbContext))]
public sealed class BotDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => GuildAppearanceMigration.Build(modelBuilder);
}

// Frozen model of the initial migration. Snowflakes are recorded using their provider
// type (decimal) rather than the CLR ulong type used by the application.
internal static class InitialPostgresModel
{
    public static void Build(ModelBuilder builder)
    {
        builder.HasAnnotation("ProductVersion", "8.0.11").HasAnnotation("Relational:MaxIdentifierLength", 63);
        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(builder);
        builder.Entity("ZenithBeep.Data.LobbyEntity", b =>
        {
            Snowflake(b, "GuildId").ValueGeneratedNever();
            Snowflake(b, "ChannelId");
            b.HasKey("GuildId");
            b.ToTable("Lobbies");
        });
        builder.Entity("ZenithBeep.Data.TemporaryRoomEntity", b =>
        {
            Snowflake(b, "ChannelId").ValueGeneratedNever();
            Snowflake(b, "GuildId");
            Snowflake(b, "OwnerId");
            b.HasKey("ChannelId");
            b.ToTable("TemporaryRooms");
        });
        builder.Entity("ZenithBeep.Data.RoleSelectorEntity", b =>
        {
            var id = b.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("integer");
            NpgsqlPropertyBuilderExtensions.UseIdentityByDefaultColumn(id);
            Snowflake(b, "GuildId");
            Snowflake(b, "ChannelId");
            Snowflake(b, "MessageId");
            Snowflake(b, "RoleId");
            NullableSnowflake(b, "RequiredRoleId");
            b.Property<string>("Emoji").IsRequired().HasColumnType("text");
            b.Property<string>("DeniedReason").HasColumnType("text");
            b.HasKey("Id");
            b.HasIndex("GuildId", "MessageId", "Emoji").IsUnique();
            b.ToTable("RoleSelectors");
        });
        builder.Entity("ZenithBeep.Data.VerificationSettings", b =>
        {
            Snowflake(b, "GuildId").ValueGeneratedNever();
            Snowflake(b, "ReviewChannelId");
            Snowflake(b, "AccessRoleId");
            NullableSnowflake(b, "ReviewerRoleId");
            b.Property<bool>("Enabled").HasColumnType("boolean");
            b.Property<Guid>("Revision").HasColumnType("uuid");
            foreach (var name in new[] { "PanelTitle", "PanelDescription", "QuestionsJson" })
                b.Property<string>(name).IsRequired().HasColumnType("text");
            b.HasKey("GuildId");
            b.ToTable("VerificationSettings");
        });
        builder.Entity("ZenithBeep.Data.VerificationApplication", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedNever().HasColumnType("uuid");
            foreach (var name in new[] { "GuildId", "UserId", "ReviewChannelId", "AccessRoleId" }) Snowflake(b, name);
            NullableSnowflake(b, "ReviewMessageId");
            NullableSnowflake(b, "ReviewerId");
            b.Property<string>("AnswersJson").IsRequired().HasColumnType("text");
            b.Property<string>("Status").IsRequired().HasColumnType("text");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset?>("DecidedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("GuildId", "UserId").IsUnique().HasFilter("\"Status\" IN ('pending', 'approving')");
            b.HasIndex("GuildId", "UserId", "CreatedAt");
            b.ToTable("VerificationApplications");
        });
        builder.Entity("ZenithBeep.Data.BotPresence", b =>
        {
            b.Property<int>("Id").ValueGeneratedNever().HasColumnType("integer");
            foreach (var name in new[] { "Status", "ActivityType", "ActivityText" })
                b.Property<string>(name).IsRequired().HasColumnType("text");
            b.HasKey("Id");
            b.ToTable("BotPresences");
        });
    }

    private static PropertyBuilder<decimal> Snowflake(EntityTypeBuilder b, string name) =>
        b.Property<decimal>(name).HasPrecision(20, 0).HasColumnType("numeric(20,0)");
    private static void NullableSnowflake(EntityTypeBuilder b, string name) =>
        b.Property<decimal?>(name).HasPrecision(20, 0).HasColumnType("numeric(20,0)");
}
