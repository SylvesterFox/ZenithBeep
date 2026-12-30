namespace ZenithBeep.DisCatSharp;

public static class VoiceRoomLifecycle
{
    public static bool ShouldDeleteEmptyRoom(
        bool temporaryRoomExists,
        int connectedMemberCount,
        bool reconnectObserved) =>
        temporaryRoomExists && connectedMemberCount == 0 && !reconnectObserved;
}
