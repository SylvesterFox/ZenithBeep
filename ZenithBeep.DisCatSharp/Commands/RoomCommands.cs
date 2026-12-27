using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;
using DisCatSharp.Enums;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

public sealed class RoomCommands(BotRepository repository, SystemMessages cards) : ApplicationCommandsModule
{
    [SlashCommand("lobby-create", "Create a lobby for private voice channels")]
    [ApplicationCommandRequireUserPermissions(Permissions.ManageChannels)]
    public async Task CreateLobbyAsync(InteractionContext ctx)
    {
        if (await repository.GetLobbyAsync(ctx.Guild.Id) is not null) { await cards.Reply(ctx, Section.Voice, "На сервере уже есть лобби."); return; }
        var channel = await ctx.Guild.CreateVoiceChannelAsync("[+] Create voice channel [+]", reason: "ZenithBeep lobby");
        await repository.SetLobbyAsync(ctx.Guild.Id, channel.Id);
        await cards.Reply(ctx, Section.Voice, $"Подключитесь к {channel.Mention}, чтобы создать свою комнату.", "🔊  Лобби создано");
    }

    [SlashCommand("lobby-delete", "Delete a lobby for private voice channels")]
    [ApplicationCommandRequireUserPermissions(Permissions.ManageChannels)]
    public async Task DeleteLobbyAsync(InteractionContext ctx)
    {
        var lobby = await repository.GetLobbyAsync(ctx.Guild.Id);
        if (lobby is not ulong id) { await cards.Reply(ctx, Section.Voice, "На этом сервере ещё нет лобби."); return; }
        await (await ctx.Client.GetChannelAsync(id)).DeleteAsync("ZenithBeep lobby removed");
        await repository.DeleteLobbyAsync(ctx.Guild.Id);
        await cards.Reply(ctx, Section.Voice, "Лобби для создания голосовых комнат удалено.");
    }

    [SlashCommand("vclock", "Lock and unlock voice channel")]
    public async Task LockAsync(InteractionContext ctx)
    {
        var channel = ctx.Member?.VoiceState?.Channel;
        if (channel is null || !await repository.IsTemporaryRoomAsync(channel.Id)) { await cards.Reply(ctx, Section.Voice, "Сначала подключитесь к временной голосовой комнате."); return; }
        var overwrite = channel.PermissionOverwrites.FirstOrDefault(x => x.Id == ctx.Guild.EveryoneRole.Id);
        var isOpen = overwrite?.Allowed.HasPermission(Permissions.UseVoice) ?? true;
        await channel.AddOverwriteAsync(ctx.Guild.EveryoneRole, isOpen ? Permissions.None : Permissions.UseVoice, isOpen ? Permissions.UseVoice : Permissions.None, "ZenithBeep room lock");
        await cards.Reply(ctx, Section.Voice,
            isOpen ? $"Вход в {channel.Mention} ограничен." : $"Участники снова могут подключаться к {channel.Mention}.",
            isOpen ? "🔒  Комната закрыта" : "🔓  Комната открыта");
    }
}
