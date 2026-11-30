using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Threading;
using Octopus.Core.Plugins;
using Octopus.Plugins.Catalog;
using Octopus.Plugins.Themes;
using Octopus.Storage;
using Octopus.Terminal.Avalonia;
using TKCode.Arc;
using TKCode.Arc.DesignTokens;

namespace Octopus.App.Plugins;

/// <summary>A color theme a plugin offers: from its manifest, or registered at run time.</summary>
public sealed record PluginThemeOption(string Key, string PluginId, string Label, ThemeAppearance Appearance, Func<ThemeDefinition?> Load);

/// <summary>
/// Applies plugin color themes (design/plugins/07-主题.md): the theme chosen for light and the one for dark, then the
/// runtime overrides plugins set, are composed (<see cref="ThemeComposer"/>) into one Arc preset with a light and a
/// dark half, so switching appearance needs nothing from here. A theme whose text would be unreadable is refused and
/// the previous colors stay. Accent, density and corners stay the user's (the appearance page).
/// </summary>
public sealed class PluginThemes : IDisposable
{
    public const string PresetName = "octopus.plugin-theme";

    private static ComposedTheme? s_lightTheme;
    private static ComposedTheme? s_darkTheme;
    private static readonly ConditionalWeakTable<MascotEffect, ThemeMascotAsset> Mascots = new();

    internal static ThemeMascotAsset? CurrentMascotAsset => CurrentEffects?.Mascot is { } mascot
        && Mascots.TryGetValue(mascot, out var asset) ? asset : null;

    /// <summary>Raised on the UI thread whenever the active theme's visual effects or appearance change.</summary>
    public static event EventHandler? ActiveEffectsChanged;

    /// <summary>The composed theme currently matching the app's active light/dark appearance.</summary>
    public static ComposedTheme? ActiveComposed => ArcTheme.Manager.IsDark ? s_darkTheme : s_lightTheme;

    /// <summary>Declarative visual effects (input glow, ambient grid, HUD corners) for the active theme, or null.</summary>
    public static ThemeEffects? CurrentEffects => ActiveComposed?.Effects;

    /// <summary>Primary accent color hex from the active plugin theme, if any.</summary>
    public static string? CurrentAccentHex => ActiveComposed?.Colors.GetValueOrDefault("Accent") ?? ActiveComposed?.Accent;

    private readonly IPluginCatalog _catalog;
    private readonly IPluginStateStore _state;
    private readonly ConcurrentDictionary<string, PluginThemeOption> _registered = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ThemeDefinition> _overrides = new(StringComparer.Ordinal);
    private bool _applyQueued;
    private bool _disposed;
    private readonly ArcThemeManager _appearanceManager;
    private readonly List<string> _loadWarnings = [];

    public PluginThemes(IPluginCatalog catalog, IPluginStateStore state)
    {
        _catalog = catalog;
        _state = state;
        _catalog.Changed += OnContributionsChanged;
        _state.Changed += OnContributionsChanged;
        _appearanceManager = ArcTheme.Manager;
        _appearanceManager.StateChanged += OnAppearanceChanged;
    }

