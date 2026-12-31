---
name: beatled
description: Architecture, conventions and recipes for the BeatLED_Remastered project (Blazor Server app that drives WLED strips with light effects, audio reactive effects and Beat Saber beatmaps). Use when working anywhere in this repo, and especially when adding, changing or debugging an LED effect, the render loop, audio capture/FFT, effect settings panels, presets, devices, segments or fixture mappings.
---

# BeatLED_Remastered

.NET 11 / C# preview (`field` keyword), Blazor Server with MudBlazor, SQLite via EF Core, NAudio loopback capture. Windows only.

| Path | Content |
| --- | --- |
| `BeatLED_Remastered/Effects/` | One folder per effect, plus `BaseEffect.cs` and `Audio/AudioEffect.cs` |
| `BeatLED_Remastered/Services/` | `DeviceService` (render threads), `EffectService` (registry), `AudioCaptureService` + `FFT`, `AudioAnalyzer`, `BpmService` + `BeatTracker`, `EnergyService` + `EnergyTracker`, `LightshowService` + `LightshowDirector` + `HitDetector`, `BeatmapService` |
| `BeatLED_Remastered/Connectivity/` | Devices (`WLED/` sends UDP), `Segment`, `FixtureMappings/` |
| `BeatLED_Remastered/Lighting/` | `RGB`, `ColorSpectrum`, Beat Saber fixtures and lamps |
| `BeatLED_Remastered/Components/` | Pages and controls; `Elements/ConfigComponents/` holds the settings controls |
| `BeatLED_Remastered/Data/` | DbContext and migrations |
| `BeatmapPlayer/` | Beat Saber map parsing (V2, V3, V4) and playback |
| `BeatmapTinder/` | Second app: swipe through maps to choose training data for the lightshow models |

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
- Override `UsesFFT` / `UsesBeatDetection` / `UsesEnergy` (default false) if the effect uses them: they show the wave, heart and flame icons in the effect list. `AudioEffect`, `BeatEffect` and `SpectrumEffect` set theirs.
- The built-in "Default" preset takes its values from a new instance (`EffectPresets.GetPresets`), so it only covers `[EffectParameter]` properties and needs nothing per effect.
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

- Look-ahead (`AudioConfig.LookAhead`, optional): the captured device is a virtual cable, and `DelayedPlayback` plays its sound on the speakers `LookAheadSeconds` later. `AudioDataAvailable` is then raised when a block leaves the speakers, so everything that reacts to sound needs no change. Anything that wants to know the music early uses `AudioAhead` and `SecondsUntilHeard(position)`; both also work live, with 0 seconds.
- `AudioAhead` runs on the capture thread, which holds only 100 ms: a slower handler loses sound, and with look-ahead the user hears the gaps. Calculate on an own thread (`LightshowService` queues the blocks). Measure in a debug build too, as the user starts the app from Visual Studio: own loops over arrays are more than ten times slower there. Use `TensorPrimitives` for them.
- The sound is only delayed while it is needed: an effect with `UsesLookAhead` runs and no beatmap plays (`LookAheadControl`). Otherwise it goes straight through. Switching the delay on inserts silence as long as the delay, switching it off skips sound; `AudioDataAvailable` still delivers the skipped blocks, all at once, so the trackers keep counting right.
- `DelayLine` is the pure part: pauses become silence, the drift between the clocks of the two devices is corrected by up to 0.2 % speed. It is tested offline with simulated clocks, much faster than real time.
- Play sound of BeatLED itself on `GetDirectOutputDevice()` (see `BeatmapPlayer.SelectOutputDevice`), or it goes through the cable and comes late if the cable is the default device.
- `AudioCaptureService` is started with the app if look-ahead is on, otherwise when it is first needed. Never play on a device of the cable (`IsFedBack`).
- For tests of real devices use virtual ones, which nobody hears, and loopback on both ends.
- Loopback delivers **no callbacks at all** while nothing plays. Code that listens to `FFT` directly freezes on its last data; `AudioAnalyzer` treats 0.15 s without data as silence.
- Only the first half of the FFT bins is usable; the second half mirrors it.
- `FFT` divides by its running peak by default. `AudioAnalyzer` turns that off and uses its own automatic gain.
- `FFTEffect` uses `FFT` directly and is the example for raw spectrum access.

