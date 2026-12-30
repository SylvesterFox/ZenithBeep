using DisCatSharp.Enums;

namespace ZenithBeep.DisCatSharp;

/// <summary>
/// Permission masks used by temporary voice rooms.
/// </summary>
public static class VoiceRoomPermissions
{
    public const Permissions EveryoneDenied = Permissions.AccessChannels | Permissions.UseVoice;

    public const Permissions OwnerAllowed =
        Permissions.AccessChannels |
        Permissions.UseVoice |
        Permissions.ManageChannels;

    public const Permissions BotAllowed = OwnerAllowed | Permissions.MoveMembers;

    public static bool OwnerCanReconnect(Permissions allowed) =>
        allowed.HasFlag(Permissions.AccessChannels) && allowed.HasFlag(Permissions.UseVoice);

    public static bool CanChangeSettings(Permissions allowed) =>
        allowed.HasFlag(Permissions.ManageChannels);

    public static bool KeepsRoomPrivate(Permissions everyoneDenied, Permissions ownerAllowed) =>
        everyoneDenied.HasFlag(Permissions.AccessChannels) &&
        everyoneDenied.HasFlag(Permissions.UseVoice) &&
        OwnerCanReconnect(ownerAllowed);
}
