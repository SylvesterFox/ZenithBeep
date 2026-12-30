using DisCatSharp.Enums;
using ZenithBeep.DisCatSharp;

Check(VoiceRoomPermissions.OwnerCanReconnect(VoiceRoomPermissions.OwnerAllowed), "owner can see and reconnect");
Check(VoiceRoomPermissions.CanChangeSettings(VoiceRoomPermissions.OwnerAllowed), "owner can change settings");
Check(VoiceRoomPermissions.KeepsRoomPrivate(
    VoiceRoomPermissions.EveryoneDenied,
    VoiceRoomPermissions.OwnerAllowed), "everyone remains closed");
Check(!VoiceRoomPermissions.OwnerAllowed.HasFlag(Permissions.Administrator), "owner has no administrator");
Check(!VoiceRoomPermissions.OwnerAllowed.HasFlag(Permissions.MoveMembers), "owner has no move-members permission");
Check(VoiceRoomPermissions.BotAllowed.HasFlag(Permissions.MoveMembers), "bot can place the owner in the room");
Check(VoiceRoomLifecycle.ShouldDeleteEmptyRoom(true, 0, false), "empty room can be deleted after grace period");
Check(!VoiceRoomLifecycle.ShouldDeleteEmptyRoom(true, 0, true), "reconnect cancels empty-room deletion");
Check(!VoiceRoomLifecycle.ShouldDeleteEmptyRoom(true, 1, false), "occupied room is retained");
Check(!VoiceRoomLifecycle.ShouldDeleteEmptyRoom(false, 0, false), "missing room metadata is retained nowhere");
Check(VoiceRoomPermissions.OwnerAllowed ==
      (Permissions.AccessChannels | Permissions.UseVoice | Permissions.ManageChannels),
    "owner overwrite is stable for repeated application");

static void Check(bool success, string scenario)
{
    if (!success)
    {
        throw new Exception(scenario);
    }

    Console.WriteLine($"PASS {scenario}");
}
