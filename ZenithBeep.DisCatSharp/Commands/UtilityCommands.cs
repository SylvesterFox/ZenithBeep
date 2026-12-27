using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;
using DisCatSharp.Enums;

namespace ZenithBeep.DisCatSharp;

public sealed class UtilityCommands(SystemMessages cards) : ApplicationCommandsModule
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
        `/messages-clean` · `/beep` · `/bugreport` · `/help`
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
        await ctx.Channel.DeleteMessagesAsync(messages);
        await ctx.EditResponseAsync(cards.Edit(ctx.Interaction, Section.System,
            $"Удалено сообщений в {ctx.Channel.Mention} — **{messages.Count}**.", "🧹  Канал очищен"));
    }
}
