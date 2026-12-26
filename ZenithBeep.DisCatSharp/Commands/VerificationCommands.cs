using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;
using DisCatSharp.Entities;
using DisCatSharp.Enums;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

public sealed class VerificationCommands(VerificationRepository repository, ILogger<VerificationCommands> logger) : ApplicationCommandsModule
{
    [SlashCommand("verification-panel", "Опубликовать панель верификации в канале")]
    public async Task PublishAsync(InteractionContext ctx, [Option("channel", "Текстовый канал")] DiscordChannel? channel = null)
    {
        if (ctx.Guild is null || ctx.Member is null || !VerificationPolicy.CanConfigure(ctx.Member))
        { await UtilityCommands.Reply(ctx, "Недостаточно прав.", true); return; }
        await ctx.CreateResponseAsync(InteractionResponseType.DeferredChannelMessageWithSource,
            new DiscordInteractionResponseBuilder().AsEphemeral());
        var settings = await repository.GetSettingsAsync(ctx.Guild.Id);
        if (settings is not { Enabled: true })
        { await Edit(ctx, "Сначала настройте и включите верификацию в веб-панели."); return; }
        channel ??= ctx.Channel;
        var bot = await ctx.Guild.GetMemberAsync(ctx.Client.CurrentUser.Id);
        if (channel.GuildId != ctx.Guild.Id || channel.Id == settings.ReviewChannelId ||
            !VerificationPolicy.CanPost(channel, bot) || !channel.PermissionsFor(ctx.Member).HasFlag(Permissions.SendMessages))
        { await Edit(ctx, "Выберите текстовый канал, где у вас и бота есть права на отправку сообщений."); return; }
        try
        {
            await channel.SendMessageAsync(VerificationService.BuildPanel(settings));
            await Edit(ctx, $"Панель опубликована в {channel.Mention}.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to publish verification panel");
            await Edit(ctx, "Не удалось опубликовать панель. Проверьте права бота.");
        }
    }

    [SlashCommand("verification-status", "Проверить статус своей заявки")]
    public async Task StatusAsync(InteractionContext ctx)
    {
        if (ctx.Guild is null) { await UtilityCommands.Reply(ctx, "Команда доступна на сервере.", true); return; }
        var latest = await repository.GetLatestAsync(ctx.Guild.Id, ctx.User.Id);
        await UtilityCommands.Reply(ctx, latest is null ? "Вы ещё не подавали заявку." :
            $"Статус вашей заявки: **{VerificationService.StatusText(latest.Status)}**.", true);
    }

    private static Task Edit(InteractionContext ctx, string text) =>
        ctx.EditResponseAsync(new DiscordWebhookBuilder().WithContent(text));
}
