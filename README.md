# BeatLED Remastered

BeatLED is a Windows app that drives [WLED](https://kno.wled.ge/) LED strips over your local network. It can show:

- **Plain effects** such as Rainbow, Static and Strobe.
- **Music effects** that react to whatever your PC is playing: its sound, its beat and how intense the song is.
- **Beat Saber maps.** BeatLED plays the song of a map and shows its light show on your strips. You don't need the game for this.

You use it in the browser, while the app itself runs on your PC.

**Contents:** [Requirements](#requirements) · [Install and start](#install-and-start) · [Quick start](#quick-start) · [Devices](#devices) · [Effects](#effects) · [Beat Saber maps](#beat-saber-maps) · [Settings](#settings) · [Troubleshooting](#troubleshooting) · [Beatmap Tinder](#beatmap-tinder) · [Your data](#your-data)

## Requirements

- Windows 10 or 11
- The [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- At least one WLED device in the same network as the PC, already set up and working in WLED

## Install and start

There is no installer yet, so you start BeatLED from its source code. Get it with git, or use **Code > Download ZIP** on GitHub and unpack it.

```powershell
git clone https://github.com/D3rPole/BeatLED_Remastered.git
```

```powershell
cd BeatLED_Remastered
```

```powershell
dotnet run --project BeatLED_Remastered --launch-profile http
```

The first start takes longer, because it downloads packages and builds the app. BeatLED then runs in the background, without a window. Click its icon next to the clock to open it in the browser, or open <http://localhost:5178>.

With Visual Studio, open `BeatLED_Remastered.sln`, make sure `BeatLED_Remastered` is the startup project, and press play. You need a version that supports .NET 11.

Windows first hides new icons behind the small arrow next to the clock. Drag the BeatLED icon onto the taskbar to always see it.

Closing the browser does not stop BeatLED or the lights. To quit, right-click the icon and choose **Quit**. Starting BeatLED while it is already running only opens it in the browser.

> [!NOTE]
> One-click downloads are on by default. BeatLED then registers itself for BeatSaver's `beatsaver://` and `bsplaylist://` links and replaces another app that handled them. You can turn this off in [Settings](#settings).

## Quick start

1. Open **Devices**, click **Discover devices** and add your strip with the plus button.
2. Open **Home** and click an effect.
3. Press the **play button** at the top right, next to the light/dark switch. It starts and stops the LEDs.
4. For a music effect, play some music on the PC.

If a music effect does not react, choose the right audio device in [Settings](#settings).

## Devices

**Discover devices** finds WLED devices in your network and takes over their name, LED count and segments. If yours is not found, use **Add device** and enter its IP address and LED count. The port is normally 21324, the default of WLED.

Click a device to open its settings. Press **Save** after changing its connection data. Changes to segments are saved when you leave the field.

### Segments

A segment is a part of the strip that can show its own effect. **A device needs at least one segment, otherwise it stays dark.** Devices that you add by hand start without one, so click **New segment** and set its range.

- **Start LED** and **End LED**: counting starts at 0, and the end LED itself is not included. `0` to `150` covers the first 150 LEDs, and the next segment starts at `150`.
- **Reversed** turns the direction around.
- **Mirrored** shows the same picture on both halves.

### Status

| Shown | Meaning |
| --- | --- |
| Connected / Offline | Whether the device answers, and how long it takes |
| FPS | How often WLED really refreshes the strip |
| Signal | Wi-Fi quality at the device: green is good, yellow is just enough, red is weak. Not shown for Ethernet. |

## Effects

On **Home**, choose where an effect should appear, then click the effect:

- **All Devices** sets it everywhere and replaces the effects of single devices and segments.
- **A device** sets it for that device and all its segments.
- **A segment** sets it only there.

The icons in the list show what an effect follows: the sound (bars), the beat (heart) or the energy of the song (flame).

While no music plays, most music effects show a calm version of themselves instead of going dark.

| Effect | What it does |
| --- | --- |
| Rainbow | Sliding rainbow |
| Static | One steady light |
| Strobe | Flashes at a fixed speed |
| FFT | Shows the sound spectrum |
| Aurora | Northern lights that breathe with the music |
| Gravity | Level meter with a ball bouncing on top |
| Inferno | Fire fuelled by the bass |
| Shockwave | Bass hits send out rings of light |
| Soundstream | The music flows along the strip as color |
| Stardust | Treble scatters stars over a bass glow |
| BeatBlink | Blinks on every beat |
| Dancefloor | Disco tiles that change on every beat |
| Helix | A twisted strand that floats slowly in calm parts and flicks with the beat in intense ones |
| Juggler | Balls that land exactly on the beat |
| Stacker | Stacks a block per beat until the tower bursts |
| Fireworks | Rockets that burst on the beat |
| Warp | Jumps to light speed on every beat |
| Lightshow | Writes a light show like that of a Beat Saber map for any music, live |
| Beatmap | Shows the lights of the Beat Saber map that is playing |

> [!WARNING]
> Strobe and some other effects flash quickly. This can trigger seizures in people with photosensitive epilepsy.

### Adjusting an effect

Changes apply immediately. Settings that several effects share:

- **Sensitivity**: how strongly the effect reacts to the sound.
- **Follow energy**: how much calm and intense parts of a song differ. The bar below shows the energy right now. Lines in it mark where the effect changes its behavior, for example in Helix and Stacker. BeatLED compares each moment with the rest of the song, so it judges better after about 45 seconds.
- **Color Spectrum**: double-click the bar to add a color, drag a point to move it, or select it to change or remove its color.

Beat effects also show the detected tempo. Give them a few seconds to find a steady rhythm. A **½×** or **2×** next to it means that the current part feels half or twice as fast as the rest of the song. This is only shown, the lights keep the tempo.

### Lightshow

**Lightshow** lights the drums and notes of any music with the same light groups as a Beat Saber map. It uses the [fixture mappings](#beat-saber-maps) of the chosen environment, so you don't have to set up anything new. A device without mappings shows the groups next to each other.

The dots in its settings blink when BeatLED hears a kick, snare, hi-hat, melody note, triplet, new part, drop or build-up. Hi-hats are only a rough guess, and build-ups need one of the **Direct colors** models below.

It works live. With [**Look ahead**](#look-ahead) it knows the music before you hear it: it lights sudden triplets from the first note and dims before a drop. For that, set the delay to at least 2.5 to 3 seconds. Up to 10 seconds are possible.

By default it follows fixed rules. With **Machine learning** switched on, a model that learned from handmade Beat Saber light shows decides what lights up. From a delay of 9.5 seconds on, it uses a version that was trained to hear the next 9 seconds. In tests that was as good as a delay of 3 seconds, not better.

With it, you can also choose one of three experimental models. They pick their own colors, so those of the effect are not used, and with too little delay the normal model decides.

- **Full control** writes the whole show: which single lights of a group, their colors, and how they fade or stay on. It needs a delay of at least 9.5 seconds.
- **Direct colors** turns the frequencies of the music straight into colors, 50 times per second. It needs a delay of at least 1.5 seconds. In a build-up the lights fill up and jump faster and faster until the drop. With at least 9.5 seconds it recognizes build-ups more reliably.
- **Direct colors + detected drums** is the same with another model, which also gets the drums, hi-hats, parts, drops and build-ups that BeatLED detects. It needs a delay of at least 9.5 seconds, with less it is the same as **Direct colors**.

### Presets

To keep your settings, change something, type a name at the top of **Effect settings** and click the save icon. The preset is then in the list for that effect. To update it, select it, change the settings and save again.

**Default** is in the list of every effect and brings back its original settings. It cannot be changed: if you change something after selecting it, you can save that as a new preset.

## Beat Saber maps

### 1. Choose a folder

Open **Settings**, enter the full path of a folder under **Beatmap directory** and save. An empty folder is fine if you want to download maps with BeatLED. You can also use the `Beat Saber_Data\CustomLevels` folder of the game, or a folder on a network drive.

Then open **Beatmaps**. If your maps are not listed, click the refresh button.

### 2. Connect the lights to your LEDs

Maps stay dark until you decide which LEDs show which Beat Saber lights. This is done in **Beatmaps > Configurator**:

1. Select your device. Leave the environment on **DefaultEnvironment**. An environment is a stage in Beat Saber, and this one is used for every stage without its own setup.
2. Click **Add fixture binding** and choose a type and a light:
   - **Static mapping** spreads the light over the LEDs.
   - **Laser mapping** shows dots that swing back and forth. It suits the rotating lasers.
   - **Ring mapping** shows a pattern that travels along the strip. It suits the rings.
3. Link it to a segment, or create it and open its entry to set the LED range yourself. Hold `Shift` while dragging to snap to segment edges.
4. Repeat this for the other lights. They may share LEDs, their light is then added together.
5. Turn on **Live preview** to see the result on the strip. This stops the running effect, so press the play button at the top again afterwards.
6. Click **Save changes**.

You can set up other environments in the same way if you want them to look different.

### 3. Play

In the **Beatmaps** tab, select a map and a difficulty and click **Play beatmap**. BeatLED switches all devices to the Beatmap effect and starts the LEDs. When you pause or stop, your previous effects come back.

The controls at the top pause, skip and seek. The other maps of the open list play next, and the queue button shows them. Drag songs there to change the order.

You can search and sort the list. The filter button can show only maps with Chroma or Noodle or hide them, and hide maps with no or few lights. The first use of these filters, and of sorting by light events, takes a while in a large library, because every map has to be read once.

If the same map is in several folders, a popup tells you and can remove the extra copies.

### Download more maps

**Beatmaps > More songs** searches [BeatSaver](https://beatsaver.com/) for maps and playlists.

- Downloading a **playlist** saves only the list. Open it in the **Beatmaps** tab and click **Download all songs** to get its maps.
- **Beatmaps > Playlists** lists all your playlists, with search and sorting. **Download missing songs of all playlists** there does this for all playlists at once.
- With one-click downloads turned on, the one-click buttons on the BeatSaver website work too while BeatLED is running.

The header shows the progress. Click it to see the list, retry failed downloads or cancel. Maps are saved in `downloads` and playlists in `playlists`, both inside your beatmap directory.

### Known limits

- Light shows in the newer **group lights** format can't be played yet. The song plays, but those lights stay dark.
- Maps that were removed from BeatSaver can't be downloaded.

## Settings

Click **Save settings** after a change.

| Setting | Meaning |
| --- | --- |
| Beatmap directory | The folder with your maps and playlists |
| Enable one-click downloads | Shows the download buttons in the search results and opens BeatSaver links from the browser |
| Use the beatmap effect while a beatmap plays | Switches to the Beatmap effect automatically. If it is off, choose the effect yourself on Home. |
| Tell me about duplicate beatmaps | Shows the popup about maps that are in the library more than once |
| Check for duplicates… | Looks for such maps now |
| Boring below | Maps with fewer light events per minute count as boring, for the filter and the cleanup |
| Delete boring maps… | Lists maps with no or few lights, so you can choose which to delete |
| Look ahead | Lets the Lightshow effect hear the music before you do, see [below](#look-ahead) |
| Audio device | The output that music effects listen to. Choose the one your music plays on. Not shown while look ahead is on. |

> [!CAUTION]
> The cleanup selects all listed maps at first, so uncheck those you want to keep. Deleted maps and duplicates go to the Windows recycle bin, but **on a network drive they are deleted for good**. If BeatLED uses the folder of the game, they are gone from Beat Saber too. Maps marked **Group lights** do have a light show, BeatLED just can't play it yet.

### Look ahead

This is optional and only used by the [Lightshow](#lightshow) effect. Your music player plays into a virtual audio cable, and BeatLED plays the sound on your speakers a moment later, in time with the lights.

1. Install a virtual audio cable, such as [VB-CABLE](https://vb-audio.com/Cable/) or Voicemeeter.
2. In BeatLED's **Settings**, turn on **Look ahead**, check **Virtual cable** and **Speakers**, set the **Delay** and save.
3. In Windows, open **Settings > System > Sound > Volume mixer** and set the output device of your music player to the cable.

The delay is only on while Lightshow runs and no beatmap plays. The music stops for that long when it starts, and you hear pause and skip with the delay. Otherwise the sound goes straight through.

> [!IMPORTANT]
> While BeatLED is closed, you hear nothing from the cable. To hear your music player then, set its output device back to your speakers.

## Troubleshooting

| Problem | What to check |
| --- | --- |
| The strip stays dark | Is an effect selected and the LED play button on? Does the device have a segment with the right range? In WLED's sync settings, is **Receive UDP realtime** on, and is the UDP port the same as in BeatLED? |
| The device is not found | Is it switched on and in the same network? Some guest networks block connections between devices. Otherwise add it by its IP address. |
| Music effects do nothing, or only glow calmly | Is the audio device in Settings the one that plays the music? With look ahead: does the music player play into the virtual cable? |
| The music player is silent | If it plays into the virtual cable, BeatLED has to be running. Is the right device chosen under **Speakers**? |
| A map plays without light | Have you connected lights in the Configurator and saved them? Does the map have lights, and are they not group lights? |
| The lights stutter or lag | Look at Signal and FPS on the Devices page. Weak Wi-Fi is a common cause. A lower **Refresh rate** can help. |
| The tempo is half or double | This can happen, especially with very fast songs. |

## Beatmap Tinder

The repository contains a second, small app for choosing the maps from which the Lightshow models could learn in the future. You don't need it to use BeatLED, and nothing is trained with your choices yet.

```powershell
dotnet run --project BeatmapTinder
```

Then open <http://localhost:5188>. It uses the maps, devices and light mappings you set up in BeatLED and plays each map on all your LEDs. Swipe right to take a map for training, or left to leave it out. Build-ups and drops are marked automatically, and you can correct them. The keys are listed at the bottom of the page.

Stop the effects in BeatLED first, or both apps control the LEDs at once.

## Your data

BeatLED keeps settings, devices, light mappings, presets and your choices in Beatmap Tinder in `%APPDATA%\BeatLED\beatled.db`. To make a backup, quit BeatLED and copy this folder. The effects you selected last are stored in your browser.