## Tempo and beats

`BpmService` (singleton) has `float Bpm` (0 until a steady rhythm is found and after the music stopped), `Confidence` and the event `Beat`. `Effects/BeatBlink/` is the example. Use it for anything that should follow the musical beat; `AudioAnalyzer.IsBeat` only means "the bass just jumped".

For an effect, derive from `BeatEffect` / `BeatEffectInstance<T>` (`Effects/Beat/`) and wrap the panel in `<BeatEffectSettings Effect="effect">` (shows the live BPM). `Clock` offers `Position` (beats so far with fraction, never runs backwards), `Beat`, `Phase`, `Pulse()`, `IsBeat` and `Presence` (fades to 0 in a short break; multiply every brightness with it).

- Compute the picture from `Clock.Position` and `Hash(beat, x)` instead of timers and random numbers where possible: then all segments and devices show the same, and movements can arrive exactly on a beat. `Juggler` is the example.
- To combine beat and sound, add an own `AudioAnalyzer` and override `UsesFFT`; see `Warp` and `Fireworks`.
- When the rhythm disappears while music goes on, `IsLost` is set and tempo and beats continue from when the rhythm was last clear (`ClearConfidence`). Another tempo then needs strong proof to take over; only silence clears it.
- `Beat` is raised on its own thread. Set a flag in the handler, consume it in `BeginFrame`, unsubscribe in `Dispose`.
- Capture arrives in bursts about every 60 ms. `BeatTracker` predicts the next beat and `BpmService` raises it on time; never raise beats directly from the capture callback.
- `BeatTracker` is pure and counts time in samples, so it can be tested on audio files much faster than real time.
- Test the tracker offline, never in real time: it counts samples, so feed `BeatTracker.Process` from a file as fast as it goes. Do not freeze the tempo while confidence is low: that made songs with a weak rhythm clearly worse.
- `RepeatWeights` were fitted to real songs with known tempo. Do not tune them by ear on one song: use local Beat Saber maps (BPM in `Info.dat`, beat n at n * 60 / BPM), fit on one half, check on the other. Reference: 88 % exact tempo on unseen songs. Decode at the original sample rate, VLC's resampler shifts the timing.
- The clock gains trust: the longer a tempo has held, the more evidence is needed to switch tempo, move the beats or give up. When changing this, count stutters (beat intervals more than 12 % off) as well as accuracy; reference: 69 in 23,700 beats of 140 songs.
- Tempos above 200 BPM are only found as the double of a slower one, by `DoubleWeights`. `DoubleBias` sets how readily: closer to 0 finds more fast songs but doubles slow ones around 90 to 110 BPM. -2.0 was the loosest value that kept the total of slow songs. Drum patterns (kick, snare and hi-hat bands) were tried as extra evidence and did not help.
- Reference for that, on songs not used for tuning (60 s each, 2 % tolerance): above 180 BPM 26 of 44 right (19 before), up to 180 BPM 125 of 132 (as before). Compare with the map's BPM as it is; folding it into 70 to 200 hides the errors.
- `BpmService.Part` (`SongPart`: Normal, HalfTime, DoubleTime) tells whether the current part feels half or twice as fast as the rest of the song; `Bpm` does not change with it. `PartTracker` compares the last 12 seconds with the median of the song so far, so it needs about 30 seconds of a song and notices a part some 13 to 15 seconds late. It is only shown next to the BPM (`BpmDisplay`). Effects do not follow it: `BeatClock.FollowParts` is off until the detection is better. Switched on, the clock runs at half or double speed in such parts, never doubled above 205 BPM; that was checked in a simulation, not on lights.
- That detection is weak: on songs not used for tuning, joined from two real songs an octave apart, it found 7 of 36 parts and reported a wrong one in 5. Half-time parts in which the hi-hats keep running are not found. Kick and snare trading places at half or double rate works on drum machine patterns, but not on real songs. When changing it, choose thresholds by cross-checking between songs: values fitted and judged on the same 38 songs looked twice as good as they were.
- Known limits: many songs above 200 BPM are still reported at half tempo, a plain 100 BPM house beat may be reported as 200, and in some songs the beats lie between the real ones.

