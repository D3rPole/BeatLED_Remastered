using BeatLED_Remastered.Components.Elements.Devices;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Connectivity.WLED;
using Newtonsoft.Json.Linq;
using Zeroconf;

namespace BeatLED_Remastered.Services
{
    public record DeviceData(string Name, Type Type, Type CreateDeviceForm, Type DeviceManagerItem)
    {
        public string Name { get; init; } = Name;
        public Type Type { get; init; } = Type;
        public Type CreateDeviceForm { get; init; } = CreateDeviceForm;
        public Type DeviceManagerItem { get; init; } = DeviceManagerItem;
    }
    public class DeviceService : IDisposable
    {
        public EventHandler<bool> OnRunning;
        public EventHandler OnState;

        private List<IDevice> devices;
        private List<Thread> loops = new();
        private readonly ConfigService configService;
        public bool IsRunning
        {
            get => field; private set
            {
                field = value;
                OnRunning?.Invoke(this, field);
                StateChanged();
            }
        }

        private readonly Dictionary<string, Type> _deviceRegistry;

        public DeviceService(ConfigService config)
        {
            // Automatically find all classes that implement IEffect and aren't abstract
            _deviceRegistry = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(p => typeof(IDevice).IsAssignableFrom(p) && !p.IsInterface && !p.IsAbstract && p != typeof(AllDevices)) // Exclude AllDevices since its just a placeholder
                .ToDictionary(t => t.Name.Replace("Effect", ""), t => t, StringComparer.OrdinalIgnoreCase);
            this.configService = config;
        }

        public IDevice? CreateEffect(Type deviceType)
        {
            if (_deviceRegistry.Any(d => d.Value == deviceType))
            {
                IDevice device = (IDevice?)Activator.CreateInstance(deviceType);
                return device;
            }
            return null;
        }

        public List<DeviceData> GetAvailableDevices()
        {
            var list = new List<DeviceData>();
            foreach (var type in _deviceRegistry.Values)
            {
                var instance = (IDevice?)Activator.CreateInstance(type);
                if (instance != null)
                {
                    list.Add(new DeviceData(instance.DeviceType, instance.GetType(), instance.CreateDeviceForm, instance.DeviceManagerItem));
                }
            }
            return list;
        }

        public async Task<List<IDevice>> GetDevices()
        {
            if (devices == null)
                LoadDevices();
            return devices;
        }

        public async void SaveDevices(List<IDevice> devices)
        {
            var cfg = configService.GetConfig();
            cfg.Devices = devices;
            configService.Save(cfg);
            StopLoops();
            LoadDevices();
        }

        public async void SaveDevice(IDevice device)
        {
            var list = GetDevices();
            if (list.Result.Any(d => d.ID == device.ID))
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
            IReadOnlyList<IZeroconfHost> results = await ZeroconfResolver.ResolveAsync("_wled._tcp.local.", TimeSpan.FromSeconds(5));
            if (results.Count <= 0)
                return new();

            Console.WriteLine("Discovered devices:");
            List<IDevice> discoveredDevices = new();
            foreach (var host in results)
            {
                string jsonResponse = await FetchJsonAsync($"http://{host.IPAddress}/cfg.json");
                CFG? wledConfig = Newtonsoft.Json.JsonConvert.DeserializeObject<CFG>(jsonResponse);
                if (wledConfig is null)
                    continue;
                jsonResponse = await FetchJsonAsync($"http://{host.IPAddress}/presets.json");
                Preset? preset = null;
                var obj = Newtonsoft.Json.Linq.JObject.Parse(jsonResponse);
                foreach (KeyValuePair<string, JToken> property in obj)
                {
                    string key = property.Key;
                    preset = property.Value.ToObject<Preset>();
                    if (preset is not null && preset.seg is not null && preset.seg.Count > 0)
                        break;
                }
                WLED device = new WLED(wledConfig.id.name, host.IPAddress, wledConfig.@if.sync.port0, wledConfig.hw.led.total);
                if (preset is null || preset.seg is null)
                {
                    device.Segments.Add(new Segment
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
                    if (segment.stop == 0)
                        continue;

                    var s = new Segment
                    {
                        Start = Math.Min(segment.start, device.LEDCount),
                        Stop = Math.Min(segment.stop, device.LEDCount),
                        Reverse = segment.rev,
                        Mirror = segment.mi
                    };

                    if (s.Start >= s.Stop)
                        continue;

                    device.Segments.Add(s);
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

        public async Task StartLoops()
        {
            foreach (var device in await GetDevices())
            {
                IsRunning = true;
                if (device is BaseDevice baseDevice)
                    baseDevice.InvokeUpdatedData();
                var loop = new Thread(new ThreadStart(async () =>
                {
                    while (IsRunning)
                    {
                        long startTime = DateTime.Now.Ticks;
                        device.Update();
                        await device.SendData();
                        long duration = DateTime.Now.Ticks - startTime;
                        long ticksToWait = TimeSpan.TicksPerSecond / device.RefreshRate - duration;
                        if (ticksToWait < 0)
                            ticksToWait = 1;
                        device.CurrentRefreshRate = (int)Math.Min(device.RefreshRate, TimeSpan.TicksPerSecond / duration);
                        Thread.Sleep(TimeSpan.FromTicks(ticksToWait));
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
            IsRunning = false;
            if (devices is not null)
            {
                foreach (IDevice device in devices)
                {
                    if (device is BaseDevice baseDevice)
                        baseDevice.InvokeUpdatedData();
                }
            }
            loops.Clear();
        }

        public void LoadDevices()
        {
            var loadedDevices = configService.GetConfig().Devices.OrderBy(t => t.CreationDate).ToList();
            DisposeEffectInstances(devices);
            devices = loadedDevices;
        }

        public void Dispose()
        {
            StopLoops();
            DisposeEffectInstances(devices);
        }

        private static void DisposeEffectInstances(IEnumerable<IDevice>? deviceList)
        {
            if (deviceList is null)
                return;

            foreach (var device in deviceList)
            {
                foreach (var segment in device.Segments)
                    segment.EffectInstance = null;
            }
        }

        private void StateChanged()
        {
            OnState?.Invoke(this, new());
        }
    }
}
