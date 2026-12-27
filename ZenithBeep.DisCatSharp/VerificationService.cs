using System.Text.Json;
using DisCatSharp;
using DisCatSharp.Entities;
using DisCatSharp.Enums;
using DisCatSharp.EventArgs;
using Microsoft.Extensions.Logging;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

public sealed class VerificationService(VerificationRepository repository, SystemMessages cards, ILogger<VerificationService> logger)
{
    internal const string PanelButton = "zb:verify:open";
    private const string ModalPrefix = "zb:verify:form:";
    private const string ApprovePrefix = "zb:verify:approve:";
    private const string DenyPrefix = "zb:verify:deny:";

    internal DiscordMessageBuilder BuildPanel(VerificationSettings settings, Permissions permissions) =>
        cards.Message(settings.GuildId, Section.Verification, settings.PanelDescription, settings.PanelTitle, permissions)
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

        var questions = VerificationQuestion.Read(settings.QuestionsJson);
        if (VerificationQuestion.Validate(questions) is not null)
        { await ReplyAsync(interaction, "Попросите администратора проверить вопросы анкеты."); return; }
        var modal = new DiscordInteractionModalBuilder()
            .WithCustomId(ModalPrefix + settings.Revision.ToString("N")).WithTitle("Анкета верификации");
        for (var i = 0; i < questions.Length; i++)
        {
            var question = questions[i];
            var label = new DiscordLabelComponent(question.Label);
            if (question.Kind == VerificationQuestion.Text)
                label = label.WithTextComponent(new DiscordTextInputComponent(TextComponentStyle.Paragraph,
                    customId: $"q{i}", required: true, minLength: 1, maxLength: 500));
            else
            {
                var multiple = question.Kind == VerificationQuestion.Multiple;
                var choices = question.Options.Select((value, index) =>
                    new DiscordStringSelectComponentOption(value, VerificationQuestion.OptionId(index))).ToList();
                label = label.WithSelectComponent(new DiscordStringSelectComponent(
                    multiple ? "Выберите один или несколько вариантов" : "Выберите один вариант",
                    choices, customId: $"q{i}", minOptions: 1, maxOptions: multiple ? choices.Count : 1));
            }
            modal.AddLabelComponent(label);
        }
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

        var questions = VerificationQuestion.Read(settings.QuestionsJson);
        var inputs = interaction.Data.ModalComponents.OfType<DiscordLabelComponent>()
            .Select(x => x.Component).ToArray();
        if (VerificationQuestion.Validate(questions) is not null || inputs.Length != questions.Length)
        { await EditAsync(interaction, "Поля анкеты не совпадают. Откройте её заново."); return; }
        var answers = new List<VerificationAnswer>();
        for (var i = 0; i < questions.Length; i++)
        {
            var key = $"q{i}";
            var text = inputs.OfType<DiscordTextInputComponent>().FirstOrDefault(x => x.CustomId == key);
            var select = inputs.OfType<DiscordStringSelectComponent>().FirstOrDefault(x => x.CustomId == key);
            var value = questions[i].Resolve(text?.Value, select?.SelectedValues);
            if (value is null)
            { await EditAsync(interaction, $"Проверьте ответ на вопрос {i + 1} и заполните анкету заново."); return; }
            answers.Add(new(questions[i].Label, value));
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
            message = await reviewChannel.SendMessageAsync(BuildReview(request, reviewChannel.PermissionsFor(bot)));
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
        var reviewer = await guild.GetMemberAsync(e.User.Id, fetch: true);
        var result = await DecideAsync(client, guild, reviewer, id, approve, e.Message);
        await EditAsync(e.Interaction, result);
    }

