using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;

namespace ZenithBeep.DisCatSharp;

/// <summary>
/// Music command surface kept stable while RustLink voice transport is implemented.
/// Lavalink is intentionally not referenced by the bot anymore.
/// </summary>
public sealed class MusicCommands(SystemMessages cards) : ApplicationCommandsModule
{
    private Task UnavailableAsync(InteractionContext ctx) => cards.Reply(
        ctx,
        Section.Music,
        "Музыка временно отключена: RustLink voice transport ещё разрабатывается.",
        "🎧  Музыкальный модуль");

    [SlashCommand("join", "Connect music bot to voice-channel")]
    public Task JoinAsync(InteractionContext ctx) => UnavailableAsync(ctx);

    [SlashCommand("leave", "Leave from voice channel")]
    public Task LeaveAsync(InteractionContext ctx) => UnavailableAsync(ctx);

    [SlashCommand("play", "Starting playing")]
    public Task PlayAsync(InteractionContext ctx, [Option("url", "Name track")] string query) =>
        UnavailableAsync(ctx);

    [SlashCommand("skip", "Skip tracks")]
    public Task SkipAsync(InteractionContext ctx, [Option("count", "Count of tracks to skip")] long count = 1) =>
        UnavailableAsync(ctx);

    [SlashCommand("queue", "Queue list")]
    public Task QueueAsync(InteractionContext ctx) => UnavailableAsync(ctx);

    [SlashCommand("remove", "Remove a track from the queue")]
    public Task RemoveAsync(InteractionContext ctx, [Option("number", "Track number")] long position) =>
        UnavailableAsync(ctx);

    [SlashCommand("looptrack", "Loop the current track")]
    public Task LoopAsync(InteractionContext ctx) => UnavailableAsync(ctx);

    [SlashCommand("pause", "Pause and resume track")]
    public Task PauseAsync(InteractionContext ctx) => UnavailableAsync(ctx);

    [SlashCommand("clear", "Clear the music queue")]
    public Task ClearAsync(InteractionContext ctx) => UnavailableAsync(ctx);

    [SlashCommand("seek", "Seek track")]
    public Task SeekAsync(InteractionContext ctx, [Option("timecode", "mm:ss or hh:mm:ss")] string timeCode) =>
        UnavailableAsync(ctx);

    [SlashCommand("move", "Move a track in the queue")]
    public Task MoveAsync(InteractionContext ctx, [Option("position", "Track position")] long position) =>
        UnavailableAsync(ctx);
}
