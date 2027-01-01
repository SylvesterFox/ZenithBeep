using System.Collections.Concurrent;
using DisCatSharp;
using DisCatSharp.Entities;
using DisCatSharp.Enums;
using DisCatSharp.EventArgs;
using Microsoft.Extensions.Logging;
using ZenithBeep.Data;

namespace ZenithBeep.DisCatSharp;

public sealed class VoiceRoomService(BotRepository repository, ILogger<VoiceRoomService> logger)
{
    private static readonly TimeSpan EmptyRoomGracePeriod = TimeSpan.FromSeconds(30);
    private readonly ConcurrentDictionary<ulong, CancellationTokenSource> pendingCleanups = new();

    public async Task OnVoiceStateUpdatedAsync(DiscordClient client, VoiceStateUpdateEventArgs e)
    {
        if (e.Guild is null || e.User.IsBot)
        {
            return;
        }

        var before = e.Before?.Channel;
        var after = e.After?.Channel;

        if (after is not null)
        {
            CancelPendingCleanup(after.Id);

            if (await repository.GetLobbyAsync(e.Guild.Id) == after.Id)
            {
                await CreateTemporaryRoomAsync(client, e.Guild, e.User.Id, after);
            }
        }

        if (before is not null && before.Id != after?.Id)
        {
            await ScheduleEmptyRoomCleanupAsync(e.Guild, before);
        }
    }

    private async Task CreateTemporaryRoomAsync(
        DiscordClient client,
        DiscordGuild guild,
        ulong ownerId,
        DiscordChannel lobby)
    {
        var owner = await guild.GetMemberAsync(ownerId);
        var bot = await guild.GetMemberAsync(client.CurrentUser.Id);
        var overwrites = BuildPrivateOverwrites(guild, owner, bot);
        var room = await guild.CreateVoiceChannelAsync(
            $"{owner.Username}'s Lair",
            lobby.Parent,
            userLimit: 0,
            overwrites: overwrites,
            reason: "ZenithBeep temporary room");

        try
        {
            await repository.AddTemporaryRoomAsync(guild.Id, room.Id, ownerId);
            await room.PlaceMemberAsync(owner);
        }
        catch
        {
            await repository.DeleteTemporaryRoomAsync(room.Id);
            await room.DeleteAsync("ZenithBeep temporary room creation failed");
            throw;
        }

        logger.LogInformation(
            "Created temporary room {ChannelId} for {UserId} in guild {GuildId}",
            room.Id,
            ownerId,
            guild.Id);
    }

    public static IReadOnlyCollection<DiscordOverwriteBuilder> BuildPrivateOverwrites(
        DiscordGuild guild,
        DiscordMember owner,
        DiscordMember bot)
    {
        var everyoneRole = guild.EveryoneRole
            ?? throw new InvalidOperationException("Guild does not have an everyone role.");

        return
        [
            new DiscordOverwriteBuilder(everyoneRole)
                .Deny(VoiceRoomPermissions.EveryoneDenied),
            new DiscordOverwriteBuilder(owner)
                .Allow(VoiceRoomPermissions.OwnerAllowed),
            new DiscordOverwriteBuilder(bot)
                .Allow(VoiceRoomPermissions.BotAllowed)
        ];
    }

    public static async Task ApplyPrivateOverwritesAsync(
        DiscordChannel channel,
        DiscordMember owner,
        DiscordMember bot,
        string reason = "ZenithBeep temporary room permissions")
    {
        var guild = channel.Guild
            ?? throw new InvalidOperationException("Temporary room is not attached to a guild.");
        var everyoneRole = guild.EveryoneRole
            ?? throw new InvalidOperationException("Guild does not have an everyone role.");

        await channel.AddOverwriteAsync(
            everyoneRole,
            Permissions.None,
            VoiceRoomPermissions.EveryoneDenied,
            reason);
        await ApplyOwnerOverwritesAsync(channel, owner, bot, reason);
    }

    public static async Task ApplyOwnerOverwritesAsync(
        DiscordChannel channel,
        DiscordMember owner,
        DiscordMember bot,
        string reason = "ZenithBeep temporary room permissions")
    {
        await channel.AddOverwriteAsync(
            owner,
            VoiceRoomPermissions.OwnerAllowed,
            Permissions.None,
            reason);
        await channel.AddOverwriteAsync(
            bot,
            VoiceRoomPermissions.BotAllowed,
            Permissions.None,
            reason);
    }

    public Task DeleteIfEmptyAsync(ulong guildId, DiscordChannel channel)
    {
        return channel.Guild is DiscordGuild guild
            ? ScheduleEmptyRoomCleanupAsync(guild, channel)
            : Task.CompletedTask;
    }

    private async Task ScheduleEmptyRoomCleanupAsync(DiscordGuild guild, DiscordChannel channel)
    {
        if (await repository.GetTemporaryRoomAsync(channel.Id) is null || channel.Users.Count != 0)
        {
            return;
        }

        var cleanup = new CancellationTokenSource();
        if (!pendingCleanups.TryAdd(channel.Id, cleanup))
        {
            cleanup.Dispose();
            return;
        }

        _ = DeleteAfterGracePeriodAsync(guild, channel.Id, cleanup);
    }

    private async Task DeleteAfterGracePeriodAsync(
        DiscordGuild guild,
        ulong channelId,
        CancellationTokenSource cleanup)
    {
        try
        {
            await Task.Delay(EmptyRoomGracePeriod, cleanup.Token);

            var room = await repository.GetTemporaryRoomAsync(channelId);
            if (room is null)
            {
                return;
            }

            if (!guild.Channels.TryGetValue(channelId, out var channel))
            {
                await repository.DeleteTemporaryRoomAsync(channelId);
                return;
            }

            if (!VoiceRoomLifecycle.ShouldDeleteEmptyRoom(
                    temporaryRoomExists: true,
                    connectedMemberCount: channel.Users.Count,
                    reconnectObserved: cleanup.IsCancellationRequested))
            {
                return;
            }

            await channel.DeleteAsync("ZenithBeep temporary room is empty");
            await repository.DeleteTemporaryRoomAsync(channelId);
            logger.LogInformation("Deleted empty temporary room {ChannelId}", channelId);
        }
        catch (OperationCanceledException) when (cleanup.IsCancellationRequested)
        {
            // The owner reconnected during the grace period.
        }
        finally
        {
            pendingCleanups.TryRemove(new KeyValuePair<ulong, CancellationTokenSource>(channelId, cleanup));
            cleanup.Dispose();
        }
    }

    private void CancelPendingCleanup(ulong channelId)
    {
        if (pendingCleanups.TryRemove(channelId, out var cleanup))
        {
            cleanup.Cancel();
            cleanup.Dispose();
        }
    }
}
