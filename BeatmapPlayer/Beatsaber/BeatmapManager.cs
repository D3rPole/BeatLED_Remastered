
using BeatmapPlayer.Beatsaber.Parsing;

namespace BeatmapPlayer.Beatsaber;

public class BeatmapManager
{
    public BeatmapPlayer BeatmapPlayer;

    public Action OnBeatmapStartEvent;

    public Action OnBeatmapPauseEvent;

    public Action OnBeatmapStopEvent;

    public Action OnBeatmapPlaylistStartedEvent;


    public BeatmapManager()
    {
        BeatmapPlayer = new BeatmapPlayer();
        BeatmapPlayer.OnBeatmapReachedEnd += NextBeatmap;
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
        OnBeatmapStartEvent?.Invoke();
    }

    public void Stop()
    {
        BeatmapPlayer.Stop();
        OnBeatmapStopEvent?.Invoke();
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
        OnBeatmapPauseEvent?.Invoke();
    }

}
