using System.Security.Cryptography;
using System.Text;

namespace BeatLED_Remastered.Services;

/// <summary>
/// Without a window it is easy to start BeatLED twice. The second one asks the first to open the web portal and ends.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle openRequested;
    private RegisteredWaitHandle? registration;

    private SingleInstance(EventWaitHandle openRequested) => this.openRequested = openRequested;

    /// <summary>Null if BeatLED already runs with the same data.</summary>
    public static SingleInstance? TryStart()
    {
        // One per data folder, so a test with a copy of the database can run next to the real one.
        string folder = Path.GetFullPath(ConfigService.AppDataFolder).ToUpperInvariant();
        string id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder)))[..16];
        var handle = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\BeatLED_Remastered.{id}", out bool isFirst);
        if (isFirst)
            return new SingleInstance(handle);

        handle.Set();
        handle.Dispose();
        return null;
    }

    /// <summary>Calls <paramref name="open"/> whenever BeatLED is started again, also for a start before this call.</summary>
    public void OnStartedAgain(Action open) =>
        registration = ThreadPool.RegisterWaitForSingleObject(openRequested, (_, _) => open(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        registration?.Unregister(null);
        openRequested.Dispose();
    }
}
