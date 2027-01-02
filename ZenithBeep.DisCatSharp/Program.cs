using DisCatSharp;
using DisCatSharp.ApplicationCommands;
using DisCatSharp.Enums;
using DisCatSharp.Lavalink;
using DisCatSharp.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using ZenithBeep.Data;
using ZenithBeep.DisCatSharp;

var options = EnvSettings.Load<BotOptions>();
if (string.IsNullOrWhiteSpace(options.TOKEN)) throw new InvalidOperationException("TOKEN is required in .env.");
if (string.IsNullOrWhiteSpace(options.DATABASE_CONNECTION_STRING)) throw new InvalidOperationException("DATABASE_CONNECTION_STRING is required in .env.");
SetProxy("HTTP_PROXY", options.PROXY_ENABLED ? options.HTTP_PROXY : null);
SetProxy("HTTPS_PROXY", options.PROXY_ENABLED ? options.HTTPS_PROXY : null);
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(options);
builder.Services.AddDbContextFactory<BotDbContext>(x => x.UseNpgsql(options.DATABASE_CONNECTION_STRING));
builder.Services.AddSingleton<BotRepository>();
builder.Services.AddSingleton<GuildAppearanceStore>();
builder.Services.AddSingleton<SystemMessages>();
builder.Services.AddSingleton<VerificationRepository>();
builder.Services.AddSingleton<VerificationService>();
builder.Services.AddSingleton<PresenceService>();
builder.Services.AddSingleton<VoiceRoomService>();
builder.Services.AddSingleton<RoleSelectorService>();
builder.Services.AddSingleton<TwitchRepository>();
builder.Services.AddHttpClient("Twitch", c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient("RustLink", client =>
{
    client.BaseAddress = new Uri($"http://{options.RUSTLINK_HOST}:{options.RUSTLINK_PORT}/");
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", options.RUSTLINK_PASSWORD);
    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Id", "zenithbeep");
    client.DefaultRequestHeaders.TryAddWithoutValidation("Client-Name", "ZenithBeep");
});
builder.Services.AddSingleton<RustLinkNodeService>();
builder.Services.AddHostedService<TwitchNotificationService>();
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(x => { x.TimestampFormat = "yyyy-MM-dd HH:mm:ss "; x.SingleLine = true; });
// Do not log OAuth callback URL query parameters (authorization codes/state).
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", Microsoft.Extensions.Logging.LogLevel.Warning);
var client = new DiscordClient(new DiscordConfiguration
{
    Token = options.TOKEN,
    TokenType = TokenType.Bot,
    Intents = DiscordIntents.Guilds | DiscordIntents.GuildVoiceStates | DiscordIntents.GuildMessageReactions | DiscordIntents.GuildMembers,
    MinimumLogLevel = Microsoft.Extensions.Logging.LogLevel.Information
});
builder.Services.AddSingleton(client);
if (options.WEB_ENABLED)
{
    builder.WebHost.UseUrls(options.WEB_LISTEN_URL);
    WebDashboard.Configure(builder, options);
}
await using var app = builder.Build();
await using (var db = await app.Services.GetRequiredService<IDbContextFactory<BotDbContext>>().CreateDbContextAsync())
    await db.Database.MigrateAsync();
await app.Services.GetRequiredService<GuildAppearanceStore>().LoadAsync();
var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Discord");
var voiceRooms = app.Services.GetRequiredService<VoiceRoomService>();
var roles = app.Services.GetRequiredService<RoleSelectorService>();
var verification = app.Services.GetRequiredService<VerificationService>();
var presence = app.Services.GetRequiredService<PresenceService>();
client.VoiceStateUpdated += voiceRooms.OnVoiceStateUpdatedAsync;
client.MessageReactionAdded += roles.OnReactionAddedAsync;
client.MessageReactionRemoved += roles.OnReactionRemovedAsync;
client.ComponentInteractionCreated += verification.OnComponentAsync;
client.Ready += async (_, _) => await presence.RestoreAsync();
client.ClientErrored += (_, e) => { logger.LogError(e.Exception, "Discord client error"); return Task.CompletedTask; };

var commands = client.UseApplicationCommands(new ApplicationCommandsConfiguration { ServiceProvider = app.Services });
RegisterCommands(commands, options.COMMAND_GUILD_ID);

if (options.AUDIO_SERVICES)
{
    var lavalink = client.UseLavalink();
    client.Ready += async (_, _) =>
    {
        try { await lavalink.ConnectAsync(new LavalinkConfiguration { 
            Password = options.LAVALINK_PASSWORD, 
            RestEndpoint = new ConnectionEndpoint 
                { 
                    Hostname = options.LAVALINK_HOST, 
                    Port = options.LAVALINK_PORT 
                }, 
            SocketEndpoint = new ConnectionEndpoint { 
                Hostname = options.LAVALINK_HOST, 
                Port = options.LAVALINK_PORT }, 
            EnableBuiltInQueueSystem = true }); 
            logger.LogInformation("Lavalink connected to {Host}:{Port}", options.LAVALINK_HOST, options.LAVALINK_PORT); }
        catch (Exception ex) { 
            logger.LogError(ex, "Lavalink connection failed; music commands remain unavailable"); 
            }
    };
    logger.LogInformation("Music is enabled");
}
else logger.LogInformation("Music is disabled by configuration");

await client.ConnectAsync();
logger.LogInformation("ZenithBeep started");
if (options.WEB_ENABLED)
{
    WebDashboard.Map(app, options);
    await app.RunAsync();
}
else
{
    // Do not open an HTTP listener when the dashboard is disabled.
    using var stopping = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; stopping.Cancel(); };
    try { await Task.Delay(Timeout.Infinite, stopping.Token); }
    catch (OperationCanceledException) { }
}

static void SetProxy(string variable, string? value) => Environment.SetEnvironmentVariable(variable, string.IsNullOrWhiteSpace(value) ? null : value);
static void RegisterCommands(ApplicationCommandsExtension extension, ulong guildId)
{
    if (guildId == 0) { 
        extension.RegisterGlobalCommands<UtilityCommands>(); 
        extension.RegisterGlobalCommands<RoomCommands>(); 
        extension.RegisterGlobalCommands<RoleCommands>(); 
        extension.RegisterGlobalCommands<MusicCommands>();
        extension.RegisterGlobalCommands<VerificationCommands>();
        extension.RegisterGlobalCommands<RustLinkCommands>(); }
    else { 
        extension.RegisterGuildCommands<UtilityCommands>(guildId); 
        extension.RegisterGuildCommands<RoomCommands>(guildId); 
        extension.RegisterGuildCommands<RoleCommands>(guildId); 
        extension.RegisterGuildCommands<MusicCommands>(guildId); 
        extension.RegisterGuildCommands<VerificationCommands>(guildId);
        extension.RegisterGuildCommands<RustLinkCommands>(guildId);
        }
}


