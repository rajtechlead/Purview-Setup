using System.Reflection;
using System.Runtime.Loader;

namespace PurviewCopilot.Application.Modules;

public sealed record PluginLoadResult(
    IReadOnlyList<IModule> Modules,
    IReadOnlyList<string> Messages);

/// <summary>
/// Discovers external modules from a directory. A plugin is any public, non-abstract class with
/// a parameterless constructor that implements <see cref="IModule"/>; it must declare a matching
/// descriptor and key, and it is keyed as <see cref="PurviewCopilot.Domain.ModuleKey.Custom"/>
/// so it cannot silently impersonate a built-in module.
///
/// Every assembly must ship a <c>&lt;name&gt;.plugin.json</c> signed manifest that declares only
/// <c>assessment:read</c> and matches the file hash; unsigned or tampered plugins are skipped before
/// any code runs. Loading executes third-party code, so the application points this at the signed-in
/// user's own <c>%LOCALAPPDATA%\PurviewGovernanceCopilot\plugins</c> directory and loads each assembly
/// in isolation so a bad plugin cannot crash the assessment.
/// </summary>
public static class PluginModuleLoader
{
    public static PluginLoadResult Load(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return new PluginLoadResult(
                Array.Empty<IModule>(),
                new[] { $"Plugin directory {directory} does not exist; no external modules loaded." });
        }

        var modules = new List<IModule>();
        var messages = new List<string>();

        foreach (var file in DllFiles(directory))
        {
            try
            {
                LoadFile(directory, file, modules, messages);
            }
            catch (Exception ex)
            {
                messages.Add($"{Path.GetFileName(file)}: not loaded — {ex.Message}");
            }
        }

        return new PluginLoadResult(modules, messages);
    }

    private static IEnumerable<string> DllFiles(string directory) =>
        Directory.EnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

    private static void LoadFile(string directory, string file, List<IModule> modules, List<string> messages)
    {
        var fileName = Path.GetFileName(file);
        if (!TryTrust(directory, file, fileName, messages, out var reason))
        {
            return;
        }

        var context = new AssemblyLoadContext(Path.GetFileNameWithoutExtension(file), isCollectible: false);
        var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(file));
        var loaded = LoadModules(assembly, fileName, modules, messages);

        messages.Add(loaded > 0
            ? $"{fileName}: {reason} Loaded {loaded} module(s)."
            : $"{fileName}: no IModule implementation found.");
    }

    /// <summary>Reads the manifest and the hash. A plugin that fails either check never runs code.</summary>
    private static bool TryTrust(
        string directory, string file, string fileName, List<string> messages, out string reason)
    {
        reason = string.Empty;
        var manifestPath = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(file)}.plugin.json");
        if (!File.Exists(manifestPath))
        {
            messages.Add($"{fileName}: rejected — no signed plugin.json manifest.");
            return false;
        }

        var manifest = PluginTrustPolicy.ParseManifest(File.ReadAllText(manifestPath));
        var trust = PluginTrustPolicy.Validate(manifest, fileName, File.ReadAllBytes(file));
        if (!trust.Trusted)
        {
            messages.Add($"{fileName}: rejected — {trust.Reason}");
            return false;
        }

        reason = trust.Reason;
        return true;
    }

    private static int LoadModules(
        Assembly assembly, string fileName, List<IModule> modules, List<string> messages)
    {
        var loaded = 0;
        foreach (var type in assembly.GetExportedTypes().Where(IsModuleType))
        {
            if (TryCreate(type, fileName, messages) is { } module)
            {
                modules.Add(module);
                loaded++;
            }
        }

        return loaded;
    }

    private static bool IsModuleType(Type type) =>
        typeof(IModule).IsAssignableFrom(type) &&
        type is { IsClass: true, IsAbstract: false } &&
        type.GetConstructor(Type.EmptyTypes) is not null;

    private static IModule? TryCreate(Type type, string fileName, List<string> messages)
    {
        if (Activator.CreateInstance(type) is not IModule module)
        {
            return null;
        }

        if (module.Descriptor is null || module.Descriptor.Key != module.Key)
        {
            messages.Add($"{fileName}: {type.Name} rejected because its descriptor key does not match its Key.");
            return null;
        }

        return module;
    }
}
