namespace BeatLED_Remastered.Configuration
{
    /// <summary>The app settings (Settings page). Stored as the single row of the Settings table.</summary>
    public class AppSettings
    {
        public const int SingletonId = 1;

        public int Id { get; set; } = SingletonId;
        public GeneralConfig General { get; set; } = new();
        public AudioConfig Audio { get; set; } = new();
    }
}
