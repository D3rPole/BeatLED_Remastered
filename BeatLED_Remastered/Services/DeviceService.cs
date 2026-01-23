using BeatLED_Remastered.Components.Elements.Devices;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Connectivity.WLED;
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.Net;
using Zeroconf;

namespace BeatLED_Remastered.Services
{
    public class DeviceService : IDeviceService
    {
        private List<IDevice> devices;
        private List<Thread> loops = new();
        private readonly IConfigService config;
        private bool looping;
        public bool IsLooping { get => looping; }

        public DeviceService(IConfigService config)
        {
            this.config = config;
        }

        public async Task<List<IDevice>> GetDevices()
        {
            if (devices == null)
                LoadDevices();
            return devices;
        }

        public async void SaveDevices(List<IDevice> devices)
        {
            var cfg = config.Load();
            cfg.Devices = devices;
            config.Save(cfg);
            StopLoops();
            LoadDevices();
        }

        public async void SaveDevice(IDevice device)
        {
            var list = GetDevices();
            if(list.Result.Any(d => d.ID == device.ID))
            {
                var existingDevice = list.Result.First(d => d.ID == device.ID);
                list.Result.Remove(existingDevice);
            }
            list.Result.Add(device);
            SaveDevices(list.Result);
        }

        public async void AddDevice(IDevice device)
        {
            var devices = await GetDevices();
            devices.Add(device);
            SaveDevices(devices);
        }

        public async Task<List<IDevice>> DiscoverDevices()
        {
            IReadOnlyList<IZeroconfHost> results = await ZeroconfResolver.ResolveAsync("_wled._tcp.local.");
            if (results.Count <= 0)
                return new();

            Console.WriteLine("Discovered devices:");
            List<IDevice> discoveredDevices = new();
            foreach (var host in results)
            {
                string jsonResponse = await FetchJsonAsync($"http://{host.IPAddress}/cfg.json");
                CFG wledConfig = Newtonsoft.Json.JsonConvert.DeserializeObject<CFG>(jsonResponse);
                if(wledConfig == null)
                    continue;
                jsonResponse = await FetchJsonAsync($"http://{host.IPAddress}/presets.json");
                Preset preset = null;
                var obj = Newtonsoft.Json.Linq.JObject.Parse(jsonResponse);
                foreach (KeyValuePair<string, JToken> property in obj)
                {
                    string key = property.Key;
                    preset = property.Value.ToObject<Preset>();
                    if(preset != null && preset.seg != null && preset.seg.Count > 0)
                        break;
                }
                WLED device = new WLED(wledConfig.id.name,host.IPAddress,wledConfig.@if.sync.port0, wledConfig.hw.led.total);
                if (preset == null || preset.seg == null)
                {
                    device.Segments.Add(new WLED.Segment
                    {
                        Start = 0,
                        Stop = (int)device.LEDCount,
                        Reverse = false
                    });
                    discoveredDevices.Add(device);
                    continue;
                }
                foreach (var segment in preset.seg)
                {
                    if(segment.stop == 0)
                        continue;
                    device.Segments.Add(new WLED.Segment
                    {
                        Start = segment.start,
                        Stop = segment.stop,
                        Reverse = segment.rev
                    });
                }

                discoveredDevices.Add(device);
            }

            return discoveredDevices;
        }

        public static async Task<string> FetchJsonAsync(string url)
        {
            using (HttpClient client = new HttpClient())
            {
                try
                {
                    HttpResponseMessage response = await client.GetAsync(url);
                    response.EnsureSuccessStatusCode();

                    string responseBody = await response.Content.ReadAsStringAsync();
                    return responseBody;
                }
                catch (HttpRequestException e)
                {
                    Console.WriteLine($"Request error: {e.Message}");
                    return null;
                }
            }
        }

        public void DeleteDevice(IDevice device)
        {
            var list = GetDevices();
            if (list.Result.Any(d => d.ID == device.ID))
            {
                var existingDevice = list.Result.First(d => d.ID == device.ID);
                list.Result.Remove(existingDevice);
            }
            SaveDevices(list.Result);
        }

        public async void StartLoops()
        {
            foreach(var device in await GetDevices())
            {
                looping = true;
                var loop = new Thread(new ThreadStart(() =>
                {
                    int counter = 0;
                    int lastTime = Environment.TickCount;
                    while (looping)
                    {
                        device.Update();
                        device.SendData();
                        Thread.Sleep(16);
                        counter++;
                        if(Environment.TickCount - lastTime >= 1000)
                        {
                            Console.WriteLine($"Device {device.Name} FPS: {counter}");
                            counter = 0;
                            lastTime = Environment.TickCount;
                        }
                    }
                }));
                
                loops.Add(loop);

            }
            foreach (var loop in loops)
            {
                if (!loop.IsAlive)
                    loop.Start();
            }
        }

        public async void StopLoops()
        {
            looping = false;
            loops.Clear();
        }

        public void LoadDevices()
        {
            devices = config.Load().Devices.OrderBy(t => t.CreationDate).ToList();
        }
    }
}
