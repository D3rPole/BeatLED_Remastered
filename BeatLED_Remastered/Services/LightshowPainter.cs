namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// The network that turns the spectrum straight into colors: 50 times per second an RGB value for each of 40 lights,
    /// eight per group, without any light events in between. It learned from how beatmaps look when they are played.
    /// It is a <see cref="LightshowModel"/> with other outputs, and its styles are the looks of single maps.
    /// </summary>
    public static class LightshowPainter
    {
        public const string FileName = "painter.model";
        /// <summary>Lights per group.</summary>
        public const int Slots = 8;
        public const int LightCount = LightshowDirector.GroupCount * Slots;
        /// <summary>Look-ahead in seconds from which on it can be used, a little more than it needs.</summary>
        public const double MinLookAheadSeconds = 1.5;

        private static readonly string InstalledPath = Path.Combine(AppContext.BaseDirectory, "Models", FileName);
        private static readonly Lazy<LightshowModel?> installed = new(() => Load(InstalledPath));
        /// <summary>Whether the file is there. Loading it takes a moment.</summary>
        public static bool IsInstalled { get; } = File.Exists(InstalledPath);
        /// <summary>The model that came with the app, null if there is none.</summary>
        public static LightshowModel? Installed => installed.Value;

        public static LightshowModel? Load(string path) => LightshowModel.Load(path, LightCount * 3);

        /// <summary>The network gives log odds of the root of each value, as dark colors matter to the eye.</summary>
        internal static float[] ToColors(float[] outputs) => Array.ConvertAll(outputs, value =>
        {
            float root = 1 / (1 + MathF.Exp(-value));
            return root * root;
        });
    }
}
