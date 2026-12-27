using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Finds, after each tick, the casters of the mana spells the rules cast at a stroke (the Fey's enchanted sleep and
/// glamour, Clan Kage's blinding dark, curse of ruin and shadow step, the Dwarves' runes of warding), so the game can
/// draw each cast from its first gesture to its last spark: the caster's pose (see <see cref="Detail.Strike.Conjure"/>)
/// and the effects (<c>CombatRenderer.Casts.cs</c>). The rules keep no caster with a cast, but each sets its caster's
/// wait as it casts, so a wait that goes up names the caster. Nothing here is part of the game state.
/// </summary>
public sealed class CastWatch
{
    /// <summary>A mana spell, as drawn.</summary>
    public enum Kind : byte { Sleep, Glamour, Darkness, Curse, Step, Ward }

    /// <summary>
    /// A cast: what, who cast it (id and owner), the tick, where the caster stood and where the spell lands (metres; for
    /// a shadow step, where its casters went in and came out), how far it reaches (metres), the building cursed, and
    /// the spots the casters came out on or the illusions were woven at (metres).
    /// </summary>
    public sealed record Cast(Kind Kind, int Caster, int Owner, long Tick, Vector3 From, Vector3 To, float Reach, int Building,
        IReadOnlyList<Vector3> Spots);

    /// <summary>
    /// Seconds from a cast that its caster draws back and lets go, and that what it threw then takes to land: the
    /// rules have it work at once, so the throw is quick, and what it leaves on the ground swells from then on.
    /// </summary>
    public const float Release = 0.17f, Flight = 0.2f;

    /// <summary>Seconds from the cast that the spell lands where it was cast (what lies on the ground after it waits for this).</summary>
    public static float LandsAfter(Kind kind) => kind switch
    {
        Kind.Sleep or Kind.Darkness or Kind.Curse => Release + Flight,
        Kind.Ward => 0.14f,
        _ => 0f,
    };

    /// <summary>Seconds a cast is kept after its tick (the longest any of its effects is drawn).</summary>
    public const float KeepSeconds = 4f;

    private Simulation _sim = null!;
    private readonly List<Cast> _casts = new();
    private Dictionary<long, int> _waits = new(), _was = new();
    private long _tick = -1;
    private long _found;
    private bool _primed;

    /// <summary>Casts made in the last few seconds, oldest first.</summary>
    public IReadOnlyList<Cast> Casts => _casts;

    /// <summary>Casts found since the match began (for <c>print</c>).</summary>
    public long Found => _found;

    public void Init(Simulation sim) => _sim = sim;

    /// <summary>The unit's latest mana spell still being drawn, if it cast one.</summary>
    public bool CastBy(int id, out Cast cast)
    {
        for (int k = _casts.Count - 1; k >= 0; k--)
            if (_casts[k].Caster == id)
            {
                cast = _casts[k];
                return true;
            }
        cast = null!;
        return false;
    }

    /// <summary>After each tick: the casts made in it.</summary>
    public void AfterTick()
    {
        long now = _sim.Tick;
        if (now < _tick)
        {
            // Wound back (a replay): nothing that was being cast is.
            _casts.Clear();
            _waits.Clear();
            _primed = false;
        }
        _tick = now;
        long tick = now - 1;
        float tps = Simulation.TicksPerSecond;
        while (_casts.Count > 0 && (tick - _casts[0].Tick) / tps > KeepSeconds) _casts.RemoveAt(0);

        (_was, _waits) = (_waits, _was);
        _waits.Clear();
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            int id = u.Id[i];
            Look(i, id, Kind.Sleep, u.SleepWait[i], tick);
            Look(i, id, Kind.Glamour, u.GlamourWait[i], tick);
            Look(i, id, Kind.Darkness, u.DarkWait[i], tick);
            Look(i, id, Kind.Curse, u.CurseWait[i], tick);
            Look(i, id, Kind.Step, u.StepWait[i], tick);
            Look(i, id, Kind.Ward, u.WardWait[i], tick);
        }
        _primed = true;
    }

    private void Look(int i, int id, Kind kind, int wait, long tick)
    {
        if (wait <= 0) return;
        long key = (long)id * 8 + (int)kind;
        _waits[key] = wait;
        if (_was.TryGetValue(key, out int was) && wait <= was) return;
        // The first look at a unit already waiting (a match loaded, a replay jumped) is no cast.
        if (!_primed) return;
        var cast = Make(i, id, kind, tick);
        if (cast == null) return;
        _casts.Add(cast);
        _found++;
    }

    private Cast? Make(int i, int id, Kind kind, long tick)
    {
        float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        var c = _sim.Combat;
        var rules = _sim.Content.Combat;
        int owner = u.Owner[i];
        var at = new Vector3(u.X[i].ToFloat(), u.Y[i], u.Z[i].ToFloat()) * bs;
        Vector3 Spot(int x, int y, int z) => new Vector3(x + 0.5f, y, z + 0.5f) * bs;
        switch (kind)
        {
            case Kind.Sleep:
                for (int k = c.Sleeps.Count - 1; k >= 0; k--)
                    if (c.Sleeps[k].Owner == owner)
                    {
                        var s = c.Sleeps[k];
                        return new Cast(kind, id, owner, tick, at, Spot(s.X, s.Y, s.Z), rules.Slumber.Radius * bs, 0, Array.Empty<Vector3>());
                    }
                return null;
            case Kind.Darkness:
                for (int k = c.Palls.Count - 1; k >= 0; k--)
                    if (c.Palls[k].Owner == owner)
                    {
                        var p = c.Palls[k];
                        return new Cast(kind, id, owner, tick, at, Spot(p.X, p.Y, p.Z), c.RadiusOf(p) * bs, 0, Array.Empty<Vector3>());
                    }
                return null;
            case Kind.Ward:
                for (int k = c.Runes.Count - 1; k >= 0; k--)
                    if (c.Runes[k].Owner == owner)
                    {
                        var r = c.Runes[k];
                        return new Cast(kind, id, owner, tick, at, Spot(r.X, r.Y, r.Z), rules.Ward.Radius * bs, 0, Array.Empty<Vector3>());
                    }
                return null;
            case Kind.Curse:
            {
                // The building it cursed: the one of a rival's freshest cursed by its side.
                Rts.Sim.Economy.Building? best = null;
                foreach (var b in _sim.Buildings.All)
                    if (b.Cursed > 0 && b.CursePlayer == owner && (best == null || b.Cursed > best.Cursed)) best = b;
                if (best == null) return null;
                float wide = Math.Max(best.MaxX + 1 - best.X, best.MaxZ + 1 - best.Z) * 0.5f;
                var mid = new Vector3((best.X + best.MaxX + 1) * 0.5f, best.Y + Math.Max(2, best.Shape.Height) * 0.55f, (best.Z + best.MaxZ + 1) * 0.5f) * bs;
                return new Cast(kind, id, owner, tick, at, mid, wide * bs, best.Id, Array.Empty<Vector3>());
            }
            case Kind.Step:
                for (int k = c.ShadowSteps.Count - 1; k >= 0; k--)
                    if (c.ShadowSteps[k].Owner == owner)
                    {
                        var s = c.ShadowSteps[k];
                        var from = Spot(s.FromX, s.FromY, s.FromZ);
                        var to = Spot(s.ToX, s.ToY, s.ToZ);
                        // Where each of them came out: the side's units now standing round the far spot.
                        var spots = new List<Vector3>();
                        float reach = (rules.ShadowStep.Spread + 1.5f) * bs;
                        for (int j = 0; j < u.Count && spots.Count < s.Count; j++)
                        {
                            if (u.Owner[j] != owner) continue;
                            var p = new Vector3(u.X[j].ToFloat(), u.Y[j], u.Z[j].ToFloat()) * bs;
                            if (new Vector2(p.X - to.X, p.Z - to.Z).Length() <= reach) spots.Add(p);
                        }
                        return new Cast(kind, id, owner, tick, from, to, rules.ShadowStep.Spread * bs, 0, spots);
                    }
                return null;
            case Kind.Glamour:
            {
                // The illusions it wove: its side's fresh ones round it.
                var spots = new List<Vector3>();
                int fresh = rules.Glamour.Ticks;
                float reach = (rules.Glamour.Spread + 1.5f) * bs;
                for (int j = 0; j < u.Count; j++)
                {
                    if (u.Owner[j] != owner || u.Illusion[j] < fresh - 1) continue;
                    var p = new Vector3(u.X[j].ToFloat(), u.Y[j], u.Z[j].ToFloat()) * bs;
                    if (new Vector2(p.X - at.X, p.Z - at.Z).Length() <= reach) spots.Add(p);
                }
                return new Cast(kind, id, owner, tick, at, at, rules.Glamour.Spread * bs, 0, spots);
            }
        }
        return null;
    }
}
