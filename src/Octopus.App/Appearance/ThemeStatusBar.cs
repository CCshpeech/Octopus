using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Octopus.App.Plugins;
using Octopus.Plugins.Themes;
using TKCode.Arc.DesignTokens;

namespace Octopus.App.Appearance;

/// <summary>Scopes optional status bar colors without changing its original token bindings or other chrome.</summary>
public sealed class ThemeStatusBar : Border
{
    internal const string HoverBrushKey = "OctopusStatusBarHoverBrush";
    internal const string ActiveBrushKey = "OctopusStatusBarActiveBrush";
    private static readonly ArcDesignTokenKind[] OwnedTokens =
    [
        ArcDesignTokenKind.SurfaceMuted, ArcDesignTokenKind.BorderSubtle, ArcDesignTokenKind.Foreground,
        ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.TextSecondary, ArcDesignTokenKind.AccentStrong,
    ];

    protected override Type StyleKeyOverride => typeof(Border);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        PluginThemes.ActiveEffectsChanged += OnThemeChanged;
        UpdatePalette();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        PluginThemes.ActiveEffectsChanged -= OnThemeChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnThemeChanged(object? sender, EventArgs e) => UpdatePalette();

    private void UpdatePalette()
    {
        foreach (var kind in OwnedTokens) Resources.Remove(ArcDesignTokens.Key(kind));
        Resources.Remove(HoverBrushKey);
        Resources.Remove(ActiveBrushKey);
        var app = PluginThemes.ActiveComposed?.App;
        var foreground = Parse(app?.GetValueOrDefault("statusBar.foreground"));
        var background = Parse(app?.GetValueOrDefault("statusBar.background"));
        var border = Parse(app?.GetValueOrDefault("statusBar.border"));
        // Resolve the original muted foreground before installing any scoped overrides.
        var fallback = this.TryFindResource(ArcDesignTokens.Key(ArcDesignTokenKind.TextMuted), out var value) && value is ISolidColorBrush muted
            ? muted.Color : Colors.Gray;
        if (background is { } bg) Resources[ArcDesignTokens.Key(ArcDesignTokenKind.SurfaceMuted)] = new SolidColorBrush(bg);
        if (border is { } edge) Resources[ArcDesignTokens.Key(ArcDesignTokenKind.BorderSubtle)] = new SolidColorBrush(edge);
        if (foreground is { } fg)
        {
            foreach (var kind in OwnedTokens.Skip(2)) Resources[ArcDesignTokens.Key(kind)] = new SolidColorBrush(fg);
        }
        if (background is not null)
        {
            var ink = foreground ?? fallback;
            Resources[HoverBrushKey] = new SolidColorBrush(ink, 0.12);
            Resources[ActiveBrushKey] = new SolidColorBrush(ink, 0.20);
        }
        Classes.Set("status-bar-custom-background", background is not null);
    }

    private static Color? Parse(string? value) => ThemeColor.TryParse(value, out var color)
        ? Color.FromArgb(color.A, color.R, color.G, color.B) : null;
}
