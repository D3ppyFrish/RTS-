using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The warlord (a lair with <see cref="LairDef.Warlord"/>; see "The warlord" in docs/rules.md): a named raider chief in a
/// war camp out in the wilds, its pack himself alone, who musters a warband and hunts one player at a time.
/// <list type="bullet">
/// <item>He rises with the map (as the barrows' dead, see <see cref="Lair.Unrisen"/>), bearing his relic, with half his
/// first warband. One of the data's <see cref="WarlordDef.Chiefs"/> is picked by the map's seed: his name, his temper,
/// what he goes after on a hunt (<see cref="WarlordChief.Prey"/>) and what he says (<see cref="GameEventKind.WarlordTaunt"/>).</item>
/// <item>At his camp (<see cref="WarlordState.Mustering"/>) a recruit joins every <see cref="WarlordDef.MusterTicks"/>
/// while the camp stands, up to <see cref="WarbandCap"/>: the plain axe, or once his warband has learned what beats it,
/// mostly the ones trained against that (<see cref="WarlordDef.Against"/>). He and his warband heal there.</item>
/// <item>From <see cref="WarlordDef.FirstTicks"/>, and <see cref="WarlordDef.RestTicks"/> after each hunt, with at least
/// <see cref="WarlordDef.Band"/> of his warband (or all he has once the camp is down), he hunts his rival
/// (<see cref="WarlordState.Hunting"/>): the player whose storage is nearest the camp at first, after that whoever hurt him
/// last when he got away. He goes after his prey, attack-moving, his warband keeping by him, for
/// <see cref="WarlordDef.GiveUpTicks"/>; then he goes home (<see cref="WarlordState.Returning"/>).</item>
/// <item>Hurt to <see cref="WarlordDef.Flee"/> percent of his hit points, while his camp stands and he has got away fewer
/// than <see cref="WarlordDef.Escapes"/> times, he runs for it (<see cref="WarlordState.Fleeing"/>), not stopping to
/// fight. Home, he got away: he is <see cref="WarlordDef.Hardened"/> percent harder to hurt for each time, his warband grows,
/// and he means to hunt whoever beat him. Otherwise he makes a last stand and fights to the death.</item>
/// <item>Every hit on him or his warband is counted by the kind of troops that struck it (<see cref="FoeOf"/>). Whenever he
/// comes home, the kind that struck most is the one his warband is ready for (<see cref="Lair.Prepared"/>): it takes
/// <see cref="WarlordDef.Prepared"/> percent less from them, and his trained hands strike their own kind of foe
/// <see cref="TrainedEdge"/> percent harder (<see cref="WarbandEdge"/>).</item>
/// <item>Killing him clears the camp: whoever did gets its reward, <see cref="WarlordDef.Bounty"/> percent more for each
/// time he got away, and his relic falls where he died. Neither he nor his warband can be tamed. What is left of his
/// warband guards the camp as any pack does.</item>
/// </list>
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Percent harder a warlord's trained hand (not the plain axe) strikes the kind of foe it was trained against.</summary>
    public const int TrainedEdge = 40;
    /// <summary>The most percent less a warlord or his warband take from a hit, however hardened and ready they are.</summary>
    public const int WarbandGuardMost = 75;
    /// <summary>Columns from the warlord within which his warband keeps by him on a hunt.</summary>
    public const int WarbandKeep = 4;
    /// <summary>Columns from every building of the rival's that a unit must be to count as a straggler.</summary>
    public const int StragglerGap = 24;
    /// <summary>Columns from the warlord within which he looks for prey (units; a storage is gone for wherever it is).</summary>
    public const int PreyRange = 240;
    /// <summary>Ticks between a hunting warlord's looks for new prey.</summary>
    public const int PreyLookTicks = 5 * Simulation.TicksPerSecond;
    /// <summary>Percent of their hit points a warlord and his warband get back each second at the camp.</summary>
    public const int CampHeal = 2;

    private readonly List<Lair> _warlords = new();
    private readonly List<int> _warMove = new(), _warAttack = new();
    // By unit type (index): the warlord whose recruit it is, or null.
    private WarlordDef?[]? _recruitOf;

    /// <summary>True if a warlord was ever placed this match: the fighting asks <see cref="WarbandEdge"/> only then.</summary>
    public bool AnyWarlord => _warlords.Count > 0;

    /// <summary>The warlords' camps, in the order they were placed.</summary>
    public IReadOnlyList<Lair> Warlords => _warlords;

    /// <summary>
    /// Match setup, after the necromancers: the warlords' camps (<see cref="LairDef.Warlord"/>), each monster's
    /// <see cref="LairDef.Count"/> of them on the map whatever its size (none on a map too small for any of its biome's lairs),
    /// spread as <see cref="PlaceWild()"/> spreads the rest (none on a hero's journey, see <see cref="HerosJourney"/>). The warlord rises at the camp's first step (as the barrows' dead,
    /// see <see cref="Lair.Unrisen"/>), so every unit placed with the map keeps its number. Returns the camps placed.
    /// </summary>
    public List<Lair> PlaceWarlords()
    {
        var placed = new List<Lair>();
        if (HerosJourney()) return placed;
        var monsters = _sim.Content.WildMonsters;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < monsters.Count; k++)
        {
            var monster = monsters[k];
            var def = monster.Lair!;
            if (def.Warlord == null || WildCount(def.Count, area) == 0) continue;
            var rng = new DeterministicRandom(_sim.Seed ^ 0x51A7E0B9UL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            for (int n = 0; n < def.Count; n++)
            for (int t = 0; t < WildTries; t++)
            {
                int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                if (_sim.Map.BiomeAt(x, z) != def.Biome || !WildSiteFits(x, z) || NearHerd(x, z)) continue;
                if (Place(monster, x, z, pack: false) is { } lair)
                {
                    lair.Unrisen = true;
                    placed.Add(lair);
                }
                break;
            }
        }
        return placed;
    }

    /// <summary>
    /// True for a story mission whose hero must walk out with a small warband and come home alive
    /// (<see cref="Content.MissionDef.KeepHero"/>) and that is not about the warlord: the map has no warlord's camp then, so
    /// the march to a chapel or a vault does not run blind into his whole warband, which no such warband can beat.
    /// </summary>
    private bool HerosJourney() => _sim.Mission is { KeepHero: true } m
        && !m.Stages.Any(st => st.Goal is Content.MissionGoal.RazeCamp or Content.MissionGoal.SlayWarlord);

    /// <summary>The warlord is in the world: he bears his relic, is one of the chiefs, and half his first warband stands by him.</summary>
    private void StartWarlord(Lair lair, WarlordDef war)
    {
        if (!_warlords.Contains(lair)) _warlords.Add(lair);
        if (war.Chiefs.Count > 0) lair.Chief = (int)(DeterministicRandom.Hash(lair.X, lair.Z, _sim.Seed ^ 0x7A3D1E55UL) % (uint)war.Chiefs.Count);
        lair.Warlord = WarlordState.Mustering;
        lair.WarlordTick = Math.Max(_sim.Tick + war.MusterTicks, war.FirstTicks);
        lair.NextRecruit = _sim.Tick + war.MusterTicks;
        if (lair.PackIds.Count > 0 && war.Relic is { } relic)
        {
            int i = U.IndexOf(lair.PackIds[0]);
            U.Relic[i] = (short)(relic.Index + 1);
            U.Hp[i] += relic.Hp;
        }
        for (int k = 0; k < war.Band / 2; k++) Recruit(lair, war);
    }

    /// <summary>A warlord placed in test mode has his whole first warband and sets out <see cref="RouseSeconds"/> from now.</summary>
    public void RouseWarlord(Lair lair)
    {
        if (lair.Monster.Lair!.Warlord is not { } war || lair.Cleared) return;
        while (lair.BandIds.Count < WarbandCap(lair, war) && Recruit(lair, war)) { }
        if (lair.Warlord == WarlordState.Mustering)
            lair.WarlordTick = Math.Min(lair.WarlordTick, _sim.Tick + RouseSeconds * Simulation.TicksPerSecond);
    }

    /// <summary>
    /// A story mission's warlord (see <see cref="MissionDef.Warband"/>): his camp musters recruits at once until his warband is
    /// <paramref name="count"/> strong, beyond <see cref="WarbandCap"/>. False if he has not risen yet (nothing done).
    /// </summary>
    public bool FillWarband(Lair lair, int count)
    {
        if (lair.Monster.Lair!.Warlord is not { } war || !_warlords.Contains(lair) || lair.Cleared) return false;
        while (lair.BandIds.Count < count && Recruit(lair, war, count)) { }
        return true;
    }

    /// <summary>The most his warband musters to now: <see cref="WarlordDef.Band"/>, and <see cref="WarlordDef.Grow"/> more for each time he got away.</summary>
    public static int WarbandCap(Lair lair, WarlordDef war) => Math.Min(war.Most, war.Band + war.Grow * lair.Escapes);

    /// <summary>The chief the camp's warlord is, or null.</summary>
    public static WarlordChief? ChiefOf(Lair lair) =>
        lair.Monster.Lair?.Warlord is { Chiefs.Count: > 0 } war ? war.Chiefs[lair.Chief % war.Chiefs.Count] : null;

    /// <summary>The kind of troops a unit of this type counts as for a warlord's warband learning what beats it.</summary>
    public static WarbandFoe FoeOf(UnitDef def) =>
        def.Role == UnitRole.Cavalry ? WarbandFoe.Riders : def.IsRanged || def.Role == UnitRole.Caster ? WarbandFoe.Ranged : WarbandFoe.Foot;

    /// <summary>Plural words for a kind of troops, as the warlord says them ("your {foe}").</summary>
    public static string FoeWords(WarbandFoe foe) => foe switch
    {
        WarbandFoe.Ranged => "bowmen and casters",
        WarbandFoe.Riders => "riders",
        WarbandFoe.Foot => "foot soldiers",
        _ => "soldiers",
    };

    /// <summary>The camp of the warlord whose warband (or who himself) unit i is, or null.</summary>
    public Lair? WarlordLair(int i)
    {
        if (_warlords.Count == 0 || (uint)i >= (uint)U.Count || !IsWild(i)) return null;
        int id = U.Id[i];
        foreach (var lair in _warlords)
        {
            if (lair.Cleared) continue;
            if ((lair.PackIds.Count > 0 && lair.PackIds[0] == id) || lair.BandIds.Contains(id)) return lair;
        }
        return null;
    }

    /// <summary>True if unit i is a warlord himself (not his warband).</summary>
    public bool IsWarlord(int i) => (uint)i < (uint)U.Count && Def(i).Lair?.Warlord != null && WarlordLair(i) != null;

    // True if unit type def is one of a warlord's recruits.
    private WarlordDef? RecruitOf(UnitDef def)
    {
        if (_recruitOf == null)
        {
            _recruitOf = new WarlordDef?[_sim.Content.Units.Count];
            foreach (var m in _sim.Content.WildMonsters)
                if (m.Lair?.Warlord is { } w)
                    foreach (var r in new[] { w.Axe, w.Shield, w.Pike, w.Bow })
                        if (r != null) _recruitOf[r.Index] = w;
        }
        return (uint)def.Index < (uint)_recruitOf.Length ? _recruitOf[def.Index] : null;
    }

    /// <summary>True if the wild unit i can never be beaten and tamed: a warlord, or one of a warlord's warband.</summary>
    internal bool Untamed(int i) => Def(i).Lair?.Warlord != null || Def(i).Lair?.Kraken != null || Def(i).Dragon != null || Def(i).Ooze != null || Def(i).Mimic != null || (_warlords.Count > 0 && RecruitOf(Def(i)) != null);

    /// <summary>
    /// Percent more (or, negative, less) a hit by unit i (of type <paramref name="def"/>) does to unit t (of type
    /// <paramref name="target"/>) for a warlord's warband: on him or his warband, <see cref="WarlordDef.Hardened"/> less for
    /// each time he got away and <see cref="WarlordDef.Prepared"/> less from the kind of troops they are ready for (at most
    /// <see cref="WarbandGuardMost"/> in all); by one of his trained hands on the kind of foe it was trained against,
    /// <see cref="TrainedEdge"/> more. 0 for anyone else.
    /// </summary>
    public int WarbandEdge(int i, UnitDef def, int t, UnitDef target)
    {
        int edge = 0;
        if (!IsWild(i) && IsWild(t) && WarlordLair(t) is { } lair && lair.Monster.Lair!.Warlord is { } war)
        {
            int guard = war.Hardened * lair.Escapes;
            if (lair.Prepared != WarbandFoe.None && FoeOf(def) == lair.Prepared) guard += war.Prepared;
            edge -= Math.Min(guard, WarbandGuardMost);
        }
        if (IsWild(i) && !IsWild(t) && RecruitOf(def) is { } w && def != w.Axe && w.Against(FoeOf(target)) == def) edge += TrainedEdge;
        return edge;
    }

    /// <summary>
    /// Every tick for a warlord's camp: his warband that fell or was taken is forgotten, and each hit on him or it this tick
    /// is counted by the kind of troops that struck it.
    /// </summary>
    private void WatchWarband(Lair lair)
    {
        var u = U;
        lair.BandIds.RemoveAll(id => u.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
        if (lair.PackIds.Count > 0) Tallied(lair, u.IndexOf(lair.PackIds[0]));
        foreach (int id in lair.BandIds) Tallied(lair, u.IndexOf(id));
    }

    private void Tallied(Lair lair, int i)
    {
        var u = U;
        if (i < 0 || u.HitBy[i] == 0) return;
        int j = u.IndexOf(u.HitBy[i]);
        if (j < 0 || IsWild(j)) return;
        lair.Tally[(int)FoeOf(Def(j))]++;
        lair.HurtBy = u.Owner[j];
    }

    /// <summary>The warband learns from the hunt it came home from: it is ready for the kind of troops that struck it most, if any did.</summary>
    private static void Learn(Lair lair)
    {
        int best = 0;
        for (int k = 1; k < lair.Tally.Length; k++)
            if (lair.Tally[k] > lair.Tally[best] || (best == 0 && lair.Tally[k] > 0)) best = k;
        if (best > 0 && lair.Tally[best] > 0) lair.Prepared = (WarbandFoe)best;
        Array.Clear(lair.Tally);
    }

    /// <summary>
    /// A recruit joins the warband at the camp, on the first of the pack's spots round it that is free ground, unless it is
    /// full (at <paramref name="cap"/>, or <see cref="WarbandCap"/>): the k-th the plain axe, or once the warband is ready for a kind of troops, two of every three the hands trained
    /// against them. False if none joined.
    /// </summary>
    private bool Recruit(Lair lair, WarlordDef war, int cap = -1)
    {
        if (lair.BandIds.Count >= (cap >= 0 ? cap : WarbandCap(lair, war))) return false;
        int k = lair.Recruited;
        var def = lair.Prepared != WarbandFoe.None
            ? (k % 3 < 2 ? war.Against(lair.Prepared) : war.Axe)
            : (k % 5) switch { 1 => war.Shield, 3 => war.Bow, 4 => war.Pike, _ => war.Axe };
        for (int s = 0; s < PackSpots.Length; s++)
        {
            var (ox, oz) = PackSpots[(lair.BandIds.Count + 1 + s) % PackSpots.Length];
            int px = lair.X + ox, pz = lair.Z + oz;
            if (!World.InBounds(px, 0, pz)) continue;
            int py = Walk.GroundLevel(World, px, pz);
            if (py < 0 || Math.Abs(py - lair.Y) > GuardHeight) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, def.Id, px, pz, py);
            if (id <= 0) continue;
            lair.BandIds.Add(id);
            lair.Recruited++;
            return true;
        }
        return false;
    }

    /// <summary>True if the warlord can still run for his camp: it stands, and he has got away fewer times than he may.</summary>
    public bool CanFlee(Lair lair) =>
        lair.Monster.Lair!.Warlord is { } war && lair.Escapes < war.Escapes && (lair.Totem == 0 || !TotemDown(lair));

    /// <summary>The warlord says his piece to the player (see <see cref="WarlordChief.Taunts"/>).</summary>
    private void Taunt(Lair lair, int player, WarlordMoment moment)
    {
        if (player < 0 || player >= Simulation.WildPlayer || ChiefOf(lair) is not { } chief) return;
        var lines = chief.Taunts.Length > (int)moment ? chief.Taunts[(int)moment] : Array.Empty<string>();
        int line = lines.Count > 0 ? (lair.Hunts + lair.Escapes) % lines.Count : 0;
        int n = lair.PackIds.Count > 0 ? U.IndexOf(lair.PackIds[0]) : -1;
        int x = n >= 0 ? U.X[n].FloorToInt() : lair.X, y = n >= 0 ? U.Y[n] : lair.Y, z = n >= 0 ? U.Z[n].FloorToInt() : lair.Z;
        _sim.Events.WarlordTaunt(player, lair, x, y, z, (int)moment * 100 + line);
    }

    /// <summary>The line of a <see cref="GameEventKind.WarlordTaunt"/> event, with his name: "Skarn Ashmantle the Grinning: ...".</summary>
    public string TauntText(GameEvent e)
    {
        Lair? lair = null;
        foreach (var l in _warlords)
            if (l.Id == e.Subject) lair = l;
        if (lair == null || ChiefOf(lair) is not { } chief) return "A warlord is hunting you";
        int moment = Math.Max(0, e.Detail) / 100, line = Math.Max(0, e.Detail) % 100;
        var lines = moment < chief.Taunts.Length ? chief.Taunts[moment] : Array.Empty<string>();
        string text = lines.Count > 0 ? lines[line % lines.Count] : "";
        text = text.Replace("{foe}", FoeWords(lair.Prepared));
        return $"{chief.FullName}: \u201c{text}\u201d";
    }

    /// <summary>The warlord is dead: his bounty goes on the camp's hoard, and his warband is left to guard the camp.</summary>
    private void Slain(Lair lair)
    {
        var war = lair.Monster.Lair!.Warlord!;
        foreach (var r in lair.Monster.Lair.Reward) lair.Hoard[(int)r.Good] += r.Amount * war.Bounty * lair.Escapes / 100;
        int killer = lair.LastBeatenBy;
        Taunt(lair, killer, WarlordMoment.Fallen);
        if (lair.Rival != killer) Taunt(lair, lair.Rival, WarlordMoment.Fallen);
        lair.PackIds.AddRange(lair.BandIds);
        lair.BandIds.Clear();
        lair.Warlord = WarlordState.Mustering;
        lair.Prey = 0;
    }

    /// <summary>True if player p has anything left on the map for a warlord to hunt: a storage, or a unit.</summary>
    private bool Huntable(int p)
    {
        if (p < 0 || p >= Simulation.WildPlayer) return false;
        if (StorageNearest(0, 0, p) != null) return true;
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == p && u.Aboard[i] == 0) return true;
        return false;
    }

    /// <summary>Once a second for a warlord's camp not yet cleared: what he does, and his warband.</summary>
    private void Hunt(Lair lair, WarlordDef war)
    {
        var u = U;
        long tick = _sim.Tick;
        int n = u.IndexOf(lair.PackIds[0]);
        bool home = DenDistance2(n, lair) <= Fix64.FromInt(RestReach * RestReach);
        bool hurt = (long)u.Hp[n] * 100 <= (long)war.Flee * _sim.MaxHpOf(n);
        bool campUp = lair.Totem == 0 || !TotemDown(lair);
        switch (lair.Warlord)
        {
            case WarlordState.Mustering:
                if (home) Heal(lair, n);
                if (campUp && tick >= lair.NextRecruit)
                {
                    lair.NextRecruit = tick + war.MusterTicks;
                    Recruit(lair, war);
                }
                // Hurt at his own camp: nowhere further to run.
                if (hurt && u.Target[n] != 0 && !lair.LastStand)
                {
                    lair.LastStand = true;
                    Taunt(lair, lair.HurtBy, WarlordMoment.Cornered);
                }
                if (tick < lair.WarlordTick || u.Target[n] != 0) break;
                if (campUp && lair.BandIds.Count < Math.Min(war.Band, WarbandCap(lair, war))) break;
                if (!Huntable(lair.Rival)) lair.Rival = StorageNearest(lair.X, lair.Z, -1)?.Owner ?? -1;
                if (lair.Rival < 0)
                {
                    lair.WarlordTick = tick + war.RestTicks; // nobody to hunt
                    break;
                }
                lair.Warlord = WarlordState.Hunting;
                lair.WarlordTick = tick + war.GiveUpTicks;
                lair.LastStand = false;
                lair.Prey = 0;
                lair.Hunts++;
                Array.Clear(lair.Tally);
                Taunt(lair, lair.Rival, lair.Escapes > 0 && lair.Prepared != WarbandFoe.None ? WarlordMoment.Return : WarlordMoment.Hunt);
                Chase(lair, n, war, fresh: true);
                break;
            case WarlordState.Hunting:
                if (hurt && Beaten(lair, n, war)) break;
                if (tick >= lair.WarlordTick || !Huntable(lair.Rival))
                {
                    WarlordHome(lair, n);
                    break;
                }
                Chase(lair, n, war, fresh: false);
                break;
            case WarlordState.Fleeing:
                if (!campUp)
                {
                    // His camp is down: nowhere to run. He turns and fights.
                    lair.Warlord = WarlordState.Hunting;
                    lair.LastStand = true;
                    Taunt(lair, lair.HurtBy >= 0 ? lair.HurtBy : lair.Rival, WarlordMoment.Cornered);
                    break;
                }
                if (home)
                {
                    lair.Escapes++;
                    Learn(lair);
                    if (lair.HurtBy >= 0) lair.Rival = lair.HurtBy; // he means to hunt whoever beat him
                    lair.Warlord = WarlordState.Mustering;
                    lair.WarlordTick = tick + war.RestTicks;
                    lair.NextRecruit = Math.Min(lair.NextRecruit, tick + war.MusterTicks);
                    Taunt(lair, lair.Rival, WarlordMoment.Escaped);
                    CallBand(lair);
                    break;
                }
                if (!(u.Order[n] == UnitOrder.Move && !u.FightsOnTheWay(n) && u.OrderX[n] == lair.X && u.OrderZ[n] == lair.Z))
                {
                    u.ClearCombat(n);
                    GoTo(n, lair.X, lair.Y, lair.Z);
                }
                break;
            case WarlordState.Returning:
                if (hurt && Beaten(lair, n, war)) break;
                if (home)
                {
                    Learn(lair);
                    lair.Warlord = WarlordState.Mustering;
                    lair.WarlordTick = tick + war.RestTicks;
                    CallBand(lair);
                    break;
                }
                if (u.Target[n] == 0 && u.TargetBuilding[n] == 0 && !(u.Order[n] == UnitOrder.Move && u.OrderX[n] == lair.X && u.OrderZ[n] == lair.Z))
                    _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, new[] { u.Id[n] }, lair.X, lair.Z));
                break;
        }
        KeepWarband(lair, n);
    }

    /// <summary>
    /// The warlord is hurt to his flee mark out on a hunt: he runs for his camp if he can (true), else makes his last stand
    /// once (and fights on, false).
    /// </summary>
    private bool Beaten(Lair lair, int n, WarlordDef war)
    {
        if (CanFlee(lair))
        {
            lair.Warlord = WarlordState.Fleeing;
            lair.Prey = 0;
            U.ClearCombat(n);
            GoTo(n, lair.X, lair.Y, lair.Z);
            Taunt(lair, lair.HurtBy >= 0 ? lair.HurtBy : lair.Rival, WarlordMoment.Flee);
            return true;
        }
        if (!lair.LastStand)
        {
            lair.LastStand = true;
            Taunt(lair, lair.HurtBy >= 0 ? lair.HurtBy : lair.Rival, WarlordMoment.Cornered);
        }
        return false;
    }

    /// <summary>The hunt is over: he heads home, fighting on the way.</summary>
    private void WarlordHome(Lair lair, int n)
    {
        lair.Warlord = WarlordState.Returning;
        lair.Prey = 0;
        _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, new[] { U.Id[n] }, lair.X, lair.Z));
    }

    /// <summary>His warband walks home to the camp.</summary>
    private void CallBand(Lair lair)
    {
        if (lair.BandIds.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, lair.BandIds.ToArray(), lair.X, lair.Z, lair.Y));
    }

    /// <summary>He and his warband at the camp get back <see cref="CampHeal"/> percent of their hit points a second.</summary>
    private void Heal(Lair lair, int n)
    {
        var u = U;
        void One(int i)
        {
            if (i < 0 || u.Target[i] != 0) return;
            int most = _sim.MaxHpOf(i);
            u.Hp[i] = Math.Min(most, u.Hp[i] + Math.Max(1, most * CampHeal / 100));
        }
        One(n);
        foreach (int id in lair.BandIds) One(u.IndexOf(id));
    }

    /// <summary>
    /// On a hunt: the warlord's prey (looked for afresh every <see cref="PreyLookTicks"/>, or when it is gone), and he goes for
    /// it when he has nothing to fight: attack-moving to a unit, or battering a building once within <see cref="ArriveReach"/>.
    /// </summary>
    private void Chase(Lair lair, int n, WarlordDef war, bool fresh)
    {
        var u = U;
        int x = u.X[n].FloorToInt(), z = u.Z[n].FloorToInt();
        if (fresh || (_sim.Tick + lair.Id) % PreyLookTicks < Simulation.TicksPerSecond || !PreyStands(lair))
            lair.Prey = FindPrey(lair, x, z);
        if (lair.Prey == 0 || u.Target[n] != 0 || u.TargetBuilding[n] != 0) return;
        if (lair.Prey < 0)
        {
            var b = _sim.Buildings.Get(-lair.Prey)!;
            if (b.ColumnDistance(x, z) <= ArriveReach)
            {
                _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, new[] { u.Id[n] }, b.Id));
                return;
            }
            var (mx, mz) = Mid(b);
            if (!(u.Order[n] == UnitOrder.Move && u.FightsOnTheWay(n) && u.OrderX[n] == mx && u.OrderZ[n] == mz))
                _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, new[] { u.Id[n] }, mx, mz));
            return;
        }
        int p = u.IndexOf(lair.Prey);
        int px = u.X[p].FloorToInt(), pz = u.Z[p].FloorToInt();
        if (!(u.Order[n] == UnitOrder.Move && u.FightsOnTheWay(n) && Math.Abs(u.OrderX[n] - px) <= 2 && Math.Abs(u.OrderZ[n] - pz) <= 2))
            _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, new[] { u.Id[n] }, px, pz));
    }

    private bool PreyStands(Lair lair)
    {
        if (lair.Prey > 0) return U.IndexOf(lair.Prey) is var i && i >= 0 && U.Owner[i] == lair.Rival;
        if (lair.Prey < 0) return _sim.Buildings.Get(-lair.Prey) is { } b && b.Owner == lair.Rival && b.Active;
        return false;
    }

    /// <summary>
    /// What the warlord goes after now (see <see cref="WarlordChief.Prey"/>): a straggler of his rival's (a unit at least
    /// <see cref="StragglerGap"/> from every building of theirs), else a soldier of theirs, else their storage nearest him;
    /// a soldier first for one who wants a fight, the storage for one who wants to burn it. Units within
    /// <see cref="PreyRange"/> of him, nearest first (ties to the lowest id). A unit's id, a building's as its negative, or 0.
    /// </summary>
    private int FindPrey(Lair lair, int x, int z)
    {
        var prey = ChiefOf(lair)?.Prey ?? WarlordPrey.Army;
        int Store() => StorageNearest(x, z, lair.Rival) is { } b ? -b.Id : 0;
        if (prey == WarlordPrey.Town && Store() is var s && s != 0) return s;
        if (prey == WarlordPrey.Stragglers && Nearest(lair, x, z, stragglers: true) is var st && st != 0) return st;
        if (Nearest(lair, x, z, stragglers: false) is var a && a != 0) return a;
        return Store();
    }

    // The rival's unit nearest (x, z) within PreyRange: a straggler (any unit away from their buildings), or a soldier.
    private int Nearest(Lair lair, int x, int z, bool stragglers)
    {
        var u = U;
        int best = -1;
        long bestD = (long)PreyRange * PreyRange;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != lair.Rival || u.Aboard[i] != 0 || u.Subdued[i] || u.Illusion[i] > 0 || u.Penned[i] != 0) continue;
            var def = Def(i);
            if (def.IsBoat || (!stragglers && (def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler || def.Damage == 0))) continue;
            long dx = u.X[i].FloorToInt() - x, dz = u.Z[i].FloorToInt() - z, d = dx * dx + dz * dz;
            if (d > bestD || (d == bestD && best >= 0 && u.Id[i] > u.Id[best])) continue;
            if (stragglers && BuildingNear(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), lair.Rival, StragglerGap) != null) continue;
            (best, bestD) = (i, d);
        }
        return best >= 0 ? u.Id[best] : 0;
    }

    /// <summary>
    /// The warband: at the camp, those with nothing to do go after the intruder nearest it, or walk back to it; out with him,
    /// they keep within <see cref="WarbandKeep"/> of him, fighting what they meet (and cover him as he runs).
    /// </summary>
    private void KeepWarband(Lair lair, int n)
    {
        if (lair.BandIds.Count == 0) return;
        var u = U;
        _warMove.Clear();
        _warAttack.Clear();
        int intruder = -2;
        Fix64 leash = Fix64.FromInt(lair.Monster.Lair!.Leash), homeR = Fix64.FromInt(HomeRadius);
        int nx = u.X[n].FloorToInt(), nz = u.Z[n].FloorToInt();
        foreach (int id in lair.BandIds)
        {
            int i = u.IndexOf(id);
            if (lair.Warlord == WarlordState.Mustering)
            {
                Fix64 d2 = DenDistance2(i, lair);
                bool goingHome = u.Order[i] == UnitOrder.Move && u.OrderX[i] == lair.X && u.OrderZ[i] == lair.Z;
                if (d2 > leash * leash)
                {
                    if (!goingHome) _warMove.Add(id);
                    continue;
                }
                if (u.Target[i] != 0 || (u.Order[i] != UnitOrder.Idle && !goingHome)) continue;
                if (intruder == -2) intruder = Intruder(lair);
                if (intruder >= 0) Attack(i, intruder);
                else if (!goingHome && d2 > homeR * homeR) _warMove.Add(id);
            }
            else
            {
                if (u.Target[i] != 0 || u.TargetBuilding[i] != 0) continue;
                int dx = u.X[i].FloorToInt() - nx, dz = u.Z[i].FloorToInt() - nz;
                bool headed = u.Order[i] == UnitOrder.Move && Math.Abs(u.OrderX[i] - nx) <= 1 && Math.Abs(u.OrderZ[i] - nz) <= 1;
                if ((Math.Abs(dx) > WarbandKeep || Math.Abs(dz) > WarbandKeep) && !headed) _warAttack.Add(id);
                else if (u.TargetBuilding[n] != 0 && u.Order[i] == UnitOrder.Idle) _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, new[] { id }, u.TargetBuilding[n]));
            }
        }
        if (_warMove.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _warMove.ToArray(), lair.X, lair.Z, lair.Y));
        if (_warAttack.Count > 0) _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, _warAttack.ToArray(), nx, nz));
    }
}
