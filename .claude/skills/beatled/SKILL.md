---
name: beatled
description: Architecture, conventions and recipes for the BeatLED_Remastered project (Blazor Server app that drives WLED strips with light effects, audio reactive effects and Beat Saber beatmaps). Use when working anywhere in this repo, and especially when adding, changing or debugging an LED effect, the render loop, audio capture/FFT, effect settings panels, presets, devices, segments or fixture mappings.
---

# BeatLED_Remastered

.NET 11 / C# preview (`field` keyword), Blazor Server with MudBlazor, SQLite via EF Core, NAudio loopback capture. Windows only.

| Path | Content |
| --- | --- |
| `BeatLED_Remastered/Effects/` | One folder per effect, plus `BaseEffect.cs` and `Audio/AudioEffect.cs` |
| `BeatLED_Remastered/Services/` | `DeviceService` (render threads), `EffectService` (registry), `AudioCaptureService` + `FFT`, `AudioAnalyzer`, `BpmService` + `BeatTracker`, `BeatmapService` |
| `BeatLED_Remastered/Connectivity/` | Devices (`WLED/` sends UDP), `Segment`, `FixtureMappings/` |
| `BeatLED_Remastered/Lighting/` | `RGB`, `ColorSpectrum`, Beat Saber fixtures and lamps |
| `BeatLED_Remastered/Components/` | Pages and controls; `Elements/ConfigComponents/` holds the settings controls |
| `BeatLED_Remastered/Data/` | DbContext and migrations |
| `BeatmapPlayer/` | Beat Saber map parsing (V2, V3, V4) and playback |

## How a frame is made

`DeviceService.RunLoop` (one thread per device) → `WLED.Update` → per segment `BaseEffectInstance.Render(buffer)` → `SendData`.

`Render` in the base class owns the LED loop. An effect implements only:

- `BeginFrame(double deltaSeconds)`: once per frame. Advance animations and take snapshots here.
- `RGB? GetColor(double position, int ledIndex)`: once per LED. `null` leaves the LED unchanged.

`position` runs from 0.0 (first LED) to 1.0 (last LED) of the segment, with the segment's Reverse and Mirror already applied. `ledIndex` is the real index on the device: not relative to the segment, not reversed or mirrored. Use `position` by default; `ledIndex` is for effects that address physical LEDs. The beatmap effect is the example: fixture mappings use device indices and may span segments, so it composes the frame in `BeginFrame` and looks LEDs up by `ledIndex`.

Mirror folds the segment first (both ends 0.0, center 1.0), then Reverse flips it (center 0.0, ends 1.0); `FixtureMappingRenderer` uses the same order. On a mirrored segment `GetColor` sees most positions twice per frame, so never draw random numbers or advance state in it.

## Effect = config + instance + settings panel

- **Config** (`XxxEffect : BaseEffect`): metadata and parameters. One config can be shared by many segments.
- **Instance** (`XxxInstance : BaseEffectInstance<XxxEffect>`): state of one segment. Read parameters through `Effect.` on every frame so slider changes apply live.
- **Panel** (`XxxConfig.razor`): gets the config through its `Effect` parameter.

`EffectService` finds every non-abstract `IEffectConfig` by reflection. There is nothing to register.

Rules that are easy to miss:

- `Name` must equal the class name without `Effect` (`ShockwaveEffect` → `"Shockwave"`), so no spaces. The Home page creates effects by `Name` through the registry key; otherwise a click selects nothing.
- Class names are stored in the database and in presets. Renaming a class or namespace orphans saved data.
- Saved parameters need `[EffectParameter]` and the `SetProperty(nameof(X), value)` setter.
- `Initialize()` runs inside the base constructor, before the derived constructor body. Field initializers have already run. Set defaults there; it also runs on `Clone()`.
- Reference-type parameters (`ColorSpectrum`) must be copied in `Clone()`. `SpectrumEffect`, the base of `AudioEffect` and `BeatEffect`, does this already.
- Override `UsesFFT` / `UsesBeatDetection` (default false) if the effect uses them: they show the wave and heart icons in the effect list. `AudioEffect` and `BeatEffect` set theirs.
- `Dispose` must release every subscription, or the capture thread keeps feeding a dead instance.

## Add an audio reactive effect

Derive from `AudioEffect` (gives `Brightness`, `Sensitivity`, `Spectrum`) and `AudioEffectInstance<T>`. Copy `Effects/Shockwave/` as a template: it is small and complete.

```csharp
public class PulseEffect : AudioEffect
{
    public override string Name => "Pulse";
    public override string Description => "...";
    [EffectParameter]
    public double Speed { get { return field; } set { field = SetProperty(nameof(Speed), value); } }
    public override Type ConfigComponent => typeof(PulseConfig);
    public override Type EffectInstance => typeof(PulseInstance);
    protected override ColorSpectrumLine[] DefaultColors => [new(0, new(255, 0, 0)), new(1, new(0, 0, 255))];
    public override void Initialize() { base.Initialize(); Speed = 1; }
}

public class PulseInstance : AudioEffectInstance<PulseEffect>
{
    public PulseInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }
    protected override void Animate(double deltaSeconds) { /* Audio is already updated */ }
    protected override RGB? GetColor(double position, int ledIndex) => GetSpectrumColor(position, Audio.Bass);
}
```

