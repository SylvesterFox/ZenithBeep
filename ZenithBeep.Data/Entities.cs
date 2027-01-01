using Microsoft.EntityFrameworkCore;

namespace ZenithBeep.Data;

public sealed class BotDbContext(DbContextOptions<BotDbContext> options) : DbContext(options)
{
    public DbSet<LobbyEntity> Lobbies => Set<LobbyEntity>();
    public DbSet<TemporaryRoomEntity> TemporaryRooms => Set<TemporaryRoomEntity>();
    public DbSet<RoleSelectorEntity> RoleSelectors => Set<RoleSelectorEntity>();
    public DbSet<VerificationSettings> VerificationSettings => Set<VerificationSettings>();
    public DbSet<VerificationApplication> VerificationApplications => Set<VerificationApplication>();
    public DbSet<BotPresence> BotPresences => Set<BotPresence>();
    public DbSet<GuildAppearance> GuildAppearances => Set<GuildAppearance>();
    public DbSet<TwitchSettings> TwitchSettings => Set<TwitchSettings>();
    public DbSet<TwitchStreamState> TwitchStreamStates => Set<TwitchStreamState>();

    // Discord snowflakes are unsigned 64-bit integers; PostgreSQL bigint is signed.
    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<ulong>().HaveConversion<SnowflakeConverter>().HavePrecision(20, 0);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<LobbyEntity>().HasKey(x => x.GuildId);
        builder.Entity<LobbyEntity>().Property(x => x.GuildId).ValueGeneratedNever();
        builder.Entity<TemporaryRoomEntity>().HasKey(x => x.ChannelId);
        builder.Entity<TemporaryRoomEntity>().Property(x => x.ChannelId).ValueGeneratedNever();
        builder.Entity<RoleSelectorEntity>().HasIndex(x => new { x.GuildId, x.MessageId, x.Emoji }).IsUnique();
        builder.Entity<VerificationSettings>().HasKey(x => x.GuildId);
        builder.Entity<VerificationSettings>().Property(x => x.GuildId).ValueGeneratedNever();
        builder.Entity<VerificationApplication>().Property(x => x.Id).ValueGeneratedNever();
        builder.Entity<VerificationApplication>().HasIndex(x => new { x.GuildId, x.UserId })
            .IsUnique().HasFilter("\"Status\" IN ('pending', 'approving')");
        builder.Entity<VerificationApplication>().HasIndex(x => new { x.GuildId, x.UserId, x.CreatedAt });
        builder.Entity<BotPresence>().Property(x => x.Id).ValueGeneratedNever();
        builder.Entity<GuildAppearance>().HasKey(x => x.GuildId);
        builder.Entity<GuildAppearance>().Property(x => x.GuildId).ValueGeneratedNever();
        builder.Entity<TwitchSettings>().HasKey(x => x.GuildId);
        builder.Entity<TwitchSettings>().Property(x => x.GuildId).ValueGeneratedNever();
        builder.Entity<TwitchStreamState>().HasKey(x => x.Channel);
    }
}
public sealed class SnowflakeConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<ulong, decimal>(x => (decimal)x, x => (ulong)x) { }
public sealed class LobbyEntity { 
    public ulong GuildId { get; set; } 
    public ulong ChannelId { get; set; } 
}

public sealed class TemporaryRoomEntity { 
    public ulong ChannelId { get; set; } 
    public ulong GuildId { get; set; } 
    public ulong OwnerId { get; set; } 

}
public sealed class RoleSelectorEntity { 
    public int Id { get; set; } 
    public ulong GuildId { get; set; } 
    public ulong MessageId { get; set; } 
    public ulong ChannelId { get; set; } 
    
    public ulong RoleId { get; set; } 
    public string Emoji { get; set; } = string.Empty; 

        // Optional requirement
    public ulong? RequiredRoleId { get; set; }

    // Message sent when user does not have RequiredRoleId
    public string? DeniedReason { get; set; }
}

public sealed class GuildAppearance
{
    public ulong GuildId { get; set; }
    public int EmbedColor { get; set; }
}

public sealed class VerificationSettings
{
    public ulong GuildId { get; set; }
    public bool Enabled { get; set; }
    public ulong ReviewChannelId { get; set; }
    public ulong AccessRoleId { get; set; }
    public ulong? ReviewerRoleId { get; set; }
    public string PanelTitle { get; set; } = "Верификация";
    public string PanelDescription { get; set; } = "Нажмите кнопку и заполните анкету, чтобы получить доступ к серверу.";
    public string QuestionsJson { get; set; } = "[\"Как к вам обращаться?\",\"Почему хотите вступить на сервер?\",\"Расскажите немного о себе\"]";
    public Guid Revision { get; set; } = Guid.NewGuid();
}

public sealed class VerificationApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ulong GuildId { get; set; }
    public ulong UserId { get; set; }
    public ulong ReviewChannelId { get; set; }
    public ulong? ReviewMessageId { get; set; }
    public ulong AccessRoleId { get; set; }
    public string AnswersJson { get; set; } = "[]";
    public string Status { get; set; } = VerificationStates.Pending;
    public ulong? ReviewerId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DecidedAt { get; set; }
}

public static class VerificationStates
{
    public const string Pending = "pending", Approving = "approving", Approved = "approved", Denied = "denied";
}

public sealed class BotPresence
{
    public int Id { get; set; } = 1;
    public string Status { get; set; } = "online";
    public string ActivityType { get; set; } = "playing";
    public string ActivityText { get; set; } = "";
}

