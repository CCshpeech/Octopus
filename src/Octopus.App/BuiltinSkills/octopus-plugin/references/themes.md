# Declarative color themes

A theme package needs `plugin.json` and a JSON theme file. It does not need `main.js` or permissions. Register each file in `contributes.themes` with an `id`, `label`, `appearance` (`light` or `dark`), and package-relative `path`. Contribution ids must equal the plugin id or start with `<plugin-id>.`.

Enable the plugin in **Settings → Plugins**, then select its color theme for the matching light/dark appearance. Development packages use `OCTOPUS_DEV_PLUGINS=/absolute/path/to/package` and must also be enabled. A theme file uses schema `1` and has a 1 MiB size limit. Bad individual values produce warnings; unsupported schemas or invalid JSON reject the file.

## Theme shape

All sections are optional:

```json
{
  "schema": 1,
  "name": "Violet",
  "appearance": "dark",
  "colors": { "Background": "#151218", "Foreground": "#F0EAFA" },
  "fonts": {
    "ui": "Helvetica Neue, Segoe UI, DejaVu Sans",
    "mono": "Menlo, Consolas, DejaVu Sans Mono"
  },
  "app": {
    "statusBar.background": "#642CC2",
    "statusBar.foreground": "#FFFFFF",
    "statusBar.border": "#642CC2"
  },
  "effects": {
    "mascot": {
      "lottie": "../assets/mascot.json",
      "size": 44,
      "tint": "#F0EAFA",
      "placement": "composer-top-right",
      "idleSpeed": 0.6,
      "workingSpeed": 1.6,
      "opacity": 1.0
    }
  }
}
```

This example assumes a theme file at `themes/dark.json` and an original Lottie asset at `assets/mascot.json` inside the same package. Supply your own animation before using the mascot section.

Other supported sections include `accent`, `corners`, `density`, `fontScale`, `controls`, `terminal`, `syntax`, and semantic `app` colors. Colors use `#RRGGBB` or `#RRGGBBAA` (alpha last). `effects` also accepts `inputGlow`, `chromeGlow`, `ambientGrid`, and `hudCorners`. Runtime definitions and overrides use the same shape, except package-local mascot assets require a theme file.

## Fonts

- `fonts.ui` sets Arc's `BodyFontFamily` and `DisplayFontFamily` tokens, covering ordinary interface text and headings.
- `fonts.mono` sets Arc's `MonoFontFamily` token. It affects places that reference that token.
- Values use Avalonia's comma-separated font-family fallback syntax. The complete list is passed through unchanged when at least one listed family is installed. Unavailable families are skipped by Avalonia; when the entire list is unavailable, Arc's default remains in place. Fonts are not downloaded or installed by a theme.
- A theme without `fonts`, or without one of the font entries, uses Arc's default for that entry. Theme and light/dark switches remove the previous theme's font overrides.
- The user's **Terminal → Font family** setting takes priority in terminals, code viewers and diffs. Theme fonts do not change this setting or overwrite those controls' explicit font choices.

## Status bar colors

Use the existing `app` dictionary; there are no additional top-level fields:

| Key | Scope | Fallback when omitted |
| --- | --- | --- |
| `statusBar.background` | Bottom status bar background | Original `SurfaceMuted` token |
| `statusBar.foreground` | All status bar text and icons, including button states | Each element's original foreground token |
| `statusBar.border` | Top border of the status bar | Original `BorderSubtle` token |

Each key is independent. With none of these keys, the original token bindings and appearance are preserved. A custom background uses the foreground at 12% opacity for hover and 20% for active/pressed button backgrounds, avoiding unrelated gray blocks. With no custom foreground, these overlays use the original muted foreground. Changes apply on theme and appearance switches.

Foreground/background contrast below 4.5:1 produces a non-blocking theme warning. For an omitted value, the contrast check uses the matching original token when available. This check does not reject the theme; the existing blocking checks for primary body text remain separate.

## Composer mascot (`effects.mascot`)

The host draws Lottie with native Skottie beside local and remote agent composers. It never loads external image or font resources. Animations with image assets can still load, but those images are not displayed.

| Field | Default | Rules |
| --- | --- | --- |
| `lottie` | Required | Relative `.json` path from the **theme JSON's directory**. The normalized path and the real path after resolving directory/file symlinks must stay inside the plugin package. Missing files, absolute paths, escapes, or files larger than 1 MiB produce a warning and disable the mascot. A parent segment is allowed only when it stays inside the package. |
| `size` | `44` | Logical pixel edge length, clamped to 24–96. |
| `tint` | Original animation colors | Optional `#RRGGBB` / `#RRGGBBAA`. Applies a whole-animation SrcIn tint, suitable for silhouettes. |
| `placement` | `composer-top-right` | Also accepts `composer-top-left`. Unknown values warn and use the default. Horizontal inset is 16px; the top offset is `-size × 0.6`. |
| `idleSpeed` | `0.6` | Playback multiplier, clamped to 0–4. Zero displays frame 0. |
| `workingSpeed` | `1.6` | Playback multiplier during an active agent turn, clamped to 0–4. Zero displays frame 0. |
| `opacity` | `1.0` | Clamped to 0–1. |

Speed changes blend over 300ms. The timer stops when the control is hidden, detached, transparent, or static; inactive windows use about 15fps instead of about 30fps. Parsed animations are cached by absolute path and modification time for the mounted overlay, and released on theme/appearance changes. The mascot does not receive pointer input.

`ThemeReader.Parse`, used by runtime JSON definitions and overrides, has no theme-file directory: it always warns and ignores `mascot`, while retaining the other valid theme settings. This does not remove a mascot supplied by the selected file-based theme underneath an override.
