using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Octopus.App.Plugins;
using Octopus.Plugins.Themes;
using TKCode.Arc.DesignTokens;

namespace Octopus.App.Appearance;

/// <summary>Applies optional status bar colors through dedicated resources, with original Arc tokens as fallbacks.</summary>
public sealed class ThemeStatusBar : Border
{
    internal const string HoverBrushKey = "OctopusStatusBarHoverBrush";
    internal const string ActiveBrushKey = "OctopusStatusBarActiveBrush";
    private static readonly ArcDesignTokenKind[] PaletteTokens =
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
        Resources.Remove(HoverBrushKey);
        Resources.Remove(ActiveBrushKey);
        var app = PluginThemes.ActiveComposed?.App;
        var foreground = Parse(app?.GetValueOrDefault("statusBar.foreground"));
        var background = Parse(app?.GetValueOrDefault("statusBar.background"));
        var border = Parse(app?.GetValueOrDefault("statusBar.border"));
        // Dedicated keys are consumed only by the bar's own chrome. Never shadow Arc tokens:
        // tooltips and future menus are logical descendants of their status bar triggers.
        foreach (var kind in PaletteTokens)
        {
            this.TryFindResource(ArcDesignTokens.Key(kind), out var original);
            var color = kind switch
            {
                ArcDesignTokenKind.SurfaceMuted => background,
                ArcDesignTokenKind.BorderSubtle => border,
                _ => foreground,
            };
            Resources["OctopusStatusBar" + kind] = color is { } custom ? new SolidColorBrush(custom) : original;
        }
        var fallback = Resources["OctopusStatusBarTextMuted"] is ISolidColorBrush muted ? muted.Color : Colors.Gray;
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
