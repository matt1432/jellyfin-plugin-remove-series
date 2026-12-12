namespace Jellyfin.Plugin.RemoveSeries.Helpers;

public static class WebLoader
{
    public static string Script { get; } = Load();

    private static string Load()
    {
        using Stream stream = typeof(WebLoader).Assembly.GetManifestResourceStream("Jellyfin.Plugin.RemoveSeries.Web.loader.js")
            ?? throw new InvalidOperationException("The embedded web loader is missing.");
        using StreamReader reader = new(stream);
        string version = typeof(WebLoader).Assembly.GetName().Version?.ToString() ?? "0";
        return reader.ReadToEnd().Replace("__VERSION__", version, StringComparison.Ordinal);
    }
}
