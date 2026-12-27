using DisCatSharp.Entities;
using DisCatSharp.Enums;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

internal static class VerificationPolicy
{
    public static bool CanConfigure(DiscordMember member) =>
        member.IsOwner || member.Permissions.HasFlag(Permissions.Administrator) ||
        member.Permissions.HasFlag(Permissions.ManageGuild | Permissions.ManageRoles);

    public static bool CanReview(DiscordMember member, VerificationSettings? settings) =>
        member.IsOwner || member.Permissions.HasFlag(Permissions.Administrator) ||
        member.Permissions.HasFlag(Permissions.ManageRoles) ||
        member.Permissions.HasFlag(Permissions.ModerateMembers) ||
        settings?.ReviewerRoleId is ulong roleId && member.Roles.Any(r => r.Id == roleId);

    public static bool CanReadApplications(DiscordGuild guild, DiscordChannel channel, DiscordMember reviewer) =>
        channel.Type == ChannelType.Text && ReviewChannelIsPrivate(guild, channel) &&
        (reviewer.IsOwner || reviewer.Permissions.HasFlag(Permissions.Administrator) ||
         channel.PermissionsFor(reviewer).HasFlag(Permissions.AccessChannels | Permissions.ReadMessageHistory));

    private const Permissions Privileged = Permissions.Administrator | Permissions.ManageGuild |
        Permissions.ManageRoles | Permissions.ManageChannels | Permissions.KickMembers |
        Permissions.BanMembers | Permissions.ModerateMembers | Permissions.ManageWebhooks |
        Permissions.ManageMessages | Permissions.ManageThreads | Permissions.ManageNicknames;

    public static bool CanGrant(DiscordGuild guild, DiscordMember bot, DiscordRole role) =>
        role.Id != guild.Id && !role.IsManaged && role.Position < bot.Hierarchy &&
        (role.Permissions & Privileged) == 0 &&
        (bot.Permissions.HasFlag(Permissions.Administrator) || bot.Permissions.HasFlag(Permissions.ManageRoles));

    public static bool CanSelectRole(DiscordGuild guild, DiscordMember actor, DiscordMember bot, DiscordRole role) =>
        CanGrant(guild, bot, role) && (actor.IsOwner || role.Position < actor.Hierarchy);

    public static bool CanPost(DiscordChannel channel, DiscordMember bot)
    {
        var permissions = channel.PermissionsFor(bot);
        return channel.Type == ChannelType.Text &&
            (permissions.HasFlag(Permissions.Administrator) ||
            permissions.HasFlag(Permissions.AccessChannels | Permissions.SendMessages | Permissions.EmbedLinks));
    }

    public static bool ReviewChannelIsPrivate(DiscordGuild guild, DiscordChannel channel) =>
        channel.PermissionOverwrites.Any(x => x.Id == guild.Id && x.Denied.HasFlag(Permissions.AccessChannels));

    public static bool AccessRoleCanSeeReviewChannel(DiscordChannel channel, ulong roleId) =>
        channel.PermissionOverwrites.Any(x => x.Id == roleId && x.Allowed.HasFlag(Permissions.AccessChannels));
}
