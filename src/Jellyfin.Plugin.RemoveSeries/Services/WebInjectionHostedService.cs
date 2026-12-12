using System.Reflection;
using System.Runtime.Loader;
using Jellyfin.Plugin.RemoveSeries.Helpers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace Jellyfin.Plugin.RemoveSeries.Services;

public sealed class WebInjectionHostedService : IHostedService
{
    internal const string FileTransformationType = "Jellyfin.Plugin.FileTransformation.PluginInterface";
    internal const string JavaScriptInjectorType = "Jellyfin.Plugin.JavaScriptInjector.PluginInterface";

    private readonly ILogger<WebInjectionHostedService> _logger;
    private readonly Func<string, Type?> _findType;

    public WebInjectionHostedService(ILogger<WebInjectionHostedService> logger)
        : this(logger, FindLoadedType)
    {
    }

    internal WebInjectionHostedService(ILogger<WebInjectionHostedService> logger, Func<string, Type?> findType)
    {
        _logger = logger;
        _findType = findType;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            Register();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Remove Series could not register its Jellyfin Web loader.");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void Register()
    {
        Type? javaScriptInjector = _findType(JavaScriptInjectorType);
        MethodInfo? registerTransformation = _findType(FileTransformationType)?.GetMethod("RegisterTransformation");
        if (registerTransformation is not null)
        {
            registerTransformation.Invoke(null, [TransformationPayload()]);

            // JavaScript Injector keeps registered scripts in its configuration, so one
            // from a start without File Transformation would otherwise load twice.
            UnregisterScripts(javaScriptInjector);
            return;
        }

        MethodInfo? registerScript = javaScriptInjector?.GetMethod("RegisterScript");
        if (registerScript is null)
        {
            _logger.LogWarning("Neither File Transformation nor JavaScript Injector was found. Install one of them to enable the Remove Series web menu.");
            return;
        }

        registerScript.Invoke(null, [ScriptPayload()]);
    }

    internal static void Uninstall(Func<string, Type?> findType) =>
        UnregisterScripts(findType(JavaScriptInjectorType));

    private static void UnregisterScripts(Type? javaScriptInjector) =>
        javaScriptInjector?.GetMethod("UnregisterAllScriptsFromPlugin")?.Invoke(null, [Plugin.PluginId.ToString()]);

    internal static Type? FindLoadedType(string fullName) =>
        AssemblyLoadContext.All
            .SelectMany(context => context.Assemblies)
            .Select(assembly => assembly.GetType(fullName))
            .FirstOrDefault(type => type is not null);

    private static JObject TransformationPayload() => new()
    {
        ["id"] = Plugin.PluginId.ToString(),
        ["fileNamePattern"] = "index.html",
        ["callbackAssembly"] = typeof(TransformationPatches).Assembly.FullName,
        ["callbackClass"] = typeof(TransformationPatches).FullName,
        ["callbackMethod"] = nameof(TransformationPatches.IndexHtml)
    };

    private static JObject ScriptPayload() => new()
    {
        ["id"] = $"{Plugin.PluginId}-loader",
        ["name"] = "Remove Series loader",
        ["script"] = WebLoader.Script,
        ["enabled"] = true,
        ["requiresAuthentication"] = false,
        ["pluginId"] = Plugin.PluginId.ToString(),
        ["pluginName"] = "Remove Series",
        ["pluginVersion"] = typeof(WebInjectionHostedService).Assembly.GetName().Version?.ToString()
    };
}
