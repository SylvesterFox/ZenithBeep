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
        var guild = ctx.Guild!;
        if (await repository.GetLobbyAsync(guild.Id) is not null)
        {
            await cards.Reply(ctx, Section.Voice, "На сервере уже есть лобби.");
            return;
        }

        var channel = await guild.CreateVoiceChannelAsync(
            "[+] Create voice channel [+]",
            reason: "ZenithBeep lobby");
        await repository.SetLobbyAsync(guild.Id, channel.Id);
        await cards.Reply(
            ctx,
            Section.Voice,
            $"Подключитесь к {channel.Mention}, чтобы создать свою комнату.",
            "🔊  Лобби создано");
    }

    [SlashCommand("lobby-delete", "Delete a lobby for private voice channels")]
    [ApplicationCommandRequireUserPermissions(Permissions.ManageChannels)]
    public async Task DeleteLobbyAsync(InteractionContext ctx)
    {
        var guild = ctx.Guild!;
        var lobby = await repository.GetLobbyAsync(guild.Id);
        if (lobby is not ulong channelId)
        {
            await cards.Reply(ctx, Section.Voice, "На этом сервере ещё нет лобби.");
            return;
        }

        await (await ctx.Client.GetChannelAsync(channelId)).DeleteAsync("ZenithBeep lobby removed");
        await repository.DeleteLobbyAsync(guild.Id);
        await cards.Reply(ctx, Section.Voice, "Лобби для создания голосовых комнат удалено.");
    }

    [SlashCommand("vclock", "Lock and unlock voice channel")]
    public async Task LockAsync(InteractionContext ctx)
    {
        var guild = ctx.Guild!;
        var member = ctx.Member!;
        var channel = member.VoiceState?.Channel;
        var room = channel is null
            ? null
            : await repository.GetTemporaryRoomAsync(channel.Id);
        if (channel is null || room is null)
        {
            await cards.Reply(ctx, Section.Voice, "Сначала подключитесь к временной голосовой комнате.");
            return;
        }

        if (room.OwnerId != member.Id)
        {
            await cards.Reply(ctx, Section.Voice, "Только владелец может менять настройки комнаты.");
            return;
        }

        var everyoneRole = guild.EveryoneRole
            ?? throw new InvalidOperationException("Guild does not have an everyone role.");
        var everyoneOverwrite = channel.PermissionOverwrites
            .FirstOrDefault(x => x.Id == everyoneRole.Id);
        var isOpen = everyoneOverwrite?.Allowed.HasPermission(Permissions.UseVoice) ?? false;
        var allow = isOpen
            ? Permissions.None
            : Permissions.AccessChannels | Permissions.UseVoice;
        var deny = isOpen
            ? VoiceRoomPermissions.EveryoneDenied
            : Permissions.None;

        await channel.AddOverwriteAsync(
            everyoneRole,
            allow,
            deny,
            "ZenithBeep room lock");

        var owner = await guild.GetMemberAsync(room.OwnerId);
        var bot = await guild.GetMemberAsync(ctx.Client.CurrentUser.Id);
        await VoiceRoomService.ApplyOwnerOverwritesAsync(channel, owner, bot);

        await cards.Reply(
            ctx,
            Section.Voice,
            isOpen
                ? $"Вход в {channel.Mention} ограничен."
                : $"Участники снова могут подключаться к {channel.Mention}.",
            isOpen ? "🔒  Комната закрыта" : "🔓  Комната открыта");
    }
}
