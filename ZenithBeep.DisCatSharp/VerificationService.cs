using System.Text.Json;
using DisCatSharp;
using DisCatSharp.Entities;
using DisCatSharp.Enums;
using DisCatSharp.EventArgs;
using Microsoft.Extensions.Logging;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

public sealed class VerificationService(VerificationRepository repository, ILogger<VerificationService> logger)
{
    internal const string PanelButton = "zb:verify:open";
    private const string ModalPrefix = "zb:verify:form:";
    private const string ApprovePrefix = "zb:verify:approve:";
    private const string DenyPrefix = "zb:verify:deny:";
    private sealed record Answer(string Question, string Value);

    public static DiscordMessageBuilder BuildPanel(VerificationSettings settings) =>
        new DiscordMessageBuilder().AddEmbed(new DiscordEmbedBuilder()
            .WithTitle(settings.PanelTitle).WithDescription(settings.PanelDescription)
            .WithColor(new DiscordColor(0x5865F2)).Build())
            .AddComponents(new DiscordButtonComponent(ButtonStyle.Primary, PanelButton, "Пройти верификацию"));

    public async Task OnComponentAsync(DiscordClient client, ComponentInteractionCreateEventArgs e)
    {
        // DisCatSharp delivers modal submissions as component interactions too.
        // A submission has its own interaction ID and needs its own acknowledgement.
        if (e.Interaction.Type == InteractionType.ModalSubmit)
        {
            var formId = e.Interaction.Data.CustomId ?? e.Id;
            if (formId?.StartsWith(ModalPrefix, StringComparison.Ordinal) == true)
                await HandleSubmissionAsync(client, e.Interaction, formId[ModalPrefix.Length..]);
            return;
        }

        if (e.Id == PanelButton)
        {
            try { await OpenAsync(client, e.Interaction); }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unable to open verification modal");
                await TryReplyAsync(e.Interaction, "Не удалось открыть анкету. Попробуйте позже.");
            }
            return;
        }

