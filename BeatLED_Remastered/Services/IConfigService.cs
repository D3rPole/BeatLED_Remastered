using BeatLED_Remastered.Configuration;
using NAudio.CoreAudioApi;

namespace BeatLED_Remastered.Services
{
    public interface IConfigService
    {
        public Config Load();
        public void Save(Config config);
        public MMDevice GetMMDevice();
    }
}
