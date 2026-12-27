using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;

namespace ZenithBeep.Data;

// Keep color lookups off the time-sensitive Discord interaction path.
public sealed class GuildAppearanceStore(IDbContextFactory<BotDbContext> factory)
{
    public const int DefaultColor = 0x5865F2;
    private readonly ConcurrentDictionary<ulong, int> colors = new();
    private readonly SemaphoreSlim writes = new(1, 1);

    public async Task LoadAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        foreach (var item in await db.GuildAppearances.AsNoTracking().ToListAsync())
            colors[item.GuildId] = item.EmbedColor;
    }

    public int GetColor(ulong guildId) => colors.GetValueOrDefault(guildId, DefaultColor);

    public async Task SaveAsync(ulong guildId, int color)
    {
        if (color is < 0 or > 0xFFFFFF) throw new ArgumentOutOfRangeException(nameof(color));
        await writes.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "GuildAppearances" ("GuildId", "EmbedColor") VALUES ({(decimal)guildId}, {color})
                ON CONFLICT ("GuildId") DO UPDATE SET "EmbedColor" = EXCLUDED."EmbedColor"
                """);
            colors[guildId] = color;
        }
        finally { writes.Release(); }
    }
}