## Energy of the song

`EnergyService` (singleton) has `float Energy` (0 calm to 1 intense; usual parts of real songs are around 0.6 to 0.7, a perfectly even one gives 0.5), `DropCount` and the event `Drop` (on the capture thread). It compares loudness, bass, treble and onsets with the last 75 seconds. During the first 45 seconds of a song a first guess, fitted to real songs, is blended in. It follows a clear change within about half a second.

- All effects based on `SpectrumEffect` follow it by `EnergyAmount`. `GetSpectrumColor` changes the brightness with the energy and flashes on a drop by itself. Use `Drive` (1 usual, 0 to 2) for size, number of things and free animation speed, and `IsDrop` for one frame of something special.
- If the effect does something from a certain energy on, list the values of `Drive` in `DriveMarks`: `EnergyMeter` draws a line at each, moved to match `EnergyAmount`, and colors the segments between them by itself. Use the same constants in the instance (see `Helix`, `Stacker`). Effects that only get gradually stronger have none.
- Never let the energy change the rhythm (half time, double time, more or fewer hits per beat): the user removed that, as energy is not a reliable sign of it. Movement in time with the music comes from `BeatClock` alone, which counts one step per beat. Energy is for brightness, size, number of things and the speed of free animation that is not tied to the beat. Do not multiply `Position` with `Drive`, it would jump. A `Drive` that switches things on or off in a beat effect is read once per beat (see `Dancefloor`).
- Test it with `dotnet run -c Release --project EnergyTest -- <song or folder>`: shows the energy of a song in a few seconds, without playing it, next to the energy in hindsight (whole song known, no delay), plus the reaction times. When changing `EnergyTracker`, compare both numbers before and after on several songs, and the drops too: reacting faster makes more of them wrong.
- Tune limits on real songs (`SpectrumEffect.GetDrive`), synthetic ones hide what becomes the norm.
- Intense must not mean less light: faster things leave the strip sooner, so make them larger or more numerous as well.
- Checked against the note density of 80 local Beat Saber maps (a rough stand-in for intensity): clear agreement in about half of the songs. Treating missing bass as a build-up found more drops, but mostly wrong ones.

## Lightshow: beatmap events for any music

The `Lightshow` effect writes a beatmap-like lightshow live and shows it with the same fixture mappings as the beatmap effect. It works without look-ahead; with it, triplets are lit from the first note and drops are dimmed beforehand.

- `HitDetector` (kick, snare, melody) + `BeatTracker` + `EnergyTracker` → `LightshowDirector` (the rules, raises `LightCue`s) → `LightshowService` (singleton, holds each cue until it is heard) → `LightshowInstance` (cues to `BeatmapLightEvent`s) → `FixtureMappingRenderer`.
- The first three and the director are pure and count samples: test them offline on audio files, much faster than real time.
- `IRingRotation` is what fixture mappings need of a player, so `BeatmapService` and `LightshowService` can both feed them.
- The rules come from what mappers light: snares nearly always, kicks mostly, melody mainly while the drums pause, hi-hats never. The beat only decides close calls. Change a rule only after measuring it on many real maps, not by ear on one song.
- Compare lit moments with the light events of the maps per quarter of a beat. Finding more triplets quickly costs precision in all other songs, so always measure both.
- Equal hits must look equal, or the show seems random. In hard techno every distorted kick also scores as a snare, so while the drums are steady (`isSteady`) the kind of a beat comes from the last bars, not from the single hit. Loudness only changes the look per bar and with a margin, colors swap at a fixed interval.
- `Hold` on a group that is already on in that color cannot be seen: use `Flash`.
- Test steady music too, not only songs with maps: artificial kicks at 145 to 160 BPM with distortion, rumble and hats show flicker at once. Measure how many beats light up, how often the same bar looks the same, and lights between the beats.
- The repository is public: no songs, maps or data taken from them in it.

