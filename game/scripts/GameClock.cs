using System;

namespace Rts.Game;

/// <summary>
/// Pause and game speed (single player). The simulation always runs the same fixed ticks; the speed only
/// sets how much game time passes per real second. Orders can still be given while paused: they are
/// scheduled for the next tick and carried out once the game runs again.
/// </summary>
public sealed class GameClock
{
    private bool _paused;
    private Rts.Sim.Net.LockstepSession? _session;

    /// <summary>
    /// In a networked match the session holds pause and speed (issue #382): the speed is the one the host set,
    /// and pausing asks the session for one of your pauses, which stops every PC at the same turn.
    /// </summary>
    public Rts.Sim.Net.LockstepSession? Session
    {
        get => _session;
        set
        {
            _session = value;
            if (value == null) return;
            int at = Array.IndexOf(NormalSpeeds, value.Setup.SpeedPercent / 100.0);
            SpeedIndex = at >= 0 ? at : 1;
        }
    }

    private static readonly double[] NormalSpeeds = { 0.5, 1, 2, 4 };
    private static readonly double[] TestSpeeds = { 0.5, 1, 2, 4, 8 };

    /// <summary>Test mode's clock also runs at 8x (set before the HUD is made).</summary>
    public static bool Fast { get; set; }

    public static double[] Speeds => Fast ? TestSpeeds : NormalSpeeds;

    /// <summary>A single tick asked for while paused (test mode's Step), not yet run.</summary>
    public bool StepPending { get; set; }

    public int SpeedIndex { get; private set; } = 1;
    public bool Paused => _session?.Paused ?? _paused;
    public double Speed => Speeds[SpeedIndex];

    /// <summary>
    /// A share of the speed the clock runs at on top of it (1 for none): the match's finale (<see cref="MatchFinale"/>)
    /// plays the last moments in slow motion. Not in a networked match, whose clock is everyone's.
    /// </summary>
    public double SlowMotion { get; set; } = 1;

    /// <summary>Game time that passes in <paramref name="realSeconds"/> of real time.</summary>
    public double Scale(double realSeconds) => _session == null && _paused ? 0 : realSeconds * Speed * (_session == null ? SlowMotion : 1);

    public void TogglePause()
    {
        if (_session == null) _paused = !_paused;
        else if (_session.Paused) _session.Resume();
        else _session.Pause();
    }

    /// <summary>Stops the clock; in a networked match it runs on, as the others' match does.</summary>
    public void Pause()
    {
        if (_session == null) _paused = true;
    }

    /// <summary>Sets the speed; <paramref name="resume"/> also unpauses (clicking a speed button does).</summary>
    public void SetSpeed(int index, bool resume)
    {
        if (_session != null)
        {
            if (resume && _session.Paused) _session.Resume();
            return;
        }
        SpeedIndex = Math.Clamp(index, 0, Speeds.Length - 1);
        if (resume) _paused = false;
    }

    public void Faster() => SetSpeed(SpeedIndex + 1, resume: false);
    public void Slower() => SetSpeed(SpeedIndex - 1, resume: false);

    public static string Label(double speed) => speed == 0.5 ? "0.5×" : $"{speed:0}×";
}
