using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Octopus.App.Appearance;
using Octopus.App.Composition;
using Octopus.App.Plugins;
using Octopus.App.Shell;
using Octopus.Core.Plugins;
using SkiaSharp;
using TKCode.Arc;
using TKCode.Arc.DesignTokens;
using TKCode.Arc.Icons.Lucide;
using Xunit;

namespace Octopus.App.Tests;

public sealed class ThemeStatusBarTests
{
    private static ISolidColorBrush Token(ArcDesignTokenKind kind)
    {
        Assert.True(Application.Current!.TryGetResource(ArcDesignTokens.Key(kind), Application.Current.ActualThemeVariant, out var value));
        return Assert.IsAssignableFrom<ISolidColorBrush>(value);
    }

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    private static SKColor[] Pixels(Window window, Control bar)
    {
        Frames.Pump();
        using var frame = window.CaptureRenderedFrame()!;
        using var stream = new MemoryStream();
        frame.Save(stream, PngBitmapEncoderOptions.Default);
        using var bitmap = SKBitmap.Decode(stream.ToArray());
        var origin = bar.TranslatePoint(default, window)!.Value;
        var scale = bitmap.Width / window.Bounds.Width;
        var pixels = new List<SKColor>();
        for (var y = (int)(origin.Y * scale); y < (int)((origin.Y + bar.Bounds.Height) * scale); y++)
        {
            for (var x = (int)(origin.X * scale); x < (int)((origin.X + bar.Bounds.Width) * scale); x++)
            {
                pixels.Add(bitmap.GetPixel(x, y));
            }
        }
        return pixels.ToArray();
    }

    private static void Select(PluginThemes themes, string? app)
    {
        themes.Register("test.status", "custom", JsonNode.Parse("{\"app\":" + (app ?? "{}") + "}"), "Status bar");
        themes.Choose(ThemeAppearance.Dark, "test.status/custom");
        themes.Apply();
        Frames.Pump();
    }