### Showing what is detected

`DetectionDisplay` in the settings panel of the effect has a blinking dot for each `MusicSignalKind`, like `BpmDisplay` has for the beat (the user asked for this on 2026-12-28).

- `LightshowDirector.Signal` tells what it heard, whether it lights something or not. `LiveShow` holds the signals until they are heard, like the cues, and `ReadSignals` hands them out. So the display fits the sound at any look-ahead. Checked in a browser with real music: on the hit with look-ahead, about 80 ms after it live.
- `LightshowService.GetListener` picks the show whose detections drive the lights. Only the painter hears build-ups, and only while a segment uses it. Without one it is the show of the rules.
- Signals must never change the cues: check with a fixed `Random` that all modes give the same cues before and after.
- `Hit.HiHat` is only for the display, no light follows it. It is a rough guess: measured on 120 songs whose drums had been separated, 50 % are found and 37 % of the reported ones are right. A peak in 1.5 to 6 kHz alone was clearly worse (20 % right). Many kicks have a click that counts as one.

### The trained model

With `LightshowEffect.UseModel`, a `LightshowModel` decides instead of the rules when which group changes. `LightshowService` runs both shows (`Rules`, `Learned`), so switching takes effect at once.

- `LightshowFeatures` (50 frames per second: 2 x 40 bands, beat, energy) → `LightshowModelRunner` (small network in plain C#, about 1 % of a core) → `LightshowDirector.Model.cs` (cues). Colors, song parts and drops still come from the rules.
- The file `Models/lightshow.model` (3 MB) is in the repository with the user's permission (2026-12-28), which covers the weights only, not the maps, songs or training data. Without the file everything must work, and the switch is disabled.
- The model was trained with the output of `LightshowFeatures`, `BeatTracker` and `EnergyTracker`. After changing the numbers any of them gives, compute the features again and train again.
- It holds three networks: one for live, one that hears 1.24 s of what comes (from 1.5 s look-ahead on) and one that hears 9.2 s (from 9.5 s on, by the user's wish). All know the same 8 styles, each learned from one map; every song gets one.
- Hearing 9.2 s ahead does not make it better: two trainings each gave the same match with unseen songs as 1.24 s, and even the live network is as good. Letting the next four bars vote on the current one did not help either. More look-ahead needs another idea than imitating the maps, for example long build-ups before a known drop.
- With long look-ahead, moments are decided many seconds after they arrived. Anything the director uses for them must be the value at their position (`GetEnergy(position)`, `sections`), not the current one. The rules decide within a second and must give the same cues at any look-ahead.
- Nothing is captured in a pause, but the seconds before it are still to be heard. `LiveShow` therefore feeds silence to the director meanwhile. Do the same at the end of a file in offline tests, or the last 9 s stay dark.
- The network judges each moment anew. What makes the show regular is around it: groups and colors stick to what the same place of the last bars had. Do not remove that for a better match with the maps.
- Reference on 44 unseen songs (match with the lights of the map per quarter of a beat, F1): model .66, rules .57, lighting every half beat .60. Lit moments repeated in the next bar: model .78, rules .50, mappers .56. More training steps or a larger network did not help: the maps themselves differ too much.
- There is no limit on how many groups light at once: the user saw lights disappear when others came, and wants everything to go crazy in a drop. In calm parts only groups about as likely as the best one join; in loud parts and for 12 s after a drop, all that the model wants. Groups per lit moment: about 3 (before with a limit 1.8, maps 1.7), so do not tune this back to the maps.
- A style is only used if it also behaves on artificial techno: beats lit, few lights on the sixteenths between.

### The composer: single lights and colors

`FullControl` uses a second, bigger network (`Models/composer.model`, `ComposerModel`). It writes the show like a language model writes text: every 40 ms and per group, whether something happens, on which eighths of the group, how, and in which colors. It reads its own last events, above all those 1, 2 and 4 bars before, and draws from the likely ones.

- `LightshowComposer` (the network) → `LightshowDirector.Composer.cs` (styles, drops) → `LightCue.Composed` → `LightshowInstance.ApplyComposed`. It has a `LiveShow` of its own, which only calculates while a segment asks for it (about a tenth of a CPU core).
- It hears 9 s ahead and there is only this one network: the user does not want a live one before this one is good. With less look-ahead the director falls back to `LightshowModel`, in the same `LiveShow`.
- Left alone it gets stuck, as it copies itself: one color for the whole song, or lights that never go out. Several things are against that: `Balancing` (colors, staying on and whole groups above their share become less likely), `Pace` (a rate to be pushed towards), and at each new part or drop `StartPart`, which gives it another `ComposerStyle` and lets it forget what it wrote. Check all of them on whole songs, a better loss in training does not show it.
- Judge it by pictures of the show next to the real map, not by how well the moments match: a map is only one of many good shows.
- Trained on Chroma maps with at least 500 light events per minute. Colors were turned at random, groups mirrored and the lasers swapped, or it prefers the colors of a few mappers.
- Without the file the switch is disabled. It is in the repository with the user's permission (2026-12-28), again for the weights only.

### The painter: spectrum straight to colors

`DirectColors` uses `Models/painter.model` (`LightshowPainter`): the same kind of network and file as `LightshowModel`, but its outputs are RGB values of 40 lights, eight per group, 50 times per second. There are no events: `LightshowDirector.Painter.cs` raises a `CueKind.Paint` per picture, and `LightshowInstance.Paint` spreads it over the lamps. The rules only find drops (a white flash) and new parts (another style).

- The training target is how 620 maps look when played. With the plain difference as loss the result is dark and blurred, as it is the average of all mappers. What helped: a style per map, a second network that judges whether half a second of lights looks like a map (that alone gives clear colors, but too little movement), and a loss for having as many changes as the map.
- Of the 620 styles only 24 are in the file, chosen for movement, color, no flicker and being in time with the music. Many others are nearly dark or never change.
- It hears 1.24 s ahead and takes about 3 % of a CPU core. The models that replace the normal one are `ExtraModel`s and are loaded when first used.
- The user found the composer worse than the normal model (2026-12-28) and had the idea for this one.
- The file is in the repository with the user's permission (2026-12-28), again for the weights only.

`PaintedShow` finishes the pictures where the painter is weak, with rules: a soft glow that follows the pitch instead of seconds of darkness, dips between the drums where groups only stay on in loud parts, build-ups, darkness in a pause, and the laser speed. The user asked for this on 2026-12-28 and liked that the painter does not flicker, so measure flicker, dark time and steady light on many songs before and after a change.

- Build-ups come from a second small network (`Models/buildup.model`, `LightshowBuildUps`). Its training target are the notes of the maps, an idea of the user: mappers place notes faster and faster until the drop. A build-up is a stretch of 3 to 14 s in which the rate of the notes at least doubles, ending in even, fast notes and a change of the sound. The app needs only the sound.
- With 9.5 s of look-ahead it hears 9.2 s ahead, and the painter is held back so that both speak of the same moment. With less, the version for 1.24 s is used, which is wrong more often.
- On 62 maps not used for training it finds 30 of 59 clear build-ups, and per three minutes of music about one more that is not in the notes, often one that the mapper ignored. It overfits quickly: small network, much dropout, shifted frequencies, and the best state on held-out maps is kept, so these numbers are slightly too good.
- The end of a build-up counts as a drop if a drum hit there is at least 2 dB louder. The energy alone misses drops after loud build-ups.
- In a build-up the lights jump on each beat, then on halves and quarters. This is the only place where the rhythm may double.

`DetectionColors` (`ExtraModel.FullPainter`) uses `Models/painter-full.model`: the painter with 27 more inputs, everything else that BeatLED detects (`LightshowDirector.Extras.cs`). They are known seconds late, so it needs 9.5 s of look-ahead, with less it is the other painter.

- An experiment the user wanted to see: on 26 maps not used for training it is not measurably better, as the inputs come from the same sound. It moves a little more.
- Its inputs depend on `HitDetector`, `BeatTracker`, `EnergyTracker`, `LightshowBuildUps` and the rules for triplets, fills and drops. Changing what those find changes this show, and it may have to be trained again.

## Default state without music

Effects must not go dark when nothing plays. `MusicDetector.HasMusic` (singleton) is false after about 2 s without sound, or with almost no energy and no rhythm. `SpectrumEffectInstance` turns that into `Idle` (0..1, faded), and most effects need nothing of their own:

- `Drive` and the brightness blend to fixed calm values, whatever `EnergyAmount` is.
- `BpmService.Position` counts slow beats (`IsIdle`) in the same count as the real ones, without raising `Beat`. `BeatClock` follows them, `Presence` stays 1 and `Pulse()` becomes a soft swell. Beat effects show this until a tempo is found, too.
- `AudioAnalyzer.Idle` mixes in slow made-up levels, but never `IsBeat`. An effect with its own analyzer sets `audio.Idle = Idle` before `Update` (see `Warp`); one that draws only on beats needs its own slow trigger (see `Shockwave`).
- `BeatBlink` and `FFT` are debug effects and may go dark (user's decision).
- `EnergyService.Energy` keeps its last value while loopback delivers nothing, so energy alone does not reveal silence. Very quiet noise can keep a tempo alive, so the tempo alone does not either.
- A break under 2 s or a quiet part with a known rhythm does not count as no music. Checked offline on 32 songs: only 4 showed the default state within the song, in very quiet parts without a known tempo.

## Downloads

Every map download goes through `BeatmapDownloadQueue` (singleton, three at once, retries, progress, `Changed` event). Never call `BeatSaverService.DownloadBeatmapAsync` directly, or it is missing in the queue in the header (`Components/Layout/DownloadQueue.razor`).

- Playlists name a version by hash. The queue loads exactly that one and falls back to the latest; the library matches by hash, then by BeatSaver id.
- The Playlists tab (`LocalPlaylists.razor`) lists the playlists of all folders and opens one in the Beatmaps tab through `BeatmapService.OpenPlaylist`. The download button for all playlists is there.
- Write map files only inside `BeatmapService.LoadMap(directory, writeFiles)`: it keeps a library refresh from reading half a map.
- Lists in `BeatmapList.Items` are replaced, not changed, once the UI can see them.
- For tests pass an `HttpMessageHandler` to `BeatSaverService` instead of loading real maps.

## Loading the library

The user's library (5,200 maps) is on a network drive over Wi-Fi: every question to it takes 10 to 100 ms, so the number of file accesses decides, not their size. Never touch files per map on the page's thread or one after the other: no `File.Exists`, no `BeatmapInfo.Hash` (use `KnownHash`), no `FileInfo` where `BeatmapInfo.Files` has the answer.

- `BeatmapList.Populate` lists the folder once (with a 64 KB buffer: 1 s instead of 20 s for 5,190 folders), takes maps whose folder date is unchanged from `BeatmapCache` (table `Beatmaps`, the raw Info.dat, so parser changes need no new cache) and reads only the others, 16 at once on own threads.
- The folder date does not change when a file is edited. So `CheckLibraryAsync` lists all map folders in the background (`FindChangedMaps`) and replaces edited maps in the lists. An edited map shows its old title until then.
- Covers are not cached. `BeatmapCover` lets the browser load them from an endpoint in `Program.cs`, which only serves covers of known maps.
- Network drives have no recycle bin: `BeatmapService.DeletesPermanently`, the dialogs have to say so.

## Metadata of the maps

`BeatmapMetadataCache` stores what is only known after parsing every difficulty of a map (table `BeatmapMetadata`): Chroma or Noodle, light events, light events of the newer group system, all events, song length. The key is a fingerprint of file names, sizes and dates; do not use `BeatmapInfo.Hash` for such lookups, it reads all files. If the detection changes or a value is added, empty the table in a migration. Reading 630 maps takes about a minute, loading them from the table 0.1 s.

- `BeatmapInfo.Metadata` is null until `LoadAsync` has run for the map, and stays null for missing playlist songs and unreadable maps. Filters hide those, and the cleanup never offers them.
- `LightEvents` counts only events that switch on a light BeatLED can show (`BeatmapLightEvent.SwitchesLightOn`), in the difficulty with the most.
- Boring means fewer than `GeneralConfig.MinLightsPerMinute` light events per minute. In the user's library most maps have more than 200 and 92 of 630 fewer than 20. 73 of these 92 have a lightshow in event box groups (`GroupLightEvents`), which the parsers count but do not play.
- `BeatmapService.DeleteMapsAsync` is the way to delete maps: it moves them to the recycle bin and updates the lists, the queue and the missing playlist songs.

If the app is running, its debug files are locked: create migrations with `dotnet ef migrations add <Name> -o Data/Migrations --configuration Release`.

## Hashes of the maps

Playlists name maps by hash, and hashing reads all files of a map (35 s for 600 maps). `BeatmapHashCache` stores the hashes (table `BeatmapHashes`) under the same kind of fingerprint as the metadata. After each refresh `BeatmapService` loads them in the background, which takes very long on a network drive with many new maps. So `MissingPlaylistSongs` (null at first) is set early from the BeatSaver ids in the folder names, after hashing only the maps in other folders, and again once all hashes are known. Nothing the user waits for may depend on all hashes. Do not call `FindMissingPlaylistSongs` from the UI. If the calculation of the hash changes, empty the table in a migration.

The same map can be in the library in two folders, or twice in a playlist, so a hash or BeatSaver id does not identify a list entry. Never use one as `@key` (duplicate keys end the circuit and the page freezes), and address the rotation (`CurrentPlaylist`) by position.

The same background check (`BeatmapService.CheckLibraryAsync`) looks for duplicates (`DuplicateBeatmaps`: same hash, not only same id) and the Beatmaps page shows `DuplicateMapsDialog` once per refresh, unless `GeneralConfig.WarnAboutDuplicates` is off. Maps behind linked folders (BSManager makes them) are never duplicates: deleting one would delete the only copy.

Lists of maps must use `Virtualize`: a library can have 5,000 maps with 2 GB of covers, and covers go to the browser as text.

## Beatmap Tinder

Own web app (http://localhost:5188) that uses BeatLED's services and database. Swipe right: training, left: leave out. The map plays on all LEDs meanwhile, build-ups and drops can be marked. The user asked for it on 2026-12-29.

- `BeatLedHost` holds what both apps need: `AddBeatLed` (services), `InitializeBeatLed` (database), `MapBeatmapCovers`. What only BeatLED does (one-click links, look-ahead, automatic effect) stays in its `Program.cs`.
- Decisions are in the tables `TrainingMaps` (key: folder name without path; `Choice` Include, Exclude or null) and `TrainingMarkers` (`BuildUp` or `Drop`, `StartMs`, `EndMs` or null, in ms from the start of the song file, without the map's song offset). Nothing trains with them yet.
- `MarkersFrom` tells what the markers are worth: `User` (set or corrected, also if none are left), `Detection` (found by the app, and the user took the map with them unchanged) or null (nobody looked, so no markers means nothing). Detected markers are only stored once the user takes the map or changes one.
- `PartDetection` marks build-ups and drops with `SongPartDetector`, which runs the network and trackers of the live show over the whole song (the user's wish on 2026-12-30: only fix what is found). About 10 ms per second of music in a release build, 50 in a debug build. The end of a build-up is where the network's `End` is highest, and it always gets a drop: this put 24 drops at the end of 59 clear build-ups, the rule of the live show 5. The starts are 3 s off on average, nothing tried was better.
- Arrow keys left and right skip 5 s, J leaves out, L takes for training (the user's wish on 2026-12-30).
- The next maps are read with their songs (`LoadedSong`), one at a time. Opening a song from the network drive only when it plays took 0.1 to 0.6 s on the tower and longer on the laptop, from memory it is 0.05 s. If a map is not ready, the last song stops at once.
- `SwipeFeed` is the feed, `LedPlayback` the lights. Effects chosen in BeatLED are ignored and nothing is saved to the devices.
- The filters are `BeatmapFilters.razor`, shared with the Beatmaps page. They work the same in both apps through `BeatmapService.Fits` and `Sort`.
- Nothing may read the whole library: with a new database that took many minutes, and the user wants only the next few maps read. `BeatmapFinder.FindAsync` is a lazy stream that reads only while `SwipeFeed` asks for more (4 maps ahead), and it never touches `BeatmapService.MainDirectory`. With "Only Chroma / Noodle", maps whose Info.dat names neither come last (`MentionsFancyLighting`), as they hardly ever fit. The orders by name, artist and mapper need every Info.dat once, the one by lights every map.
- So the number of maps that fit is only known at the end of the feed (`IsComplete`).
- BeatLED is an app and not a library, so its web assets are left out in the csproj (`LeaveOutBeatLedWebAssets`), or the build fails on duplicate files. Styles of its components must be repeated here.
- The output folder also contains a `BeatLED_Remastered.exe`: a real BeatLED, do not start it for tests.

VLC, for both apps:

- It jumps to time * nominal bitrate, up to 20 s off, but the time it reports afterwards is right. `OggSeekIndex` corrects the jump (checked against the decoded audio of 22 songs: mostly within 0.3 s, 3 s at worst).
- Never take the lock of `BeatmapPlayer` in an event of VLC: `Play` and `Stop` hold it while they wait for VLC's threads to end.
- `LoadedSong.Decode` gives the samples of a whole song without playing it.
- `SetOutputDevice` with a module only counts for outputs opened later, without one only for the open one. Without both, the first song after the start plays on the default device.

## Running in the background

BeatLED is a `WinExe` without a console or window (the user asked for this on 2026-12-31). `TrayIcon` is the icon next to the clock: a click opens the web portal, the menu has Quit. It needs `net11.0-windows` and Windows Forms, so every project that references BeatLED needs that target too. The implicit usings of Windows Forms are removed, as `Color` and others clash with MudBlazor.

- `Console.WriteLine` and the log are only visible in Visual Studio or with redirected output. Errors that end the app show a message box (`Program.Main`).
- `SingleInstance`: a second start with the same data folder opens the portal of the first and ends.
- Open pages hold up the shutdown of the server for 5 to 30 s. `Program` gives it 2 s after Quit, then closes the services that matter (downloads, player, LEDs, sound) and exits. A new service that must be closed properly belongs in that list.
- Loops of a page must end in its `Dispose`: the app runs for days, and pages still ask for things while it quits.

## Working in the repo

- Build: `dotnet build BeatLED_Remastered.sln`. Existing code produces a few hundred warnings; look for errors and for warnings in files you touched.
- `EnergyTest` is the only test project, see the energy section. For effects, use a throwaway console project outside the repo that references the web project, puts a fake `AudioCaptureService` into `AudioCaptureService.Instance`, raises `AudioDataAvailable` with synthetic audio in real time, and writes the frames as rows of an image (x = position, y = time). Problems are obvious in that picture.
- Set the environment variable `BEATLED_DATA` to a folder with a copy of `beatled.db` to test without the real database. Change the devices in the copy to 127.0.0.1, or the real LEDs light up, and check with the audio sessions of the process where the sound goes.
- Running the real app uses the user's database (`%APPDATA%/BeatLED/beatled.db`), may register URL protocols for one-click downloads, and sends to real LED devices once effects are started. Do not start it just to test without asking.
- Schema changes need a migration: `dotnet tool restore`, then `dotnet ef migrations add <Name> --project BeatLED_Remastered --output-dir Data/Migrations`. New effect parameters do not, they are stored as JSON.
- Style: never mark an item with a colored border or bar on one side only (the user dislikes it). Use a background, a full border or a badge.
- Many components import both `MudBlazor` and `Lighting`: write `MudBlazor.Color.Primary` in full.
- Source files use CRLF, most with a UTF-8 BOM.
