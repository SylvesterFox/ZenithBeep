using System.Globalization;
using DisCatSharp;
using Microsoft.AspNetCore.Antiforgery;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

internal static partial class WebDashboard
{
    private static async Task<IResult> GeneralAsync(HttpContext ctx, ulong guildId, BotOptions options,
        DiscordClient client, VerificationRepository repository, GuildAppearanceStore appearance, IAntiforgery csrf)
    {
        var access = await AccessAsync(ctx, client, guildId);
        if (access is null) return Results.NotFound();
        var (guild, member) = access.Value;
        var settings = await repository.GetSettingsAsync(guildId);
        var color = $"#{appearance.GetColor(guildId):X6}";
        var canEdit = VerificationPolicy.CanConfigure(member);
        var controls = canEdit ? $"""
            <label for="hex-color">Цвет Embed</label>
            <div class="color-controls">
              <input aria-label="Выбрать цвет" type="color" id="color-picker" value="{color}">
              <input id="hex-color" name="color" value="{color}" minlength="7" maxlength="7" pattern="#[a-fA-F0-9]+" required
                     spellcheck="false" title="Укажите цвет в формате #RRGGBB">
              <button type="button" class="secondary" data-color="#{GuildAppearanceStore.DefaultColor:X6}">По умолчанию</button>
            </div>
            <div class="swatches" aria-label="Готовые цвета">
              {Swatch("5865F2", "Индиго")}{Swatch("9B76FF", "Сиреневый")}{Swatch("E774B4", "Розовый")}
              {Swatch("FF686B", "Коралловый")}{Swatch("FFB54A", "Янтарный")}{Swatch("47CB95", "Мятный")}
              {Swatch("41CCDB", "Бирюзовый")}{Swatch("499DFF", "Голубой")}
            </div>
            <script defer src="/general.js"></script>
            """ : $"""
            <strong>Цвет Embed · {color}</strong>
            <p>Менять цвет могут владелец, администраторы и участники с правами управления сервером и ролями.</p>
            """;
        var notice = canEdit && ctx.Request.Query["saved"] == "1" ? "Цвет системных сообщений сохранён." : null;
        return Page(ctx, options, csrf, "Общие", $"""
            {ServerHeader(guild, member, settings, ServerTab.General)}
            {Notice(notice)}
            <form method="post" class="form-stack">
              {(canEdit ? Token(ctx, csrf) : "")}
              <section class="card appearance">
                <h2>Системные сообщения</h2>
                <p>Цвет полоски слева применяется к новым ответам бота, уведомлениям и панелям этого сервера.</p>
                {controls}
                <h3>Предпросмотр в Discord</h3>
                <div id="embed-preview" style="border-left-color:{color}">
                  <strong>🔒 &nbsp;Комната закрыта</strong>
                  <span>Вход в <span class="channel-mention">🔊 Голосовая комната</span> ограничен.</span>
                  <img src="/covers/voice.png" width="640" height="100" alt="">
                  <small>ZenithBeep</small>
                </div>
                <small>Для показа обложек боту нужны разрешения «Встраивать ссылки» и «Прикреплять файлы».</small>
              </section>
              {(canEdit ? "<div class='actions'><button type='submit'>Сохранить настройки</button></div>" : "")}
            </form>
            """);
    }

    private static string Swatch(string hex, string label) =>
        $"<button type='button' data-color='#{hex}' aria-label='{label}' title='{label}' style='background:#{hex}'></button>";

    private static async Task<IResult> SaveGeneralAsync(HttpContext ctx, ulong guildId, DiscordClient client,
        GuildAppearanceStore appearance, IAntiforgery csrf)
    {
        if (!await ValidFormAsync(ctx, csrf)) return Results.BadRequest("Invalid CSRF token.");
        var access = await AccessAsync(ctx, client, guildId);
        if (access is null) return Results.NotFound();
        if (!VerificationPolicy.CanConfigure(access.Value.Member)) return Results.StatusCode(403);
        var form = await ctx.Request.ReadFormAsync();
        var hex = form["color"].ToString();
        if (hex.Length != 7 || hex[0] != '#' || !hex[1..].All(char.IsAsciiHexDigit))
            return Results.BadRequest("Укажите цвет в формате #RRGGBB.");
        var color = int.Parse(hex[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        await appearance.SaveAsync(guildId, color);
        return Results.Redirect($"/servers/{guildId}/general?saved=1");
    }
}