        var approve = e.Id.StartsWith(ApprovePrefix, StringComparison.Ordinal);
        if (!approve && !e.Id.StartsWith(DenyPrefix, StringComparison.Ordinal)) return;
        if (!Guid.TryParseExact(e.Id[(approve ? ApprovePrefix : DenyPrefix).Length..], "N", out var id)) return;
        await DeferAsync(e.Interaction);
        try { await ReviewAsync(client, e, id, approve); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Verification decision failed for application {ApplicationId}", id);
            await EditAsync(e.Interaction, "Не удалось завершить решение. Проверьте права бота и повторите действие.");
        }
    }

    private async Task OpenAsync(DiscordClient client, DiscordInteraction interaction)
    {
        if (interaction.Guild is not { } guild || interaction.User.IsBot)
        { await ReplyAsync(interaction, "Верификация доступна только на сервере."); return; }
        var settings = await repository.GetSettingsAsync(guild.Id);
        if (settings is not { Enabled: true })
        { await ReplyAsync(interaction, "Верификация сейчас отключена."); return; }
        if (!guild.Roles.ContainsKey(settings.AccessRoleId) || !guild.Channels.ContainsKey(settings.ReviewChannelId))
        { await ReplyAsync(interaction, "Настройки верификации требуют обновления администратором."); return; }
        if (interaction.User is DiscordMember member && member.Roles.Any(x => x.Id == settings.AccessRoleId))
        { await ReplyAsync(interaction, "Вы уже прошли верификацию."); return; }
        var latest = await repository.GetLatestAsync(guild.Id, interaction.User.Id);
        if (latest?.Status == VerificationStates.Approving ||
            latest?.Status == VerificationStates.Pending &&
            (latest.ReviewMessageId is not null || latest.CreatedAt > DateTimeOffset.UtcNow.AddMinutes(-15)))
        { await ReplyAsync(interaction, "Ваша заявка уже на рассмотрении."); return; }

        var questions = JsonSerializer.Deserialize<string[]>(settings.QuestionsJson) ?? [];
        var modal = new DiscordInteractionModalBuilder()
            .WithCustomId(ModalPrefix + settings.Revision.ToString("N")).WithTitle("Анкета верификации");
        for (var i = 0; i < questions.Length; i++)
            modal.AddLabelComponent(new DiscordLabelComponent(questions[i])
                .WithTextComponent(new DiscordTextInputComponent(TextComponentStyle.Paragraph,
                    customId: $"q{i}", required: true, minLength: 1, maxLength: 500)));
        await interaction.CreateInteractionModalResponseAsync(modal);
    }

    private async Task HandleSubmissionAsync(DiscordClient client, DiscordInteraction interaction, string revision)
    {
        try { await DeferAsync(interaction); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to acknowledge verification modal {InteractionId}", interaction.Id);
            return;
        }
        logger.LogInformation("Verification modal {InteractionId} acknowledged", interaction.Id);
        try { await SubmitAsync(client, interaction, revision); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Verification submission failed for interaction {InteractionId}", interaction.Id);
            await EditAsync(interaction, "Не удалось завершить отправку. Проверьте /verification-status перед повторной попыткой.");
        }
    }

    private async Task SubmitAsync(DiscordClient client, DiscordInteraction interaction, string revision)
    {
        if (interaction.Guild is not { } guild || interaction.User.IsBot)
        { await EditAsync(interaction, "Верификация доступна только на сервере."); return; }
        var settings = await repository.GetSettingsAsync(guild.Id);
        if (settings is not { Enabled: true } || settings.Revision.ToString("N") != revision)
        { await EditAsync(interaction, "Настройки изменились. Откройте анкету заново."); return; }

        var member = await guild.GetMemberAsync(interaction.User.Id, fetch: true);
        var bot = await guild.GetMemberAsync(client.CurrentUser.Id);
        if (member.Roles.Any(x => x.Id == settings.AccessRoleId))
        { await EditAsync(interaction, "Вы уже прошли верификацию."); return; }
        if (!guild.Roles.TryGetValue(settings.AccessRoleId, out var role) ||
            !VerificationPolicy.CanGrant(guild, bot, role))
        { await EditAsync(interaction, "Бот не может выдать роль доступа. Попросите администратора проверить права и порядок ролей."); return; }
        if (!guild.Channels.TryGetValue(settings.ReviewChannelId, out var reviewChannel) ||
            !VerificationPolicy.CanPost(reviewChannel, bot))
        { await EditAsync(interaction, "Бот не может отправить заявку в канал модерации. Обратитесь к администратору."); return; }
        if (!VerificationPolicy.ReviewChannelIsPrivate(guild, reviewChannel) ||
            VerificationPolicy.AccessRoleCanSeeReviewChannel(reviewChannel, role.Id) ||
            (reviewChannel.PermissionsFor(member).HasFlag(Permissions.AccessChannels) &&
             !VerificationPolicy.CanReview(member, settings)))
        { await EditAsync(interaction, "Канал заявок доступен обычным участникам. Попросите администратора закрыть его для них."); return; }

        var questions = JsonSerializer.Deserialize<string[]>(settings.QuestionsJson) ?? [];
        var inputs = interaction.Data.ModalComponents.OfType<DiscordLabelComponent>()
            .Select(x => x.Component).OfType<DiscordTextInputComponent>().ToArray();
        var answers = new List<Answer>();
        for (var i = 0; i < questions.Length; i++)
        {
            var value = inputs.FirstOrDefault(x => x.CustomId == $"q{i}")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(value) || value.Length > 500)
            { await EditAsync(interaction, "Заполните все поля анкеты."); return; }
            answers.Add(new(questions[i], value));
        }
        var request = new VerificationApplication
        {
            GuildId = guild.Id, UserId = member.Id, ReviewChannelId = reviewChannel.Id,
            AccessRoleId = role.Id, AnswersJson = JsonSerializer.Serialize(answers)
        };
        if (!await repository.TryCreateAsync(request))
        { await EditAsync(interaction, "Ваша заявка уже на рассмотрении."); return; }

        DiscordMessage? message = null;
        try
        {
            message = await reviewChannel.SendMessageAsync(BuildReview(request));
            await repository.SetReviewMessageAsync(request.Id, message.Id);
            logger.LogInformation("Verification application {ApplicationId} posted to channel {ChannelId}", request.Id, reviewChannel.Id);
        }
        catch
        {
            // If posting failed, do not leave a phantom pending request. If delivery succeeded
            // but saving its ID failed, try removing the unbound message first.
            if (message is not null)
                try { await message.DeleteAsync("Verification delivery failed"); } catch (Exception ex) { logger.LogWarning(ex, "Could not delete orphan review message"); }
            await repository.DeleteUnpublishedAsync(request.Id);
            throw;
        }
        await EditAsync(interaction, "Анкета отправлена модераторам. Результат придёт в личные сообщения; статус можно проверить командой /verification-status.");
    }

    private async Task ReviewAsync(DiscordClient client, ComponentInteractionCreateEventArgs e, Guid id, bool approve)
    {
        if (e.Guild is not { } guild || e.User.IsBot)
        { await EditAsync(e.Interaction, "Нет доступа."); return; }
        var settings = await repository.GetSettingsAsync(guild.Id);
        var reviewer = await guild.GetMemberAsync(e.User.Id, fetch: true);
        if (!VerificationPolicy.CanReview(reviewer, settings))
        { await EditAsync(e.Interaction, "Рассматривать заявки могут только модераторы."); return; }
        var request = await repository.GetAsync(guild.Id, id);
        if (request is null || request.ReviewChannelId != e.Channel.Id ||
            (request.ReviewMessageId is not null && request.ReviewMessageId != e.Message.Id) ||
            e.Message.Author.Id != client.CurrentUser.Id)
        { await EditAsync(e.Interaction, "Заявка не найдена или ещё сохраняется. Повторите попытку."); return; }
        // Recover a message delivered just before a process restart, but not yet bound in PostgreSQL.
        if (request.ReviewMessageId is null && request.Status == VerificationStates.Pending)
        {
            await repository.SetReviewMessageAsync(id, e.Message.Id);
            request = await repository.GetAsync(guild.Id, id);
            if (request?.ReviewMessageId != e.Message.Id)
            { await EditAsync(e.Interaction, "Заявка больше не доступна."); return; }
        }
        if (request.UserId == reviewer.Id)
        { await EditAsync(e.Interaction, "Нельзя рассматривать собственную заявку."); return; }
        if (request.Status is VerificationStates.Approved or VerificationStates.Denied)
        { await FinalizeMessageAsync(e.Message, request); await EditAsync(e.Interaction, "Заявка уже рассмотрена."); return; }
        if (!approve && request.Status == VerificationStates.Approving)
        { await EditAsync(e.Interaction, "Принятие уже началось. Повторите кнопку «Принять», чтобы завершить выдачу роли."); return; }

        DiscordMember? applicant = null;
        DiscordRole? role = null;
        if (approve)
        {
            var bot = await guild.GetMemberAsync(client.CurrentUser.Id);
            if (!guild.Roles.TryGetValue(request.AccessRoleId, out role) || !VerificationPolicy.CanGrant(guild, bot, role) ||
                !VerificationPolicy.ReviewChannelIsPrivate(guild, e.Channel) ||
                VerificationPolicy.AccessRoleCanSeeReviewChannel(e.Channel, role.Id))
            { await EditAsync(e.Interaction, "Бот не может выдать роль. Проверьте её права и положение в иерархии."); return; }
            applicant = await guild.GetMemberAsync(request.UserId, fetch: true);
        }

        var won = await repository.TryDecideAsync(id, guild.Id, reviewer.Id, approve);
        if (!won)
        {
            var current = await repository.GetAsync(guild.Id, id);
            if (!approve || current?.Status != VerificationStates.Approving)
            { await EditAsync(e.Interaction, "Заявка уже обработана другим модератором."); return; }
        }
        if (approve)
        {
            // Granting an existing role is idempotent. Persist the approval intent before
            // touching Discord; after a crash or network error, another click retries it.
            if (!applicant!.Roles.Any(x => x.Id == role!.Id))
                await applicant.GrantRoleAsync(role!, $"Verification application {id:N}");
            if (!await repository.FinishApprovalAsync(id, guild.Id))
            { await EditAsync(e.Interaction, "Заявка уже принята."); return; }
        }

        request = (await repository.GetAsync(guild.Id, id))!;
        await FinalizeMessageAsync(e.Message, request);
        bool notified;
        try
        {
            var user = await client.GetUserAsync(request.UserId);
            await user.SendMessageAsync(approve
                ? $"Ваша заявка на сервере «{guild.Name}» принята. Доступ выдан!"
                : $"Ваша заявка на сервере «{guild.Name}» отклонена. Роль доступа не выдана.");
            notified = true;
        }
        catch (Exception ex)
        {
            logger.LogInformation(ex, "Could not DM verification result for {ApplicationId}", id);
            notified = false;
        }
        await EditAsync(e.Interaction, (approve ? "Заявка принята, роль выдана." : "Заявка отклонена.") +
            (notified ? " Пользователь уведомлён." : " Личные сообщения недоступны; пользователь может узнать результат через /verification-status."));
    }

    private async Task FinalizeMessageAsync(DiscordMessage message, VerificationApplication request)
    {
        try { await message.ModifyAsync(BuildReview(request)); }
        catch (Exception ex) { logger.LogWarning(ex, "Could not update review message for {ApplicationId}", request.Id); }
    }

    private static DiscordMessageBuilder BuildReview(VerificationApplication request)
    {
        var completed = request.Status is VerificationStates.Approved or VerificationStates.Denied;
        var embed = new DiscordEmbedBuilder().WithTitle("Заявка на верификацию")
            .WithDescription($"Пользователь: <@{request.UserId}>\nID: `{request.UserId}`\nРоль: <@&{request.AccessRoleId}>")
            .WithColor(new DiscordColor(request.Status switch { VerificationStates.Approved => 0x3BA55C, VerificationStates.Denied => 0xED4245, _ => 0x5865F2 }))
            .WithTimestamp(request.CreatedAt);
        foreach (var answer in JsonSerializer.Deserialize<Answer[]>(request.AnswersJson) ?? [])
            embed.AddField(new DiscordEmbedField(answer.Question, answer.Value));
        embed.AddField(new DiscordEmbedField("Статус", StatusText(request.Status) + (request.ReviewerId is ulong reviewer ? $" — <@{reviewer}>" : "")));
        return new DiscordMessageBuilder().AddEmbed(embed.Build()).AddComponents(
            new DiscordButtonComponent(ButtonStyle.Success, ApprovePrefix + request.Id.ToString("N"), "Принять", completed),
            new DiscordButtonComponent(ButtonStyle.Danger, DenyPrefix + request.Id.ToString("N"), "Отказать", completed));
    }

    public static string StatusText(string status) => status switch
    {
        VerificationStates.Pending => "На рассмотрении",
        VerificationStates.Approving => "Принятие — выдача роли в процессе",
        VerificationStates.Approved => "Принята",
        VerificationStates.Denied => "Отклонена",
        _ => "Неизвестный статус"
    };

    private static async Task ReplyAsync(DiscordInteraction interaction, string text) =>
        await interaction.CreateResponseAsync(InteractionResponseType.ChannelMessageWithSource,
            new DiscordInteractionResponseBuilder().WithContent(text).AsEphemeral());
    private static async Task DeferAsync(DiscordInteraction interaction) =>
        await interaction.CreateResponseAsync(InteractionResponseType.DeferredChannelMessageWithSource,
            new DiscordInteractionResponseBuilder().AsEphemeral());
    private static async Task EditAsync(DiscordInteraction interaction, string text) =>
        await interaction.EditOriginalResponseAsync(new DiscordWebhookBuilder().WithContent(text));
    private static async Task TryReplyAsync(DiscordInteraction interaction, string text)
    { try { await ReplyAsync(interaction, text); } catch { /* Interaction may have already expired. */ } }
}
