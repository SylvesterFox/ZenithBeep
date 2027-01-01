using System.Text;
using System.Text.Json;
using DisCatSharp;
using DisCatSharp.Entities;
using Microsoft.AspNetCore.Antiforgery;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

internal static partial class WebDashboard
{
    private const int PageSize = 10;

    private enum ServerTab { General, Verification, Applications, Twitch }

    private static string ServerHeader(DiscordGuild guild, DiscordMember member, VerificationSettings? settings,
        ServerTab current = ServerTab.Verification)
    {
        var root = $"/servers/{guild.Id}";
        string Active(ServerTab tab) => current == tab ? "aria-current='page'" : "";
        var tab = VerificationPolicy.CanReview(member, settings)
            ? $"<a href='{root}/applications' {Active(ServerTab.Applications)}>Заявки</a>" : "";
        return $"""
            <header><a class="back" href="/">← Серверы</a><h1>{E(guild.Name)}</h1>
              <nav class="tabs" aria-label="Разделы сервера">
                <a href="{root}/general" {Active(ServerTab.General)}>Общие</a>
                <a href="{root}/twitch" {Active(ServerTab.Twitch)}>Twitch</a>
                <a href="{root}" {Active(ServerTab.Verification)}>Верификация</a>{tab}
              </nav>
            </header>
            """;
    }

    private static string QuestionEditor(VerificationQuestion[] questions) => $"""
        <section class="card" id="question-editor" data-limit="{VerificationQuestion.Limit}">
          <div class="section-head"><h2>Вопросы анкеты</h2><span class="muted" id="question-count" aria-live="polite"></span></div>
          <div id="questions">{string.Concat(questions.Select(QuestionField))}</div>
          <template id="new-question">{QuestionField(new("", VerificationQuestion.Text, []))}</template>
          <button type="button" class="secondary add-question" id="add-question">+ Добавить вопрос</button>
          <small>До 5 обязательных вопросов по 45 символов. После сохранения новая анкета откроется по уже опубликованной кнопке.</small>
        </section>
        <script defer src="/verification.js"></script>
        """;

    private static string QuestionField(VerificationQuestion question) => $"""
        <fieldset class="question">
          <div class="section-head">
            <strong class="question-name">Вопрос</strong>
            <div class="tools">
              <button type="button" class="secondary" data-move="-1" aria-label="Переместить выше">↑</button>
              <button type="button" class="secondary" data-move="1" aria-label="Переместить ниже">↓</button>
              <button type="button" class="secondary remove" data-remove>Удалить</button>
            </div>
          </div>
          <label>Текст вопроса<input name="question" maxlength="45" required value="{E(question.Label)}" placeholder="Например, как вы узнали о сервере?"></label>
          <label>Тип ответа<select name="kind">
            {Option(VerificationQuestion.Text, "Текст", question.Kind)}
            {Option(VerificationQuestion.Single, "Один вариант из списка", question.Kind)}
            {Option(VerificationQuestion.Multiple, "Несколько вариантов из списка", question.Kind)}
          </select></label>
          <label class="choices" {(question.Kind == VerificationQuestion.Text ? "hidden" : "")}>Варианты ответа
            <textarea name="choices" rows="4" maxlength="2600" placeholder="Друзья&#10;Поиск&#10;Социальные сети">{E(string.Join("\n", question.Options))}</textarea>
            <small>От 2 до 25 разных вариантов, каждый с новой строки, до 100 символов. При множественном выборе весь список ограничен 1024 символами.</small>
          </label>
        </fieldset>
        """;

