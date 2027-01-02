using DisCatSharp.ApplicationCommands;
using DisCatSharp.ApplicationCommands.Attributes;
using DisCatSharp.ApplicationCommands.Context;

namespace ZenithBeep.DisCatSharp;

public sealed class RustLinkCommands(RustLinkNodeService node, SystemMessages cards)
    : ApplicationCommandsModule
{
    [SlashCommand("rustlink-status", "Check the RustLink control plane")]
    public async Task StatusAsync(InteractionContext ctx)
    {
        if (!node.Enabled)
        {
            await cards.Reply(ctx, Section.System,
                "RustLink control plane отключён в конфигурации.",
                "🦀  RustLink");
            return;
        }

        var status = await node.GetStatusAsync();
        if (status is null)
        {
            await cards.Reply(ctx, Section.System,
                "RustLink недоступен. Проверьте адрес, пароль и логи узла.",
                "🦀  RustLink недоступен");
            return;
        }

        await cards.Reply(ctx, Section.System,
            $"Версия: `{status.Version}`\n" +
            $"Плееров: `{status.PlayingPlayers}/{status.Players}`\n" +
            $"Uptime: `{TimeSpan.FromMilliseconds(status.Uptime):dd\\:hh\\:mm\\:ss}`",
            "🦀  RustLink работает");
    }
}
