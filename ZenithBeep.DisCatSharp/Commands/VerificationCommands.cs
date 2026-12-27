using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;
using DisCatSharp.Entities;
using DisCatSharp.Enums;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

public sealed class VerificationCommands(VerificationRepository repository, VerificationService verification, SystemMessages cards, ILogger<VerificationCommands> logger) : ApplicationCommandsModule
{
    [SlashCommand("verification-panel", "Опубликовать панель верификации в канале")]
    public async Task PublishAsync(InteractionContext ctx, [Option("channel", "Текстовый канал")] DiscordChannel? channel = null)
    {
        if (ctx.Guild is null || ctx.Member is null || !VerificationPolicy.CanConfigure(ctx.Member))
        { await cards.Reply(ctx, Section.Verification, "Недостаточно прав."); return; }
        await SystemMessages.DeferAsync(ctx);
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
            await channel.SendMessageAsync(verification.BuildPanel(settings, channel.PermissionsFor(bot)));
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
        if (ctx.Guild is null) { await cards.Reply(ctx, Section.Verification, "Команда доступна на сервере."); return; }
        var latest = await repository.GetLatestAsync(ctx.Guild.Id, ctx.User.Id);
        await cards.Reply(ctx, Section.Verification, latest is null ? "Вы ещё не подавали заявку." :
            $"Статус вашей заявки: **{VerificationService.StatusText(latest.Status)}**.");
    }

    private Task Edit(InteractionContext ctx, string text) =>
        ctx.EditResponseAsync(cards.Edit(ctx.Interaction, Section.Verification, text));
}
