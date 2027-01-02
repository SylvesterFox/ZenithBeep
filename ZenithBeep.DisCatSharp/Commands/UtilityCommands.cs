using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;
using DisCatSharp.Enums;
using Microsoft.Extensions.Logging;

namespace ZenithBeep.DisCatSharp;

public sealed class UtilityCommands(SystemMessages cards, ILogger<UtilityCommands> logger) : ApplicationCommandsModule
{
    [SlashCommand("beep", "ping command!")]
    public Task BeepAsync(InteractionContext ctx) => cards.Reply(ctx, Section.System, "Бип! Бот на связи.", "⚡  Проверка связи");

    [SlashCommand("help", "Get list commands")]
    public Task HelpAsync(InteractionContext ctx) => cards.Reply(ctx, Section.System, """
        **Голосовые комнаты**
        `/lobby-create` · `/lobby-delete` · `/vclock`

        **Роли**
        `/roleselector-create` · `/roleselector-delrole` · `/roleselector-list`

        **Верификация**
        `/verification-panel` · `/verification-status`

        **Музыка**
        `/join` · `/leave` · `/play` · `/skip` · `/queue` · `/remove` · `/looptrack` · `/pause` · `/clear` · `/seek` · `/move`

        **Сервис**
        `/messages-clean` · `/beep` · `/bugreport` · `/rustlink-status` · `/help`
        """, "📖  Команды бота");

    [SlashCommand("bugreport", "Bug report command")]
    public Task BugReportAsync(InteractionContext ctx) => cards.Reply(ctx, Section.System,
        "Опишите проблему и шаги для её повторения в [GitHub Issues](https://github.com/SylvesterFox/ZenithBeep/issues).", "🐞  Сообщить об ошибке");

    [SlashCommand("messages-clean", "Delete messages from channel")]
    [ApplicationCommandRequireUserPermissions(Permissions.Administrator)]
    public async Task CleanAsync(InteractionContext ctx, [Option("count", "Count of messages to delete")] long count)
    {
        await SystemMessages.DeferAsync(ctx);
        var messages = await ctx.Channel.GetMessagesAsync((int)Math.Clamp(count, 1, 100));
        var cutoff = DateTimeOffset.UtcNow.AddDays(-14);
        var recent = messages.Where(message => message.CreationTimestamp > cutoff).ToList();
        var old = messages.Where(message => message.CreationTimestamp <= cutoff).ToList();
        var deleted = 0;
        var failed = 0;

        // Discord bulk-delete rejects every batch containing a message older than
        // two weeks. Keep the fast endpoint for recent messages and delete older
        // messages one by one, which Discord permits.
        if (recent.Count >= 2)
        {
            try
            {
                await ctx.Channel.DeleteMessagesAsync(recent, "ZenithBeep message cleanup");
                deleted += recent.Count;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Bulk message cleanup failed in channel {ChannelId}", ctx.Channel.Id);
                foreach (var message in recent)
                {
                    try { await message.DeleteAsync("ZenithBeep message cleanup"); deleted++; }
                    catch (Exception itemEx)
                    {
                        failed++;
                        logger.LogWarning(itemEx, "Message cleanup failed for message {MessageId}", message.Id);
                    }
                }
            }
        }
        else
        {
            foreach (var message in recent)
            {
                try { await message.DeleteAsync("ZenithBeep message cleanup"); deleted++; }
                catch (Exception ex)
                {
                    failed++;
                    logger.LogWarning(ex, "Message cleanup failed for message {MessageId}", message.Id);
                }
            }
        }

        foreach (var message in old)
        {
            try { await message.DeleteAsync("ZenithBeep message cleanup"); deleted++; }
            catch (Exception ex)
            {
                failed++;
                logger.LogWarning(ex, "Old message cleanup failed for message {MessageId}", message.Id);
            }
        }

        var result = failed == 0
            ? $"Удалено сообщений в {ctx.Channel.Mention} — **{deleted}**."
            : $"Удалено сообщений — **{deleted}** из **{messages.Count}**. Не удалось удалить — **{failed}**. Проверьте право Manage Messages у бота.";
        await ctx.EditResponseAsync(cards.Edit(ctx.Interaction, Section.System,
            result, "🧹  Канал очищен"));
    }
}
