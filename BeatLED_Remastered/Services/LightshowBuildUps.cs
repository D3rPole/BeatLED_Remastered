namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// The network that hears build-ups. It learned from the notes of beatmaps: in a build-up mappers place them faster and
    /// faster until the drop. Notes only served for the training, it needs nothing but the sound. Without the file there
    /// are no build-ups for the <see cref="LightshowPainter"/>.
    /// </summary>
    public static class LightshowBuildUps
    {
        public const string FileName = "buildup.model";
        private const int Outputs = 4;

        private static readonly Lazy<LightshowModel?> installed = new(() => Load(Path.Combine(AppContext.BaseDirectory, "Models", FileName)));
        /// <summary>The model that came with the app, null if there is none.</summary>
        public static LightshowModel? Installed => installed.Value;

        public static LightshowModel? Load(string path) => LightshowModel.Load(path, Outputs);

        /// <param name="Chance">How sure it is that this is a build-up, 0..1.</param>
        /// <param name="Progress">How much of it is over, 0..1.</param>
        /// <param name="End">How sure it is that a build-up ends right now, 0..1.</param>
        /// <param name="Speed">How fast a mapper would place the notes here, compared with the rest of the song, 0..1.</param>
        internal readonly record struct Moment(double Chance, double Progress, double End, double Speed)
        {
            public static Moment None => new(0, 0, 0, 0.5);

            public static Moment From(float[] outputs)
            {
                return new(ToShare(outputs[0]), ToShare(outputs[1]), ToShare(outputs[2]), ToShare(outputs[3]));

                static double ToShare(float value) => 1 / (1 + Math.Exp(-value));
            }
        }
    }
}
