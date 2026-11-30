using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Octopus.App.Composition;
using Octopus.App.Plugins;
using Octopus.Core.Plugins;
using Octopus.Storage;
using TKCode.Arc;
using TKCode.Arc.DesignTokens;
using Xunit;

namespace Octopus.App.Tests;

public sealed class ThemeFontTests
{
    private static FontFamily Token(ArcDesignTokenKind kind)
    {
        Assert.True(Application.Current!.TryGetResource(ArcDesignTokens.Key(kind), Application.Current.ActualThemeVariant, out var value));
        return Assert.IsType<FontFamily>(value);
    }

    [AvaloniaFact]
    public void Font_only_theme_preserves_fallback_lists_and_resets_on_theme_or_appearance_switch()
    {
        var themes = AppHost.Get<PluginThemes>();
        ArcTheme.Apply(b => b.Appearance(ArcAppearance.Dark));
        themes.Choose(ThemeAppearance.Dark, null);
        themes.Apply();
        var body = Token(ArcDesignTokenKind.BodyFontFamily);
        var display = Token(ArcDesignTokenKind.DisplayFontFamily);
        var mono = Token(ArcDesignTokenKind.MonoFontFamily);
        var installed = FontManager.Current.SystemFonts.First().Name;
        var fallback = "Unavailable theme font, " + installed;
        themes.Register("test.fonts", "custom", new JsonObject { ["fonts"] = new JsonObject { ["ui"] = fallback, ["mono"] = fallback } }, "Font only");
        themes.Choose(ThemeAppearance.Dark, "test.fonts/custom");
        themes.Apply();
        Assert.Null(themes.Problem);
        Assert.Equal(new FontFamily(fallback), Token(ArcDesignTokenKind.BodyFontFamily));
        Assert.Equal(new FontFamily(fallback), Token(ArcDesignTokenKind.DisplayFontFamily));
        Assert.Equal(new FontFamily(fallback), Token(ArcDesignTokenKind.MonoFontFamily));
        ArcTheme.Apply(b => b.Appearance(ArcAppearance.Light));
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(new FontFamily(fallback), Token(ArcDesignTokenKind.BodyFontFamily));
        ArcTheme.Apply(b => b.Appearance(ArcAppearance.Dark));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new FontFamily(fallback), Token(ArcDesignTokenKind.BodyFontFamily));
        themes.Choose(ThemeAppearance.Dark, null);
        themes.Apply();
        Assert.Equal(body, Token(ArcDesignTokenKind.BodyFontFamily));
        Assert.Equal(display, Token(ArcDesignTokenKind.DisplayFontFamily));
        Assert.Equal(mono, Token(ArcDesignTokenKind.MonoFontFamily));
    }

    [AvaloniaFact]
    public void Unavailable_fonts_keep_Arc_defaults_and_user_terminal_font_is_preserved()
    {
        var themes = AppHost.Get<PluginThemes>();
        ArcTheme.Apply(b => b.Appearance(ArcAppearance.Dark));
        themes.Choose(ThemeAppearance.Dark, null);
        themes.Apply();
        var body = Token(ArcDesignTokenKind.BodyFontFamily);
        var mono = Token(ArcDesignTokenKind.MonoFontFamily);
        var settings = AppHost.Get<ISettingsStore>();
        settings.Update(s => s.Terminal.FontFamily = "User selected mono");
        themes.Register("test.fonts", "missing", JsonNode.Parse("""{"fonts":{"ui":"Missing font A, Missing font B","mono":"Missing font C"}}"""), "Missing");
        themes.Choose(ThemeAppearance.Dark, "test.fonts/missing");
        themes.Apply();
        Assert.Equal(body, Token(ArcDesignTokenKind.BodyFontFamily));
        Assert.Equal(mono, Token(ArcDesignTokenKind.MonoFontFamily));
        Assert.Equal("User selected mono", settings.Current.Terminal.FontFamily);
    }
}
