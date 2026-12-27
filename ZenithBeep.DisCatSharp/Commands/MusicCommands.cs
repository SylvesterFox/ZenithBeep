using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;
using DisCatSharp.Lavalink;
using DisCatSharp.Lavalink.Entities;
using DisCatSharp.Lavalink.Enums;

namespace ZenithBeep.DisCatSharp;

/// <summary>Music commands backed by DisCatSharp.Lavalink's built-in per-guild queue.</summary>
public sealed class MusicCommands(BotOptions options, SystemMessages cards) : ApplicationCommandsModule
{
    private bool Enabled => options.AUDIO_SERVICES;

    private Task ReplyAsync(InteractionContext ctx, string message) => cards.Reply(ctx, Section.Music, message);
    private Task DisabledAsync(InteractionContext ctx) => ReplyAsync(ctx, "Музыкальный модуль отключён.");
    private LavalinkGuildPlayer? GetPlayer(InteractionContext ctx) => ctx.Client.GetLavalink().GetGuildPlayer(ctx.Guild);

    [SlashCommand("join", "Connect music bot to voice-channel")]
    public async Task JoinAsync(InteractionContext ctx)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var voice = ctx.Member?.VoiceState?.Channel;
        if (voice is null) { await ReplyAsync(ctx, "Сначала подключитесь к голосовому каналу."); return; }
        var session = ctx.Client.GetLavalink().ConnectedSessions.Values.FirstOrDefault();
        if (session is null) { await ReplyAsync(ctx, "Музыкальный сервер пока недоступен."); return; }
        await session.ConnectAsync(voice);
        await ReplyAsync(ctx, $"Подключился к {voice.Mention}.");
    }

    [SlashCommand("leave", "Leave from voice channel")]
    public async Task LeaveAsync(InteractionContext ctx)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player is null) { await ReplyAsync(ctx, "Нет подключения к музыкальному серверу."); return; }
        await player.DisconnectAsync();
        await ReplyAsync(ctx, "Отключился от голосового канала.");
    }

    [SlashCommand("play", "Statring playing")]
    public async Task PlayAsync(InteractionContext ctx, [Option("url", "Name track")] string query)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player is null) { await ReplyAsync(ctx, "Сначала подключите бота командой `/join`."); return; }
        var result = await player.LoadTracksAsync(LavalinkSearchType.Youtube, query);
        if (result.LoadType is LavalinkLoadResultType.Empty or LavalinkLoadResultType.Error) { await ReplyAsync(ctx, $"По запросу «{query}» ничего не найдено."); return; }
        if (result.LoadType == LavalinkLoadResultType.Track) player.AddToQueue(result.GetResultAs<LavalinkTrack>());
        else player.AddToQueue(result.GetResultAs<LavalinkPlaylist>());
        player.PlayQueue();
        await ReplyAsync(ctx, "Запись добавлена в очередь.");
    }

    [SlashCommand("skip", "Skiping track")]
    public async Task SkipAsync(InteractionContext ctx, [Option("count", "Counts tracks skip")] long count = 1)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player?.CurrentTrack is null) { await ReplyAsync(ctx, "Сейчас ничего не играет."); return; }
        for (var i = 0; i < Math.Clamp(count, 1, 25); i++) await player.SkipAsync();
        await ReplyAsync(ctx, "Трек пропущен.");
    }

    [SlashCommand("queue", "Queue list")]
    public async Task QueueAsync(InteractionContext ctx)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player is null) { await ReplyAsync(ctx, "Нет подключения к музыкальному серверу."); return; }
        var tracks = player.Queue.Take(15).Select((track, index) => $"`{index + 1}.` {track.Info.Title}").ToList();
        await ReplyAsync(ctx, tracks.Count > 0 ? string.Join('\n', tracks) : "Очередь пуста.");
    }

    [SlashCommand("remove", "Remove track from queue")]
    public async Task RemoveAsync(InteractionContext ctx, [Option("Nunber", "Removing number track from queue.")] long position)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player is null || position < 1 || position > player.Queue.Count) { await ReplyAsync(ctx, $"В очереди нет трека под номером `{position}`."); return; }
        player.RemoveFromQueueAt((int)position - 1);
        await ReplyAsync(ctx, $"Трек № {position} удалён из очереди.");
    }

    [SlashCommand("looptrack", "Looping track")]
    public async Task LoopAsync(InteractionContext ctx)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player?.CurrentTrack is null) { await ReplyAsync(ctx, "Сейчас ничего не играет."); return; }
        player.SetRepeatMode(RepeatMode.Current);
        await ReplyAsync(ctx, "Включён повтор текущего трека.");
    }

    [SlashCommand("pause", "Pause and resume track.")]
    public async Task PauseAsync(InteractionContext ctx)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player?.CurrentTrack is null) { await ReplyAsync(ctx, "Сейчас ничего не играет."); return; }
        await player.PauseAsync();
        await ReplyAsync(ctx, "Воспроизведение приостановлено.");
    }

    [SlashCommand("clear", "Clear all queue music bot.")]
    public async Task ClearAsync(InteractionContext ctx)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player is null) { await ReplyAsync(ctx, "Нет подключения к музыкальному серверу."); return; }
        player.ClearQueue();
        await ReplyAsync(ctx, "Очередь очищена.");
    }

    [SlashCommand("seek", "Seek track")]
    public async Task SeekAsync(InteractionContext ctx, [Option("Timecode", "Seek track, mm:ss or hh:mm:ss")] string timeCode)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player?.CurrentTrack is null || !TryParseTimeCode(timeCode, out var position)) { await ReplyAsync(ctx, "Проверьте, что трек играет. Укажите время в формате `/seek чч:мм:сс` или `/seek мм:сс`."); return; }
        await player.SeekAsync(position);
        await ReplyAsync(ctx, $"Перемотка на {position:hh\\:mm\\:ss}");
    }

    [SlashCommand("move", "Move tracks to the top of the queue")]
    public async Task MoveAsync(InteractionContext ctx, [Option("Position", "Move track to the top of the queue")] long position)
    {
        if (!Enabled) { await DisabledAsync(ctx); return; }
        var player = GetPlayer(ctx);
        if (player is null || position < 1 || position > player.Queue.Count) { await ReplyAsync(ctx, "Проверьте номер трека в очереди."); return; }
        var track = player.Queue[(int)position - 1];
        player.RemoveFromQueueAt((int)position - 1);
        player.AddToQueueAt(0, track);
        await ReplyAsync(ctx, $"Трек «{track.Info.Title}» перемещён в начало очереди.");
    }

    private static bool TryParseTimeCode(string value, out TimeSpan result) => TimeSpan.TryParse(value, out result) && result >= TimeSpan.Zero;
}
