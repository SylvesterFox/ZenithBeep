using Microsoft.EntityFrameworkCore;
using Npgsql;
using ZenithBeep.Data;

var connection = Environment.GetEnvironmentVariable("ZENITHBEEP_TEST_DB");
if (string.IsNullOrWhiteSpace(connection) ||
    new NpgsqlConnectionStringBuilder(connection).Database?.EndsWith("_test", StringComparison.Ordinal) != true)
    throw new InvalidOperationException("Set ZENITHBEEP_TEST_DB to a dedicated PostgreSQL database ending in _test.");
var options = new DbContextOptionsBuilder<BotDbContext>().UseNpgsql(connection).Options;
var factory = new TestFactory(options);
await using var db = factory.CreateDbContext();
await db.Database.MigrateAsync();
var repo = new BotRepository(factory);
var verification = new VerificationRepository(factory);
// Exercise values above Int64.MaxValue, including nullable snowflakes.
var guild = ulong.MaxValue - (ulong)Random.Shared.Next(100, 1_000_000_000);
var user = guild - 1;
var channel = guild - 2;
var role = guild - 3;
var reviewer = guild - 4;
try
{
    var appearance = new GuildAppearanceStore(factory);
    Check(appearance.GetColor(guild) == GuildAppearanceStore.DefaultColor, "default color");
    await appearance.SaveAsync(guild, 0);
    Check(appearance.GetColor(guild) == 0, "black accent");
    await appearance.SaveAsync(guild, 0xFFEEDD);
    var restored = new GuildAppearanceStore(factory);
    await restored.LoadAsync();
    Check(restored.GetColor(guild) == 0xFFEEDD, "color persistence");
    Check(restored.GetColor(guild - 6) == GuildAppearanceStore.DefaultColor, "color isolation");
    await repo.SetLobbyAsync(guild, channel);
    Check(await repo.GetLobbyAsync(guild) == channel, "snowflake round trip");
    await repo.SetLobbyAsync(guild, channel - 1);
    Check(await repo.GetLobbyAsync(guild) == channel - 1, "lobby upsert");
    await repo.AddTemporaryRoomAsync(guild, channel, user);
    Check(await repo.IsTemporaryRoomAsync(channel), "temporary room storage");
    Check((await repo.GetTemporaryRoomAsync(channel))?.OwnerId == user, "temporary room owner persistence");

    RoleSelectorEntity Selector() => new()
    {
        GuildId = guild, MessageId = guild - 5, ChannelId = channel, RoleId = role,
        RequiredRoleId = reviewer, Emoji = "👍", DeniedReason = "Test"
    };
    var selector = await repo.AddRoleSelectorAsync(Selector());
    Check(selector?.Id > 0, "identity column");
    Check(await repo.AddRoleSelectorAsync(Selector()) is null, "unique selector");
    Check((await repo.ListRoleSelectorsAsync(guild)).Single().RequiredRoleId == reviewer, "nullable snowflake");

    await verification.SaveSettingsAsync(new VerificationSettings
    {
        GuildId = guild, Enabled = true, ReviewChannelId = channel, AccessRoleId = role,
        ReviewerRoleId = reviewer
    });
    Check((await verification.GetSettingsAsync(guild))?.AccessRoleId == role, "guild settings");
    Check(await verification.GetSettingsAsync(guild - 6) is null, "guild isolation");
    var settings = (await verification.GetSettingsAsync(guild))!;
    settings.ReviewerRoleId = null;
    await verification.SaveSettingsAsync(settings);
    Check((await verification.GetSettingsAsync(guild))?.ReviewerRoleId is null, "settings upsert");

    VerificationApplication NewRequest() => new()
    { GuildId = guild, UserId = user, ReviewChannelId = channel, AccessRoleId = role };
    var first = NewRequest();
    Check(await verification.TryCreateAsync(first), "first application");
    Check(!await verification.TryCreateAsync(NewRequest()), "no repeated active application");
    Check((await verification.ListPublishedAsync(guild, [channel], false, 0, 10)).Count == 0, "hide unpublished");
    await verification.SetReviewMessageAsync(first.Id, channel - 10);
    Check((await verification.ListPublishedAsync(guild, [channel, channel - 1], false, 0, 10)).Single().Id == first.Id, "queue");
    Check((await verification.ListPublishedAsync(guild, [channel - 1], false, 0, 10)).Count == 0, "channel isolation");
    Check((await verification.ListPublishedAsync(guild - 6, [channel], false, 0, 10)).Count == 0, "queue guild isolation");
    Check((await verification.GetAsync(guild, first.Id))?.ReviewMessageId == channel - 10, "review message persistence");
    var decisions = await Task.WhenAll(verification.TryDecideAsync(first.Id, guild, reviewer, true),
        verification.TryDecideAsync(first.Id, guild, reviewer, false));
    Check(decisions.Count(x => x) == 1, "exactly one initial decision");
    if (decisions[0])
    {
        Check(!await verification.TryDecideAsync(first.Id, guild, reviewer, false), "no denial during approval");
        Check(await verification.FinishApprovalAsync(first.Id, guild), "complete approval");
        Check(!await verification.FinishApprovalAsync(first.Id, guild), "idempotent completion");
    }
    Check((await verification.ListPublishedAsync(guild, [channel], true, 0, 10)).Single().Id == first.Id, "history");
    Check((await verification.ListPublishedAsync(guild, [channel], false, 0, 10)).Count == 0, "remove completed from queue");
    Check(await verification.DeleteHistoryAsync(guild, first.Id, [channel]), "delete history");
    Check(await verification.GetAsync(guild, first.Id) is null, "history removed");
    Check(!await verification.DeleteHistoryAsync(guild, first.Id, [channel]), "delete history idempotent");
    Check(await verification.TryCreateAsync(NewRequest()), "reapply after terminal decision");
    Console.WriteLine("All PostgreSQL smoke checks passed.");
}
finally
{
    await db.GuildAppearances.Where(x => x.GuildId == guild).ExecuteDeleteAsync();
    await db.VerificationApplications.Where(x => x.GuildId == guild).ExecuteDeleteAsync();
    await db.VerificationSettings.Where(x => x.GuildId == guild).ExecuteDeleteAsync();
    await db.RoleSelectors.Where(x => x.GuildId == guild).ExecuteDeleteAsync();
    await db.TemporaryRooms.Where(x => x.GuildId == guild).ExecuteDeleteAsync();
    Check(await repo.GetTemporaryRoomAsync(channel) is null, "temporary room owner cleanup");
    await db.Lobbies.Where(x => x.GuildId == guild).ExecuteDeleteAsync();
}

static void Check(bool success, string description)
{
    if (!success) throw new Exception($"Failed: {description}");
}

sealed class TestFactory(DbContextOptions<BotDbContext> options) : IDbContextFactory<BotDbContext>
{
    public BotDbContext CreateDbContext() => new(options);
}
