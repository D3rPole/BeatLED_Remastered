using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects;
using Microsoft.JSInterop;
using Newtonsoft.Json;
using HomePage = BeatLED_Remastered.Components.Pages.Home;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Keeps the selected effects (global, per device, per segment), their parameters and the selected preset
    /// in the browser's localStorage, so a fresh app start can bring them back. Restoring only sets the effects;
    /// nothing is started, the user resumes with Play. Beatmap playback is not part of this.
    /// </summary>
    public class EffectSelectionStorage
    {
        private const string StorageKey = "beatled.effectSelection";

        // Restore at most once per app run: afterwards the server's live effects are the truth, and an old
        // selection stored in another browser must not overwrite them.
        private static int restoredThisRun;

        private static readonly JsonSerializerSettings parameterSettings = new()
        {
            ContractResolver = new PresetResolver(),
            TypeNameHandling = TypeNameHandling.Objects
        };

        private readonly IJSRuntime js;
        private readonly EffectService effectService;
        private readonly EffectPresets effectPresets;
        private readonly BeatmapAutoEffectService autoEffect;
        private readonly ILogger<EffectSelectionStorage> logger;

        public EffectSelectionStorage(IJSRuntime js, EffectService effectService, EffectPresets effectPresets, BeatmapAutoEffectService autoEffect, ILogger<EffectSelectionStorage> logger)
        {
            this.autoEffect = autoEffect;
            this.js = js;
            this.effectService = effectService;
            this.effectPresets = effectPresets;
            this.logger = logger;
        }

        #region Stored format

        private sealed class StoredEffect
        {
            public string Type { get; set; } = "";
            /// <summary>The effect's [EffectParameter] values, same format as presets.</summary>
            public string Parameters { get; set; } = "";
            public Guid? PresetId { get; set; }
        }

        private sealed class StoredDevice
        {
            public StoredEffect? Effect { get; set; }
            public Dictionary<Guid, StoredEffect> Segments { get; set; } = new();
        }

        private sealed class StoredSelection
        {
            public StoredEffect? Global { get; set; }
            /// <summary>By device ID.</summary>
            public Dictionary<string, StoredDevice> Devices { get; set; } = new();
        }

        #endregion

        /// <summary>Stores the current global, device and segment effects.</summary>
        public async Task SaveAsync(IEnumerable<IDevice> devices)
        {
            // During auto beatmap playback these are the effects kept aside, not the beatmap effect.
            var effects = autoEffect.GetUserEffects(devices);
            var selection = new StoredSelection { Global = Capture(effects.Global) };
            foreach (var device in devices)
            {
                var stored = new StoredDevice { Effect = Capture(effects.DeviceEffect(device)) };
                foreach (var segment in device.Segments ?? [])
                {
                    if (Capture(effects.SegmentEffect(segment)) is { } segmentEffect)
                        stored.Segments[segment.Id] = segmentEffect;
                }
                if (stored.Effect is not null || stored.Segments.Count > 0)
                    selection.Devices[device.ID] = stored;
            }

            try
            {
                await js.InvokeVoidAsync("localStorage.setItem", StorageKey, JsonConvert.SerializeObject(selection));
            }
            catch (Exception ex) when (ex is JSDisconnectedException or TaskCanceledException or InvalidOperationException)
            {
                // Page closed or not rendered yet; the next change saves again.
            }
        }

        /// <summary>
        /// On the first page load after the app started (no global effect yet), applies the stored selection
        /// to the devices. Returns true when something was restored.
        /// </summary>
        public async Task<bool> RestoreOnceAsync(IEnumerable<IDevice> devices)
        {
            if (autoEffect.GetUserEffects(devices).Global is not null || Volatile.Read(ref restoredThisRun) != 0)
                return false;

            string? json;
            try
            {
                json = await js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
            }
            catch (Exception ex) when (ex is JSDisconnectedException or TaskCanceledException or InvalidOperationException)
            {
                return false;
            }
            if (string.IsNullOrEmpty(json) || Interlocked.Exchange(ref restoredThisRun, 1) != 0)
                return false;

            try
            {
                var selection = JsonConvert.DeserializeObject<StoredSelection>(json);
                if (selection is null)
                    return false;

                // Start from the current effects: what was not stored (e.g. a device added since) keeps its effect.
                var current = autoEffect.GetUserEffects(devices);
                var effects = new EffectAssignment { Global = Create(selection.Global) };
                foreach (var device in devices)
                {
                    selection.Devices.TryGetValue(device.ID, out var stored);
                    effects.SetDeviceEffect(device, stored is null ? current.DeviceEffect(device) : Create(stored.Effect));
                    foreach (var segment in device.Segments ?? [])
                    {
                        effects.SetSegmentEffect(segment, stored is not null && stored.Segments.TryGetValue(segment.Id, out var segmentEffect)
                            ? Create(segmentEffect)
                            : current.SegmentEffect(segment));
                    }
                }
                // During auto beatmap playback they are kept aside and come back when it ends.
                autoEffect.SetUserEffects(effects, devices);
                // Effect instances are created by the device loops when they render, i.e. after Play.
                return true;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not restore the stored effect selection.");
                return false;
            }
        }

        private static StoredEffect? Capture(IEffectConfig? effect)
        {
            if (effect is null)
                return null;
            return new StoredEffect
            {
                Type = effect.GetType().Name,
                Parameters = JsonConvert.SerializeObject(effect, parameterSettings),
                PresetId = effect.PresetId
            };
        }

        private IEffectConfig? Create(StoredEffect? stored)
        {
            if (stored is null)
                return null;
            var effect = effectService.CreateEffectOfType(stored.Type);
            if (effect is null)
                return null; // effect type no longer exists

            // Keep the preset selection only while that preset still exists.
            var preset = stored.PresetId is { } presetId
                ? effectPresets.GetPresets(effect).FirstOrDefault(p => p.Id == presetId)
                : null;
            effect.PresetId = preset?.Id;

            // With the default preset the new effect is right already, also if its defaults changed since.
            if (preset is not { IsDefault: true } && !string.IsNullOrEmpty(stored.Parameters))
                JsonConvert.PopulateObject(stored.Parameters, effect, parameterSettings);
            return effect;
        }
    }
}
