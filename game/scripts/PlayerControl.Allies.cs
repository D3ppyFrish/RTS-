using System.Linq;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;


namespace Rts.Game;

/// <summary>
/// Your allies (see <see cref="AllianceSystem"/>): calling them to attack or hold a spot you click, calling them to your
/// town, asking them for goods and sending them yours, and answering their calls. Driven by the Allies menu in the top bar
/// (see <see cref="Hud"/>).
/// </summary>
public partial class PlayerControl
{
    /// <summary>What the next click with the ally tool calls your allies to (attack or hold the spot).</summary>
    public AllyCallKind AllyTool { get; private set; } = AllyCallKind.Attack;

    /// <summary>Goods asked for, and sent, at a time.</summary>
    public const int AllyGoods = 100;

    /// <summary>The allies of yours still in the match.</summary>
    public System.Collections.Generic.List<int> Allies() => _sim.Allies.AlliesOf(LocalPlayer);

    /// <summary>The ally menu's Attack and Hold buttons: the tool whose click calls every ally there (again to put it away).</summary>
    public void ToggleAllyCall(AllyCallKind kind)
    {
        if (Allies().Count == 0) return;
        if (Tool == ToolMode.AllyCall && AllyTool == kind) { SetTool(ToolMode.Select); return; }
        AllyTool = kind;
        if (Tool != ToolMode.AllyCall) SetTool(ToolMode.AllyCall);
        else Changed?.Invoke();
    }

    /// <summary>A click with the ally tool: every ally is called to attack (or hold) the spot; then the tool is put away.</summary>
    private void AllyCallAt(Vector2 screen)
    {
        if (!GroundUnder(screen, out int x, out int y, out int z)) return;
        _sim.Schedule(_sim.Tick, new AllyCallCommand(LocalPlayer, -1, AllyTool, x, z));
        _rings.ShowMarker(new Vector3(x + 0.5f, y, z + 0.5f) * ChunkMesher.BlockSize,
            AllyTool == AllyCallKind.Attack ? SelectionRenderer.Other : SelectionRenderer.Own);
        SetTool(ToolMode.Select);
    }

    /// <summary>The ally menu's Help button: every ally called to your town hall nearest where you look (or your first).</summary>
    public void CallForHelp()
    {
        var look = _rig.Position / ChunkMesher.BlockSize;
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != LocalPlayer || !b.Active || b.Def.Kind != BuildingKind.TownHall) continue;
            long dx = (b.X + b.MaxX) / 2 - (long)look.X, dz = (b.Z + b.MaxZ) / 2 - (long)look.Z;
            if (dx * dx + dz * dz < bestD) (best, bestD) = (b, dx * dx + dz * dz);
        }
        best ??= _sim.Economy.TownHall(LocalPlayer);
        if (best == null) return;
        _sim.Schedule(_sim.Tick, new AllyCallCommand(LocalPlayer, -1, AllyCallKind.Help, (best.X + best.MaxX) / 2, (best.Z + best.MaxZ) / 2));
        Changed?.Invoke();
    }

    /// <summary>Asks one ally for <see cref="AllyGoods"/> of a good.</summary>
    public void AskAlly(int ally, Good good)
    {
        _sim.Schedule(_sim.Tick, new AllyCallCommand(LocalPlayer, ally, AllyCallKind.Goods, 0, 0, good, AllyGoods));
        Changed?.Invoke();
    }

    /// <summary>Sends one ally <see cref="AllyGoods"/> of a good (fewer if you have fewer).</summary>
    public void SendAlly(int ally, Good good)
    {
        int n = System.Math.Min(AllyGoods, _sim.Economy.Stock(LocalPlayer, good));
        if (n <= 0) return;
        _sim.Schedule(_sim.Tick, new GiftCommand(LocalPlayer, ally, good, n));
        Changed?.Invoke();
    }

    /// <summary>The newest call from an ally waiting for your answer, or null.</summary>
    public AllyCall? WaitingCall(int ally) => _sim.Allies.Waiting(LocalPlayer).LastOrDefault(c => c.From == ally);

    /// <summary>
    /// Answers an ally's waiting call: yes to goods sends them (as many as you have, up to what they asked); yes to a call to
    /// arms tells them you come (and looks there), no tells them you are busy.
    /// </summary>
    public void AnswerAlly(int ally, bool yes)
    {
        if (WaitingCall(ally) is not { } call) return;
        var reason = yes ? AllyReason.Coming : AllyReason.Busy;
        if (call.Kind == AllyCallKind.Goods)
        {
            int n = System.Math.Min(call.Amount, _sim.Economy.Stock(LocalPlayer, call.Good));
            if (yes && n <= 0) (yes, reason) = (false, AllyReason.Short);
            else if (yes)
            {
                _sim.Schedule(_sim.Tick, new GiftCommand(LocalPlayer, ally, call.Good, n));
                reason = AllyReason.Sending;
            }
            else reason = AllyReason.Short;
        }
        else if (yes)
        {
            if (call.Kind == AllyCallKind.Attack) reason = AllyReason.Gathering;
            LookAt(call.X, System.Math.Max(0, _sim.World.SurfaceHeight(call.X, call.Z)), call.Z);
        }
        _sim.Schedule(_sim.Tick, new AllyAnswerCommand(LocalPlayer, call.Id, yes, reason));
        Changed?.Invoke();
    }
}