`Audio` (`AudioAnalyzer`) offers, all 0..1 and volume independent: `Level`, `Bass`, `Mid`, `Treble`, `Tone` (dull to bright), `GetSpectrum(position)` (logarithmic), plus `IsBeat` (true for one frame) and `ReleaseSeconds` (how slowly levels fall).

Helpers: `GetSpectrumColor(at, intensity)`, `FromCenter(position)`, `Glow(distance, radius)`, `LedSpacing`.

The panel wraps its own controls in `<AudioEffectSettings Effect="effect">`. It needs `@using MudBlazor` and `@using BeatLED_Remastered.Components.Elements.ConfigComponents`.

Make it look right on every strip and frame rate:

- Express sizes and speeds in segment lengths, never in LEDs.
- Keep dots at least `LedSpacing` in radius (twice that when folded with `FromCenter`), or they vanish between LEDs on short strips.
- Scale all motion with `deltaSeconds`. Run simulations in fixed steps on their own cell grid (see `Inferno`).

## Audio path

`AudioCaptureService` (WASAPI loopback) raises `AudioDataAvailable` on the capture thread → `FFT` keeps the last 1024 samples of channel 0 and raises `OnFFTUpdate` with a new array → `AudioAnalyzer` swaps the reference; all analysis runs on the render thread.

- Loopback delivers **no callbacks at all** while nothing plays. Code that listens to `FFT` directly freezes on its last data; `AudioAnalyzer` treats 0.15 s without data as silence.
- Only the first half of the FFT bins is usable; the second half mirrors it.
- `FFT` divides by its running peak by default. `AudioAnalyzer` turns that off and uses its own automatic gain.
- `FFTEffect` uses `FFT` directly and is the example for raw spectrum access.

## Tempo and beats

`BpmService` (singleton) has `float Bpm` (0 while no steady rhythm is found), `Confidence` and the event `Beat`. `Effects/BeatBlink/` is the example. Use it for anything that should follow the musical beat; `AudioAnalyzer.IsBeat` only means "the bass just jumped".

For an effect, derive from `BeatEffect` / `BeatEffectInstance<T>` (`Effects/Beat/`) and wrap the panel in `<BeatEffectSettings Effect="effect">` (shows the live BPM). `Clock` offers `Position` (beats so far with fraction, never runs backwards), `Beat`, `Phase`, `Pulse()`, `IsBeat` and `Presence` (fades to 0 without a rhythm; multiply every brightness with it).

- Compute the picture from `Clock.Position` and `Hash(beat, x)` instead of timers and random numbers where possible: then all segments and devices show the same, and movements can arrive exactly on a beat. `Juggler` is the example.
- To combine beat and sound, add an own `AudioAnalyzer` and override `UsesFFT`; see `Warp` and `Fireworks`.
- `Beat` is raised on its own thread. Set a flag in the handler, consume it in `BeginFrame`, unsubscribe in `Dispose`.
- Capture arrives in bursts about every 60 ms. `BeatTracker` predicts the next beat and `BpmService` raises it on time; never raise beats directly from the capture callback.
- `BeatTracker` is pure and counts time in samples, so it can be tested on audio files much faster than real time.
- `RepeatWeights` were fitted to real songs with known tempo. Do not tune them by ear on one song: use local Beat Saber maps (BPM in `Info.dat`, beat n at n * 60 / BPM), fit on one half, check on the other. Reference: 88 % exact tempo on unseen songs. Decode at the original sample rate, VLC's resampler shifts the timing.
- The clock gains trust: the longer a tempo has held, the more evidence is needed to switch tempo, move the beats or give up. When changing this, count stutters (beat intervals more than 12 % off) as well as accuracy; reference: 69 in 23,700 beats of 140 songs.
- Known limits: half or double tempo above about 180 BPM, and in some songs the beats lie between the real ones.

## Working in the repo

- Build: `dotnet build BeatLED_Remastered.sln`. Existing code produces a few hundred warnings; look for errors and for warnings in files you touched.
- There is no test project. For effects, use a throwaway console project outside the repo that references the web project, puts a fake `AudioCaptureService` into `AudioCaptureService.Instance`, raises `AudioDataAvailable` with synthetic audio in real time, and writes the frames as rows of an image (x = position, y = time). Problems are obvious in that picture.
- Running the real app uses the user's database (`%APPDATA%/BeatLED/beatled.db`), may register URL protocols for one-click downloads, and sends to real LED devices once effects are started. Do not start it just to test without asking.
- Schema changes need a migration: `dotnet tool restore`, then `dotnet ef migrations add <Name> --project BeatLED_Remastered --output-dir Data/Migrations`. New effect parameters do not, they are stored as JSON.
- Many components import both `MudBlazor` and `Lighting`: write `MudBlazor.Color.Primary` in full.
- Source files use CRLF, most with a UTF-8 BOM.
