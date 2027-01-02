using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What soldiers teaming up on combo moves look like (the core's CombatSystem.Combos.cs). Each combo has a shape of
/// its own, drawn in light over the fight with a word that pops up and rises, so a mixed army working together is
/// easy to see at a glance:
/// <list type="bullet">
/// <item>Shield cover: the guard stands behind a bow of light on the ground bent towards the shooter, beads of light
/// run from it back to its archer, and a small shield hangs over the archer's head. A shot it catches throws a big
/// shield of light off its arm, ripples out over the ground ahead of it and breaks the shot in splinters ("Covered!").</item>
/// <item>Spear check: an eight-pointed star where the point met the charge, a lance of light driven through the rider
/// and out beyond, a shock ring, and the ground cracking under the rider ("Checked!").</item>
/// <item>Counter-charge: a flare over each soldier going in, and arrowheads of gold racing over the ground from it to
/// the checked rider ("Counter-charge!").</item>
/// <item>Pincer: two jaws of light closing on the foe from the two soldiers either side of it, snapping white hot ("Pincer!").</item>
/// <item>Reeling: a red-gold sight on the ground closing on the foe as its time runs out, and stars circling its head.</item>
/// <item>Finisher: by who strikes it. Foot soldiers cut a cross of two blade sweeps ("Finisher!"), riders drive a
/// lance of light clean through ("Run through!"), shooters snap a sight shut on the mark ("Bullseye!"), casters draw
/// the light in and burst it ("Blasted!"). One that kills leaves a pillar of red-gold light, embers and the sight
/// flying apart. Finishers by one side close together count up ("Finished x3!").</item>
/// </list>
/// Nothing here is part of the game state, and its dice are each combo's own (its tick and who made it), so a replay
/// looks the same.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color TeamCover = new(0.55f, 0.82f, 1f, 1f);
    private static readonly Color TeamSpark = new(1f, 0.96f, 0.85f, 1f);
    private static readonly Color TeamGold = new(1f, 0.8f, 0.32f, 1f);
    private static readonly Color TeamCrimson = new(0.95f, 0.16f, 0.12f, 1f);

    /// <summary>How a finisher is drawn: by who struck it.</summary>
    private enum Finish { Cross, RunThrough, Bullseye, Blast }

    /// <summary>Ticks after it is struck that a finisher lands, drawn: a shot's or a spell's time in flight.</summary>
    private static float Lag(Finish how) => how == Finish.Bullseye ? Flight(true, false) : how == Finish.Blast ? Flight(true, true) : 0f;

    // The words over the fight: a pool of labels, and when each unit last had a word for each kind (so a cover catching
    // shot after shot says it once in a while, not every shot).
    private readonly List<Label3D> _teamWords = new();
    private readonly Dictionary<(int Id, ComboKind Kind), (long Tick, int By)> _teamSaid = new();
    private const int MostWords = 12;

    // Finishers taken up as they happen: how each is drawn, and how many its side has landed close by in a row.
    private readonly List<(long Tick, int Owner, float X, float Z)> _teamRuns = new();
    private readonly Dictionary<(long Tick, int By), (int Run, Finish How)> _teamFinish = new();
    // Where each word hangs: words close together are stacked, each keeping its place for as long as it shows.
    private readonly Dictionary<(long Tick, int By, ComboKind Kind), (int Lane, Vector3 Anchor)> _teamLane = new();
    private readonly List<(float X, float Z, int Lane, Vector3 Anchor)> _teamPlaced = new();
    private const int MostLanes = 5;
    private long _teamSeen = long.MinValue, _teamTick = long.MinValue;
    private int _teamDrawn, _teamBest;
    /// <summary>Finishers of one side no further apart than this in time (ticks) and place (blocks) count up as a run.</summary>
    private const int RunTicks = 8 * Simulation.TicksPerSecond;
    private const float RunReach = 18f;

    /// <summary>
    /// For scripted checks: combos taken up to be drawn, the longest run of finishers counted, units drawn thrown about
    /// by a combo and bodies thrown clear by a finisher (UnitRenderer).
    /// </summary>
    public string DescribeTeamwork() => $"team_drawn={_teamDrawn} finisher_run={_teamBest} team_knocks={_units?.ComboKnocks ?? 0} team_flung={_units?.ComboThrown ?? 0}";

    private Vector3 TeamAt(int k, float lift)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        return new Vector3(Mathf.Lerp(u.PrevX[k].ToFloat(), u.X[k].ToFloat(), _alpha), u.Y[k] + lift, Mathf.Lerp(u.PrevZ[k].ToFloat(), u.Z[k].ToFloat(), _alpha)) * bs;
    }

    /// <summary>The ground under unit k, where a ring or an arc of light lies.</summary>
    private Vector3 TeamFoot(int k)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float x = Mathf.Lerp(u.PrevX[k].ToFloat(), u.X[k].ToFloat(), _alpha) * bs, z = Mathf.Lerp(u.PrevZ[k].ToFloat(), u.Z[k].ToFloat(), _alpha) * bs;
        return new Vector3(x, GroundAt(x, z, u.Y[k]) + Lift, z);
    }

    private static Vector3 OnGround(Vector3 p, int level) => new(p.X, GroundAt(p.X, p.Z, level) + Lift, p.Z);

    private Finish FinishOf(int by)
    {
        if (by < 0) return Finish.Cross;
        var def = _sim.Content.Units[_sim.Units.Def[by]];
        if (def.Role == UnitRole.Caster) return Finish.Blast;
        if (def.IsRanged) return Finish.Bullseye;
        return def.Role == UnitRole.Cavalry ? Finish.RunThrough : Finish.Cross;
    }

    /// <summary>Takes up the combos new since the last frame: counts them, and gives each finisher its look and its place in a run.</summary>
    private void TakeTeamwork()
    {
        var combos = _sim.Combat.Combos;
        var u = _sim.Units;
        // A replay wound back: start again.
        if (_sim.Tick < _teamTick)
        {
            _teamSeen = long.MinValue;
            _teamRuns.Clear();
            _teamFinish.Clear();
            _teamSaid.Clear();
            _teamLane.Clear();
        }
        _teamTick = _sim.Tick;
        foreach (var c in combos)
        {
            if (c.Tick <= _teamSeen) continue;
            _teamDrawn++;
            if (c.Kind != ComboKind.Finisher) continue;
            int by = u.IndexOf(c.By);
            int owner = by >= 0 ? u.Owner[by] : -1;
            float x = c.X.ToFloat(), z = c.Z.ToFloat();
            int run = 1;
            foreach (var r in _teamRuns)
                if (r.Owner == owner && owner >= 0 && c.Tick - r.Tick <= RunTicks && (r.X - x) * (r.X - x) + (r.Z - z) * (r.Z - z) <= RunReach * RunReach)
                    run++;
            _teamRuns.Add((c.Tick, owner, x, z));
            _teamFinish[(c.Tick, c.By)] = (run, FinishOf(by));
            _teamBest = Math.Max(_teamBest, run);
        }
        if (combos.Count > 0) _teamSeen = Math.Max(_teamSeen, combos[^1].Tick);
        _teamRuns.RemoveAll(r => _sim.Tick - r.Tick > RunTicks);
        if (_teamFinish.Count > 256) _teamFinish.Clear();
        if (_teamLane.Count > 256) _teamLane.Clear();
    }

    private void DrawTeamwork(double now)
    {
        TakeTeamwork();
        var combat = _sim.Combat;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        _fade = 1f;
        // A big fight full of combos: fewer bits to each.
        _detail = Math.Clamp(20f / Math.Max(1, combat.Combos.Count), 0.4f, 1f);
        DrawGallops(); // riders' run-ups into a charge (CombatRenderer.Charges.cs)
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || !_fog.Shows(i)) continue;
            if (u.Covering[i] != 0 && u.IndexOf(u.Covering[i]) is var a && a >= 0) DrawCover(i, a);
            if (u.Reeling[i] > 0) DrawReeling(i);
            if (u.Target[i] != 0 && combat.StandsToCharge(i)) DrawBraced(i, u.IndexOf(u.Target[i]));
        }
        int words = 0;
        foreach (var c in combat.Combos)
        {
            float age = (float)(now - c.Tick);
            // What a shot does (caught on a shield, or finishing its mark) waits for the shot to arrive.
            if (c.Kind == ComboKind.ShieldCover) age -= Flight(true, false);
            else if (c.Kind == ComboKind.Finisher) age -= Lag(_teamFinish.TryGetValue((c.Tick, c.By), out var kept) ? kept.How : Finish.Cross);
            if (age < 0 || age > CombatSystem.ComboShownTicks || !_fog.Sees(c.X.FloorToInt(), c.Z.FloorToInt())) continue;
            var at = new Vector3(c.X.ToFloat(), c.Y + 1.3f, c.Z.ToFloat()) * bs;
            int by = u.IndexOf(c.By), foe = u.IndexOf(c.Target), partner = c.Partner != 0 ? u.IndexOf(c.Partner) : -1;
            var team = by >= 0 ? UnitRenderer.TeamColors[u.Owner[by] & 7] : TeamGold;
            uint seed = Mix((uint)c.Tick * 2654435761u ^ (uint)c.By * 40503u ^ (uint)c.Kind * 977u);
            _fade = 1f;
            switch (c.Kind)
            {
                case ComboKind.ShieldCover: DrawCatch(in c, at, age, seed, by, foe, team); break;
                case ComboKind.SpearCheck: DrawCheck(in c, at, age, seed, by, foe); break;
                case ComboKind.CounterCharge: DrawCharge(age, by, foe, team); break;
                case ComboKind.Pincer: DrawPincer(in c, at, age, seed, by, partner, foe, team); break;
                case ComboKind.Finisher: DrawFinisher(in c, at, age, seed, by); break;
                case ComboKind.ChargeImpact: DrawImpact(in c, at, age, seed, by, foe, team); break; // CombatRenderer.Charges.cs
                case ComboKind.Trampled: DrawBowled(in c, at, age, seed, by, foe); break;
            }
            // The counter-charge's word stands over the rider they go for, with the spear check's.
            var wordAt = c.Kind == ComboKind.CounterCharge && foe >= 0 ? TeamAt(foe, 1.3f) : at;
            if (c.Kind != ComboKind.Trampled && words < MostWords && Say(in c, wordAt, age, words)) words++;
        }
        _fade = 1f;
        _teamPlaced.Clear();
        for (int k = words; k < _teamWords.Count; k++) _teamWords[k].Visible = false;
    }

    /// <summary>A soldier standing cover: the shield's bow on the ground before it, the bond back to its archer, a shield over the archer.</summary>
    private void DrawCover(int i, int a)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        var c = UnitRenderer.TeamColors[u.Owner[i] & 7].Lerp(TeamCover, 0.6f);
        Vector3 foot = TeamFoot(i), archer = TeamFoot(a);
        int s = u.IndexOf(u.CoverFrom[i]);
        var toward = s >= 0 ? Flat(TeamAt(s, 0f) - TeamAt(i, 0f)) : Flat(foot - archer);
        float beat = 0.5f + 0.5f * Mathf.Sin(_time * 5f + u.Id[i]);
        GroundArc(foot, toward, 1.25f * bs, With(c, 0.7f + 0.25f * beat), half: 0.36f, band: 0.24f, hot: 0.55f);
        GroundArc(foot, toward, 1.8f * bs, With(c, 0.25f + 0.25f * (1f - beat)), half: 0.3f, band: 0.12f, hot: 0.3f);
        // The bond: a faint thread and beads of light running from the guard back to the one it covers.
        Streak(archer, foot, 0.06f * bs, With(c, 0.22f), hot: 0.3f);
        for (int k = 0; k < 3; k++)
        {
            float f = (_time * 0.9f + k / 3f + u.Id[i] * 0.37f) % 1f;
            Glow(foot.Lerp(archer, f) + Vector3.Up * (0.08f * bs), 0.11f * bs, With(TeamCover, 0.8f * Mathf.Sin(Mathf.Pi * f)), hot: 0.9f);
        }
        Emblem(TeamAt(a, 3.3f) + Vector3.Up * (0.06f * bs * Mathf.Sin(_time * 3f + u.Id[a])), 0.3f * bs, With(c, 0.9f), rim: 0.09f, hot: 0.5f);
        Ring(archer, 0.75f * bs, With(c, 0.3f + 0.2f * beat), band: 0.14f, hot: 0.3f);
    }

    /// <summary>
    /// A spearman standing to the charge of the rider coming at it: a hedge of points of light set in the ground
    /// towards the rider, behind a bow of gold, tighter and brighter as the rider closes.
    /// </summary>
    private void DrawBraced(int i, int rider)
    {
        if (rider < 0) return;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        var foot = TeamFoot(i);
        var to = TeamFoot(rider) - foot;
        to.Y = 0;
        float dist = to.Length();
        if (dist < 0.05f) return;
        var dir = to / dist;
        var side = dir.Cross(Vector3.Up);
        // How near the rider is: 0 as it comes into the reach the spearman stands at, 1 on the point.
        float near = 1f - Math.Clamp(dist / (CombatSystem.BraceReach * bs), 0f, 1f);
        float pulse = 0.8f + 0.2f * Mathf.Sin(_time * (10f + 14f * near) + u.Id[i]);
        var gold = TeamGold.Lerp(TeamSpark, 0.35f * near);
        GroundArc(foot, dir, (1.15f - 0.2f * near) * bs, With(gold, (0.55f + 0.4f * near) * pulse), half: 0.2f, band: 0.2f, hot: 0.35f + 0.4f * near);
        for (int k = -1; k <= 1; k++)
        {
            var from = foot + side * (0.42f * k * bs) + dir * (0.45f * bs) + Vector3.Up * (0.12f * bs);
            var tip = from + (dir + side * (0.22f * k)).Normalized() * ((1.0f + 0.5f * near - 0.15f * Math.Abs(k)) * bs) + Vector3.Up * (0.55f * bs);
            Streak(from, tip, 0.075f * bs, With(gold, (0.6f + 0.35f * near) * pulse), hot: 0.5f + 0.4f * near);
        }
    }

    /// <summary>A foe set up and wide open: a sight on the ground closing on it as its time runs out, and stars round its head.</summary>
    private void DrawReeling(int i)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float left = Math.Clamp((u.Reeling[i] - _alpha) / CombatSystem.ReelTicks, 0f, 1f), shut = 1f - left;
        var foot = TeamFoot(i);
        float pulse = 0.78f + 0.22f * Mathf.Sin(_time * 16f + u.Id[i]);
        var c = TeamCrimson.Lerp(TeamGold, 0.3f + 0.4f * shut);
        Reticle(foot, Mathf.Lerp(2.3f, 1.25f, Ease(shut)) * bs, _time * 1.7f + u.Id[i], With(c, (0.75f + 0.25f * shut) * pulse * Mathf.Sqrt(Math.Min(1f, left * 5f))),
            band: 0.17f, open: 0.3f, hot: 0.45f + 0.35f * shut);
        Pool(foot, 1.3f * bs, With(TeamCrimson, (0.22f + 0.2f * shut) * Math.Min(1f, left * 5f)), hot: 0.15f);
        var head = TeamAt(i, 2.6f);
        for (int s = 0; s < 3; s++)
        {
            float ang = _time * 9f + s * Mathf.Tau / 3f + u.Id[i];
            var p = head + new Vector3(Mathf.Cos(ang) * 0.55f, 0.12f * Mathf.Sin(ang * 2f), Mathf.Sin(ang) * 0.55f) * bs;
            Glint(p, 0.24f * bs, With(TeamGold, 0.95f * Mathf.Sqrt(left)), turn: ang);
        }
    }

    /// <summary>A shot caught on the cover's shield.</summary>
    private void DrawCatch(in CombatSystem.ComboMove c, Vector3 at, float age, uint seed, int by, int foe, Color team)
    {
        float bs = ChunkMesher.BlockSize;
        var mid = by >= 0 ? TeamAt(by, 1.3f) : at;
        var toward = foe >= 0 ? Flat(TeamAt(foe, 1.3f) - mid) : new Vector3(Mathf.Cos(seed), 0, Mathf.Sin(seed));
        var face = mid + toward * (0.5f * bs);
        var foot = OnGround(mid, c.Y);
        var col = team.Lerp(TeamCover, 0.6f);
        if (age < 12f)
        {
            float f = age / 12f, g = 1f - f;
            // The shield thrown off the guard's arm in light, swelling towards the shooter.
            Emblem(face + toward * (0.6f * f * bs) + Vector3.Up * (0.2f * f * bs), (0.6f + 0.9f * Ease(f)) * bs, With(col.Lerp(TeamSpark, g * g), g), rim: 0.09f, hot: 0.4f + 0.5f * g);
            // Ripples running out over the ground ahead of it.
            GroundArc(foot, toward, (1.1f + 2.4f * Ease(f)) * bs, With(TeamSpark.Lerp(col, f), 0.95f * g), half: 0.3f, band: 0.13f, hot: 0.7f);
            if (age > 2.5f)
            {
                float f2 = (age - 2.5f) / 9.5f;
                GroundArc(foot, toward, (1.1f + 1.9f * Ease(f2)) * bs, With(col, 0.6f * (1f - f2)), half: 0.26f, band: 0.1f, hot: 0.4f);
            }
            if (age < 3f) Lamp(face, TeamCover, 1.8f * (1f - age / 3f), 5f * bs);
        }
        if (foe >= 0) Sparks(TeamAt(foe, 1.3f), mid, age, seed);
        // The shot broken on it: splinters thrown back and left lying.
        const float Lies = 30f;
        if (age < Lies)
        {
            var fx = new Fx { Ground = GroundAt(face.X, face.Z, c.Y), Level = c.Y };
            _fade = Math.Clamp((Lies - age) / 6f, 0f, 1f);
            Chips(face, toward, age / Simulation.TicksPerSecond, seed, N(5), 2.4f, 0.035f, in fx, Shaft, Arrow, thin: 0.4f);
            _fade = 1f;
        }
    }

    /// <summary>A rider's charge taken on the point of a spear.</summary>
    private void DrawCheck(in CombatSystem.ComboMove c, Vector3 at, float age, uint seed, int by, int foe)
    {
        float bs = ChunkMesher.BlockSize, t = age / Simulation.TicksPerSecond;
        float f = age / CombatSystem.ComboShownTicks, fade = 1f - f;
        var spear = by >= 0 ? TeamAt(by, 1.3f) : at;
        var rider = foe >= 0 ? TeamAt(foe, 1.5f) : spear + new Vector3(Mathf.Cos(seed), 0, Mathf.Sin(seed)) * (1.5f * bs);
        var dir = Flat(rider - spear);
        var point = spear.Lerp(rider, 0.6f);
        var ground = OnGround(point, c.Y);
        if (age < 9f)
        {
            float g = 1f - age / 9f;
            // An eight-pointed star where the point met the charge.
            Glint(point, (1.0f + 1.5f * (1f - g)) * bs, With(TeamSpark, g), turn: 0f);
            Glint(point, (0.7f + 1.0f * (1f - g)) * bs, With(TeamGold, g), turn: Mathf.Pi / 4f);
            Glow(point, (0.4f + 0.5f * (1f - g)) * bs, With(Colors.White, g * g), hot: 1f, falloff: 1.4f);
            if (age < 4f) Lamp(point, TeamSpark, 3.5f * (1f - age / 4f), 9f * bs);
            // The lance: light driven from behind the spearman through the rider and out beyond.
            float reach = Math.Min(1f, (age + 1f) / 3f);
            var tail = spear - dir * (1.4f * bs);
            Streak(tail, tail.Lerp(rider + dir * (2.8f * bs), reach), (0.12f + 0.16f * g) * bs, With(TeamSpark.Lerp(TeamGold, 1f - g), g), hot: 0.95f, body: 0.3f);
        }
        Shards(point, t, seed, N(14), 7.5f * bs, 0.055f * bs, TeamSpark.Lerp(TeamGold, 0.4f), 0.55f, fall: 5f);
        Ring(ground, (0.5f + 3.6f * Ease(f)) * bs, With(TeamSpark, 0.9f * fade * fade), band: 0.07f, hot: 0.6f, body: 0.5f);
        DustRing(ground, (0.4f + 2.8f * Ease(f)) * bs, With(DustTan, 0.55f * fade * fade), band: 0.4f);
        // The ground cracking under the rider, away from the spear.
        var under = OnGround(rider, c.Y);
        float grown = Math.Min(1f, age / 3f), dark = Math.Min(1f, (CombatSystem.ComboShownTicks - age) / 12f);
        int n = N(7);
        for (int k = 0; k < n; k++)
        {
            float turn = ((k + 0.5f) / n - 0.5f) * 2.4f + (Rand(seed, k) - 0.5f) * 0.3f;
            float cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
            var way = new Vector3(dir.X * cs - dir.Z * sn, 0, dir.X * sn + dir.Z * cs);
            var side = way.Cross(Vector3.Up);
            float len = (1.0f + 1.7f * Rand(seed, k + 20)) * bs * grown;
            var knee = under + way * (len * 0.5f) + side * ((Rand(seed, k + 40) - 0.5f) * 0.5f * bs * grown);
            var end = under + way * len;
            StreakOn(_puffs, knee, under, 0.26f * bs, With(Soot, 0.9f * dark), 0f);
            StreakOn(_puffs, end, knee, 0.17f * bs, With(Soot, 0.85f * dark), 0f);
            // Hot at first, where the shock went through it.
            if (age < 14f)
            {
                var glow = With(TeamGold.Lerp(TeamCrimson, age / 14f), 0.9f * (1f - age / 14f));
                Streak(knee, under, 0.1f * bs, glow, hot: 0.8f);
                Streak(end, knee, 0.07f * bs, glow, hot: 0.6f);
            }
        }
        for (int k = 0; k < N(6); k++)
        {
            float r = Rand(seed, k + 60), turn = Rand(seed, k + 70) * Mathf.Tau;
            var p = under + new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * ((0.3f + 0.9f * r) * (0.5f + f) * bs) + Vector3.Up * ((0.2f + 1.3f * f * r) * bs);
            Puff(p, (0.3f + 0.55f * f) * bs, With(DustTan, 0.5f * fade * fade), r);
        }
    }

    /// <summary>A soldier going in to finish the checked rider: a flare over it, and arrowheads racing over the ground to its mark.</summary>
    private void DrawCharge(float age, int by, int foe, Color team)
    {
        if (by < 0) return;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float fade = 1f - age / CombatSystem.ComboShownTicks;
        var gold = TeamGold.Lerp(team, 0.25f);
        var foot = TeamFoot(by);
        if (age < 12f)
        {
            float g = 1f - age / 12f;
            Glint(TeamAt(by, 3.0f), (0.5f + 0.6f * (1f - g)) * bs, With(TeamGold, g), turn: age * 0.15f);
            Ring(foot, (0.5f + 2.0f * (1f - g)) * bs, With(gold, 0.85f * g), band: 0.12f, hot: 0.5f);
        }
        // The wind of its going, while it moves.
        var vel = new Vector3((u.X[by] - u.PrevX[by]).ToFloat(), 0, (u.Z[by] - u.PrevZ[by]).ToFloat());
        if (vel.LengthSquared() > 0.0004f)
        {
            var back = -vel.Normalized();
            var side = back.Cross(Vector3.Up);
            var chest = TeamAt(by, 1.2f);
            for (int k = -1; k <= 1; k++)
            {
                var off = side * (0.38f * k * bs) + Vector3.Up * ((0.25f - 0.2f * Math.Abs(k)) * bs);
                Streak(chest + off + back * ((1.5f + 0.5f * Math.Abs(k)) * bs), chest + off + back * (0.3f * bs), 0.07f * bs, With(gold, 0.6f * fade), hot: 0.6f);
            }
        }
        if (foe < 0) return;
        var to = TeamFoot(foe);
        var along = to - foot;
        along.Y = 0;
        float dist = along.Length();
        if (dist < 0.8f * bs) return;
        var dir = along / dist;
        int n = Math.Clamp((int)(dist / (1.0f * bs)), 2, 8);
        for (int k = 0; k < n; k++)
        {
            float ph = (k / (float)n + _time * 1.6f) % 1f;
            var p = foot + dir * (dist * ph);
            p.Y = Mathf.Lerp(foot.Y, to.Y, ph);
            Arrowmark(p, dir, 0.62f * bs, With(gold, 0.95f * fade * Mathf.Sin(Mathf.Pi * ph)), thick: 0.26f, hot: 0.3f);
        }
    }

    /// <summary>A foe caught between two soldiers: jaws of light closing on it from both, snapping shut.</summary>
    private void DrawPincer(in CombatSystem.ComboMove c, Vector3 at, float age, uint seed, int by, int partner, int foe, Color team)
    {
        const float Snap = 3f;
        float bs = ChunkMesher.BlockSize;
        var mid = foe >= 0 ? TeamAt(foe, 1.3f) : at;
        var ground = OnGround(mid, c.Y);
        var one = by >= 0 ? Flat(TeamAt(by, 1.3f) - mid) : new Vector3(Mathf.Cos(seed), 0, Mathf.Sin(seed));
        var two = partner >= 0 ? Flat(TeamAt(partner, 1.3f) - mid) : -one;
        if (one.Dot(two) > 0.2f) two = -one;
        float shut = Math.Min(1f, age / Snap), after = age - Snap;
        float radius = Mathf.Lerp(2.7f, 1.0f, shut * shut) * bs;
        float hold = after < 0 ? 1f : Math.Max(0f, 1f - after / 16f);
        var col = after < 0 ? team.Lerp(TeamSpark, 0.3f) : TeamSpark.Lerp(team, Math.Min(1f, after / 10f));
        float hot = after < 0 ? 0.5f : 0.95f * hold;
        GroundArc(ground, one, radius, With(col, 0.95f * hold), half: 0.44f, band: 0.3f, hot: hot);
        GroundArc(ground, two, radius, With(col, 0.95f * hold), half: 0.44f, band: 0.3f, hot: hot);
        if (age < Snap + 6f)
        {
            float g = 1f - age / (Snap + 6f);
            if (by >= 0) Streak(TeamAt(by, 1.3f), TeamAt(by, 1.3f).Lerp(mid, shut), 0.1f * bs, With(col, 0.75f * g), hot: 0.8f);
            if (partner >= 0) Streak(TeamAt(partner, 1.3f), TeamAt(partner, 1.3f).Lerp(mid, shut), 0.1f * bs, With(col, 0.75f * g), hot: 0.8f);
        }
        if (after < 0) return;
        if (after < 3f) Lamp(mid, team.Lerp(TeamSpark, 0.5f), 2.4f * (1f - after / 3f), 6f * bs);
        if (after < 8f)
        {
            float g = 1f - after / 8f;
            Glint(mid, (0.5f + 1.0f * (1f - g)) * bs, With(TeamSpark, g), turn: seed % 6);
            Halo(mid, (0.3f + 1.5f * (1f - g)) * bs, With(col, 0.9f * g), band: 0.12f);
        }
        Shards(mid, after / Simulation.TicksPerSecond, seed, N(10), 6f * bs, 0.05f * bs, TeamSpark.Lerp(team, 0.4f), 0.45f, fall: 5f);
    }

    /// <summary>The blow that finishes a reeling foe, drawn by who struck it; one that kills leaves a pillar of light.</summary>
    private void DrawFinisher(in CombatSystem.ComboMove c, Vector3 at, float age, uint seed, int by)
    {
        float bs = ChunkMesher.BlockSize, t = age / Simulation.TicksPerSecond;
        float f = age / CombatSystem.ComboShownTicks, fade = 1f - f;
        float big = c.Killed ? 1.3f : 1f;
        var how = _teamFinish.TryGetValue((c.Tick, c.By), out var kept) ? kept.How : FinishOf(by);
        var ground = OnGround(at, c.Y);
        var dir = by >= 0 ? Flat(at - TeamAt(by, 1.3f)) : new Vector3(Mathf.Cos(seed), 0, Mathf.Sin(seed));
        switch (how)
        {
            case Finish.Cross:
                // Two sweeps of the blade crossing on the foe, one after the other.
                for (int k = 0; k < 2; k++)
                {
                    float a0 = age - k * 2.5f;
                    if (a0 < 0 || a0 >= 14f) continue;
                    float g = 1f - a0 / 14f;
                    float turn = (k == 0 ? 0.25f : 0.75f) * Mathf.Pi + (Rand(seed, 7 + k) - 0.5f) * 0.35f;
                    float radius = 1.8f * big * bs;
                    // The crescent's middle passes through the foe: its centre stands back from it.
                    var off = (_right * Mathf.Cos(turn) + _up * Mathf.Sin(turn)) * (0.86f * radius);
                    Sweep(at - off, radius, turn, With(TeamSpark.Lerp(k == 0 ? TeamGold : TeamCrimson, 1f - g), g), half: 0.2f + 0.17f * Math.Min(1f, a0 / 2f), wide: 0.3f, hot: 0.9f * g);
                }
                break;
            case Finish.RunThrough:
                if (age < 12f)
                {
                    float g = 1f - age / 12f;
                    float reach = Math.Min(1f, (age + 1f) / 2.5f);
                    var tail = at - dir * (3.4f * bs);
                    var head = tail.Lerp(at + dir * (3.6f * bs), reach);
                    Streak(tail, head, (0.14f + 0.2f * g) * big * bs, With(TeamSpark.Lerp(TeamGold, 1f - g), g), hot: 0.95f, body: 0.35f);
                    var side = dir.Cross(Vector3.Up);
                    for (int k = -1; k <= 1; k += 2)
                        Streak(tail + side * (0.55f * k * bs), head + side * (0.55f * k * bs) - dir * (1.0f * bs), 0.08f * bs, With(TeamGold, 0.75f * g), hot: 0.7f);
                    Glint(at, (0.6f + 0.9f * (1f - g)) * big * bs, With(TeamSpark, g), turn: 0.4f);
                }
                break;
            case Finish.Bullseye:
                if (age < 12f)
                {
                    float g = 1f - age / 12f, shut = Math.Min(1f, age / 3f);
                    var from = by >= 0 ? TeamAt(by, 1.6f) : at - dir * (6f * bs);
                    Streak(from, at, 0.1f * bs, With(TeamSpark, 0.85f * g * g), hot: 0.9f);
                    // The sight snapping shut on the mark.
                    Reticle(ground, Mathf.Lerp(1.9f, 0.55f, Ease(shut)) * big * bs, age * 0.2f, With(TeamGold.Lerp(TeamSpark, shut), g), band: 0.2f, open: 0.2f, hot: 0.85f);
                    Glint(at, (0.5f + 0.8f * shut) * big * bs, With(TeamSpark, g), turn: 0f);
                    Glint(at, (0.35f + 0.55f * shut) * big * bs, With(TeamGold, g), turn: Mathf.Pi / 4f);
                }
                break;
            default:
                // Light drawn in to the foe, then thrown out in a star of many points.
                if (age < 3f)
                    Halo(at, (2.0f - 1.6f * age / 3f) * big * bs, With(Arcane.Lerp(TeamSpark, age / 3f), 0.9f), band: 0.16f);
                else if (age < 15f)
                {
                    float k = (age - 3f) / 12f, g = 1f - k;
                    for (int j = 0; j < 3; j++)
                        Glint(at, (0.5f + (1.0f + 0.5f * j) * Ease(k)) * big * bs, With(j == 0 ? TeamSpark : j == 1 ? Arcane : TeamCrimson, g), turn: j * Mathf.Pi / 6f + k * 0.5f);
                    Halo(at, (0.4f + 2.6f * Ease(k)) * big * bs, With(Arcane, 0.8f * g), band: 0.1f);
                }
                break;
        }
        if (age < 5f) Lamp(at, TeamCrimson.Lerp(TeamGold, 0.45f), 3.5f * big * (1f - age / 5f), 9f * bs);
        Glow(at, (0.6f + 1.4f * f) * big * bs, With(TeamGold.Lerp(TeamCrimson, Math.Min(1f, f * 2f)), 0.9f * fade * fade), hot: 0.8f, body: 0.3f);
        if (age < 14f) Halo(at, (0.4f + 2.2f * age / 14f) * big * bs, With(TeamSpark, 0.9f * (1f - age / 14f)), band: 0.1f);
        Ring(ground, (0.5f + 3.4f * Ease(f)) * big * bs, With(TeamCrimson, 0.85f * fade), band: 0.08f, hot: 0.6f, body: 0.5f);
        Shards(at, t, seed, N(c.Killed ? 16 : 9), 7f * big * bs, 0.055f * bs, TeamGold, 0.6f, fall: 5f);
        if (!c.Killed) return;
        // Where it fell: a pillar of red-gold light, embers going up, and the sight that was on it flying apart.
        float rise = Ease(age / 4f), hold = age < 22f ? 1f : Math.Max(0f, 1f - (age - 22f) / 18f);
        var top = ground + Vector3.Up * (8f * rise * bs);
        Streak(top, ground, 1.0f * bs, With(TeamCrimson.Lerp(TeamGold, 0.3f), 0.5f * hold), hot: 0.3f, body: 0.25f);
        Streak(top, ground, 0.34f * bs, With(TeamGold, 0.9f * hold), hot: 0.9f);
        Pool(ground, 1.6f * bs, With(TeamCrimson.Lerp(TeamGold, 0.4f), 0.65f * hold), hot: 0.4f);
        Motes(ground + Vector3.Up * (0.3f * bs), t, seed + 5, N(14), 0.9f * bs, 0.09f * bs, With(Ember, 0.9f), 1.9f, rise: 1.2f);
        DustRing(ground, (0.5f + 3.0f * Ease(f)) * bs, With(DuelAsh, 0.5f * fade * fade), band: 0.4f);
        if (age < 16f)
        {
            float k = age / 16f;
            for (int j = 0; j < 4; j++)
            {
                float turn = j * Mathf.Tau / 4f + seed % 7;
                GroundArc(ground, new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)), (0.9f + 2.8f * Ease(k)) * bs, With(TeamCrimson.Lerp(TeamGold, 0.4f), 0.95f * (1f - k)),
                    half: 0.16f * (1f - 0.5f * k), band: 0.18f * (1f - 0.6f * k), hot: 0.6f);
            }
        }
    }

    /// <summary>The word over combo c, popping up, rising and fading; false if this one gets none (a cover said its word lately, or it is far off).</summary>
    private bool Say(in CombatSystem.ComboMove c, Vector3 at, float age, int slot)
    {
        // One word for all who go in for the same rider; a cover catching shot after shot says so once in a while.
        var key = (c.Kind == ComboKind.CounterCharge ? c.Target : c.By, c.Kind);
        if (_teamSaid.Count > 512) _teamSaid.Clear();
        if (!_teamSaid.TryGetValue(key, out var said) || c.Tick - said.Tick >= 3 * Simulation.TicksPerSecond || c.Tick < said.Tick)
            _teamSaid[key] = said = (c.Tick, c.By);
        if (said != (c.Tick, c.By)) return false;
        if (_eye.DistanceSquaredTo(at) > 70f * 70f) return false;
        // Its place among the words round it: the lowest that no word near it has.
        var mine = (c.Tick, c.By, c.Kind);
        float wx = at.X / ChunkMesher.BlockSize, wz = at.Z / ChunkMesher.BlockSize;
        if (!_teamLane.TryGetValue(mine, out var place))
        {
            // The words of one fight stand in one column, over the first of them.
            var anchor = at;
            bool found = false;
            foreach (var w in _teamPlaced)
                if (!found && (w.X - wx) * (w.X - wx) + (w.Z - wz) * (w.Z - wz) < 5f * 5f)
                    (anchor, found) = (w.Anchor, true);
            int free;
            for (free = 0; free < MostLanes; free++)
            {
                bool taken = false;
                foreach (var w in _teamPlaced)
                    taken |= w.Lane == free && (w.X - wx) * (w.X - wx) + (w.Z - wz) * (w.Z - wz) < 5f * 5f;
                if (!taken) break;
            }
            _teamLane[mine] = place = (free, anchor);
        }
        int lane = place.Lane;
        // A crowd of words: only a finisher still gets its own, over the rest.
        if (lane >= MostLanes && c.Kind != ComboKind.Finisher) return false;
        _teamPlaced.Add((wx, wz, lane, place.Anchor));
        int run = 1;
        var how = Finish.Cross;
        if (c.Kind == ComboKind.Finisher && _teamFinish.TryGetValue((c.Tick, c.By), out var kept)) (run, how) = kept;
        string text = c.Kind switch
        {
            ComboKind.ShieldCover => "Covered!",
            ComboKind.SpearCheck => "Checked!",
            ComboKind.CounterCharge => "Counter-charge!",
            ComboKind.Pincer => "Pincer!",
            ComboKind.ChargeImpact => c.Killed ? "Ridden down!" : "Charge!",
            _ => how switch
            {
                Finish.RunThrough => c.Killed ? "Ridden down!" : "Run through!",
                Finish.Bullseye => "Bullseye!",
                Finish.Blast => c.Killed ? "Blasted!" : "Finisher!",
                _ => c.Killed ? "Finished!" : "Finisher!",
            },
        };
        if (run >= 2) text = text.TrimEnd('!') + " x" + run + "!";
        var colour = c.Kind switch
        {
            ComboKind.ShieldCover => TeamCover,
            ComboKind.SpearCheck => TeamSpark,
            ComboKind.CounterCharge => TeamGold,
            ComboKind.Pincer => new Color(1f, 0.62f, 0.3f),
            ComboKind.ChargeImpact => new Color(1f, 0.86f, 0.55f),
            _ => run >= 3 ? TeamGold : new Color(1f, 0.35f, 0.25f),
        };
        if (slot == _teamWords.Count)
        {
            var made = new Label3D
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                PixelSize = 0.009f * ChunkMesher.BlockSize,
                FontSize = 44,
                OutlineSize = 12,
                NoDepthTest = true,
                OutlineModulate = new Color(0.08f, 0.05f, 0.03f, 0.9f),
            };
            AddChild(made);
            _teamWords.Add(made);
        }
        float f = Math.Clamp(age / CombatSystem.ComboShownTicks, 0f, 1f);
        // Pops up past its size, settles, then rises and fades.
        float pop = age < 2f ? Mathf.Lerp(0.4f, 1.45f, age / 2f) : age < 5f ? Mathf.Lerp(1.45f, 1f, (age - 2f) / 3f) : 1f;
        float size = c.Kind == ComboKind.Finisher ? 1.25f + Math.Min(0.5f, 0.12f * (run - 1)) : 1f;
        var label = _teamWords[slot];
        label.Visible = !Plain;
        label.Text = text;
        label.Scale = Vector3.One * (pop * size);
        label.Modulate = With(colour, 1f - f * f);
        label.OutlineModulate = new Color(0.08f, 0.05f, 0.03f, 0.9f * (1f - f * f));
        label.Position = place.Anchor + Vector3.Up * ((1.7f + 0.9f * lane + 0.7f * f) * ChunkMesher.BlockSize);
        return true;
    }
}
