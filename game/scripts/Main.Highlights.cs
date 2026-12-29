using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Rts.Sim;
using Rts.Sim.Replay;

namespace Rts.Game;

/// <summary>
/// The highlights reel's part of the game (see "Highlights" in docs/playing.md): the match's best moments noted as it
/// is played (<see cref="HighlightRecorder"/>), and at its end, once its replay is saved, the replay made ready in the
/// background up to the first moment while the finale and the end panel show (<see cref="Preroll"/>), so Watch
/// highlights starts at once; then the reel itself (<see cref="HighlightReel"/>) on the replay.
/// </summary>
public partial class Main
{
    private HighlightRecorder? _highlights;
    private Preroll? _preroll, _highlightsNext;
    private (IReadOnlyList<Highlight> Reel, string War)? _reelPlan;
    private HighlightReel? _reelView;

    /// <summary>The highlights reel being shown, or null (scripted input waits on it).</summary>
    public HighlightReel? Reel => _reelView;

    /// <summary>
    /// A finished match's replay played on in the background to the first highlight: it is watched from there. The
    /// thread touches nothing but its own simulation, which nothing else sees until it is done.
    /// </summary>
    private sealed class Preroll
    {
        public readonly string Path;
        public readonly IReadOnlyList<Highlight> Reel;
        public readonly string War;
        public ReplayPlayback? Playback;
        public string Comment = "";
        public CommandLog? Log;
        public string? Error;
        public long Target;
        private long _tick;
        private volatile bool _cancel;
        public Task Work = Task.CompletedTask;

        public Preroll(string path, IReadOnlyList<Highlight> reel, string war)
        {
            Path = path;
            Reel = reel;
            War = war;
            Target = reel.Count > 0 ? reel[0].ClipStart : 0;
        }

        public void Start(Rts.Sim.Content.ContentDb content)
        {
            Work = Task.Run(() =>
            {
                try
                {
                    string text = System.IO.File.ReadAllText(Path);
                    Log = CommandLog.Parse(text);
                    string first = text.Split('\n', 2)[0];
                    Comment = first.StartsWith('#') ? first[1..].Trim() : System.IO.Path.GetFileName(Path);
                    var playback = new ReplayPlayback(Log, content);
                    while (!_cancel && playback.Sim.Tick < Target && playback.Step())
                        Interlocked.Exchange(ref _tick, playback.Sim.Tick);
                    Playback = playback;
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or ArgumentException)
                {
                    Error = e.Message;
                }
            });
        }

        public void Cancel() => _cancel = true;
        public bool Ready => Work.IsCompleted;
        public int Percent => Target > 0 ? (int)Math.Min(100, Interlocked.Read(ref _tick) * 100 / Target) : 100;
    }

    /// <summary>A match played from here on is noted for its highlights (not a replay, and only if it is recorded).</summary>
    private void StartHighlights()
    {
        _highlights = _playback == null && _sim.Recording != null && !(_args.TryGetValue("highlights", out var h) && h is "off" or "0" or "false")
            ? new HighlightRecorder(_sim) : null;
    }

    /// <summary>Once a frame: a look at the match if a match second has gone by.</summary>
    private void NoteHighlights()
    {
        if (!_ended) _highlights?.Tick();
    }

    /// <summary>The match is over and its replay saved: the reel picked and its replay made ready in the background.</summary>
    private IReadOnlyList<Highlight> PrepareHighlights(WarStory war)
    {
        DropPreroll();
        if (_highlights == null || _replayPath == null) return Array.Empty<Highlight>();
        long end = _sim.Match.EndTick >= 0 ? _sim.Match.EndTick : _sim.Tick;
        var reel = _highlights.Reel(end: end);
        _highlights = null;
        GD.Print($"Highlights picked: {reel.Count} ({string.Join(", ", reel.ConvertAll(r => $"{r.Kind}@{r.Peak}"))})");
        if (reel.Count == 0) return reel;
        _preroll = new Preroll(_replayPath, reel, war.Name);
        _preroll.Start(_content);
        return reel;
    }

    private void DropPreroll()
    {
        _preroll?.Cancel();
        _preroll = null;
    }

    /// <summary>Watch highlights: off to the start screen, which says how far the replay is while it gets there, then the reel.</summary>
    private void WatchHighlights()
    {
        if (_preroll is not { } ready) return;
        _preroll = null; // handed on, not dropped with the match
        var last = _setup!;
        LeaveMatch();
        ShowStartScreen(last with { Seed = StartScreen.RandomSeed() });
        _highlightsNext = ready;
        _startScreen?.ShowLoadingText("Preparing the highlights…");
    }

    /// <summary>A frame of waiting for the highlights' replay; once it is there, the reel starts.</summary>
    private void ContinueHighlights()
    {
        var next = _highlightsNext!;
        if (!next.Ready)
        {
            _startScreen?.ShowLoadingText($"Preparing the highlights… {next.Percent}%");
            return;
        }
        _highlightsNext = null;
        if (next.Playback == null || next.Log == null)
        {
            GD.PrintErr($"Could not prepare the highlights: {next.Error}");
            _startScreen?.ShowFailed($"Could not prepare the highlights: {next.Error}");
            return;
        }
        _watching = next.Playback;
        _watchPath = next.Path;
        _watchComment = next.Comment;
        _reelPlan = (next.Reel, next.War);
        GD.Print($"Highlights ready at tick {next.Playback.Sim.Tick} of {next.Log.Ticks}");
        _startScreen?.QueueFree();
        _startScreen = null;
        StartMatch(WatchSetup(next.Log, next.Comment), fromMenu: true);
    }

    /// <summary>Called as a replay is set up: if it is to be the highlights, the reel takes over the screen.</summary>
    private void BeginReel()
    {
        if (_reelPlan is not { } plan || _playback == null) return;
        _reelPlan = null;
        _hud.Visible = false;
        if (_replayBar != null) _replayBar.Visible = false;
        _control.SetProcessUnhandledInput(false);
        _reelView = new HighlightReel { Name = "HighlightReel" };
        _match!.AddChild(_reelView);
        var playback = _playback;
        var reel = plan.Reel;
        string war = plan.War, path = _watchPath!;
        _reelView.Init(_sim, _rig, _clock, _sounds, reel, war, tick => _skipTo = Math.Min(playback.End, tick));
        _reelView.LeavePressed += LeaveWatch;
        _reelView.FullPressed += RestartWatch;
        _reelView.AgainPressed += () =>
        {
            LeaveMatch();
            ShowStartScreen(_menuSetup ?? new MatchSetup(StartScreen.RandomSeed(), 0, Computer: true, Fog: true));
            _highlightsNext = new Preroll(path, reel, war);
            _highlightsNext.Start(_content);
            _startScreen?.ShowLoadingText("Preparing the highlights…");
        };
    }

    /// <summary>For scripted checks (<c>print</c>).</summary>
    private string DescribeHighlights() =>
        _reelView != null ? _reelView.Describe()
        : $"reel=none highlights_noted={_highlights?.Count ?? -1} highlights_ready={(_preroll == null ? "none" : _preroll.Ready ? "yes" : "no")}";
}
