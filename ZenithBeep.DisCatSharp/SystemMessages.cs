using DisCatSharp.ApplicationCommands.Context;
using DisCatSharp.Entities;
using DisCatSharp.Enums;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

internal enum Section { System, Voice, Music, Roles, Verification }

public sealed class SystemMessages(GuildAppearanceStore appearances, IWebHostEnvironment environment)
{
    private const string CoverName = "zenith.png";
    private readonly Dictionary<Section, byte[]?> covers = Enum.GetValues<Section>()
        .ToDictionary(section => section, section => ReadCover(environment, section));

    private static byte[]? ReadCover(IWebHostEnvironment environment, Section section)
    {
        var file = environment.WebRootFileProvider.GetFileInfo($"covers/{section.ToString().ToLowerInvariant()}.png");
        if (!file.Exists) return null;
        using var source = file.CreateReadStream();
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string Heading(Section section) => section switch
    {
        Section.Voice => "🎙️  Голосовые комнаты",
        Section.Music => "🎧  Музыка",
        Section.Roles => "🏷️  Роли",
        Section.Verification => "🛡️  Верификация",
        _ => "✨  ZenithBeep"
    };

    private static string Limit(string text, int length) => text.Length <= length ? text :
        text[..(char.IsHighSurrogate(text[length - 2]) ? length - 2 : length - 1)] + "…";

    private static bool Allows(Permissions permissions, Permissions required) =>
        permissions.HasFlag(Permissions.Administrator) || permissions.HasFlag(required);

    private static Permissions PermissionsFor(DiscordInteraction interaction) =>
        interaction.Guild is null ? Permissions.All : interaction.AppPermissions;

    private DiscordEmbed Card(ulong guildId, Section section, string text, string? title, Permissions permissions,
        Action<string, Stream> attach, DiscordEmbedBuilder? embed = null)
    {
        embed ??= new DiscordEmbedBuilder().WithTimestamp(DateTimeOffset.UtcNow);
        embed.WithTitle(title ?? Heading(section)).WithDescription(Limit(text, 4096))
            .WithColor(new DiscordColor(appearances.GetColor(guildId))).WithFooter("ZenithBeep");
        if (Allows(permissions, Permissions.AttachFiles) && covers[section] is { } bytes)
        {
            // Discord reads each stream during the asynchronous send. Never share a cursor between users.
            attach(CoverName, new MemoryStream(bytes, writable: false));
            embed.WithImageUrl($"attachment://{CoverName}");
        }
        return embed.Build();
    }

    internal DiscordMessageBuilder Message(ulong guildId, Section section, string text, string? title = null,
        Permissions permissions = Permissions.All, DiscordEmbedBuilder? embed = null)
    {
        var message = new DiscordMessageBuilder();
        return message.AddEmbed(Card(guildId, section, text, title, permissions,
            (name, stream) => message.AddFile(name, stream), embed));
    }

    internal DiscordInteractionResponseBuilder Response(DiscordInteraction interaction, Section section,
        string text, string? title = null)
    {
        var response = new DiscordInteractionResponseBuilder().AsEphemeral();
        var permissions = PermissionsFor(interaction);
        if (!Allows(permissions, Permissions.EmbedLinks)) return response.WithContent(Limit(text, 2000));
        return response.AddEmbed(Card(interaction.Guild?.Id ?? 0, section, text, title, permissions,
            (name, stream) => response.AddFile(name, stream)));
    }

    internal DiscordWebhookBuilder Edit(DiscordInteraction interaction, Section section, string text, string? title = null)
    {
        var response = new DiscordWebhookBuilder();
        var permissions = PermissionsFor(interaction);
        if (!Allows(permissions, Permissions.EmbedLinks)) return response.WithContent(Limit(text, 2000));
        return response.AddEmbed(Card(interaction.Guild?.Id ?? 0, section, text, title, permissions,
            (name, stream) => response.AddFile(name, stream)));
    }

    internal Task Reply(InteractionContext ctx, Section section, string text, string? title = null) =>
        ctx.CreateResponseAsync(InteractionResponseType.ChannelMessageWithSource,
            Response(ctx.Interaction, section, text, title));

    internal static Task DeferAsync(InteractionContext ctx) =>
        ctx.CreateResponseAsync(InteractionResponseType.DeferredChannelMessageWithSource,
            new DiscordInteractionResponseBuilder().AsEphemeral());
}
