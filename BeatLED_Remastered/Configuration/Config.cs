using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Configuration
{
    /// <summary>
    /// Shape of the old config.json. Only used to import it into the database (see LegacyJsonImport);
    /// the configuration itself lives in the database now (ConfigService).
    /// </summary>
    public class Config
    {
        public List<IDevice> Devices { get; set; }
        public GeneralConfig General { get; set; }
        public AudioConfig Audio { get; set; }
    }
}
