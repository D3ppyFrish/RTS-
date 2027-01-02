using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// A boss brought down (a unit with <c>"boss"</c> in data/units.json: the stone giant, the dragon, the hydra, the cave
/// wyrm, the warlord and the colossi): drawn only, the rules have already done with it.
/// <list type="bullet">
/// <item><b>Death throes</b>: struck its death blow, it reels from it for <see cref="BossFall.Reel"/> seconds, shuddering,
/// before it goes (a colossus does not: the core's fall is timed from its death, CombatSystem.Colossi.cs).</item>
/// <item><b>A heavy fall</b>: it goes over at its own pace (<see cref="FallSpeed"/>), far slower than a man; a dragon shot
/// down out of the air plummets first.</item>
/// <item><b>The ground answers</b> as it lands (CombatRenderer.BossFalls.cs draws the dust, the debris and the shock, and
/// jolts the camera if the Camera shake option is on): everyone near is rocked away from it as the shock passes under
/// them, those closest lifted off their feet.</item>
/// <item><b>Brought down together</b>: those fighting it when it died all raise their weapons over it, not only the one
/// that struck the last blow; once it is down its foes round it who are not in another fight cheer.</item>
/// <item>It lies longer than the common dead (<see cref="BossFall.Stay"/>), and sinks deeper as it goes.</item>
/// </list>
/// Nothing here stops the match or holds the camera; it changes nothing in the simulation.
/// </summary>
public partial class UnitRenderer
{
    /// <summary>What a boss is made of, for what its fall throws up (CombatRenderer.BossFalls.cs).</summary>
    public enum FallKind { Earth, Stone, Iron, Fire, Swamp, Crystal, Bone, Wood, Shadow }

    /// <summary>A boss falling or lying where it fell.</summary>
    public sealed class BossFall
    {
        internal Corpse Corpse = null!;
        public FallKind Kind;
        /// <summary>How big it is (blocks): about half its length lying down.</summary>
        public float Size;
        /// <summary>Where its feet were and the ground there (blocks), and the way it goes over (a unit length).</summary>
        public float X, Ground, Z, DirX, DirZ;
        /// <summary>A colossus: the core's fall draws its own dust (CombatRenderer.Colossi.cs).</summary>
        public bool Colossus;
        /// <summary>Who was fighting it as it died (unit ids), and the side it was on.</summary>
        public int[] Fighters = Array.Empty<int>();
        public int Owner;
        /// <summary>The camera has been jolted for its landing.</summary>
        public bool Jolted;
        public int Id => Corpse.Death.Id;
        public int Def => Corpse.Death.Def;
        public float Reel => Corpse.Reel;
        public float Stay => Corpse.Stay;
        /// <summary>Seconds after its death blow that it lands.</summary>
        public float Lands => Corpse.Reel + Math.Max(Down / Corpse.Slow, Corpse.Drop > 0f ? Mathf.Sqrt(2f * Corpse.Drop / 19.6f) : 0f);
        /// <summary>The middle of it lying down (blocks).</summary>
        public float MidX => X + DirX * Size * 0.8f;
        public float MidZ => Z + DirZ * Size * 0.8f;
    }

    /// <summary>Seconds a man takes from the blow to lying on the ground.</summary>
    private const float Down = DetailedUnits.StaggerSeconds + DetailedUnits.FallSeconds;
    /// <summary>Seconds a boss reels from its death blow before it goes over.</summary>
    public const float BossReel = 0.55f;
    /// <summary>Seconds a boss lies where it fell before it sinks away.</summary>
    public const float BossStays = 12f;
    /// <summary>How fast the shock of its landing goes out over the ground (blocks a second), and for how long it rocks those it passes (seconds).</summary>
    private const float ShockSpeed = 14f, ShockSeconds = 0.45f;
    /// <summary>Seconds its foes round it cheer once it is down.</summary>
    private const float CheerSeconds = 3.5f;

    private readonly List<BossFall> _bossFalls = new();

    /// <summary>The bosses falling or lying dead now.</summary>
    public IReadOnlyList<BossFall> BossFalls => _bossFalls;

    /// <summary>Seconds since <paramref name="f"/>'s death blow, as drawn.</summary>
    public float SinceFall(BossFall f, float alpha) => SinceDeath(f.Corpse.Death, alpha);

    /// <summary>For <c>print</c>: bosses brought down so far, and how often (units by frames) the living were drawn rocked by one landing and cheering one.</summary>
    public int BossesFelled { get; private set; }
    public int BossRocked { get; private set; }
    public int BossCheered { get; private set; }
    private int _rocked, _cheered;