    private static VerificationQuestion[]? ReadQuestionForm(IFormCollection form)
    {
        var labels = form["question"];
        var kinds = form["kind"];
        var choices = form["choices"];
        if (labels.Count is < 1 or > VerificationQuestion.Limit ||
            labels.Count != kinds.Count || labels.Count != choices.Count) return null;
        var questions = new VerificationQuestion[labels.Count];
        for (var i = 0; i < labels.Count; i++)
        {
            var kind = kinds[i] ?? "";
            var options = kind == VerificationQuestion.Text ? Array.Empty<string>() :
                (choices[i] ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            questions[i] = new((labels[i] ?? "").Trim(), kind, options);
        }
        return questions;
    }

    private static async Task<IResult> ApplicationsAsync(HttpContext ctx, ulong guildId, BotOptions options,
        DiscordClient client, VerificationRepository repository, IAntiforgery csrf)
    {
        var access = await AccessAsync(ctx, client, guildId);
        if (access is null) return Results.NotFound();
        return await ApplicationListAsync(ctx, options, repository, csrf, access.Value.Guild, access.Value.Member);
    }

    private static async Task<IResult> DecideApplicationAsync(HttpContext ctx, ulong guildId, BotOptions options,
        DiscordClient client, VerificationRepository repository, VerificationService service, IAntiforgery csrf,
        ILogger<VerificationService> logger)
    {
        if (!await ValidFormAsync(ctx, csrf)) return Results.BadRequest("Invalid CSRF token.");
        var access = await AccessAsync(ctx, client, guildId);
        if (access is null) return Results.NotFound();
        var (guild, reviewer) = access.Value;
        var form = await ctx.Request.ReadFormAsync();
        var action = form["decision"].ToString();
        if (!Guid.TryParseExact(form["application"].ToString(), "N", out var id) ||
            action is not ("approve" or "deny")) return Results.BadRequest();
        string notice;
        try
        {
            notice = await service.DecideAsync(client, guild, reviewer, id, action == "approve");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Dashboard decision failed for application {ApplicationId}", id);
            notice = "Не удалось завершить действие. Проверьте статус заявки, наличие участника и права бота.";
        }
        return await ApplicationListAsync(ctx, options, repository, csrf, guild, reviewer, notice);
    }

    private static async Task<IResult> DeleteApplicationAsync(HttpContext ctx, ulong guildId, BotOptions options,
        DiscordClient client, VerificationRepository repository, IAntiforgery csrf)
    {
        if (!await ValidFormAsync(ctx, csrf)) return Results.BadRequest("Invalid CSRF token.");
        var access = await AccessAsync(ctx, client, guildId);
        if (access is null) return Results.NotFound();
        var (guild, reviewer) = access.Value;
        var settings = await repository.GetSettingsAsync(guildId);
        if (!VerificationPolicy.CanReview(reviewer, settings)) return Results.StatusCode(403);
        if (!Guid.TryParseExact((await ctx.Request.ReadFormAsync())["application"].ToString(), "N", out var id))
            return Results.BadRequest();
        var channels = guild.Channels.Values.Where(c => VerificationPolicy.CanReadApplications(guild, c, reviewer))
            .Select(c => c.Id).ToArray();
        var deleted = await repository.DeleteHistoryAsync(guildId, id, channels);
        return await ApplicationListAsync(ctx, options, repository, csrf, guild, reviewer,
            deleted ? "Заявка удалена из истории веб-панели. Сообщение в Discord сохранено." :
                "Заявка не найдена в истории или уже удалена.");
    }

    private static async Task<IResult> ApplicationListAsync(HttpContext ctx, BotOptions options,
        VerificationRepository repository, IAntiforgery csrf, DiscordGuild guild, DiscordMember member, string? notice = null)
    {
        var settings = await repository.GetSettingsAsync(guild.Id);
        if (!VerificationPolicy.CanReview(member, settings)) return Results.StatusCode(403);
        var channels = guild.Channels.Values.Where(c => VerificationPolicy.CanReadApplications(guild, c, member))
            .Select(c => c.Id).ToArray();
        var history = ctx.Request.Query["view"] == "history";
        var page = int.TryParse(ctx.Request.Query["page"], out var n) && n > 0 && n <= int.MaxValue / PageSize ? n : 1;
        var rows = await repository.ListPublishedAsync(guild.Id, channels, history, (page - 1) * PageSize, PageSize + 1);
        var path = $"/servers/{guild.Id}/applications";
        var prefix = $"{path}?view={(history ? "history" : "pending")}&amp;page=";
        var cards = new StringBuilder();
        var token = Token(ctx, csrf);
        foreach (var row in rows.Take(PageSize))
            cards.Append(ApplicationCard(guild, member, row, token, history));
        if (rows.Count == 0)
        {
            var empty = page > 1 ? "На этой странице больше нет заявок." :
                history ? "Рассмотренных заявок пока нет." : "Нет заявок на рассмотрении.";
            cards.Append($"<div class='card'>{empty}</div>");
        }
        if (settings is { Enabled: true } && !channels.Contains(settings.ReviewChannelId))
            cards.Append("<p>Для просмотра новых анкет нужен доступ к закрытому каналу модерации и истории его сообщений.</p>");
        return Page(ctx, options, csrf, "Заявки", $"""
            {ServerHeader(guild, member, settings, ServerTab.Applications)}
            <div class="form-stack">
              <div class="section-head">
                <nav class="filters" aria-label="Статус заявок">
                  <a href="{path}" {(!history ? "aria-current='page'" : "")}>На рассмотрении</a>
                  <a href="{path}?view=history" {(history ? "aria-current='page'" : "")}>История</a>
                </nav>
                <a href="{prefix}{page}" class="refresh">Обновить</a>
              </div>
              {Notice(notice)}
              {cards}
              <div class="pager">
                {(page > 1 ? $"<a href='{prefix}{page - 1}'>← Назад</a>" : "")}
                {(rows.Count > PageSize ? $"<a href='{prefix}{page + 1}'>Далее →</a>" : "")}
              </div>
            </div>
            """);
    }

    private static string ApplicationCard(DiscordGuild guild, DiscordMember reviewer, VerificationApplication row,
        string token, bool history)
    {
        string MemberName(ulong id) => guild.Members.TryGetValue(id, out var member)
            ? $"{E(member.DisplayName)} <small>({id})</small>" : $"ID {id}";
        var role = guild.Roles.TryGetValue(row.AccessRoleId, out var target) ? E(target.Name) : $"ID {row.AccessRoleId}";
        var answers = JsonSerializer.Deserialize<VerificationAnswer[]>(row.AnswersJson) ?? [];
        var fields = string.Concat(answers.Select(a => $"<dt>{E(a.Question)}</dt><dd>{E(a.Value)}</dd>"));
        var active = row.Status is VerificationStates.Pending or VerificationStates.Approving;
        var buttons = "";
        if (active && row.UserId == reviewer.Id)
            buttons = "<small>Вашу заявку должен рассмотреть другой модератор.</small>";
        else if (active)
            buttons = $"""
                <form method="post" class="decision">
                  {token}<input type="hidden" name="application" value="{row.Id:N}">
                  <button class="accept" name="decision" value="approve">{(row.Status == VerificationStates.Approving ? "Повторить выдачу роли" : "Принять")}</button>
                  {(row.Status == VerificationStates.Pending ? "<button class='deny' name='decision' value='deny'>Отказать</button>" : "")}
                </form>
                """;
        else if (history)
            buttons = $"""
                <form method="post" action="/servers/{guild.Id}/applications/delete" class="decision">
                  {token}<input type="hidden" name="application" value="{row.Id:N}">
                  <button class="delete-history" type="submit">Удалить и разрешить повторную подачу</button>
                </form>
                """;
        var reviewerInfo = row.ReviewerId is ulong id
            ? $"<small>Модератор · {MemberName(id)} {row.DecidedAt?.ToString("dd.MM.yyyy HH:mm 'UTC'")}</small>" : "";
        return $"""
            <article class="card application">
              <div class="section-head"><h3>{MemberName(row.UserId)}</h3>
                <span class="state {E(row.Status)}">{E(VerificationService.StatusText(row.Status))}</span></div>
              <div class="muted">{row.CreatedAt:dd.MM.yyyy HH:mm} UTC · Роль {role}</div>
              <dl>{fields}</dl>
              {reviewerInfo}
              <div class="section-head">
                <a class="refresh" href="https://discord.com/channels/{guild.Id}/{row.ReviewChannelId}/{row.ReviewMessageId}" target="_blank" rel="noopener noreferrer">Открыть в Discord ↗</a>
                {buttons}
              </div>
            </article>
            """;
    }
}