    internal async Task<string> DecideAsync(DiscordClient client, DiscordGuild guild, DiscordMember reviewer,
        Guid id, bool approve, DiscordMessage? source = null)
    {
        var settings = await repository.GetSettingsAsync(guild.Id);
        if (reviewer.GuildId != guild.Id || reviewer.IsBot || !VerificationPolicy.CanReview(reviewer, settings))
            return "Рассматривать заявки могут только модераторы.";
        var request = await repository.GetAsync(guild.Id, id);
        if (request is null || !guild.Channels.TryGetValue(request.ReviewChannelId, out var channel) ||
            !VerificationPolicy.CanReadApplications(guild, channel, reviewer))
            return "Заявка не найдена или нет доступа к каналу модерации.";
        if (source is not null && (source.ChannelId != channel.Id || source.Author.Id != client.CurrentUser.Id ||
            (request.ReviewMessageId is not null && request.ReviewMessageId != source.Id)))
            return "Сообщение не соответствует заявке.";
        if (request.UserId == reviewer.Id) return "Нельзя рассматривать собственную заявку.";
        // Recover a message delivered just before a process restart, but not yet bound in PostgreSQL.
        if (request.ReviewMessageId is null)
        {
            if (source is null) return "Заявка ещё не опубликована.";
            await repository.SetReviewMessageAsync(id, source.Id);
            request = await repository.GetAsync(guild.Id, id);
            if (request?.ReviewMessageId != source.Id) return "Заявка больше не доступна.";
        }
        if (request.Status is VerificationStates.Approved or VerificationStates.Denied)
        {
            if (source is not null) await FinalizeMessageAsync(client, guild, channel, source, request);
            return "Заявка уже рассмотрена.";
        }
        if (!approve && request.Status == VerificationStates.Approving)
            return "Принятие уже началось. Повторите выдачу роли.";

        DiscordMember? applicant = null;
        DiscordRole? role = null;
        if (approve)
        {
            var bot = await guild.GetMemberAsync(client.CurrentUser.Id);
            if (!guild.Roles.TryGetValue(request.AccessRoleId, out role) || !VerificationPolicy.CanGrant(guild, bot, role) ||
                VerificationPolicy.AccessRoleCanSeeReviewChannel(channel, role.Id))
                return "Бот не может выдать роль. Проверьте её права и положение в иерархии.";
            applicant = await guild.GetMemberAsync(request.UserId, fetch: true);
        }

        if (request.Status != VerificationStates.Approving &&
            !await repository.TryDecideAsync(id, guild.Id, reviewer.Id, approve))
            return "Другой модератор уже начал обработку заявки.";
        if (approve)
        {
            // Granting an existing role is idempotent. Persist the approval intent before
            // touching Discord; after a crash or network error, another click retries it.
            if (!applicant!.Roles.Any(x => x.Id == role!.Id))
                await applicant.GrantRoleAsync(role!, $"Verification application {id:N}");
            if (!await repository.FinishApprovalAsync(id, guild.Id)) return "Заявка уже принята.";
        }

        request = (await repository.GetAsync(guild.Id, id))!;
        var synced = await FinalizeMessageAsync(client, guild, channel, source, request);
        bool notified;
        try
        {
            var user = await client.GetUserAsync(request.UserId);
            await user.SendMessageAsync(cards.Message(guild.Id, Section.Verification, approve
                ? $"Ваша заявка на сервере «{guild.Name}» принята. Доступ выдан!"
                : $"Ваша заявка на сервере «{guild.Name}» отклонена. Роль доступа не выдана.",
                approve ? "✅  Заявка принята" : "❌  Заявка отклонена"));
            notified = true;
        }
        catch (Exception ex)
        {
            logger.LogInformation(ex, "Could not DM verification result for {ApplicationId}", id);
            notified = false;
        }
        return (approve ? "Заявка принята, роль выдана." : "Заявка отклонена.") +
            (notified ? " Пользователь уведомлён." : " Личные сообщения недоступны. Результат доступен через /verification-status.") +
            (synced ? "" : " Не удалось обновить сообщение в Discord.");
    }

    private async Task<bool> FinalizeMessageAsync(DiscordClient client, DiscordGuild guild, DiscordChannel channel,
        DiscordMessage? message, VerificationApplication request)
    {
        try
        {
            message ??= await channel.GetMessageAsync(request.ReviewMessageId!.Value);
            if (message.Author.Id != client.CurrentUser.Id || message.ChannelId != channel.Id) return false;
            var bot = await guild.GetMemberAsync(client.CurrentUser.Id);
            await message.ModifyAsync(BuildReview(request, channel.PermissionsFor(bot)));
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not update review message for {ApplicationId}", request.Id);
            return false;
        }
    }

    private DiscordMessageBuilder BuildReview(VerificationApplication request, Permissions permissions)
    {
        var completed = request.Status is VerificationStates.Approved or VerificationStates.Denied;
        var description = $"Пользователь: <@{request.UserId}>\nID: `{request.UserId}`\nРоль: <@&{request.AccessRoleId}>";
        var title = request.Status switch
        {
            VerificationStates.Approved => "✅  Заявка принята",
            VerificationStates.Denied => "❌  Заявка отклонена",
            _ => "📋  Заявка на верификацию"
        };
        var embed = new DiscordEmbedBuilder().WithTimestamp(request.CreatedAt);
        foreach (var answer in JsonSerializer.Deserialize<VerificationAnswer[]>(request.AnswersJson) ?? [])
            embed.AddField(new DiscordEmbedField(answer.Question, answer.Value));
        embed.AddField(new DiscordEmbedField("Статус", StatusText(request.Status) + (request.ReviewerId is ulong reviewer ? $" — <@{reviewer}>" : "")));
        return cards.Message(request.GuildId, Section.Verification, description, title, permissions, embed).AddComponents(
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

    private async Task ReplyAsync(DiscordInteraction interaction, string text) =>
        await interaction.CreateResponseAsync(InteractionResponseType.ChannelMessageWithSource,
            cards.Response(interaction, Section.Verification, text));
    private static async Task DeferAsync(DiscordInteraction interaction) =>
        await interaction.CreateResponseAsync(InteractionResponseType.DeferredChannelMessageWithSource,
            new DiscordInteractionResponseBuilder().AsEphemeral());
    private async Task EditAsync(DiscordInteraction interaction, string text) =>
        await interaction.EditOriginalResponseAsync(cards.Edit(interaction, Section.Verification, text));
    private async Task TryReplyAsync(DiscordInteraction interaction, string text)
    { try { await ReplyAsync(interaction, text); } catch { /* Interaction may have already expired. */ } }
}