    /// <summary>How fast a boss goes over against a man (1), by what it is: the heavier, the slower.</summary>
    private static float FallSpeed(string id) => id switch
    {
        "stone_giant" => 0.4f,
        "dragon" or "hydra" or "cave_wyrm" => 0.5f,
        "warlord" => 0.65f,
        _ => 0.55f,
    };

    /// <summary>What a boss is made of, by its id.</summary>
    private static FallKind KindOf(string id) => id switch
    {
        "stone_giant" or "rune_golem" => FallKind.Stone,
        "iron_colossus" => FallKind.Iron,
        "dragon" => FallKind.Fire,
        "hydra" or "swamp_leviathan" => FallKind.Swamp,
        "cave_wyrm" or "brood_mother" => FallKind.Crystal,
        "bone_colossus" => FallKind.Bone,
        "elder_treant" or "erlking" => FallKind.Wood,
        "shadow_oni" => FallKind.Shadow,
        _ => FallKind.Earth,
    };

    /// <summary>How big a boss is (blocks; see <see cref="BossFall.Size"/>).</summary>
    private static float SizeOf(UnitDef def) => def.Colossus is { } c ? c.FallLength * 0.5f : def.Id switch
    {
        "stone_giant" => 3f,
        "dragon" => 3.4f,
        "hydra" or "cave_wyrm" => 3f,
        "warlord" => 1.5f,
        _ => 2f,
    };

