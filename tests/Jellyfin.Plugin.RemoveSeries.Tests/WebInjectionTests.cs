using Jellyfin.Plugin.RemoveSeries.Services;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace Jellyfin.Plugin.RemoveSeries.Tests;

// Fakes mirror the public static PluginInterface methods that File Transformation and
// JavaScript Injector expose for other plugins to call by reflection.
public sealed class WebInjectionTests
{
    private const string FileTransformationType = "Jellyfin.Plugin.FileTransformation.PluginInterface";
    private const string JavaScriptInjectorType = "Jellyfin.Plugin.JavaScriptInjector.PluginInterface";

    public WebInjectionTests()
    {
        FakeFileTransformation.Registered.Clear();
        FakeJavaScriptInjector.Registered.Clear();
        FakeJavaScriptInjector.UnregisteredPlugins.Clear();
    }

    [Fact]
    public async Task RegistersLoaderWithJavaScriptInjectorWhenItIsTheOnlyInjector()
    {
        ListLogger<WebInjection> logger = new();
        WebInjection injection = new(logger, Locator(javaScriptInjector: true));

        await injection.StartAsync(CancellationToken.None);

        JObject payload = Assert.Single(FakeJavaScriptInjector.Registered);
        Assert.Equal($"{Plugin.PluginId}-loader", payload.Value<string>("id"));
        Assert.Equal(Plugin.PluginId.ToString(), payload.Value<string>("pluginId"));
        Assert.Equal("Remove Series", payload.Value<string>("pluginName"));
        Assert.False(payload.Value<bool>("requiresAuthentication"));
        Assert.True(payload.Value<bool>("enabled"));
        Assert.Contains("RemoveSeries/Web/plugin.js", payload.Value<string>("script"), StringComparison.Ordinal);
        Assert.DoesNotContain("<script", payload.Value<string>("script"), StringComparison.Ordinal);
        Assert.Empty(FakeFileTransformation.Registered);
        Assert.DoesNotContain(logger.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task PrefersFileTransformationAndDropsAnyEarlierJavaScriptInjectorScript()
    {
        ListLogger<WebInjection> logger = new();
        WebInjection injection = new(logger, Locator(fileTransformation: true, javaScriptInjector: true));

        await injection.StartAsync(CancellationToken.None);

        JObject payload = Assert.Single(FakeFileTransformation.Registered);
        Assert.Equal("index.html", payload.Value<string>("fileNamePattern"));
        Assert.Empty(FakeJavaScriptInjector.Registered);
        Assert.Equal([Plugin.PluginId.ToString()], FakeJavaScriptInjector.UnregisteredPlugins);
        Assert.DoesNotContain(logger.Entries, entry => entry.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task WarnsOnceWhenNeitherInjectorIsInstalled()
    {
        ListLogger<WebInjection> logger = new();
        WebInjection injection = new(logger, Locator());

        await injection.StartAsync(CancellationToken.None);

        (LogLevel level, string message) = Assert.Single(logger.Entries, entry => entry.Level >= LogLevel.Warning);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains("File Transformation", message, StringComparison.Ordinal);
        Assert.Contains("JavaScript Injector", message, StringComparison.Ordinal);
    }

    [Fact]
    public void UninstallRemovesTheJavaScriptInjectorScript()
    {
        WebInjection.Uninstall(Locator(javaScriptInjector: true));

        Assert.Equal([Plugin.PluginId.ToString()], FakeJavaScriptInjector.UnregisteredPlugins);
    }

    [Fact]
    public void UninstallWithoutJavaScriptInjectorDoesNothing()
    {
        WebInjection.Uninstall(Locator());

        Assert.Empty(FakeJavaScriptInjector.UnregisteredPlugins);
    }

    private static Func<string, Type?> Locator(bool fileTransformation = false, bool javaScriptInjector = false) =>
        name => name switch
        {
            FileTransformationType when fileTransformation => typeof(FakeFileTransformation),
            JavaScriptInjectorType when javaScriptInjector => typeof(FakeJavaScriptInjector),
            _ => null
        };

    public static class FakeFileTransformation
    {
        public static List<JObject> Registered { get; } = [];

        public static void RegisterTransformation(JObject payload) => Registered.Add(payload);
    }

    public static class FakeJavaScriptInjector
    {
        public static List<JObject> Registered { get; } = [];

        public static List<string> UnregisteredPlugins { get; } = [];

        public static bool RegisterScript(JObject payload)
        {
            Registered.Add(payload);
            return true;
        }

        public static int UnregisterAllScriptsFromPlugin(string pluginId)
        {
            UnregisteredPlugins.Add(pluginId);
            return 1;
        }
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
