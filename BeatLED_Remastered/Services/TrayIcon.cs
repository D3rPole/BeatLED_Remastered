using System.Diagnostics;
using System.Windows.Forms;

namespace BeatLED_Remastered.Services;

/// <summary>
/// The icon next to the clock. BeatLED has no window, so this is how the user opens the web portal and quits the app.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly string portalUrl;
    private readonly Action quit;
    private readonly Thread thread;
    private readonly ManualResetEventSlim ready = new();
    private ApplicationContext? context;
    private SynchronizationContext? threadContext;

    public TrayIcon(string portalUrl, Action quit)
    {
        this.portalUrl = portalUrl;
        this.quit = quit;
        // The icon and its menu need a thread of their own that handles window messages.
        thread = new Thread(Run) { IsBackground = true, Name = "Tray icon" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
    }

    public void OpenPortal()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(portalUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"The browser could not be opened. BeatLED is running at {portalUrl}\n\n{ex.Message}", "BeatLED",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void Run()
    {
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            threadContext = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(threadContext);
            context = new ApplicationContext();

            using var menu = new ContextMenuStrip();
            var open = menu.Items.Add("Open BeatLED", null, (_, _) => OpenPortal());
            open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
            menu.Items.Add("Quit", null, (_, _) => quit());

            using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("BeatLED.ico")!;
            using var image = new System.Drawing.Icon(stream, SystemInformation.SmallIconSize);
            using var icon = new NotifyIcon { Icon = image, Text = "BeatLED", ContextMenuStrip = menu };
            icon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    OpenPortal();
            };
            icon.Visible = true;
            ready.Set();
            Application.Run(context);
            icon.Visible = false;
        }
        finally
        {
            ready.Set();
        }
    }

    /// <summary>Removes the icon. Without this Windows shows it until the mouse moves over it.</summary>
    public void Dispose()
    {
        threadContext?.Post(_ => context?.ExitThread(), null);
        thread.Join(TimeSpan.FromSeconds(2));
    }
}
