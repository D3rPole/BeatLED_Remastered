using NAudio.CoreAudioApi;

namespace BeatLED_Remastered.Services
{
    /// <summary>Recognizes virtual audio cables. Windows does not mark them, so only the names tell.</summary>
    public static class VirtualCable
    {
        private static readonly string[] CableNames = ["cable", "voicemeeter", "vb-audio"];

        public static bool IsCable(MMDevice device) => HasName(device, CableNames);

        /// <summary>Cables and other devices without a loudspeaker, like those of streaming and VR software.</summary>
        public static bool IsVirtual(MMDevice device) => IsCable(device) || HasName(device, ["virtual", "steam streaming"]);

        /// <summary>The usual input of an installed cable, not the variant with 16 channels.</summary>
        public static MMDevice? Find(IEnumerable<MMDevice> devices) =>
            devices.Where(IsCable).OrderBy(d => HasName(d, ["16ch", "aux"])).FirstOrDefault();

        /// <summary>Two outputs of the same driver may be mixed together, like the two of VB-CABLE.</summary>
        public static bool IsSameDevice(MMDevice a, MMDevice b) => a.ID == b.ID || a.DeviceFriendlyName == b.DeviceFriendlyName;

        private static bool HasName(MMDevice device, string[] names) =>
            names.Any(name => device.FriendlyName.Contains(name, StringComparison.OrdinalIgnoreCase));
    }
}
