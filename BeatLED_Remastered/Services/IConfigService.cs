using BeatLED_Remastered.Configuration;

namespace BeatLED_Remastered.Services
{
    public interface IConfigService
    {
        public Config Load();
        public void Save(Config config);
    }
}
