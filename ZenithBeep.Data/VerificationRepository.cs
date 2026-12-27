using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ZenithBeep.Data;

public sealed class VerificationRepository(IDbContextFactory<BotDbContext> factory)
{
    public async Task<VerificationSettings?> GetSettingsAsync(ulong guildId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.VerificationSettings.AsNoTracking().SingleOrDefaultAsync(x => x.GuildId == guildId);
    }

    public async Task SaveSettingsAsync(VerificationSettings settings)
    {
        await using var db = await factory.CreateDbContextAsync();
        decimal? reviewer = settings.ReviewerRoleId is ulong id ? (decimal)id : null;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "VerificationSettings" ("GuildId", "Enabled", "ReviewChannelId", "AccessRoleId",
                "ReviewerRoleId", "PanelTitle", "PanelDescription", "QuestionsJson", "Revision")
            VALUES ({(decimal)settings.GuildId}, {settings.Enabled}, {(decimal)settings.ReviewChannelId},
                {(decimal)settings.AccessRoleId}, {reviewer}, {settings.PanelTitle},
                {settings.PanelDescription}, {settings.QuestionsJson}, {settings.Revision})
            ON CONFLICT ("GuildId") DO UPDATE SET "Enabled"=EXCLUDED."Enabled",
                "ReviewChannelId"=EXCLUDED."ReviewChannelId", "AccessRoleId"=EXCLUDED."AccessRoleId",
                "ReviewerRoleId"=EXCLUDED."ReviewerRoleId", "PanelTitle"=EXCLUDED."PanelTitle",
                "PanelDescription"=EXCLUDED."PanelDescription", "QuestionsJson"=EXCLUDED."QuestionsJson",
                "Revision"=EXCLUDED."Revision"
            """);
    }

    public async Task<bool> TryCreateAsync(VerificationApplication application)
    {
        await using var db = await factory.CreateDbContextAsync();
        // A crash before publishing a Discord message must not block a user forever.
        var staleBefore = DateTimeOffset.UtcNow.AddMinutes(-15);
        await db.VerificationApplications.Where(x => x.GuildId == application.GuildId && x.UserId == application.UserId &&
            x.Status == VerificationStates.Pending && x.ReviewMessageId == null && x.CreatedAt < staleBefore).ExecuteDeleteAsync();
        db.VerificationApplications.Add(application);
        try { await db.SaveChangesAsync(); return true; }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { return false; }
    }

    public async Task SetReviewMessageAsync(Guid id, ulong messageId)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.VerificationApplications.Where(x => x.Id == id && x.Status == VerificationStates.Pending && x.ReviewMessageId == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReviewMessageId, (ulong?)messageId));
    }

    public async Task DeleteUnpublishedAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.VerificationApplications.Where(x => x.Id == id && x.ReviewMessageId == null && x.Status == VerificationStates.Pending)
            .ExecuteDeleteAsync();
    }

    public async Task<VerificationApplication?> GetAsync(ulong guildId, Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.VerificationApplications.AsNoTracking().SingleOrDefaultAsync(x => x.GuildId == guildId && x.Id == id);
    }

    public async Task<VerificationApplication?> GetLatestAsync(ulong guildId, ulong userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.VerificationApplications.AsNoTracking().Where(x => x.GuildId == guildId && x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync();
    }

    public async Task<List<VerificationApplication>> ListPublishedAsync(ulong guildId, IEnumerable<ulong> channelIds,
        bool history, int offset, int limit)
    {
        // Restrict both existing and historical submissions to readable review channels
        // before paginating. The snowflake columns are PostgreSQL numeric(20,0).
        var channels = channelIds.Select(id => (decimal)id).Distinct().ToArray();
        if (channels.Length == 0) return [];
        await using var db = await factory.CreateDbContextAsync();
        var query = db.VerificationApplications.FromSqlInterpolated($"""
            SELECT * FROM "VerificationApplications"
            WHERE "GuildId" = {(decimal)guildId} AND "ReviewMessageId" IS NOT NULL
              AND "ReviewChannelId" = ANY ({channels})
            """).AsNoTracking();
        return history
            ? await query.Where(x => x.Status == VerificationStates.Approved || x.Status == VerificationStates.Denied)
                .OrderByDescending(x => x.DecidedAt).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync()
            : await query.Where(x => x.Status == VerificationStates.Pending || x.Status == VerificationStates.Approving)
                .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync();
    }

    public async Task<bool> DeleteHistoryAsync(ulong guildId, Guid id, IEnumerable<ulong> readableChannelIds)
    {
        var channels = readableChannelIds.ToHashSet();
        if (channels.Count == 0) return false;
        await using var db = await factory.CreateDbContextAsync();
        var application = await db.VerificationApplications.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == id && x.GuildId == guildId && x.ReviewMessageId != null &&
            (x.Status == VerificationStates.Approved || x.Status == VerificationStates.Denied));
        if (application is null || !channels.Contains(application.ReviewChannelId)) return false;
        return await db.VerificationApplications.Where(x => x.Id == id && x.GuildId == guildId &&
            (x.Status == VerificationStates.Approved || x.Status == VerificationStates.Denied))
            .ExecuteDeleteAsync() > 0;
    }

    // The database arbitrates competing decisions. Once approval is selected it cannot be denied
    // while Discord role assignment is in progress; the same approval can safely be retried.
    public async Task<bool> TryDecideAsync(Guid id, ulong guildId, ulong reviewerId, bool approve)
    {
        await using var db = await factory.CreateDbContextAsync();
        var status = approve ? VerificationStates.Approving : VerificationStates.Denied;
        DateTimeOffset? decidedAt = approve ? null : DateTimeOffset.UtcNow;
        return await db.VerificationApplications.Where(x => x.Id == id && x.GuildId == guildId && x.Status == VerificationStates.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status)
                .SetProperty(x => x.ReviewerId, (ulong?)reviewerId).SetProperty(x => x.DecidedAt, decidedAt)) == 1;
    }

    public async Task<bool> FinishApprovalAsync(Guid id, ulong guildId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.VerificationApplications.Where(x => x.Id == id && x.GuildId == guildId && x.Status == VerificationStates.Approving)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, VerificationStates.Approved)
                .SetProperty(x => x.DecidedAt, (DateTimeOffset?)DateTimeOffset.UtcNow)) == 1;
    }

    public async Task<BotPresence> GetPresenceAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.BotPresences.AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1) ?? new BotPresence();
    }

    public async Task SavePresenceAsync(BotPresence presence)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BotPresences" ("Id", "Status", "ActivityType", "ActivityText")
            VALUES (1, {presence.Status}, {presence.ActivityType}, {presence.ActivityText})
            ON CONFLICT ("Id") DO UPDATE SET "Status"=EXCLUDED."Status",
                "ActivityType"=EXCLUDED."ActivityType", "ActivityText"=EXCLUDED."ActivityText"
            """);
    }
}