    [AvaloniaFact]
    public void Each_color_falls_back_independently_and_reset_restores_identical_pixels()
    {
        var themes = AppHost.Get<PluginThemes>();
        ArcTheme.Apply(b => b.Appearance(ArcAppearance.Dark));
        themes.Choose(ThemeAppearance.Dark, null);
        themes.Apply();
        var window = new MainWindow();
        window.Show();
        try
        {
            Frames.Pump();
            var bar = Assert.Single(window.GetVisualDescendants().OfType<ThemeStatusBar>());
            var baseline = Pixels(window, bar);
            var foregrounds = bar.GetVisualDescendants().OfType<TextBlock>().Select(t => ColorOf(t.Foreground)).ToArray();
            Assert.Same(Token(ArcDesignTokenKind.SurfaceMuted), bar.Background);
            Assert.Same(Token(ArcDesignTokenKind.BorderSubtle), bar.BorderBrush);
            Select(themes, """{"statusBar.background":"#642CC2"}""");
            Assert.Equal(Color.Parse("#642CC2"), ColorOf(bar.Background));
            Assert.Same(Token(ArcDesignTokenKind.BorderSubtle), bar.BorderBrush);
            Assert.Equal(foregrounds, bar.GetVisualDescendants().OfType<TextBlock>().Select(t => ColorOf(t.Foreground)).ToArray());
            Select(themes, """{"statusBar.border":"#123456"}""");
            Assert.Same(Token(ArcDesignTokenKind.SurfaceMuted), bar.Background);
            Assert.Equal(Color.Parse("#123456"), ColorOf(bar.BorderBrush));
            Select(themes, """{"statusBar.foreground":"#FFFFFF"}""");
            Assert.Same(Token(ArcDesignTokenKind.SurfaceMuted), bar.Background);
            Assert.Same(Token(ArcDesignTokenKind.BorderSubtle), bar.BorderBrush);
            Assert.All(bar.GetVisualDescendants().OfType<TextBlock>(), text => Assert.Equal(Colors.White, ColorOf(text.Foreground)));
            Select(themes, null);
            Assert.Same(Token(ArcDesignTokenKind.SurfaceMuted), bar.Background);
            Assert.Same(Token(ArcDesignTokenKind.BorderSubtle), bar.BorderBrush);
            Assert.Equal(baseline, Pixels(window, bar));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Purple_bar_recolors_all_text_icons_and_button_states_and_appearance_switch_clears_it()
    {
        var themes = AppHost.Get<PluginThemes>();
        ArcTheme.Apply(b => b.Appearance(ArcAppearance.Dark));
        var window = new MainWindow();
        window.Show();
        try
        {
            Select(themes, """{"statusBar.background":"#642CC2","statusBar.foreground":"#FFFFFF","statusBar.border":"#642CC2"}""");
            var bar = Assert.Single(window.GetVisualDescendants().OfType<ThemeStatusBar>());
            Assert.All(bar.GetVisualDescendants().OfType<TextBlock>(), text => Assert.Equal(Colors.White, ColorOf(text.Foreground)));
            Assert.All(bar.GetVisualDescendants().OfType<LucideIcon>(), icon => Assert.Equal(Colors.White, ColorOf(icon.Foreground)));
            var button = bar.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Last();
            var frame = button.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Bg");
            window.MouseMove(button.TranslatePoint(new Point(3, 3), window)!.Value);
            Frames.Pump();
            Assert.Equal(Colors.White, ColorOf(button.Foreground));
            Assert.Equal(0.12, Assert.IsAssignableFrom<ISolidColorBrush>(frame.Background).Opacity);
            button.Classes.Add("active");
            Frames.Pump();
            Assert.Equal(Colors.White, ColorOf(button.Foreground));
            Assert.Equal(0.20, Assert.IsAssignableFrom<ISolidColorBrush>(frame.Background).Opacity);
            button.IsEnabled = false;
            Frames.Pump();
            Assert.Equal(Colors.White, ColorOf(button.Foreground));
            var evidence = Environment.GetEnvironmentVariable("OCTOPUS_MASCOT_EVIDENCE");
            if (!string.IsNullOrWhiteSpace(evidence)) Frames.Save(window, Path.Combine(evidence, "status-bar-purple-headless.png"));
            ArcTheme.Apply(b => b.Appearance(ArcAppearance.Light));
            Dispatcher.UIThread.RunJobs();
            Assert.Same(Token(ArcDesignTokenKind.SurfaceMuted), bar.Background);
            Assert.DoesNotContain("status-bar-custom-background", bar.Classes);
            ArcTheme.Apply(b => b.Appearance(ArcAppearance.Dark));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Color.Parse("#642CC2"), ColorOf(bar.Background));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tooltips_and_menus_keep_global_tokens_in_both_appearances(bool light)
    {
        var themes = AppHost.Get<PluginThemes>();
        var appearance = light ? ThemeAppearance.Light : ThemeAppearance.Dark;
        ArcTheme.Apply(b => b.Appearance(light ? ArcAppearance.Light : ArcAppearance.Dark));
        themes.Register("test.status", "popup", JsonNode.Parse("""{"app":{"statusBar.background":"#642CC2","statusBar.foreground":"#FFFFFF","statusBar.border":"#642CC2"}}"""), "Popup isolation");
        themes.Choose(appearance, "test.status/popup");
        themes.Apply();
        var window = new MainWindow();
        window.Show();
        try
        {
            Frames.Pump();
            var bar = Assert.Single(window.GetVisualDescendants().OfType<ThemeStatusBar>());
            var buttons = bar.GetVisualDescendants().OfType<Avalonia.Controls.Button>().ToArray();
            var getPopup = typeof(TKCode.Arc.Tooltip).GetMethod("GetPopup", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!;
            foreach (var button in buttons)
            {
                TKCode.Arc.Tooltip.SetIsOpen(button, true);
                Frames.Pump();
                var popup = Assert.IsType<TKCode.Arc.Primitives.ArcPopup>(getPopup.Invoke(null, [button]));
                Assert.True(popup.IsOpen);
                var bubble = Assert.Single(popup.Child!.GetVisualDescendants().OfType<TKCode.Arc.Tooltip>());
                Assert.Equal(Token(ArcDesignTokenKind.Foreground).Color, ColorOf(bubble.Foreground));
                Assert.Equal(Token(ArcDesignTokenKind.Surface).Color, ColorOf(bubble.Background));
                Assert.All(bubble.GetVisualDescendants().OfType<TextBlock>(), text =>
                    Assert.Equal(Token(ArcDesignTokenKind.Foreground).Color, ColorOf(text.Foreground)));
                AssertGlobalPalette(bubble);
                TKCode.Arc.Tooltip.SetIsOpen(button, false);
            }
            // Exercise another floating surface anchored to the same logical branch.
            var menu = new MenuSurface();
            menu.Items.Add(new MenuEntry { Header = "Theme check" });
            menu.Open(buttons[^1]);
            Frames.Pump();
            AssertGlobalPalette(menu);
            menu.Close(true);
        }
        finally
        {
            window.Close();
            themes.Choose(appearance, null);
            themes.Apply();
        }
    }

    private static void AssertGlobalPalette(Control surface)
    {
        foreach (var kind in new[] { ArcDesignTokenKind.SurfaceMuted, ArcDesignTokenKind.BorderSubtle,
            ArcDesignTokenKind.Foreground, ArcDesignTokenKind.TextMuted, ArcDesignTokenKind.TextSecondary,
            ArcDesignTokenKind.AccentStrong })
        {
            Assert.True(surface.TryFindResource(ArcDesignTokens.Key(kind), out var found));
            Assert.Same(Token(kind), found);
        }
    }

    [AvaloniaFact]
    public void Low_status_bar_contrast_is_reported_without_refusing_theme()
    {
        var themes = AppHost.Get<PluginThemes>();
        Select(themes, """{"statusBar.background":"#777777","statusBar.foreground":"#777777"}""");
        Assert.Contains("statusBar.foreground", themes.Problem!, StringComparison.Ordinal);
    }
}