    /// <summary>
    /// A boss just struck dead (its corpse made, after <see cref="Topple"/> for a colossus): it reels and goes over at its
    /// own pace, and who was fighting it is noted.
    /// </summary>
    private void FellBoss(Corpse c, UnitDef def)
    {
        var u = _sim.Units;
        var d = c.Death;
        bool colossus = def.Colossus != null;
        if (!colossus)
        {
            c.Reel = BossReel;
            c.Slow = FallSpeed(def.Id);
            (c.PushX, c.PushZ) = (c.PushX * 0.4f, c.PushZ * 0.4f); // too heavy to be thrown back far
            c.Hop = 0f;
        }
        float size = SizeOf(def);
        c.Stay = BossStays;
        c.Sink = 1.2f + size;
        // The way it goes over: away from the blow, or (a colossus) the way the core says.
        float dx = c.PushX, dz = c.PushZ;
        foreach (var t in _sim.Combat.Topplings)
            if (t.Id == d.Id) (dx, dz) = (t.Dx.ToFloat(), t.Dz.ToFloat());
        float len = Mathf.Sqrt(dx * dx + dz * dz);
        if (len < 1e-4f) (dx, dz, len) = (Mathf.Sin(c.Yaw), Mathf.Cos(c.Yaw), 1f);
        // Those fighting it: its foes whose mark it was, and those close round it.
        var fighters = new List<int>();
        float reach = size + 4f, close = size + 2.5f, x = d.X.ToFloat(), z = d.Z.ToFloat();
        var defs = _sim.Content.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || defs[u.Def[i]].Machine || defs[u.Def[i]].IsBoat || !_sim.Truces.Hostile(u.Owner[i], d.Owner)) continue;
            float ox = u.X[i].ToFloat() - x, oz = u.Z[i].ToFloat() - z, far = ox * ox + oz * oz;
            if (far <= close * close || (u.Target[i] == d.Id && far <= reach * reach)) fighters.Add(u.Id[i]);
        }
        if (d.Killer != 0 && !fighters.Contains(d.Killer)) fighters.Add(d.Killer);
        _bossFalls.Add(new BossFall
        {
            Corpse = c,
            Kind = KindOf(def.Id),
            Size = size,
            X = c.X,
            Z = c.Z,
            Ground = c.Y - c.Drop,
            DirX = dx / len,
            DirZ = dz / len,
            Colossus = colossus,
            Fighters = fighters.ToArray(),
            Owner = d.Owner,
        });
        BossesFelled++;
    }

    /// <summary>Forgets the bosses whose bodies have sunk away (or all of them, the match played back from the start).</summary>
    private void ForgetBossFalls(float alpha, bool all)
    {
        if (all) _bossFalls.Clear();
        else _bossFalls.RemoveAll(f => SinceFall(f, alpha) > f.Stay + SinkSeconds);
        BossRocked += _rocked;
        BossCheered += _cheered;
        _rocked = _cheered = 0;
        // Those fighting a boss as it died hold their weapons up over it, as the one who struck the last blow does.
        foreach (var f in _bossFalls)
        {
            float fl = Flourishing(SinceFall(f, alpha) - f.Reel * 0.5f);
            if (fl <= 0f) continue;
            foreach (int id in f.Fighters)
                if (!_flourishes.TryGetValue(id, out float had) || had < fl) _flourishes[id] = fl;
        }
    }

    /// <summary>
    /// How a living unit at (x, z) (blocks) is moved by the bosses coming down round it this frame: rocked away from where
    /// one lands as the shock goes under it (into <see cref="_flinches"/>, and lifted by <paramref name="y"/>), and, a foe
    /// of the boss not in a fight, cheering (<paramref name="cheer"/>, lifted as it jumps).
    /// </summary>
    /// <summary>The falls whose shock or cheering is going on this frame (see <see cref="FindLiveFalls"/>).</summary>
    private readonly List<BossFall> _liveFalls = new();

    /// <summary>
    /// Once a frame, before the units: the falls still shaking the ground or being cheered. A fall lies there long after
    /// that, and every unit looking at every one of them was a cost for nothing.
    /// </summary>
    private void FindLiveFalls(float alpha)
    {
        _liveFalls.Clear();
        foreach (var f in _bossFalls)
        {
            float age = SinceFall(f, alpha) - f.Lands;
            if (age >= -0.1f && age <= CheerSeconds + 0.6f) _liveFalls.Add(f);
        }
    }

    private void BossAftermath(int i, int id, float x, float z, float fight, float alpha, ref float y, ref float cheer)
    {
        var u = _sim.Units;
        int owner = u.Owner[i];
        foreach (var f in _liveFalls)
        {
            float age = SinceFall(f, alpha) - f.Lands;
            if (age < -0.1f || age > CheerSeconds + 0.6f) continue;
            float ox = x - f.MidX, oz = z - f.MidZ;
            float far = Mathf.Sqrt(ox * ox + oz * oz), reach = f.Size * 2.8f + 2f;
            // The shock: it gets here a moment after the landing, the further off the later.
            float hit = age - far / ShockSpeed;
            if (far < reach && hit > 0f && hit < ShockSeconds && f.Id != id)
            {
                float near = 1f - far / reach;
                float k = Envelope(hit, ShockSeconds) * (0.45f + 0.55f * near);
                y += 0.35f * near * near * Mathf.Sin(Mathf.Pi * Math.Min(1f, hit / 0.3f));
                float nx = far > 1e-3f ? ox / far : 0f, nz = far > 1e-3f ? oz / far : 0f;
                if (!_flinches.TryGetValue(id, out var had) || had.F < k) _flinches[id] = (k, nx, nz);
                _rocked++;
            }
            // Its foes round it, not in a fight: arms up, now and then a jump, each starting in its own time.
            float start = 0.3f + 0.5f * ((((uint)id * 2654435761u) >> 24) / 255f);
            float cheering = age - start;
            if (cheering > 0f && cheering < CheerSeconds && (fight < 0.2f || Array.IndexOf(f.Fighters, id) >= 0) && far < f.Size + 12f && _sim.Truces.Hostile(owner, f.Owner))
            {
                float fade = Math.Min(1f, cheering / 0.25f) * Math.Min(1f, (CheerSeconds - cheering) / 0.6f);
                float beat = cheering * 9f + (id & 7);
                cheer = Math.Max(cheer, fade * (0.6f + 0.4f * Mathf.Sin(beat)));
                if (((id >> 2) & 1) == 0) y += 0.25f * fade * Mathf.Max(0f, Mathf.Sin(beat * 0.5f));
                _cheered++;
            }
        }
    }

    /// <summary>
    /// A boss in its death throes, <paramref name="t"/> seconds after its death blow: shuddering where it stands, rocked
    /// back the way the blow went (its own frame: x to its right, z ahead), first hard, then weaker as its legs go.
    /// </summary>
    private static void Throes(Corpse c, float t, ref DetailedUnits.Motion mo, ref float yaw)
    {
        if (c.Reel <= 0f || c.Stumbles || t <= 0f || t >= c.Reel + 0.15f) return;
        float f = t / c.Reel;
        float shudder = (0.55f + 0.45f * Mathf.Sin(t * 26f)) * (1f - 0.5f * f) * Mathf.SmoothStep(0f, 0.06f, t) * (1f - Mathf.SmoothStep(1f, 1.25f, f));
        float s = Mathf.Sin(c.Yaw), co = Mathf.Cos(c.Yaw);
        float px = c.PushX, pz = c.PushZ, pl = Mathf.Sqrt(px * px + pz * pz);
        (px, pz) = pl > 1e-4f ? (px / pl, pz / pl) : (-s, -co);
        mo.Flinch = shudder;
        (mo.FlinchX, mo.FlinchZ) = (px * co - pz * s, px * s + pz * co);
        yaw += Mathf.Sin(t * 17f) * 0.1f * (1f - f);
    }
}
