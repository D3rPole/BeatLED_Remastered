using EnergyTest;
using System.Diagnostics;
using System.Globalization;
using System.Text;

// Shows the song energy of audio files without playing them. See the usage text below.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = Encoding.UTF8;

double step = 5;
var files = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--step" && i + 1 < args.Length && double.TryParse(args[i + 1], out step) && step >= 0.05)
        i++;
    else if (Directory.Exists(args[i]))
        files.AddRange(Directory.EnumerateFiles(args[i], "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".egg" or ".ogg" or ".mp3" or ".wav" or ".flac" or ".m4a"));
    else if (File.Exists(args[i]))
        files.Add(args[i]);
    else
    {
        Console.Error.WriteLine($"Not found: {args[i]}");
        return 1;
    }
}

if (files.Count == 0)
{
    Console.WriteLine("""
        Shows the energy the app would give a song, without waiting for the song to play.

        dotnet run -c Release --project EnergyTest -- <song or folder> [more songs] [--step <seconds>]

        One song: its energy over time (every 5 seconds or --step). Several songs: one line each and the summary.
        "Hindsight" is the energy as it would be if the app already knew the whole song and had no delay.
        """);
    return 1;
}

int failed = 0;
var rises = new List<double>();
var falls = new List<double>();
var startErrors = new List<double>();
foreach (string file in files)
{
    var watch = Stopwatch.StartNew();
    EnergyRun run;
    Song song;
    try
    {
        song = Song.Load(file);
        run = new EnergyRun(song);
    }
    catch (Exception e)
    {
        Console.Error.WriteLine($"{file}: {e.Message}");
        failed++;
        continue;
    }

    rises.AddRange(run.RiseDelays);
    falls.AddRange(run.FallDelays);
    startErrors.Add(run.GetError(0, 20));
    if (files.Count == 1)
        PrintCurve(run);
    Console.WriteLine($"{Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(file)))}/{Path.GetFileName(file)}: {Time(song.Seconds)} long, result after {watch.Elapsed.TotalSeconds:F1} s");
    Console.WriteLine($"  reaction {Delay(run.RiseDelays)} up, {Delay(run.FallDelays)} down; error first 20 s {run.GetError(0, 20):F2}, then {run.GetError(20, double.PositiveInfinity):F2}; "
        + $"drops {(run.Drops.Count == 0 ? "none" : string.Join(", ", run.Drops.Select(Time)))}");
}

if (files.Count > 1)
    Console.WriteLine($"All {startErrors.Count} songs: reaction {Delay(rises)} up, {Delay(falls)} down; error first 20 s {startErrors.DefaultIfEmpty().Average():F2}");
return failed == 0 ? 0 : 1;

void PrintCurve(EnergyRun run)
{
    Console.WriteLine("  time  energy  hindsight");
    int frames = Math.Max((int)Math.Round(step * 20), 1);
    for (int i = 0; i < run.Live.Length; i += frames)
        Console.WriteLine($"{Time(i / 20.0),6}  {run.Live[i],6:F2}  {run.Hindsight[i],9:F2}  {new string('█', (int)Math.Round(run.Live[i] * 40))}");
}

static string Time(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:D2}";

// Median and number of clear changes in the song.
static string Delay(List<double> delays) =>
    delays.Count == 0 ? "-" : $"{delays.Order().ElementAt(delays.Count / 2):F2} s ({delays.Count})";
