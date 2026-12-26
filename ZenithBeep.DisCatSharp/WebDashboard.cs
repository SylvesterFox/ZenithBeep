using System.Net;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DisCatSharp;
using DisCatSharp.Entities;
using DisCatSharp.Enums;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

internal static class WebDashboard
{
    private const string DiscordScheme = "Discord";
    private static readonly string[] StatusValues = ["online", "idle", "dnd", "invisible"];
    private static readonly string[] ActivityValues = ["playing", "listening", "watching", "competing"];
    private sealed record OAuthGuild([property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("owner")] bool Owner,
        [property: JsonPropertyName("permissions")] string Permissions);

    public static void Configure(WebApplicationBuilder builder, BotOptions options)
    {
        if (!ulong.TryParse(options.DISCORD_CLIENT_ID, out _) || string.IsNullOrWhiteSpace(options.DISCORD_CLIENT_SECRET))
            throw new InvalidOperationException("Set DISCORD_CLIENT_ID and DISCORD_CLIENT_SECRET to enable the dashboard.");
        var uri = PublicUri(options);
        builder.Services.AddAntiforgery(o =>
        {
            o.Cookie.Name = "ZenithBeep.Csrf";
            o.Cookie.SecurePolicy = uri.Scheme == "https" ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        });
        var protection = builder.Services.AddDataProtection().SetApplicationName("ZenithBeep");
        if (!string.IsNullOrWhiteSpace(options.WEB_DATA_PROTECTION_PATH))
            protection.PersistKeysToFileSystem(new DirectoryInfo(options.WEB_DATA_PROTECTION_PATH));
        builder.Services.AddHttpClient("DiscordOAuth", c => c.Timeout = TimeSpan.FromSeconds(15));
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(o =>
            {
                o.LoginPath = "/login";
                o.Cookie.Name = "ZenithBeep.Session";
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Cookie.SecurePolicy = uri.Scheme == "https" ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                o.ExpireTimeSpan = TimeSpan.FromHours(2);
                o.SlidingExpiration = false;
            })
            .AddOAuth(DiscordScheme, o =>
            {
                o.ClientId = options.DISCORD_CLIENT_ID;
                o.ClientSecret = options.DISCORD_CLIENT_SECRET;
                o.CallbackPath = "/signin-discord";
                o.AuthorizationEndpoint = "https://discord.com/oauth2/authorize";
                o.TokenEndpoint = "https://discord.com/api/v10/oauth2/token";
                o.UserInformationEndpoint = "https://discord.com/api/v10/users/@me";
                o.Scope.Add("identify");
                o.Scope.Add("guilds");
                o.SaveTokens = true;
                o.CorrelationCookie.SameSite = SameSiteMode.Lax;
                o.CorrelationCookie.SecurePolicy = uri.Scheme == "https" ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                o.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, "id");
                o.ClaimActions.MapJsonKey(ClaimTypes.Name, "username");
                o.Events.OnCreatingTicket = async ctx =>
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, ctx.Options.UserInformationEndpoint);
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ctx.AccessToken);
                    using var response = await ctx.Backchannel.SendAsync(request, ctx.HttpContext.RequestAborted);
                    response.EnsureSuccessStatusCode();
                    using var user = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ctx.HttpContext.RequestAborted));
                    ctx.RunClaimActions(user.RootElement);
                };
                o.Events.OnRemoteFailure = ctx =>
                {
                    ctx.HandleResponse();
                    ctx.Response.Redirect("/?loginFailed=1");
                    return Task.CompletedTask;
                };
            });
        builder.Services.AddAuthorization();
        if (!string.IsNullOrWhiteSpace(options.WEB_TRUSTED_PROXY))
        {
            if (!IPAddress.TryParse(options.WEB_TRUSTED_PROXY, out var address))
                throw new InvalidOperationException("WEB_TRUSTED_PROXY must be the IP of your reverse proxy.");
            builder.Services.Configure<ForwardedHeadersOptions>(o =>
            {
                o.ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
                o.KnownNetworks.Clear();
                o.KnownProxies.Clear();
                o.KnownProxies.Add(address);
                o.AllowedHosts.Add(uri.Host);
                o.ForwardLimit = 1;
            });
        }
    }

    public static void Map(WebApplication app, BotOptions options)
    {
        var publicUri = PublicUri(options);
        if (!string.IsNullOrWhiteSpace(options.WEB_TRUSTED_PROXY)) app.UseForwardedHeaders();
        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            ctx.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";
            if (!string.Equals(ctx.Request.Host.Host, publicUri.Host, StringComparison.OrdinalIgnoreCase) ||
                (ctx.Request.Host.Port ?? (ctx.Request.IsHttps ? 443 : 80)) != publicUri.Port ||
                ctx.Request.Scheme != publicUri.Scheme)
            {
                ctx.Response.StatusCode = 400;
                await ctx.Response.WriteAsync("Use the configured WEB_PUBLIC_URL.");
                return;
            }
            await next();
        });
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapGet("/login", () => Results.Challenge(new AuthenticationProperties { RedirectUri = "/" }, [DiscordScheme]));
        app.MapPost("/logout", async (HttpContext ctx, IAntiforgery csrf) =>
        {
            if (!await ValidFormAsync(ctx, csrf)) return Results.BadRequest("Invalid CSRF token.");
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/");
        }).RequireAuthorization();

        app.MapGet("/", HomeAsync);
        app.MapGet("/servers/{guildId}", ServerAsync).RequireAuthorization();
        app.MapPost("/servers/{guildId}", SaveServerAsync).RequireAuthorization();
        app.MapGet("/admin", AdminAsync).RequireAuthorization();
        app.MapPost("/admin", SaveAdminAsync).RequireAuthorization();
    }

    private static Uri PublicUri(BotOptions options)
    {
        if (!Uri.TryCreate(options.WEB_PUBLIC_URL, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.AbsolutePath != "/" || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
            !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidOperationException("WEB_PUBLIC_URL must be an HTTPS origin (HTTP only for localhost).");
        return uri;
    }

    private static ulong UserId(HttpContext ctx) => ulong.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    private static bool IsBotAdmin(HttpContext ctx, BotOptions options) =>
        UserId(ctx) != 0 && options.BOT_ADMIN_IDS.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(s => ulong.TryParse(s, out var id) && id == UserId(ctx));

    private static async Task<IReadOnlyList<OAuthGuild>?> UserGuildsAsync(HttpContext ctx, IHttpClientFactory clients)
    {
        var token = await ctx.GetTokenAsync("access_token");
        if (string.IsNullOrEmpty(token)) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://discord.com/api/v10/users/@me/guilds?limit=200");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await clients.CreateClient("DiscordOAuth").SendAsync(request, ctx.RequestAborted);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<OAuthGuild[]>(cancellationToken: ctx.RequestAborted) ?? [];
    }

    private static bool OAuthCanConfigure(OAuthGuild guild)
    {
        if (guild.Owner) return true;
        if (!long.TryParse(guild.Permissions, out var raw)) return false;
        var p = (Permissions)raw;
        return p.HasFlag(Permissions.Administrator) || p.HasFlag(Permissions.ManageGuild | Permissions.ManageRoles);
    }

    // Live membership + role permission check, not a permission claim cached at login.
    private static async Task<(DiscordGuild Guild, DiscordMember Member)?> AccessAsync(HttpContext ctx, DiscordClient client, ulong guildId)
    {
        if (UserId(ctx) == 0 || !client.Guilds.TryGetValue(guildId, out var guild)) return null;
        try { return (guild, await guild.GetMemberAsync(UserId(ctx), fetch: true)); }
        catch (global::DisCatSharp.Exceptions.NotFoundException) { return null; }
        catch (global::DisCatSharp.Exceptions.UnauthorizedException) { return null; }
    }

    private static async Task<IResult> HomeAsync(HttpContext ctx, BotOptions options, DiscordClient client, IHttpClientFactory clients, IAntiforgery csrf)
    {
        if (ctx.User.Identity?.IsAuthenticated != true)
            return Page(ctx, options, csrf, "Вход", """
                <section class="login"><div class="brandmark">Z</div><h1>ZenithBeep</h1>
                <p>Управление ботом и настройками ваших Discord-серверов.</p>
                <a class="button" href="/login">Войти через Discord</a></section>
                """ + (ctx.Request.Query.ContainsKey("loginFailed") ? "<p class='notice'>Не удалось войти. Проверьте авторизацию Discord и попробуйте снова.</p>" : ""));
        var guilds = await UserGuildsAsync(ctx, clients);
        if (guilds is null)
            return Page(ctx, options, csrf, "Серверы", "<p class='notice'>Не удалось получить серверы из Discord. Попробуйте обновить страницу или войдите снова.</p>");
        var cards = new StringBuilder();
        foreach (var g in guilds.Where(g => ulong.TryParse(g.Id, out var id) && client.Guilds.ContainsKey(id)).OrderBy(g => g.Name))
        {
            var mode = OAuthCanConfigure(g) ? "Можно настроить" : "Участник";
            cards.Append($"""
                <a class="guild-card" href="/servers/{E(g.Id)}"><div class="guild-icon">{E(Initial(g.Name))}</div>
                <div><h3>{E(g.Name)}</h3><span class="muted">{mode}</span></div><span class="arrow">›</span></a>
                """);
        }
        var empty = cards.Length == 0 ? "<div class='card'>Пока нет общих серверов с ботом. Если бот только подключается, обновите страницу.</div>" : "";
        return Page(ctx, options, csrf, "Серверы", $"""
            <header><h1>Ваши серверы</h1><p>Выберите сервер, на котором установлен ZenithBeep.</p></header>
            <div class="guild-grid">{cards}{empty}</div>
            """);
    }

    private static async Task<IResult> ServerAsync(HttpContext ctx, ulong guildId, BotOptions options, DiscordClient client,
        VerificationRepository repository, IAntiforgery csrf)
    {
        var access = await AccessAsync(ctx, client, guildId);
        if (access is null) return Results.NotFound();
        var (guild, member) = access.Value;
        var settings = await repository.GetSettingsAsync(guildId) ?? new VerificationSettings { GuildId = guildId };
        if (!VerificationPolicy.CanConfigure(member))
            return Page(ctx, options, csrf, guild.Name, $"""
                <header><h1>{E(guild.Name)}</h1><p>Настройки сервера</p></header>
                <section class="card"><h2>Верификация</h2><p>{(settings.Enabled ? "Включена" : "Отключена")}</p>
                <p class="muted">Изменять настройки могут только администраторы или участники с правами управления сервером и ролями.</p></section>
                """);
        return await ServerFormAsync(ctx, options, csrf, client, guild, member, settings, ctx.Request.Query.ContainsKey("saved") ? "Настройки сохранены." : null);
    }

    private static async Task<IResult> ServerFormAsync(HttpContext ctx, BotOptions options, IAntiforgery csrf, DiscordClient client,
        DiscordGuild guild, DiscordMember member, VerificationSettings settings, string? notice)
    {
        var bot = await guild.GetMemberAsync(client.CurrentUser.Id);
        var channels = guild.Channels.Values.Where(c => VerificationPolicy.CanPost(c, bot) &&
            VerificationPolicy.ReviewChannelIsPrivate(guild, c) && c.PermissionsFor(member).HasFlag(Permissions.AccessChannels))
            .OrderBy(c => c.Name).Select(c => Option(c.Id.ToString(), "#" + c.Name, settings.ReviewChannelId.ToString()));
        var roles = guild.Roles.Values.Where(r => VerificationPolicy.CanSelectRole(guild, member, bot, r))
            .OrderByDescending(r => r.Position).Select(r => Option(r.Id.ToString(), r.Name, settings.AccessRoleId.ToString()));
        var moderators = guild.Roles.Values.Where(r => r.Id != guild.Id && !r.IsManaged && (member.IsOwner || r.Position < member.Hierarchy))
            .OrderByDescending(r => r.Position).Select(r => Option(r.Id.ToString(), r.Name, settings.ReviewerRoleId?.ToString() ?? ""));
        var questions = JsonSerializer.Deserialize<string[]>(settings.QuestionsJson) ?? [];
        var questionFields = string.Concat(Enumerable.Range(0, 3).Select(i =>
            $"<label>Вопрос {i + 1}<input name='q{i}' maxlength='45' {(i == 0 ? "required" : "")} value='{E(i < questions.Length ? questions[i] : "")}' placeholder='Текст вопроса'></label>"));
        return Page(ctx, options, csrf, guild.Name, $"""
            <header><a class="back" href="/">← Серверы</a><h1>{E(guild.Name)}</h1><p>Настройки верификации</p></header>
            {Notice(notice)}
            <form method="post" class="form-stack">
              {Token(ctx, csrf)}
              <section class="card"><div class="section-head"><div><h2>Верификация</h2><p>Приём заявок на доступ к серверу.</p></div>
                <label class="toggle"><input type="checkbox" name="enabled" value="true" {(settings.Enabled ? "checked" : "")}> Включена</label></div>
                <label>Закрытый канал модерации<select name="reviewChannel">{Option("", "Выберите канал", settings.ReviewChannelId == 0 ? "" : settings.ReviewChannelId.ToString())}{string.Concat(channels)}</select></label>
                <small>Появляются только текстовые каналы с запретом просмотра для @everyone и доступом у бота. Не выдавайте роль доступа к этому каналу.</small>
                <label>Роль после принятия<select name="accessRole">{Option("", "Выберите роль", settings.AccessRoleId == 0 ? "" : settings.AccessRoleId.ToString())}{string.Concat(roles)}</select></label>
                <small>Роль должна быть ниже роли бота и не иметь административных прав.</small>
                <label>Дополнительная роль модератора<select name="reviewerRole">{Option("", "Только модераторы и администраторы", settings.ReviewerRoleId?.ToString() ?? "")}{string.Concat(moderators)}</select></label>
              </section>
              <section class="card"><h2>Панель в Discord</h2>
                <label>Заголовок<input name="panelTitle" maxlength="100" required value="{E(settings.PanelTitle)}"></label>
                <label>Описание<textarea name="panelDescription" maxlength="1000" required rows="3">{E(settings.PanelDescription)}</textarea></label>
                <small>После сохранения отправьте /verification-panel в Discord. Для изменения текста уже опубликованной панели создайте новую.</small>
              </section>
              <section class="card"><h2>Вопросы анкеты</h2><p>От одного до трёх вопросов. Ответы видны только в закрытом канале модерации.</p>{questionFields}</section>
              <div class="actions"><button type="submit">Сохранить настройки</button></div>
            </form>
            """);
    }

    private static async Task<IResult> SaveServerAsync(HttpContext ctx, ulong guildId, BotOptions options, DiscordClient client,
        VerificationRepository repository, IAntiforgery csrf)
    {
        if (!await ValidFormAsync(ctx, csrf)) return Results.BadRequest("Invalid CSRF token.");
        var access = await AccessAsync(ctx, client, guildId);
        if (access is null) return Results.NotFound();
        var (guild, member) = access.Value;
        if (!VerificationPolicy.CanConfigure(member)) return Results.StatusCode(403);
        var form = await ctx.Request.ReadFormAsync();
        var enabled = form["enabled"] == "true";
        var title = form["panelTitle"].ToString().Trim();
        var description = form["panelDescription"].ToString().Trim();
        var questions = Enumerable.Range(0, 3).Select(i => form[$"q{i}"].ToString().Trim()).Where(q => q.Length > 0).ToArray();
        var current = await repository.GetSettingsAsync(guildId) ?? new VerificationSettings { GuildId = guildId };
        if (title.Length is < 1 or > 100 || description.Length is < 1 or > 1000 || questions.Length == 0 ||
            questions.Any(q => q.Length > 45 || q.Contains('\n') || q.Contains('\r')))
            return await ServerFormAsync(ctx, options, csrf, client, guild, member, current, "Проверьте длину заголовка, описания и вопросов.");

        var settings = new VerificationSettings { GuildId = guildId, Enabled = enabled, PanelTitle = title,
            PanelDescription = description, QuestionsJson = JsonSerializer.Serialize(questions) };
        var bot = await guild.GetMemberAsync(client.CurrentUser.Id);
        var channelValid = ulong.TryParse(form["reviewChannel"], out var channelId) && guild.Channels.TryGetValue(channelId, out var channel) &&
            VerificationPolicy.CanPost(channel, bot) && VerificationPolicy.ReviewChannelIsPrivate(guild, channel) &&
            channel.PermissionsFor(member).HasFlag(Permissions.AccessChannels);
        var roleValid = ulong.TryParse(form["accessRole"], out var roleId) && guild.Roles.TryGetValue(roleId, out var role) &&
            VerificationPolicy.CanSelectRole(guild, member, bot, role);
        if (enabled && (!channelValid || !roleValid))
            return await ServerFormAsync(ctx, options, csrf, client, guild, member, current, "Выберите закрытый канал и доступную боту роль.");
        if (channelValid && roleValid && VerificationPolicy.AccessRoleCanSeeReviewChannel(guild.Channels[channelId], roleId))
            return await ServerFormAsync(ctx, options, csrf, client, guild, member, current, "Роль доступа не должна иметь разрешение на просмотр канала модерации.");
        settings.ReviewChannelId = channelValid ? channelId : 0;
        settings.AccessRoleId = roleValid ? roleId : 0;
        if (!string.IsNullOrEmpty(form["reviewerRole"]))
        {
            if (!ulong.TryParse(form["reviewerRole"], out var modRoleId) || modRoleId == guild.Id || modRoleId == roleId ||
                !guild.Roles.TryGetValue(modRoleId, out var modRole) || modRole.IsManaged || (!member.IsOwner && modRole.Position >= member.Hierarchy))
                return await ServerFormAsync(ctx, options, csrf, client, guild, member, current, "Выберите корректную дополнительную роль модератора.");
            settings.ReviewerRoleId = modRoleId;
        }
        await repository.SaveSettingsAsync(settings);
        return Results.Redirect($"/servers/{guildId}?saved=1");
    }

    private static async Task<IResult> AdminAsync(HttpContext ctx, BotOptions options, VerificationRepository repository, IAntiforgery csrf)
    {
        if (!IsBotAdmin(ctx, options)) return Results.StatusCode(403);
        return AdminForm(ctx, options, csrf, await repository.GetPresenceAsync(), null);
    }

    private static IResult AdminForm(HttpContext ctx, BotOptions options, IAntiforgery csrf, BotPresence presence, string? notice) =>
        Page(ctx, options, csrf, "Админ-панель", $"""
            <header><h1>Админ-панель</h1><p>Глобальные настройки ZenithBeep для всех серверов.</p></header>{Notice(notice)}
            <form method="post" class="form-stack">{Token(ctx, csrf)}
              <section class="card"><h2>Статус бота</h2>
              <label>Статус<select name="status">{Option("online", "В сети", presence.Status)}{Option("idle", "Не активен", presence.Status)}{Option("dnd", "Не беспокоить", presence.Status)}{Option("invisible", "Невидимый", presence.Status)}</select></label>
              <label>Тип активности<select name="activityType">{Option("playing", "Играет в", presence.ActivityType)}{Option("listening", "Слушает", presence.ActivityType)}{Option("watching", "Смотрит", presence.ActivityType)}{Option("competing", "Соревнуется в", presence.ActivityType)}</select></label>
              <label>Текст активности<input name="activityText" maxlength="128" value="{E(presence.ActivityText)}" placeholder="Например: ZenithBeep"></label>
              <small>Оставьте поле пустым, чтобы убрать активность. Изменения сохраняются в PostgreSQL.</small></section>
              <div class="actions"><button type="submit">Сохранить статус</button></div>
            </form>
            """);

    private static async Task<IResult> SaveAdminAsync(HttpContext ctx, BotOptions options, IAntiforgery csrf,
        VerificationRepository repository, PresenceService service)
    {
        if (!IsBotAdmin(ctx, options)) return Results.StatusCode(403);
        if (!await ValidFormAsync(ctx, csrf)) return Results.BadRequest("Invalid CSRF token.");
        var form = await ctx.Request.ReadFormAsync();
        var status = form["status"].ToString();
        var activityType = form["activityType"].ToString();
        var activityText = form["activityText"].ToString().Trim();
        if (!StatusValues.Contains(status) || !ActivityValues.Contains(activityType) || activityText.Length > 128)
            return AdminForm(ctx, options, csrf, await repository.GetPresenceAsync(), "Недопустимый статус или тип активности.");
        var notice = await service.SaveAsync(new BotPresence { Status = status, ActivityType = activityType, ActivityText = activityText });
        return AdminForm(ctx, options, csrf, await repository.GetPresenceAsync(), notice);
    }

    private static async Task<bool> ValidFormAsync(HttpContext ctx, IAntiforgery csrf)
    {
        if (!ctx.Request.HasFormContentType) return false;
        try { await csrf.ValidateRequestAsync(ctx); return true; }
        catch (AntiforgeryValidationException) { return false; }
    }
    private static string Token(HttpContext ctx, IAntiforgery csrf)
    {
        var token = csrf.GetAndStoreTokens(ctx);
        return $"<input type='hidden' name='{E(token.FormFieldName)}' value='{E(token.RequestToken)}'>";
    }
    private static string E(string? text) => HtmlEncoder.Default.Encode(text ?? "");
    private static string Initial(string text) => string.IsNullOrWhiteSpace(text) ? "?" : StringInfo.GetNextTextElement(text).ToUpperInvariant();
    private static string Option(string value, string label, string selected) =>
        $"<option value='{E(value)}' {(value == selected ? "selected" : "")}>{E(label)}</option>";
    private static string Notice(string? message) => message is null ? "" : $"<p class='notice' role='status'>{E(message)}</p>";

    private static IResult Page(HttpContext ctx, BotOptions options, IAntiforgery csrf, string title, string body)
    {
        var signedIn = ctx.User.Identity?.IsAuthenticated == true;
        var nav = signedIn ? $"""
            <nav><a href="/">Серверы</a>{(IsBotAdmin(ctx, options) ? "<a href='/admin'>Админ-панель</a>" : "")}</nav>
            <div class="account"><span>{E(ctx.User.Identity?.Name)}</span><form method="post" action="/logout">{Token(ctx, csrf)}<button class="secondary">Выйти</button></form></div>
            """ : "";
        return Results.Content($$"""
            <!doctype html><html lang="ru"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{E(title)}} — ZenithBeep</title><style>{{Css}}</style></head>
            <body><aside><a class="brand" href="/"><span class="brandmark">Z</span>ZenithBeep</a>{{nav}}</aside>
            <main>{{body}}</main></body></html>
            """, "text/html; charset=utf-8");
    }

    private const string Css = """
        :root{color-scheme:dark;--bg:#11131b;--panel:#1b1f2c;--edge:#303646;--text:#f1f3f9;--muted:#a3adbf;--accent:#8a95ff;--button:#5969e7}
        *{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:15px/1.55 system-ui,sans-serif;display:grid;grid-template-columns:245px minmax(0,1fr);min-height:100vh}
        a{color:inherit;text-decoration:none}aside{background:#161925;border-right:1px solid var(--edge);padding:26px 18px;display:flex;flex-direction:column;gap:32px}
        .brand{display:flex;align-items:center;gap:12px;font-size:19px;font-weight:750}.brandmark{display:grid;place-items:center;background:var(--button);border-radius:11px;width:38px;height:38px;font-weight:800;color:white}
        nav{display:grid;gap:7px}nav a{padding:10px 12px;border-radius:8px;color:var(--muted)}nav a:hover,nav a:focus-visible{background:var(--panel);color:var(--text)}
        .account{margin-top:auto;display:grid;gap:10px;color:var(--muted);overflow-wrap:anywhere}.account form{margin:0}
        main{width:100%;max-width:1120px;padding:48px clamp(20px,5vw,65px);margin:0 auto}header{margin-bottom:28px}h1{font-size:clamp(28px,4vw,36px);line-height:1.2;letter-spacing:-.7px;margin:0 0 8px}h2{font-size:20px;margin:0 0 8px}h3{font-size:16px;margin:0 0 2px;overflow-wrap:anywhere}p{margin:0 0 12px;color:var(--muted)}small,.muted{color:var(--muted);font-size:13px}.back{display:inline-block;color:var(--accent);margin-bottom:16px}
        .guild-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(250px,100%),1fr));gap:16px}.guild-card,.card{background:var(--panel);border:1px solid var(--edge);border-radius:13px;padding:24px}.guild-card{display:flex;align-items:center;gap:14px;padding:18px;transition:border-color .15s}.guild-card:hover{border-color:var(--accent)}.guild-icon{background:#303958;border-radius:12px;width:48px;height:48px;display:grid;place-items:center;color:#c5ccff;font-size:22px;font-weight:700;flex-shrink:0}.arrow{margin-left:auto;color:var(--muted);font-size:25px}
        .form-stack{display:grid;gap:18px;max-width:800px}.card{display:grid;gap:14px}.card h2,.card p{margin:0}.section-head{display:flex;justify-content:space-between;align-items:center;gap:16px;flex-wrap:wrap}
        label{display:grid;gap:6px;font-weight:600}input,select,textarea,button{font:inherit}input:not([type=checkbox]),select,textarea{width:100%;min-width:0;background:#111520;border:1px solid #3a4155;color:var(--text);padding:10px 12px;border-radius:7px}textarea{resize:vertical}input:focus,select:focus,textarea:focus,a:focus-visible,button:focus-visible{outline:2px solid var(--accent);outline-offset:2px}
        .toggle{display:flex;align-items:center;gap:9px;font-weight:500;white-space:nowrap}input[type=checkbox]{accent-color:var(--accent);width:18px;height:18px}.actions{display:flex;justify-content:flex-end}
        button,.button{background:var(--button);color:white;border:0;border-radius:8px;display:inline-flex;align-items:center;justify-content:center;padding:11px 20px;font-weight:650;cursor:pointer}button:hover,.button:hover{background:#6978f1}.secondary{background:transparent;border:1px solid var(--edge);color:var(--muted);padding:7px 12px}.notice{border:1px solid #525e91;background:#232c48;color:#e3e7ff;padding:13px 16px;border-radius:8px;margin-bottom:18px}.login{min-height:65vh;display:flex;flex-direction:column;align-items:center;justify-content:center;text-align:center;gap:16px}.login .brandmark{width:66px;height:66px;font-size:30px}
        @media(max-width:700px){body{display:block}aside{flex-direction:row;align-items:center;flex-wrap:wrap;gap:12px;padding:14px;border-right:0;border-bottom:1px solid var(--edge)}nav{display:flex;gap:2px}.account{margin:0 0 0 auto;display:flex;align-items:center}.account span{display:none}main{padding:25px 16px}.card{padding:18px}.actions button{width:100%}}
        """;
}