    private void OnAppearanceChanged(object? sender, ArcThemeChangedEventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            // Pending callbacks belong to this host even if another host reuses the same manager.
            if (!_disposed) ActiveEffectsChanged?.Invoke(null, EventArgs.Empty);
        });

    private void OnContributionsChanged(object? sender, EventArgs e) => QueueApply();

    /// <summary>Release the exact manager and stores this host subscribed to, including pending work.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _catalog.Changed -= OnContributionsChanged;
        _state.Changed -= OnContributionsChanged;
        _appearanceManager.StateChanged -= OnAppearanceChanged;
        s_lightTheme = null;
        s_darkTheme = null;
    }

    /// <summary>Why the last theme was refused or partly applied; null when it applied cleanly.</summary>
    public string? Problem { get; private set; }

    public event EventHandler? Changed;

    public IReadOnlyList<PluginThemeOption> Available
    {
        get
        {
            var list = new List<PluginThemeOption>();
            foreach (var package in _catalog.Packages.Where(p => p.Status == PluginStatus.Enabled && p.Manifest is not null))
            {
                foreach (var theme in package.Manifest!.Contributes.Themes)
                {
                    var path = Path.Combine(package.Directory, theme.Path);
                    list.Add(new PluginThemeOption($"{package.Id}/{theme.Id}", package.Id,
                        theme.Localized.Pick(PluginText.Language, "label") ?? theme.Label, theme.Appearance,
                        () => LoadPackageTheme(path, package.Directory)));
                }
            }
            list.AddRange(_registered.Values);
            return list;
        }
    }

    private ThemeDefinition? LoadPackageTheme(string path, string packageDirectory)
    {
        var result = ThemeReader.ReadFile(path);
        foreach (var issue in result.Issues)
        {
            _loadWarnings.Add(issue.Message);
            Logger.TryGet(LogEventLevel.Warning, "Theme")?.Log(null, "{Path}: {Message}", path, issue.Message);
        }
        if (result.Theme?.Effects?.Mascot is { } mascot)
        {
            var asset = ThemeMascotAsset.Resolve(packageDirectory, path, mascot.Lottie, out var warning);
            if (asset is not null)
            {
                Mascots.Add(mascot, asset);
            }
            else
            {
                _loadWarnings.Add("Mascot ignored: " + warning);
                Logger.TryGet(LogEventLevel.Warning, "Theme")?.Log(null, "Mascot ignored: {Message}", warning);
            }
        }
        return result.Theme;
    }

    public PluginThemeChoice Choice => _state.Current.Themes;

    public void Choose(ThemeAppearance appearance, string? key) => _state.Update(d =>
    {
        if (appearance == ThemeAppearance.Light) d.Themes.Light = key;
        else d.Themes.Dark = key;
    });

    // ---------------------------------------------------------------- run-time themes from plugins

    public void Register(string pluginId, string id, JsonNode? definition, string? label)
    {
        if (ParseDefinition(definition) is not { } theme) return;
        var key = $"{pluginId}/{id}";
        _registered[key] = new PluginThemeOption(key, pluginId, label ?? theme.Name ?? id, theme.Appearance ?? ThemeAppearance.Dark, () => theme);
        QueueApply();
    }

    public void Unregister(string pluginId, string id)
    {
        if (_registered.TryRemove($"{pluginId}/{id}", out _)) QueueApply();
    }

    public void SetOverride(string pluginId, string key, JsonNode? definition)
    {
        if (ParseDefinition(definition) is not { } theme) return;
        _overrides[$"{pluginId}#{key}"] = theme;
        QueueApply();
    }

    public void RemoveOverride(string pluginId, string key)
    {
        if (_overrides.TryRemove($"{pluginId}#{key}", out _)) QueueApply();
    }

    /// <summary>A plugin stopped: its run-time themes and overrides go with it.</summary>
    public void Forget(string pluginId)
    {
        var changed = false;
        foreach (var key in _registered.Keys.Where(k => k.StartsWith(pluginId + "/", StringComparison.Ordinal))) changed |= _registered.TryRemove(key, out _);
        foreach (var key in _overrides.Keys.Where(k => k.StartsWith(pluginId + "#", StringComparison.Ordinal))) changed |= _overrides.TryRemove(key, out _);
        if (changed) QueueApply();
    }

    private static ThemeDefinition? ParseDefinition(JsonNode? definition) =>
        definition is null ? null : ThemeReader.Parse(definition.ToJsonString()).Theme;

    // ---------------------------------------------------------------- applying

    private void QueueApply()
    {
        if (_disposed || _applyQueued) return;
        _applyQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _applyQueued = false;
            Apply();
        });
    }

    /// <summary>Composes and applies the chosen themes now (UI thread).</summary>
    public void Apply()
    {
        if (_disposed) return;
        _loadWarnings.Clear();
        var available = Available;
        ThemeDefinition? Load(string? key) => key is null ? null : available.FirstOrDefault(o => o.Key == key)?.Load();
        var light = ThemeComposer.Compose(ThemeAppearance.Light, Load(Choice.Light), UserAppearance.FollowTheme, [.. _overrides.Values], BaseColors(false));
        var dark = ThemeComposer.Compose(ThemeAppearance.Dark, Load(Choice.Dark), UserAppearance.FollowTheme, [.. _overrides.Values], BaseColors(true));
        foreach (var problem in new[] { light, dark }.SelectMany(theme => theme.Problems)
            .Where(problem => problem.Foreground == "statusBar.foreground" && !problem.Blocking))
        {
            _loadWarnings.Add($"{problem.Foreground} on {problem.Background} is only {problem.Ratio}:1 (at least {problem.Required}:1)");
        }
        var refused = new[] { light, dark }.Where(c => !c.IsAcceptable).ToList();
        if (refused.Count > 0)
        {
            Problem = string.Join("; ", refused.SelectMany(c => c.Problems.Where(p => p.Blocking))
                .Select(p => PluginText.Get($"{p.Foreground} 与 {p.Background} 的对比度只有 {p.Ratio}:1（至少 {p.Required}:1）", $"{p.Foreground} on {p.Background} is only {p.Ratio}:1 (at least {p.Required}:1)")));
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }
        var empty = light.Colors.Count == 0 && dark.Colors.Count == 0 && light.Controls.Count == 0 && dark.Controls.Count == 0
            && light.UiFont is null && dark.UiFont is null && light.MonoFont is null && dark.MonoFont is null;
        try
        {
            ArcTheme.Apply(b =>
            {
                b.RemovePreset(PresetName);
                if (!empty) b.Preset(Preset(light, dark, withControls: true));
            });
            Problem = _loadWarnings.Count == 0 ? null : string.Join("; ", _loadWarnings);
        }
        catch (ArcThemeException e)
        {
            // A control token Arc does not know: keep the colors, drop the per-control part.
            try
            {
                ArcTheme.Apply(b => b.RemovePreset(PresetName).Preset(Preset(light, dark, withControls: false)));
                Problem = PluginText.Get("主题里有 Arc 不认识的控件设置，已忽略：", "The theme has control settings Arc does not know; they were ignored: ") + e.Message;
            }
            catch (ArcThemeException inner)
            {
                ArcTheme.Apply(b => b.RemovePreset(PresetName));
                Problem = inner.Message;
            }
        }
        s_lightTheme = light;
        s_darkTheme = dark;
        TerminalPalettes.SetCustomOverrides(BuildTerminalPalette(light, dark: false), BuildTerminalPalette(dark, dark: true));
        ActiveEffectsChanged?.Invoke(null, EventArgs.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static TKCode.Terminal.Core.TerminalPalette? BuildTerminalPalette(ComposedTheme theme, bool dark)
    {
        var t = theme.Terminal;
        if (t is null) return null;
        int? ParseRgb(string? hex) => ThemeColor.TryParse(hex, out var c) ? (c.R << 16) | (c.G << 8) | c.B : null;
        IReadOnlyList<int>? ansi = null;
        if (t.Ansi is { Count: 16 })
        {
            var list = new int[16];
            var ok = true;
            for (var i = 0; i < 16; i++)
            {
                if (ParseRgb(t.Ansi[i]) is { } rgb)
                {
                    list[i] = rgb;
                }
                else
                {
                    ok = false;
                    break;
                }
            }
            if (ok) ansi = list;
        }
        var fg = ParseRgb(t.Foreground);
        var bg = ParseRgb(t.Background) ?? ParseRgb(theme.Colors.GetValueOrDefault("Surface"));
        var cur = ParseRgb(t.Cursor);
        if (fg is null && bg is null && cur is null && ansi is null) return null;
        return TerminalPalettes.BuildCustom(dark, fg, bg, cur, ansi);
    }

    private static ArcThemePreset Preset(ComposedTheme light, ComposedTheme dark, bool withControls) =>
        ArcThemePreset.Create(PresetName, p =>
        {
            p.ForLight(l => Fill(l, light, withControls));
            p.ForDark(d => Fill(d, dark, withControls));
        }, slot: PresetName); // its own slot: RemovePreset goes by slot

    private static void Fill(ArcThemePresetBuilder builder, ComposedTheme theme, bool withControls)
    {
        // Keep the original fallback list. An entirely unavailable list leaves Arc's default in place.
        if (HasInstalledFont(theme.UiFont))
        {
            builder.Token(nameof(ArcDesignTokenKind.BodyFontFamily), theme.UiFont!);
            builder.Token(nameof(ArcDesignTokenKind.DisplayFontFamily), theme.UiFont!);
        }
        if (HasInstalledFont(theme.MonoFont)) builder.Token(nameof(ArcDesignTokenKind.MonoFontFamily), theme.MonoFont!);
        foreach (var (name, value) in theme.Colors)
        {
            // Only names Arc has: the reader already warned about the others.
            if (Enum.TryParse<ArcDesignTokenKind>(name, ignoreCase: false, out _)) builder.Token(name, value);
        }
        if (!withControls) return;
        foreach (var (control, tokens) in theme.Controls)
        {
            foreach (var (name, value) in tokens) builder.Token(control, name, value);
        }
    }

    private static bool HasInstalledFont(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        try
        {
            var family = new FontFamily(value);
            return family.FamilyNames.Any(name => FontManager.Current.SystemFonts.Any(installed =>
                string.Equals(installed.Name, name, StringComparison.OrdinalIgnoreCase)));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string Hex(Avalonia.Media.Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>Arc's colors for an appearance as they are now, for the contrast check of unset tokens.</summary>
    private static IReadOnlyDictionary<string, string>? BaseColors(bool dark)
    {
        if (Application.Current is not { } app || ArcTheme.Manager.IsDark != dark) return null;
        var colors = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kind in new[] { ArcDesignTokenKind.Foreground, ArcDesignTokenKind.Background, ArcDesignTokenKind.Surface, ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.Accent, ArcDesignTokenKind.AccentForeground, ArcDesignTokenKind.SurfaceMuted, ArcDesignTokenKind.TextMuted })
        {
            if (!app.TryGetResource(ArcDesignTokens.Key(kind), app.ActualThemeVariant, out var value)) continue;
            // #RRGGBB: Avalonia writes #AARRGGBB, which a theme file would read as #RRGGBBAA.
            if (value is Avalonia.Media.ISolidColorBrush brush) colors[kind.ToString()] = Hex(brush.Color);
            else if (value is Avalonia.Media.Color color) colors[kind.ToString()] = Hex(color);
        }
        return colors;
    }
}
