
using BeatmapPlayer.Beatsaber.Parsing;

namespace BeatmapPlayer.Beatsaber;

public class BeatmapManager
{
    public BeatmapPlayer BeatmapPlayer;

    public delegate void StartBeatmapEventHandler();
    public event StartBeatmapEventHandler BeatmapStartEvent;

    public delegate void PauseBeatmapEventHandler();
    public event PauseBeatmapEventHandler BeatmapPauseEvent;

    public delegate void StopBeatmapEventHandler();
    public event StopBeatmapEventHandler BeatmapStopEvent;

    public delegate void PlayPlaylistEventHandler();
    public event PlayPlaylistEventHandler BeatmapPlaylistStartedEvent;


    public BeatmapManager()
    {
        BeatmapPlayer = new BeatmapPlayer();
        BeatmapPlayer.PlayerReachedEndEvent += NextBeatmap;
    }

    /*private void PlayCurrentBeatmap()
    {
        Beatmap? beatmap = BeatmapParser.ParseDifficulty(
            Playlist.SelectedBeatmap.DifficultyToPlay.DifficultyPath,
            Playlist.SelectedBeatmap);
        if (beatmap != null)
        {
            BeatmapPlayer.Play(beatmap);
            BeatmapStartEvent?.Invoke();
        }
    }*/
    public void Play(Beatmap beatmap)
    {
        BeatmapPlayer.Play(beatmap);
        BeatmapStartEvent?.Invoke();
    }

    public void Stop()
    {
        BeatmapPlayer.Stop();
        BeatmapStopEvent?.Invoke();
    }

    public void NextBeatmap()
    {
        new Thread(() =>
        {
            Stop();
            //if (Playlist == null) return;
            //Playlist.NextBeatmap();
            //PlayCurrentBeatmap();
        }).Start();
    }

    public void Pause()
    {
        BeatmapPlayer.Pause();
        BeatmapPauseEvent.Invoke();
    }

}
