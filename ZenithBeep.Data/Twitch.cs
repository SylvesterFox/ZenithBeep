using Microsoft.EntityFrameworkCore;
namespace ZenithBeep.Data;
public sealed class TwitchSettings
{
    public ulong GuildId { get; set; }
    public bool Enabled { get; set; }
    public string ChannelsJson { get; set; } = "[]";
    public ulong PublishChannelId { get; set; }
    public ulong? PingRoleId { get; set; }
    public string MessageTemplate { get; set; } = "{streamername} is live: {streamname} — {streamtitle} {streamurl}";
}
public sealed class TwitchStreamState
{
    public string Channel { get; set; } = "";
    public bool IsLive { get; set; }
    public string? StreamId { get; set; }
    public DateTimeOffset LastCheckedAt { get; set; }
}
public sealed class TwitchRepository(IDbContextFactory<BotDbContext> factory)
{
    public async Task<TwitchSettings?> GetAsync(ulong guildId) { await using var db=await factory.CreateDbContextAsync(); return await db.TwitchSettings.AsNoTracking().SingleOrDefaultAsync(x=>x.GuildId==guildId); }
    public async Task SaveAsync(TwitchSettings s) { await using var db=await factory.CreateDbContextAsync(); await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"TwitchSettings\" (\"GuildId\",\"Enabled\",\"ChannelsJson\",\"PublishChannelId\",\"PingRoleId\",\"MessageTemplate\") VALUES ({(decimal)s.GuildId},{s.Enabled},{s.ChannelsJson},{(decimal)s.PublishChannelId},{(s.PingRoleId is ulong r ? (decimal?)r : null)},{s.MessageTemplate}) ON CONFLICT (\"GuildId\") DO UPDATE SET \"Enabled\"=EXCLUDED.\"Enabled\",\"ChannelsJson\"=EXCLUDED.\"ChannelsJson\",\"PublishChannelId\"=EXCLUDED.\"PublishChannelId\",\"PingRoleId\"=EXCLUDED.\"PingRoleId\",\"MessageTemplate\"=EXCLUDED.\"MessageTemplate\""); }
    public async Task<TwitchStreamState?> GetStateAsync(string channel) { await using var db=await factory.CreateDbContextAsync(); return await db.TwitchStreamStates.AsNoTracking().SingleOrDefaultAsync(x=>x.Channel==channel); }
    public async Task SetStateAsync(string channel,bool live,string? streamId) { await using var db=await factory.CreateDbContextAsync(); await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"TwitchStreamStates\" (\"Channel\",\"IsLive\",\"StreamId\",\"LastCheckedAt\") VALUES ({channel},{live},{streamId},{DateTimeOffset.UtcNow}) ON CONFLICT (\"Channel\") DO UPDATE SET \"IsLive\"=EXCLUDED.\"IsLive\",\"StreamId\"=EXCLUDED.\"StreamId\",\"LastCheckedAt\"=EXCLUDED.\"LastCheckedAt\""); }
    public async Task<List<(ulong GuildId,TwitchSettings Settings)>> EnabledAsync() { await using var db=await factory.CreateDbContextAsync(); return await db.TwitchSettings.AsNoTracking().Where(x=>x.Enabled).Select(x=>new {x.GuildId,x}).ToListAsync().ContinueWith(t=>t.Result.Select(x=>(x.GuildId,x.x)).ToList()); }
}

