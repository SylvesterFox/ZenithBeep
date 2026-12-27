using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;
using DisCatSharp.Entities;
using DisCatSharp.Enums;
using ZenithBeep.Data;
using Microsoft.Extensions.Logging;

namespace ZenithBeep.DisCatSharp;

public sealed class RoleCommands(BotRepository repository, SystemMessages cards, ILogger<RoleCommands> logger) : ApplicationCommandsModule
{
    [SlashCommand("roleselector-create", "Create role selector")]
    [ApplicationCommandRequireUserPermissions(Permissions.ManageRoles)]
    public async Task CreateAsync(InteractionContext ctx, 
    [Option("Roles", "Select role")] DiscordRole role, 
    [Option("MesaageId", "Message id")] string messageId, 
    [Option("Emoji", "Your emoji")] string emoji, 
    [Option("Channel", "Select channel")] DiscordChannel? channel = null,
    [Option("RequiredRole", "User must have this role")] DiscordRole? requiredRole = null,
    [Option("DeniedReason", "Reason shown when user lacks required role")] string? deniedReason = null

    )
    {
        await SystemMessages.DeferAsync(ctx);

        if (!ulong.TryParse(messageId, out var id))
        {
            await EditResponseAsync(
                ctx,
                "Укажите числовой ID сообщения.");

            return;
        }

        channel ??= ctx.Channel;

        DiscordMessage message;

        try
        {
            message = await channel.GetMessageAsync(id);
        }
        catch
        {
            await EditResponseAsync(
                ctx,
                "Сообщение не найдено.");

            return;
        }

        if (!EmojiParser.TryParse(
                ctx.Client,
                emoji,
                out var discordEmoji))
        {
            await EditResponseAsync(
                ctx,
                "Укажите эмодзи в формате ✅, `:name:` или `<:name:id>`.");

            return;
        }

        // If a reason was supplied without a required role,
        // the reason has no meaning.
        if (requiredRole is null &&
            !string.IsNullOrWhiteSpace(deniedReason))
        {
            await EditResponseAsync(
                ctx,
                "Чтобы указать причину отказа, выберите обязательную роль.");

            return;
        }

        var selector = await repository.AddRoleSelectorAsync(
            new RoleSelectorEntity
            {
                GuildId = ctx.Guild.Id,
                MessageId = id,
                ChannelId = channel.Id,
                RoleId = role.Id,
                Emoji = discordEmoji.ToString(),

                RequiredRoleId = requiredRole?.Id,
                DeniedReason = string.IsNullOrWhiteSpace(deniedReason)
                    ? null
                    : deniedReason.Trim()
            });

        if (selector is null)
        {
            await EditResponseAsync(
                ctx,
                "Для этого сообщения уже настроена роль с таким эмодзи.");

            return;
        }

        try
        {
            await message.CreateReactionAsync(discordEmoji);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to create reaction {Emoji} on message {MessageId}",
                discordEmoji,
                id);
        }

        var requirementText = requiredRole is null
            ? "Дополнительная роль не требуется."
            : $"Обязательная роль — {requiredRole.Mention}";

        await EditResponseAsync(
            ctx,
            $"Реакция {discordEmoji} выдаёт роль {role.Mention}.\n" +
            $"Ключ для удаления — `{selector.Id}`\n" +
            $"{requirementText}");
    }

    [SlashCommand("roleselector-delrole", "Delete role selector")]
    [ApplicationCommandRequireUserPermissions(Permissions.ManageRoles)]
    public async Task DeleteAsync(InteractionContext ctx, [Option("KeyId", "Key role selector")] long key)
    {
        var found = await repository.DeleteRoleSelectorAsync(ctx.Guild.Id, (int)key);
        await cards.Reply(ctx, Section.Roles, found ? "Выдача роли по реакции отключена." : "Настройка для этого ключа не найдена.");
    }

    [SlashCommand("roleselector-list", "Get list role selector")]
    [ApplicationCommandRequireUserPermissions(Permissions.ManageRoles)]
    public async Task ListAsync(InteractionContext ctx, [Option("messageId", "Message ID")] string? messageId = null)
    {
        var items = await repository.ListRoleSelectorsAsync(ctx.Guild.Id, ulong.TryParse(messageId, out var parsed) ? parsed : null);
        var text = items.Count == 0 ? "Выдача ролей по реакциям не настроена." : string.Join('\n', items.Select(x => $"{x.Emoji}  <@&{x.RoleId}>  ·  Ключ `{x.Id}`"));
        await cards.Reply(ctx, Section.Roles, text, "🏷️  Роли по реакциям");
    }

    private Task EditResponseAsync(InteractionContext ctx, string content) =>
        ctx.EditResponseAsync(cards.Edit(ctx.Interaction, Section.Roles, content));
}
