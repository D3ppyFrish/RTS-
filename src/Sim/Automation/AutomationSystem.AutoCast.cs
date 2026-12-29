using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Auto-cast (<see cref="AutoCastCommand"/>, J on selected casters; <see cref="AutoCastAllCommand"/>): a player's casters
/// cast their targeted spells on their own at good moments, through the same commands a click gives. Every
/// <see cref="AutoCastTicks"/> (each player on its own tick), for each player with a caster on auto-cast, automation
/// looks at the enemy fighters that player sees within <see cref="LookRadius"/> columns (and <see cref="LookHeight"/>
/// levels) of one of those casters, and in this order:
/// <list type="number">
/// <item><b>Chasm</b>: its mages open a chasm under enemies bunched together, on the line (across or along, through
/// one of them) that catches the most of them, at least <see cref="ChasmLeast"/>, and nobody else.</item>
/// <item><b>Earth Wall</b>, when no chasm opened: a wall across the way of at least <see cref="WallLeast"/> enemy melee
/// fighters on the move at its archers and casters, between <see cref="ChargeClose"/> and <see cref="ChargeReach"/>
/// columns off (none closer: a wall then only walls in the fight), halfway between, square to the way they come, if
/// earth rises on at least <see cref="WallRoomLeast"/> columns.</item>
/// <item><b>Flood</b>: its shamans flood the line under at least <see cref="FloodLeast"/> enemies who are not
/// amphibious, with nobody on it who is not amphibious and not an enemy.</item>
/// <item><b>Enchanted sleep</b>: each enchanter sleeps the spot in its range that catches the most enemy fighters, at
/// least <see cref="SleepLeast"/>.</item>
/// <item><b>Blinding dark</b>: each shadow caster darkens the spot in its range that blinds the most enemy shooters,
/// at least <see cref="DarkLeast"/>.</item>
/// <item><b>Rune of warding</b>: each runesmith carves a rune under the spot in its range that wards the most of the
/// player's soldiers in a fight, at least <see cref="WardLeast"/> (none already warded).</item>
/// </list>
/// Terrain spells (chasm, wall, flood) are cast only by casters already in range of the line, so none walks into the
/// fight, and as many of them as are in range and the mana pays for (a group spell, up to three). They stop the caster,
/// so a caster walking where the player sent it, or with orders queued, is left to its walk. The rest are cast where
/// the caster stands, without stopping it. Each spell costs its mana and waits as when cast by hand; automation casts
/// nothing the player could not, and stops when the mana runs out.
///
/// Casters time their spells with the side's fighters round them and hold one that would be wasted (see
/// <see cref="CastSense"/>): nothing on a fight already won, a sleep only on enemies not yet in the fight, and an earth
/// wall only from casters with no chasm to keep the mana for, never with the side's own blades before its shooters, in
/// the fight or on the line. Each caster's last reason is kept for its unit panel (<see cref="CastNote"/>).
///
/// Whether a unit auto-casts is part of the state (<see cref="UnitStore.AutoCast"/>); a player's trained units take
/// their default (<see cref="Economy.PlayerEconomy.AutoCast"/>, on from the start). Computer players turn it off at
/// the start, since they cast their own spells. The thresholds are the computer players' own, first guesses for playtesting.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Ticks between a player's looks for a spell to cast on its own: half a second.</summary>
    public const int AutoCastTicks = Tps / 2;
    /// <summary>Columns from one of its casters within which an enemy fighter counts.</summary>
    public const int LookRadius = 24;
    /// <summary>Levels up or down from that caster an enemy may be and still count.</summary>
    public const int LookHeight = 8;
    /// <summary>Fewest enemy fighters a chasm must catch.</summary>
    public const int ChasmLeast = 3;
    /// <summary>Fewest enemy melee fighters charging its shooters for an earth wall.</summary>
    public const int WallLeast = 2;
    /// <summary>A charger counts between these distances (columns) from the nearest of its shooters: closer is already on them.</summary>
    public const int ChargeClose = 4, ChargeReach = 16;
    /// <summary>Fewest columns of an earth wall that earth must rise on for it to be worth casting.</summary>
    public const int WallRoomLeast = 5;
    /// <summary>Fewest enemy fighters (not amphibious) a flood must catch.</summary>
    public const int FloodLeast = 2;
    /// <summary>Fewest enemy fighters an enchanted sleep must catch.</summary>
    public const int SleepLeast = 3;
    /// <summary>Fewest enemy shooters a pall of darkness must blind.</summary>
    public const int DarkLeast = 2;
    /// <summary>Fewest of the player's fighting soldiers a rune of warding must ward.</summary>
    public const int WardLeast = 3;
    /// <summary>Fewest enemy fighters wading the water an ice bridge must freeze fast for an auto-casting mage to freeze it.</summary>
    public const int FreezeLeast = 2;

    /// <summary>Spells automation has cast for players' casters on auto-cast since the match began (tests, the HUD).</summary>
    public long AutoCasts { get; private set; }
    /// <summary>Times a caster on auto-cast held a spell it could have cast because it would have been wasted (tests, the HUD).</summary>
    public long AutoCastsHeld { get; private set; }

    /// <summary>
    /// Why each caster on auto-cast last cast or held a spell, by unit id, with the tick: shown in its unit panel. Only
    /// read by the HUD and tests, never by the rules, so it is not part of the match's state.
    /// </summary>
    private readonly SortedDictionary<int, (long Tick, string Text)> _castNotes = new();

    /// <summary>Why the caster with this id last cast or held a spell on auto-cast, and when (tick); null if it never has.</summary>
    public string? CastNote(int id, out long tick)
    {
        if (_castNotes.TryGetValue(id, out var n)) { tick = n.Tick; return n.Text; }
        tick = -1;
        return null;
    }

    private void Noted(IEnumerable<int> ids, string text)
    {
        foreach (int id in ids) _castNotes[id] = (_sim.Tick, text);
    }

    private void Cast(int[] ids, string text)
    {
        Noted(ids, text);
        AutoCasts++;
    }

    private void Held(int i, string text)
    {
        _castNotes[U.Id[i]] = (_sim.Tick, text);
        AutoCastsHeld++;
    }

    private static string Of(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    private readonly List<(int X, int Z, int Y, bool Room)> _castPlan = new();
    private readonly SortedSet<long> _castColumns = new();

    /// <summary>
    /// True if unit i has a spell auto-cast can cast for it: Chasm, Earth Wall, Flood, Enchanted sleep, Blinding dark or
    /// Rune of warding (ready or not). The HUD shows the auto-cast switch for these.
    /// </summary>
    public bool CanAutoCast(int i)
    {
        if ((uint)i >= (uint)U.Count) return false;
        var spells = _sim.Spells;
        var combat = _sim.Combat;
        return spells.Has(i, Spell.Chasm) || spells.Has(i, Spell.EarthWall) || spells.Has(i, Spell.Flood)
            || combat.CanSlumber(i) || combat.CanDarken(i) || combat.CanWard(i);
    }

    /// <summary>Turns auto-cast on or off for the command's units.</summary>
    internal void Apply(AutoCastCommand c)
    {
        foreach (int i in _sim.OwnedUnits(c)) U.AutoCast[i] = c.On;
    }

    /// <summary>Turns auto-cast on or off for all the player's units, and for those trained from now on.</summary>
    internal void Apply(AutoCastAllCommand c)
    {
        if (!Economy.HasPlayer(c.PlayerId)) return;
        Economy.Player(c.PlayerId).AutoCast = c.On;
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == c.PlayerId) u.AutoCast[i] = c.On;
    }

    /// <summary>Each player with a caster on auto-cast looks for a spell worth casting, every <see cref="AutoCastTicks"/>.</summary>
    private void StepAutoCast()
    {
        long tick = _sim.Tick;
        for (int p = 0; p < Economy.PlayerCount; p++)
            if ((tick + p * 3) % AutoCastTicks == 0) AutoCast(p);
    }

    private void AutoCast(int p)
    {
        var u = U;
        var casters = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || !u.AutoCast[i] || u.Hp[i] <= 0 || u.Aboard[i] != 0 || u.Rout[i] > 0 || u.Subdued[i]) continue;
            if (_sim.Combat.IsIllusion(i) || !CanAutoCast(i)) continue;
            casters.Add(i);
        }
        if (casters.Count == 0) return;
        if (_castNotes.Count > 0)
        {
            // Forget the notes of casters that are gone.
            List<int>? gone = null;
            foreach (var id in _castNotes.Keys)
                if (!u.Exists(id)) (gone ??= new List<int>()).Add(id);
            if (gone != null) foreach (int id in gone) _castNotes.Remove(id);
        }

        // The enemy fighters the player sees near its casters.
        var enemies = new List<int>();
        var enemy = new bool[u.Count];
        long look2 = (long)LookRadius * LookRadius;
        for (int e = 0; e < u.Count; e++)
        {
            if (!_sim.Truces.Hostile(p, u.Owner[e]) || u.Subdued[e] || u.Hp[e] <= 0 || u.Aboard[e] != 0) continue;
            if (_sim.Combat.IsIllusion(e)) continue;
            var def = _sim.Content.Units[u.Def[e]];
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) continue;
            if (!Near(e, casters, look2, LookHeight) || !_sim.Vision.SeesUnit(p, e)) continue;
            enemies.Add(e);
            enemy[e] = true;
        }

        // The side's own fighters there (and its allies'): what the spells are timed with.
        var friends = new List<int>();
        if (enemies.Count > 0)
        {
            long near2 = (long)(LookRadius + FriendMargin) * (LookRadius + FriendMargin);
            for (int f = 0; f < u.Count; f++)
            {
                if ((u.Owner[f] != p && !_sim.Allies.Allied(p, u.Owner[f])) || u.Rout[f] > 0 || !CastSense.Fighter(_sim, f)) continue;
                if (_sim.Combat.IsIllusion(f) || !Near(f, casters, near2, LookHeight)) continue;
                friends.Add(f);
            }
            if (CastSense.Won(_sim, friends, enemies))
            {
                // The fight here is won without magic: keep the mana for the next one.
                foreach (int i in casters)
                    if (ReadyForAny(i)) Held(i, "saving mana: this fight is already won");
                return;
            }
        }

        var casting = new List<int>(); // ids of casters given a spell this look
        if (enemies.Count > 0)
        {
            AutoFreeze(p, casters, enemies, casting); // freeze the waders fast first: the set-up for lightning and heavy blows
            if (!AutoChasm(p, casters, enemies, enemy, casting)) AutoEarthWall(p, casters, enemies, friends, casting);
            AutoFlood(p, casters, enemies, enemy, casting);
            AutoSleep(p, casters, enemies, friends, casting);
            AutoDark(p, casters, enemies, casting);
        }
        AutoWard(p, casters, casting);
    }

    /// <summary>Columns beyond <see cref="LookRadius"/> from a caster within which the side's own fighters count for timing.</summary>
    public const int FriendMargin = 8;

    /// <summary>True if caster i could cast one of its auto-cast spells now, mana aside (for notes on holding).</summary>
    private bool ReadyForAny(int i)
    {
        var spells = _sim.Spells;
        var combat = _sim.Combat;
        return spells.CanCast(i, Spell.Chasm) || spells.CanCast(i, Spell.EarthWall) || spells.CanCast(i, Spell.Flood)
            || combat.ReadyToSlumber(i) || combat.ReadyToDarken(i) || combat.ReadyToWard(i);
    }

    // --- Terrain spells --------------------------------------------------------------------------

    /// <summary>
    /// Casters among <paramref name="casters"/> free to cast the terrain spell now: ready, not already casting, not given a
    /// spell this look, and not walking where the player sent them nor holding queued orders (a terrain spell stops them).
    /// </summary>
    private List<int> TerrainCasters(List<int> casters, Spell spell, List<int> casting)
    {
        var u = U;
        var spells = _sim.Spells;
        var free = new List<int>();
        foreach (int i in casters)
        {
            int id = u.Id[i];
            if (casting.Contains(id) || !spells.CanCast(i, spell) || spells.Casting(id)) continue;
            if (u.Order[i] == UnitOrder.Move || _sim.Queues.Of(id).Count > 0) continue;
            free.Add(i);
        }
        return free;
    }

    /// <summary>
    /// Mages freeze an ice bridge over the water where it catches at least <see cref="FreezeLeast"/> enemy fighters wading
    /// it, frozen fast in the ice (see "Elemental combos" in docs/rules.md). Only those already in range cast.
    /// </summary>
    private void AutoFreeze(int p, List<int> casters, List<int> enemies, List<int> casting)
    {
        int cost = SpellSystem.ManaCost(Spell.IceBridge);
        int mana = Economy.Player(p).Mana;
        if (mana < cost) return;
        var mages = TerrainCasters(casters, Spell.IceBridge, casting);
        if (mages.Count == 0) return;
        int most = Math.Min(Math.Min(mages.Count, SpellSystem.MaxGroup), mana / cost);
        int caught = _sim.Spells.BestFreeze(p, mages, most, enemies, out int x1, out int z1, out int x2, out int z2, out int k);
        if (caught < FreezeLeast) return;
        var group = Nearest(mages, (x1 + x2) / 2, (z1 + z2) / 2, k);
        Issue(new IceBridgeCommand(p, group, x1, z1, x2, z2));
        casting.AddRange(group);
        Cast(group, $"froze {Of(caught, "enemy", "enemies")} fast in the ice, for lightning and heavy blows");
    }

    private bool AutoChasm(int p, List<int> casters, List<int> enemies, bool[] enemy, List<int> casting)
    {
        if (enemies.Count < ChasmLeast) return false;
        var mages = TerrainCasters(casters, Spell.Chasm, casting);
        if (mages.Count == 0) return false;
        var spare = Spare(mages, i => !enemy[i]);
        return CastLine(p, Spell.Chasm, mages, enemies, spare, ChasmLeast, casting);
    }

    private void AutoFlood(int p, List<int> casters, List<int> enemies, bool[] enemy, List<int> casting)
    {
        var u = U;
        var slowed = new List<int>();
        foreach (int e in enemies)
            if (!_sim.Content.Units[u.Def[e]].Amphibious) slowed.Add(e);
        if (slowed.Count < FloodLeast) return;
        var shamans = TerrainCasters(casters, Spell.Flood, casting);
        if (shamans.Count == 0) return;
        // Everyone near who must stay dry: not amphibious and not an enemy.
        var spare = Spare(shamans, i => !_sim.Truces.Hostile(p, u.Owner[i]) && !_sim.Content.Units[u.Def[i]].Amphibious);
        CastLine(p, Spell.Flood, shamans, slowed, spare, FloodLeast, casting);
    }

    /// <summary>The units near <paramref name="from"/> (as far as a line they cast could reach) that a line must not catch.</summary>
    private List<int> Spare(List<int> from, Func<int, bool> mustSpare)
    {
        var u = U;
        int reach = SpellSystem.CastRange + SpellSystem.WallLength(SpellSystem.MaxGroup) / 2 + 2;
        long reach2 = (long)reach * reach;
        var spare = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Aboard[i] != 0 || u.Hp[i] <= 0 || !mustSpare(i)) continue;
            if (Near(i, from, reach2, int.MaxValue)) spare.Add(i);
        }
        return spare;
    }

    /// <summary>
    /// Opens a chasm or floods (<paramref name="spell"/>) the line, across or along through one of the
    /// <paramref name="targets"/>, that catches the most of them (at least <paramref name="least"/>) and none of
    /// <paramref name="spare"/>, cast by as many of <paramref name="free"/> as are in range of it now and the mana pays
    /// for, nearest the line first. True if it cast.
    /// </summary>
    private bool CastLine(int p, Spell spell, List<int> free, List<int> targets, List<int> spare, int least, List<int> casting)
    {
        var u = U;
        var spells = _sim.Spells;
        int cost = SpellSystem.ManaCost(spell);
        int mana = Economy.Player(p).Mana;
        if (mana < cost) return false;
        int most = Math.Min(Math.Min(free.Count, SpellSystem.MaxGroup), mana / cost);
        int half = SpellSystem.WallLength(most) / 2;
        long range2 = (long)(SpellSystem.CastRange - 1) * (SpellSystem.CastRange - 1);

        int best = 0, bx1 = 0, bz1 = 0, bx2 = 0, bz2 = 0, bk = 0;
        foreach (int t in targets)
        {
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            for (int across = 0; across < 2; across++)
            {
                int x1 = across == 0 ? tx - half : tx, z1 = across == 0 ? tz : tz - half;
                int x2 = across == 0 ? tx + half : tx, z2 = across == 0 ? tz : tz + half;
                int mx = (x1 + x2) / 2, mz = (z1 + z2) / 2;
                int k = 0;
                foreach (int c in free)
                    if (Dist2(c, mx, mz) <= range2) k++;
                k = Math.Min(k, most);
                if (k == 0) continue;
                if (spell == Spell.Flood) spells.PlanFlood(x1, z1, x2, z2, _castPlan, k);
                else spells.PlanChasm(x1, z1, x2, z2, _castPlan, k);
                _castColumns.Clear();
                foreach (var col in _castPlan)
                    if (col.Room) _castColumns.Add(Column(col.X, col.Z));
                if (_castColumns.Count == 0) continue;
                int caught = 0;
                foreach (int o in targets)
                    if (OnColumns(o)) caught++;
                if (caught < least || caught <= best) continue;
                bool blocked = false;
                foreach (int o in spare)
                    if (OnColumns(o)) { blocked = true; break; }
                if (blocked) continue;
                (best, bx1, bz1, bx2, bz2, bk) = (caught, x1, z1, x2, z2, k);
            }
        }
        if (best == 0) return false;
        var group = Nearest(free, (bx1 + bx2) / 2, (bz1 + bz2) / 2, bk);
        Issue(spell == Spell.Flood ? new FloodCommand(p, group, bx1, bz1, bx2, bz2) : new ChasmCommand(p, group, bx1, bz1, bx2, bz2));
        casting.AddRange(group);
        Cast(group, spell == Spell.Flood ? $"flooded the ground under {Of(best, "enemy", "enemies")}" : $"opened a chasm under {Of(best, "enemy", "enemies")} bunched together");
        return true;
    }

    private void AutoEarthWall(int p, List<int> casters, List<int> enemies, List<int> friends, List<int> casting)
    {
        int cost = SpellSystem.ManaCost(Spell.EarthWall);
        int mana = Economy.Player(p).Mana;
        if (mana < cost || enemies.Count < WallLeast) return;
        var mages = TerrainCasters(casters, Spell.EarthWall, casting);
        if (mages.Count == 0) return;
        var u = U;

        // The player's shooters near those mages: archers and casters, not siege engines.
        var shooters = new List<int>();
        long look2 = (long)LookRadius * LookRadius;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Hp[i] <= 0 || u.Aboard[i] != 0 || u.Rout[i] > 0) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (def.Role == UnitRole.Siege || !(def.IsRanged || def.Role == UnitRole.Caster)) continue;
            if (Near(i, mages, look2, LookHeight)) shooters.Add(i);
        }
        if (shooters.Count == 0) return;

        // The chargers: enemy melee fighters on the move near its shooters but not on them yet.
        long ex = 0, ez = 0;
        int chargers = 0;
        foreach (int e in enemies)
        {
            var def = _sim.Content.Units[u.Def[e]];
            if (def.IsRanged || def.Role == UnitRole.Siege || u.Order[e] == UnitOrder.Idle) continue;
            int x = u.X[e].FloorToInt(), z = u.Z[e].FloorToInt();
            long nearest = long.MaxValue;
            foreach (int s in shooters) nearest = Math.Min(nearest, Dist2(s, x, z));
            if (nearest < (long)ChargeClose * ChargeClose) return; // already on them: a wall now walls in the fight
            if (nearest > (long)ChargeReach * ChargeReach) continue;
            ex += x;
            ez += z;
            chargers++;
        }
        if (chargers < WallLeast) return;
        if (mages.Exists(m => _sim.Spells.Has(m, Spell.Chasm)))
        {
            // In an open fight a wall shuts off its own shooters' shots while the charge walks round it: a chasm under
            // them does far more for the mana, so mages that know one keep it for that.
            foreach (int m in mages) Held(m, "holding the earth wall: keeping the mana for a chasm, which does more against a charge in the open");
            return;
        }
        long sx = 0, sz = 0;
        foreach (int s in shooters)
        {
            sx += u.X[s].FloorToInt();
            sz += u.Z[s].FloorToInt();
        }
        int rx = (int)(sx / shooters.Count), rz = (int)(sz / shooters.Count);
        int cx = (int)(ex / chargers), cz = (int)(ez / chargers);
        int px = (rx + cx) / 2, pz = (rz + cz) / 2;

        // The side's own blades already standing between its shooters and the charge meet it: a wall would only cut
        // them off from the shooters behind.
        var melee = friends.FindAll(f => !_sim.Content.Units[u.Def[f]].IsRanged && _sim.Content.Units[u.Def[f]].Role is not (UnitRole.Siege or UnitRole.Caster));
        foreach (int e in enemies)
        {
            var edef = _sim.Content.Units[u.Def[e]];
            if (edef.IsRanged || edef.Role == UnitRole.Siege || !CastSense.Engaged(_sim, e, melee)) continue;
            // The fight is joined at the front: a wall now only cuts it in two.
            foreach (int m in mages) Held(m, "holding the earth wall: our blades are already fighting the charge");
            return;
        }
        int screen = CastSense.Screen(_sim, melee, rx, rz, cx, cz, ChargeReach);
        if (CastSense.Screened(screen, chargers))
        {
            foreach (int m in mages) Held(m, $"holding the earth wall: {Of(screen, "of our blades stands", "of our blades stand")} between our shooters and the charge");
            return;
        }

        long range2 = (long)(SpellSystem.CastRange - 1) * (SpellSystem.CastRange - 1);
        mages.RemoveAll(m => Dist2(m, px, pz) > range2);
        if (mages.Count == 0) return;
        int k = Math.Min(Math.Min(mages.Count, SpellSystem.MaxGroup), mana / cost);
        int half = SpellSystem.WallLength(k) / 2;
        // Square to the way they come: along z when they come along x, and the other way round.
        bool alongZ = Math.Abs(cx - rx) >= Math.Abs(cz - rz);
        int x1 = alongZ ? px : px - half, z1 = alongZ ? pz - half : pz;
        int x2 = alongZ ? px : px + half - 1, z2 = alongZ ? pz + half - 1 : pz;
        int among = CastSense.OnLine(_sim, melee, x1, z1, x2, z2);
        if (among > 0)
        {
            foreach (int m in mages) Held(m, $"holding the earth wall: it would rise among {Of(among, "of our blades", "of our blades")}");
            return;
        }
        _sim.Spells.Plan(x1, z1, x2, z2, _castPlan, k);
        int room = 0;
        foreach (var c in _castPlan)
            if (c.Room) room++;
        if (room < WallRoomLeast) return;
        var group = Nearest(mages, px, pz, k);

        Issue(new EarthWallCommand(p, group, x1, z1, x2, z2));
        casting.AddRange(group);
        Cast(group, $"raised an earth wall before {Of(chargers, "enemy", "enemies")} charging our shooters");
    }

    // --- Spells cast on a spot -------------------------------------------------------------------

    private void AutoSleep(int p, List<int> casters, List<int> enemies, List<int> friends, List<int> casting)
    {
        var combat = _sim.Combat;
        var rules = _sim.Content.Combat.Slumber;
        var awake = enemies.FindAll(e => !combat.IsAsleep(e) && combat.Sleepable(e));
        // Only those not yet locked in the fight: the next blow on a sleeper wakes it, so a sleep on the brawl is wasted.
        // Asleep, the ones still coming stand out of it while the side fights the rest.
        var sleepable = awake.FindAll(e => !CastSense.Engaged(_sim, e, friends));
        foreach (int i in casters)
        {
            if (Economy.Player(p).Mana < rules.Mana) return;
            if (casting.Contains(U.Id[i]) || !combat.ReadyToSlumber(i)) continue;
            if (sleepable.Count < SleepLeast)
            {
                if (awake.Count >= SleepLeast) Held(i, "holding the sleep: the enemy here is already locked with our soldiers, whose blows would wake them");
                return;
            }
            int best = BestSpot(i, sleepable, rules.Range, rules.Radius, rules.Height, out int bx, out int bz);
            if (best < SleepLeast) continue;
            Issue(new SlumberCommand(p, new[] { U.Id[i] }, bx, bz));
            casting.Add(U.Id[i]);
            Cast(new[] { U.Id[i] }, $"put {Of(Math.Min(best, rules.Most), "enemy", "enemies")} to sleep before they reached our line");
            Caught(sleepable, bx, bz, rules.Radius); // the next enchanter picks others
        }
    }

    private void AutoDark(int p, List<int> casters, List<int> enemies, List<int> casting)
    {
        var u = U;
        var combat = _sim.Combat;
        var rules = _sim.Content.Combat.Darkness;
        var shooters = enemies.FindAll(e => _sim.Content.Units[u.Def[e]].IsRanged && !combat.Blinded(e));
        foreach (int i in casters)
        {
            if (Economy.Player(p).Mana < rules.Mana || shooters.Count < DarkLeast) return;
            if (casting.Contains(u.Id[i]) || !combat.ReadyToDarken(i)) continue;
            int best = BestSpot(i, shooters, rules.Range, rules.Radius, rules.Height, out int bx, out int bz);
            if (best < DarkLeast) continue;
            Issue(new DarknessCommand(p, new[] { u.Id[i] }, bx, bz));
            casting.Add(u.Id[i]);
            Cast(new[] { u.Id[i] }, $"blinded {Of(best, "enemy shooter", "enemy shooters")} in a pall of darkness");
            Caught(shooters, bx, bz, rules.Radius);
        }
    }

    private void AutoWard(int p, List<int> casters, List<int> casting)
    {
        var u = U;
        var combat = _sim.Combat;
        var rules = _sim.Content.Combat.Ward;
        List<int>? fighting = null;
        foreach (int i in casters)
        {
            if (Economy.Player(p).Mana < rules.Mana) return;
            if (casting.Contains(u.Id[i]) || !combat.ReadyToWard(i)) continue;
            if (fighting == null)
            {
                // The player's soldiers in a fight now, not warded already.
                fighting = new List<int>();
                for (int s = 0; s < u.Count; s++)
                {
                    if (u.Owner[s] != p || u.Target[s] == 0 || u.Subdued[s] || u.Aboard[s] != 0 || u.Hp[s] <= 0) continue;
                    var def = _sim.Content.Units[u.Def[s]];
                    if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Boat) continue;
                    if (!combat.Warded(s)) fighting.Add(s);
                }
            }
            if (fighting.Count < WardLeast) return;
            int best = BestSpot(i, fighting, rules.Range, rules.Radius, rules.Height, out int bx, out int bz);
            if (best < WardLeast) continue;
            Issue(new WardCommand(p, new[] { u.Id[i] }, bx, bz));
            casting.Add(u.Id[i]);
            Cast(new[] { u.Id[i] }, $"carved a rune of warding under {Of(best, "of our soldiers", "of our soldiers")} in the fight");
            Caught(fighting, bx, bz, rules.Radius);
        }
    }

    /// <summary>
    /// The spot (one of <paramref name="units"/>' columns, within <paramref name="range"/> of caster i) whose circle of
    /// <paramref name="radius"/> columns and <paramref name="height"/> levels takes in the most of them; how many it does.
    /// </summary>
    private int BestSpot(int i, List<int> units, int range, int radius, int height, out int bx, out int bz)
    {
        var u = U;
        long range2 = (long)range * range, radius2 = (long)radius * radius;
        int best = 0;
        bx = bz = 0;
        foreach (int s in units)
        {
            int sx = u.X[s].FloorToInt(), sz = u.Z[s].FloorToInt();
            if (Dist2(i, sx, sz) > range2) continue;
            int n = 0;
            foreach (int o in units)
                if (Math.Abs(u.Y[o] - u.Y[s]) <= height && Dist2(o, sx, sz) <= radius2) n++;
            if (n > best) (best, bx, bz) = (n, sx, sz);
        }
        return best;
    }

    /// <summary>Takes the units within <paramref name="radius"/> columns of (x, z) off the list.</summary>
    private void Caught(List<int> units, int x, int z, int radius) =>
        units.RemoveAll(o => Dist2(o, x, z) <= (long)radius * radius);

    // --- Helpers ---------------------------------------------------------------------------------

    /// <summary>The ids of the <paramref name="count"/> units of <paramref name="from"/> nearest (x, z), ties to the lowest id.</summary>
    private int[] Nearest(List<int> from, int x, int z, int count)
    {
        var u = U;
        var sorted = new List<int>(from);
        sorted.Sort((a, b) =>
        {
            long da = Dist2(a, x, z), db = Dist2(b, x, z);
            return da != db ? da.CompareTo(db) : u.Id[a].CompareTo(u.Id[b]);
        });
        var ids = new int[Math.Min(count, sorted.Count)];
        for (int n = 0; n < ids.Length; n++) ids[n] = u.Id[sorted[n]];
        return ids;
    }

    /// <summary>True if unit i is within <paramref name="r2"/> (squared columns) and <paramref name="height"/> levels of one of <paramref name="of"/>.</summary>
    private bool Near(int i, List<int> of, long r2, int height)
    {
        var u = U;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        foreach (int c in of)
            if (Math.Abs(u.Y[c] - u.Y[i]) <= height && Dist2(c, x, z) <= r2) return true;
        return false;
    }

    /// <summary>Squared distance in columns from unit i to (x, z).</summary>
    private long Dist2(int i, int x, int z)
    {
        long dx = U.X[i].FloorToInt() - x, dz = U.Z[i].FloorToInt() - z;
        return dx * dx + dz * dz;
    }

    private static long Column(int x, int z) => ((long)x << 32) | (uint)z;

    private bool OnColumns(int i) => _castColumns.Contains(Column(U.X[i].FloorToInt(), U.Z[i].FloorToInt()));
}
