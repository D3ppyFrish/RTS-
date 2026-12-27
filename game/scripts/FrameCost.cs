using System.Diagnostics;
using System.Globalization;

namespace Rts.Game;

/// <summary>
/// How long one part of a frame's work takes, for <c>print</c>: its average over the frames since it was last
/// read, and the worst of them. Scripted runs read it to see that drawing a town coming down stays cheap.
/// </summary>
public sealed class FrameCost
{
    private long _start, _frame, _sum, _worst;
    private int _frames;

    /// <summary>Starts timing a stretch of this frame's work.</summary>
    public void Begin() => _start = Stopwatch.GetTimestamp();

    /// <summary>Ends a stretch; with <paramref name="frameDone"/> the frame's work is complete and counted.</summary>
    public void End(bool frameDone = true)
    {
        _frame += Stopwatch.GetTimestamp() - _start;
        if (!frameDone) return;
        _sum += _frame;
        if (_frame > _worst) _worst = _frame;
        _frames++;
        _frame = 0;
    }

    /// <summary>
    /// For <c>print</c>: <c>NAME_ms</c>, the average, and <c>NAME_worst_ms</c>, the worst frame, since it was last
    /// read. Reading starts both again, so each <c>print</c> tells of the frames since the one before.
    /// </summary>
    public string Take(string name)
    {
        double ms = 1000.0 / Stopwatch.Frequency;
        string text = string.Create(CultureInfo.InvariantCulture, $"{name}_ms={(_frames == 0 ? 0 : _sum * ms / _frames):F3} {name}_worst_ms={_worst * ms:F2}");
        (_sum, _worst, _frames) = (0, 0, 0);
        return text;
    }
}
