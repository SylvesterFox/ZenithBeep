namespace ZenithBeep.DisCatSharp;

public sealed class BotOptions
{
    public string TOKEN { get; set; } = string.Empty;
    public ulong COMMAND_GUILD_ID { get; set; }
    public string DATABASE_CONNECTION_STRING { get; set; } = "";
    public bool WEB_ENABLED { get; set; }
    public string WEB_LISTEN_URL { get; set; } = "http://localhost:8080";
    public string WEB_PUBLIC_URL { get; set; } = "";
    public string WEB_TRUSTED_PROXY { get; set; } = "";
    public string DISCORD_CLIENT_ID { get; set; } = "";
    public string DISCORD_CLIENT_SECRET { get; set; } = "";
    public string BOT_ADMIN_IDS { get; set; } = "";
    public string WEB_DATA_PROTECTION_PATH { get; set; } = "";
    public string LAVALINK_HOST { get; set; } = "lavalink";
    public int LAVALINK_PORT { get; set; } = 2333;
    public string LAVALINK_PASSWORD { get; set; } = "youshallnotpass";
    public bool AUDIO_SERVICES { get; set; }
    public bool RUSTLINK_CONTROL_PLANE_ENABLED { get; set; }
    public string RUSTLINK_HOST { get; set; } = "rustlink";
    public int RUSTLINK_PORT { get; set; } = 2333;
    public string RUSTLINK_PASSWORD { get; set; } = "youshallnotpass";
    public string TWITCH_CLIENT_ID { get; set; } = "";
    public string TWITCH_CLIENT_SECRET { get; set; } = "";
    public int TWITCH_POLL_SECONDS { get; set; } = 60;
    public bool PROXY_ENABLED { get; set; }
    public string? HTTP_PROXY { get; set; }
    public string? HTTPS_PROXY { get; set; }
}
public static class EnvSettings
{
    public static T Load<T>() where T : new()
    {
        DotNetEnv.Env.TraversePath().Load();
        var config = new T();
        foreach (var property in typeof(T).GetProperties().Where(x => x.CanWrite))
        {
            var value = Environment.GetEnvironmentVariable(property.Name);
            if (string.IsNullOrWhiteSpace(value)) continue;
            property.SetValue(config, Convert.ChangeType(value, Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType));
        }
        return config;
    }
}


