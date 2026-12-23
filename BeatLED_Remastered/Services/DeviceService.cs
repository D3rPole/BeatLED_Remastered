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
        // One render/send loop per device while running, stopped through its cancellation token.
        private readonly Dictionary<IDevice, CancellationTokenSource> loops = new(ReferenceEqualityComparer.Instance);
        private readonly object loopLock = new();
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

        /// <summary>
        /// Persists the devices. The in-memory devices stay the live instances (they are what the UI edits
        /// and what the loops render), so running loops, effect instances and the beatmap stage survive saving.
        /// Loops are only started or stopped for devices that were added or removed.
        /// </summary>
        public void SaveDevices(List<IDevice> devices)
        {
            configService.SaveDevices(devices);
            this.devices = devices;
            SyncLoops();
            StateChanged();
        }

        public void SaveDevice(IDevice device)
        {
            var list = GetDevices().Result;
            int index = list.FindIndex(d => d.ID == device.ID);
            if (index < 0)
                list.Add(device);
            else if (!ReferenceEquals(list[index], device))
            {
                // A different instance of the same device replaces the old one at the same position.
                StopLoop(list[index]);
                DisposeEffectInstances([list[index]]);
                list[index] = device;
            }
            SaveDevices(list);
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

                var discoveredSegments = new List<Segment>();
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

                    discoveredSegments.Add(s);
                }

                device.Segments.AddRange(discoveredSegments
                    .OrderBy(segment => segment.Start)
                    .ThenBy(segment => segment.Stop));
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
                StopLoop(existingDevice);
                DisposeEffectInstances([existingDevice]);
            }
            SaveDevices(list.Result);
        }

        public async Task StartLoops()
        {
            var deviceList = await GetDevices();
            if (deviceList.Count == 0)
                return;
            IsRunning = true;
            SyncLoops();
        }

        public void StopLoops()
        {
            IsRunning = false;
            lock (loopLock)
            {
                foreach (var device in loops.Keys.ToList())
                    StopLoop(device);
            }
            if (devices is not null)
            {
                foreach (IDevice device in devices)
                {
                    if (device is BaseDevice baseDevice)
                        baseDevice.InvokeUpdatedData();
                }
            }
        }

        /// <summary>While running, makes sure exactly the current devices have a loop.</summary>
        private void SyncLoops()
        {
            lock (loopLock)
            {
                if (!IsRunning || devices is null)
                    return;

                foreach (var device in loops.Keys.Where(device => !devices.Any(d => ReferenceEquals(d, device))).ToList())
                    StopLoop(device);

                foreach (var device in devices.Where(device => !loops.ContainsKey(device)))
                    StartLoop(device);
            }
        }

        private void StartLoop(IDevice device)
        {
            var cancellation = new CancellationTokenSource();
            lock (loopLock)
                loops[device] = cancellation;

            if (device is BaseDevice baseDevice)
                baseDevice.InvokeUpdatedData();

            var thread = new Thread(() => RunLoop(device, cancellation.Token))
            {
                IsBackground = true,
                Name = $"LED loop {device.Name}"
            };
            thread.Start();
        }

        private void StopLoop(IDevice device)
        {
            lock (loopLock)
            {
                if (!loops.Remove(device, out var cancellation))
                    return;
                cancellation.Cancel();
            }
        }

        private static void RunLoop(IDevice device, CancellationToken cancellation)
        {
            while (!cancellation.IsCancellationRequested)
            {
                long startTime = DateTime.Now.Ticks;
                try
                {
                    device.Update();
                    device.SendData().GetAwaiter().GetResult();
                }
                catch (Exception e)
                {
                    // A single failing frame (e.g. a segment edited mid-render) must not end the loop.
                    Console.WriteLine($"Frame for {device.Name} failed: {e.Message}");
                }
                long duration = Math.Max(DateTime.Now.Ticks - startTime, 1);
                long ticksToWait = TimeSpan.TicksPerSecond / Math.Max(device.RefreshRate, 1) - duration;
                if (ticksToWait < 0)
                    ticksToWait = 1;
                device.CurrentRefreshRate = (int)Math.Min(device.RefreshRate, TimeSpan.TicksPerSecond / duration);
                cancellation.WaitHandle.WaitOne(TimeSpan.FromTicks(ticksToWait));
            }
        }

        public void LoadDevices()
        {
            var loadedDevices = configService.LoadDevices();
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
