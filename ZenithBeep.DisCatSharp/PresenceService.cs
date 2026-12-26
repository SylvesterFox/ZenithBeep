using DisCatSharp;
using DisCatSharp.Entities;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

public sealed class PresenceService(VerificationRepository repository, DiscordClient client, ILogger<PresenceService> logger)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    public bool IsReady { get; private set; }
    private DateTimeOffset lastUpdate = DateTimeOffset.MinValue;

    public async Task RestoreAsync()
    {
        await gate.WaitAsync();
        try
        {
            IsReady = true;
            await ApplyAsync(await repository.GetPresenceAsync());
        }
        catch (Exception ex) { logger.LogError(ex, "Failed to restore bot presence"); }
        finally { gate.Release(); }
    }

    public async Task<string> SaveAsync(BotPresence presence)
    {
        await gate.WaitAsync();
        try
        {
            if (DateTimeOffset.UtcNow - lastUpdate < TimeSpan.FromSeconds(5))
                return "Пожалуйста, подождите 5 секунд перед следующим изменением.";
            await repository.SavePresenceAsync(presence);
            if (!IsReady) return "Настройки сохранены. Статус применится при подключении бота.";
            try
            {
                await ApplyAsync(presence);
                lastUpdate = DateTimeOffset.UtcNow;
                return "Статус сохранён и отправлен в Discord.";
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to apply bot presence");
                return "Настройки сохранены, но Discord не подтвердил обновление. Повторите позже.";
            }
        }
        finally { gate.Release(); }
    }

    private Task ApplyAsync(BotPresence presence)
    {
        var status = presence.Status switch
        {
            "idle" => UserStatus.Idle, "dnd" => UserStatus.DoNotDisturb,
            "invisible" => UserStatus.Invisible, _ => UserStatus.Online
        };
        var type = presence.ActivityType switch
        {
            "listening" => ActivityType.ListeningTo, "watching" => ActivityType.Watching,
            "competing" => ActivityType.Competing, _ => ActivityType.Playing
        };
        var activity = string.IsNullOrWhiteSpace(presence.ActivityText) ? null : new DiscordActivity(presence.ActivityText, type);
        return client.UpdateStatusAsync(activity, status);
    }
}
