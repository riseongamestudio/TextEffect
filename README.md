# RiseOn TextEffect

## Overview

TextMesh Pro whole-label transitions, motion and composable glyph effects. TextEffect owns one effect run on a caller-owned label; the host owns placement, pooling and frame time. It does not implement FloatText or a UI stack.

## Requirements

Use Unity 6000.7.0f1 or newer, Odin Inspector, TMP Essential Resources, `com.riseon.transition@2.0.0`, `com.riseon.core@8.0.0`, `com.unity.ugui@2.7.0` and `com.unity.splines@2.8.4`. This source preparation is not a registry publication.

## Contents

- [Overview](#overview)
- [Requirements](#requirements)
- [Installation](#installation)
- [Quick start](#quick-start)
- [Text on a path](#text-on-a-path)
- [Components](#components)
- [Localized and shaped presentation](#localized-and-shaped-presentation)
- [Validation and release](#validation-and-release)
- [Change log](#change-log)
- [License](#license)

## Installation

<!-- riseon:self-install -->
"com.riseon.texteffect": "1.0.0"
Install from `https://github.com/riseongamestudio/TextEffect.git` or copy the package folder into `Packages/com.riseon.texteffect` with `file:com.riseon.texteffect`; Unity resolves the declared dependencies.
<!-- /riseon:self-install -->

Configure the RiseOn registry at `https://upm.riseongamestudio.com` for `com.riseon` dependencies. Odin is a licensed Asset Store prerequisite. Package 1.0.0 and its renamed dependencies must be released before registry installation is available.

## Quick start

Assign a TMP label and CanvasGroup, then construct one run per message:

```csharp
var style = new RiseOn.TextEffect.TextEffectStyle { holdDuration = 1f };
using var run = new RiseOn.TextEffect.TextEffectRun(label, group, message, style);
while (!run.Advance(Time.unscaledDeltaTime, out _)) {
    label.rectTransform.anchoredPosition = origin + run.Offset;
    yield return null;
}
```

The host supplies elapsed seconds. The run evaluates Show, Hold and Hide transitions, motion and glyph effects. `Hide()` enters Hide early. `Advance` returns unused time through its second argument. Dispose the run before reusing or disabling the label so transitions, custom effects and presentation leases release their per-label state.

## Text on a path

Add `TextOnPath` to the same GameObject as a TMP label. Choose **Arc** and adjust **Curvature** between -1 and 1. Zero leaves the original mesh untouched. Positive values arch up. A value of 0.2 raises the midpoint by 10% of the RectTransform width. The arc endpoints stay on the original line baseline.

For **Spline**, assign a `SplineContainer` and edit it with Unity's Splines tools. The first spline is projected onto the label's local XY plane. Its direction defines reading order along the path. Set the TMP alignment to Left, Center or Right. Use No Wrap for single-line ribbons. The component keeps the advances measured by TMP and extends beyond the ends along their tangents instead of stretching or clipping glyphs. Missing and degenerate paths leave the label flat.

```csharp
var path = label.gameObject.AddComponent<RiseOn.TextEffect.TextOnPath>();
path.Curvature = .2f;
// For an authored path instead:
path.Spline = container;
path.Mode = RiseOn.TextEffect.TextPathMode.Spline;
```

Changes to text, layout and spline knots update the preview in Edit Mode. Call `Refresh()` after editing knots through an API that suppresses change notifications. The component transforms glyph quads, including fallback materials, after layout and shaping. It does not bend underline, highlight or strikethrough meshes. Use TMP's normal geometry sorting order.

## Components

| Component | Ownership and use |
|---|---|
| `TextEffectStyle` | Serializable appearance, durations, transitions and optional presentation callback; do not put per-label state in a shared style. |
| `TextEffectRun` | One label's disposable Show/Hold/Hide lifetime and motion offset; caller advances time. |
| `EffectMarkup` | Parses effect tags and cleaned logical UTF-16 ranges; ordinary TMP markup is preserved. |
| `TextEffectPlayer` | Applies glyph transforms to one active TMP label and restores them on disposal. |
| `ITextEffect` | Consumer extension; Apply receives normalized progress, Reset releases per-label state before pooling. |

## Glyph markup

Use nested tags such as `<wave>Gain <shake>100</shake> coins</wave>` or static `<tilt>bonus</tilt>`. Ordinary TMP formatting stays in the cleaned label. Effect ranges address logical UTF-16 positions in that label.

```csharp
var parsed = RiseOn.TextEffect.EffectMarkup.Parse(message);
label.text = parsed.Text;
using var player = new RiseOn.TextEffect.TextEffectPlayer(label, parsed);
player.Apply(progress);
```

Call `Apply` with normalized lifetime progress. Use one active player per label and dispose before replacing its message or returning it to a pool.

## Localized and shaped presentation

Set `TextEffectStyle.present` to the sole presenter for cleaned logical text. It receives the TMP target and logical string, must retain that string as `target.text`, and must return an `IDisposable` lease. Implement shaping through the TMP preprocessor and restore logical UTF-16 character indices in `OnPreRenderText` before glyph effects run. Release callbacks and font ownership from the lease. TextEffect does not select localization roots or match fonts by name.

`TextEffectStyle.font` and `fontMaterial` define appearance; use a prepared font and matching material through the consumer's presentation contract. The presentation callback must not replace logical indices with shaped-string indices.

## UI integration

The separate RiseOn UI package may compose TextEffect runs for FloatText. UI owns layers, anchors, world-to-screen projection, queue policy, block grouping, label prewarm and pooling. TextEffect does not depend on UI or expose FloatText APIs.

## Validation and release

Run `python tools/riseon.py check --all` from this Git repository. The launcher verifies the exact tooling commit and digest in `riseon-tooling.json`. Unity EditMode coverage lives in `Tests/Editor`; source packaging checks do not establish runtime or visual acceptance. Use the official release CLI and dependency ordering before publishing version 1.0.0.

## Failure handling

| Condition | Result and owner action |
|---|---|
| Missing label/group, non-finite or negative duration, unavailable default font | Construction fails; fix the caller's inputs or import TMP Essential Resources. |
| Presenter throws, returns no lease or replaces logical text | Construction disposes acquired resources and rethrows; fix the presentation adapter. |
| Hide or completion | Continue advancing through Hide; dispose the run before releasing the label. |
| HUD disable, cancellation or scene exit | The caller disposes its run immediately; no hidden scheduler or timeout owns the label. |

## Change log

See [CHANGELOG.md](CHANGELOG.md).

## License

See [LICENSE.md](LICENSE.md).
