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
        public const string FullFileName = "painter-full.model";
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

        private static readonly string InstalledFullPath = Path.Combine(AppContext.BaseDirectory, "Models", FullFileName);
        /// <summary>
        /// A painter that also gets the hits, parts, drops and build-ups which BeatLED finds itself. It needs the look-ahead
        /// of the better network for build-ups. Null if there is none.
        /// </summary>
        public static LightshowModel? InstalledFull => installedFull.Value;
        private static readonly Lazy<LightshowModel?> installedFull = new(() => LoadFull(InstalledFullPath));
        /// <summary>Whether it can be used. It needs the other painter, for a short look-ahead, and the network for build-ups.</summary>
        public static bool IsFullInstalled { get; } = IsInstalled && LightshowBuildUps.Installed is not null && File.Exists(InstalledFullPath);
        /// <summary>Look-ahead in seconds from which on it is used, before that it is the other painter.</summary>
        public const double FullMinLookAheadSeconds = 9.5;

        internal static LightshowModel? LoadFull(string path) => LightshowModel.Load(path, LightCount * 3, LightshowFeatures.Count + LightshowDirector.ExtraCount);

        /// <summary>The network gives log odds of the root of each value, as dark colors matter to the eye.</summary>
        internal static float[] ToColors(float[] outputs) => Array.ConvertAll(outputs, value =>
        {
            float root = 1 / (1 + MathF.Exp(-value));
            return root * root;
        });
    }
}
