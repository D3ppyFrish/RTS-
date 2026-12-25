using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Where a mercenary company stands (see <see cref="MercenarySystem"/>).</summary>
public enum CompanyState : byte
{
    /// <summary>At its camp, for hire.</summary>
    Camped = 0,
    /// <summary>Out under contract, fighting for its employer.</summary>
    Hired,
    /// <summary>Walking home to its camp: its contract ran out, or its captain fell. It takes no orders on the way.</summary>
    Leaving,
    /// <summary>Unpaid and raiding the employer who stopped paying, before it goes home.</summary>
    Raiding,
    /// <summary>Its captain fell: home, mourning, not for hire until a new captain is chosen.</summary>
    Broken,
}

/// <summary>One of the mercenary companies camped out in the wild (see <see cref="MercenarySystem.Companies"/>).</summary>
public sealed class MercCompany
{
    /// <summary>Position in <see cref="MercenarySystem.Companies"/>.</summary>
    public int Index { get; init; }
    /// <summary>The camp's middle (its fire), and the level a unit standing there has its feet at.</summary>
    public int X { get; init; }
    public int Y { get; init; }
    public int Z { get; init; }
    public CompanyDef Def { get; }
    public CompanyState State { get; internal set; }
    /// <summary>Who it fights for (while hired), or last fought for (leaving or raiding); -1 if nobody yet.</summary>
    public int Holder { get; internal set; } = -1;
    /// <summary>Gold its holder paid for the contract it is on now (a rival's offer must beat it by half again).</summary>
    public int Paid { get; internal set; }
    /// <summary>The tick its contract runs out (while hired).</summary>
    public long Until { get; internal set; }
    /// <summary>The tick it is ready again after its captain fell (while broken), or the tick a raid ends (while raiding).</summary>
    public long Wait { get; internal set; }
    /// <summary>The army it forms for its holder (while hired), or 0.</summary>
    public int Army { get; internal set; }
    /// <summary>Times it has been hired, renewals and buy-outs among them.</summary>
    public int Hires { get; internal set; }
    /// <summary>Its captain fell on the contract it is coming home from: once home it is <see cref="CompanyState.Broken"/>.</summary>
    public bool Mourning { get; internal set; }
    /// <summary>Its soldiers at the camp, of each of <see cref="CompanyDef.Troops"/> (full strength unless some fell).</summary>
    internal readonly int[] Strength;
    /// <summary>The units out with it (while hired, leaving or raiding), in the order they stood up; the captain first.</summary>
    internal readonly List<int> Ids = new();
    /// <summary>The captain's unit id while out, or 0 once it fell.</summary>
    public int Captain { get; internal set; }
    /// <summary>Players who have seen its camp and so can hire it.</summary>
    internal readonly bool[] Known = new bool[Simulation.WildPlayer + 1];
    internal bool Warned;
    internal int RaidStart;
    internal long NextRefill;

    internal MercCompany(CompanyDef def)
    {
        Def = def;
        Strength = new int[def.Troops.Length];
        for (int k = 0; k < Strength.Length; k++) Strength[k] = def.Troops[k].Count;
    }

    /// <summary>Soldiers it has at the camp (the captain left out).</summary>
    public int AtCamp
    {
        get
        {
            int n = 0;
            foreach (int s in Strength) n += s;
            return n;
        }
    }

    /// <summary>Soldiers of the <paramref name="k"/>th of <see cref="CompanyDef.Troops"/> it has at the camp.</summary>
    public int StrengthOf(int k) => Strength[k];

    /// <summary>Its units out in the field (ids, the captain first while it lives).</summary>
    public IReadOnlyList<int> Out => Ids;

    /// <summary>True if the player has seen its camp.</summary>
    public bool KnownTo(int player) => player >= 0 && player < Known.Length && Known[player];
}

/// <summary>
/// Mercenary companies: a few named free companies camped out in the wild, each with its captain, its own soldiers and
/// colours, and its own way of fighting (<see cref="CompanyDef"/>, <c>data/companies.json</c>). A usual match puts
/// <see cref="CompaniesPer512"/> camps (in halves) for every 512 by 512 blocks of map, away from the starts
/// (<see cref="Place"/>).
///
/// Any side that has seen a camp hires the company there for gold (<see cref="HireCompanyCommand"/>, <see cref="PriceFor"/>):
/// its captain and soldiers stand up round the fire as the hirer's units, needing no housing, and form an army of their
/// own given the company's battle plan, stance and setup and set to defend the hirer's towns (under the hirer's general if
/// they have one), so they fight on their own as any army does and take any order the player gives. A contract runs
/// <see cref="CompanyDef.ContractTicks"/>; the holder can pay the fee again to run it on (up to two contracts ahead). A
/// rival who has seen the camp can buy a hired company away by paying half again what the holder paid: it turns on the
/// spot, wherever it is. When a contract runs out unpaid, a company that leaves walks home taking no orders (anyone may hire
/// it on the way back); one that raids turns on the stingy employer as wild raiders for <see cref="RaidTicks"/>, at their
/// nearest building to the camp, before it goes home. A company whose captain falls breaks: the rest walk home, and it is
/// not for hire for <see cref="BrokenTicks"/>. Soldiers who fall are lost until the camp takes in another, one every
/// <see cref="RefillTicks"/>. All numbers are first guesses for playtesting.
/// </summary>
public sealed class MercenarySystem
{
    /// <summary>Camps for every two 512 by 512 blocks of map: 3 on the default map.</summary>
    public const int CompaniesPer512 = 3;
    /// <summary>Smallest map (blocks across) that has camps.</summary>
    public const int MinMapSize = 256;
    /// <summary>Nearest a camp is to a start (columns).</summary>
    public const int StartGap = 80;
    /// <summary>Nearest a camp is to another camp (columns).</summary>
    public const int CampGap = 120;
    /// <summary>Nearest a camp is to a lair, herd, town, ruin, band or quest (columns).</summary>
    public const int FeatureGap = 32;
    public const int CampHalf = 2;
    public const int ClearRadius = 5;
    /// <summary>A rival's offer for a hired company: this many percent of what its holder paid.</summary>
    public const int OutbidPercent = 150;
    /// <summary>Ticks before a contract runs out that its holder is told.</summary>
    public const int WarnTicks = 30 * Simulation.TicksPerSecond;
    /// <summary>Ticks an unpaid company raids before it goes home.</summary>
    public const int RaidTicks = 90 * Simulation.TicksPerSecond;
    /// <summary>Ticks a company whose captain fell is not for hire, once home.</summary>
    public const int BrokenTicks = 300 * Simulation.TicksPerSecond;
    /// <summary>Ticks for the camp to take in one lost soldier again.</summary>
    public const int RefillTicks = 45 * Simulation.TicksPerSecond;
    /// <summary>Ticks a company walking home has before it is gone anyway, wherever it stands.</summary>
    public const int HomeTicks = 120 * Simulation.TicksPerSecond;
    /// <summary>Columns from the fire within which a unit walking home is home.</summary>
    public const int HomeReach = 4;
    private const int Tries = 400;

    private readonly Simulation _sim;
    private readonly List<MercCompany> _companies = new();

    public MercenarySystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;

    /// <summary>The map's companies, in the order their camps were placed.</summary>
    public IReadOnlyList<MercCompany> Companies => _companies;

    /// <summary>The company unit i serves (or is walking home with, or raiding with), or null.</summary>
    public MercCompany? Of(int i)
    {
        if ((uint)i >= (uint)U.Count || U.Company[i] == 0) return null;
        int k = Math.Abs(U.Company[i]) - 1;
        return k < _companies.Count ? _companies[k] : null;
    }

    /// <summary>The company whose camp is at column (x, z) (within a column of it), or null.</summary>
    public MercCompany? At(int x, int z)
    {
        foreach (var c in _companies)
            if (Math.Abs(x - c.X) <= CampHalf + 1 && Math.Abs(z - c.Z) <= CampHalf + 1) return c;
        return null;
    }

    /// <summary>
    /// What the player would pay in gold to hire the company now, or -1 if they cannot: its fee while it is at its camp or
    /// walking home, or as a renewal by its holder; half again what was paid for a rival's buy-out. Raiding or broken, and
    /// for a camp the player has not seen, -1.
    /// </summary>
    public int PriceFor(int player, MercCompany c)
    {
        if (player < 0 || player >= Simulation.WildPlayer || !c.KnownTo(player)) return -1;
        switch (c.State)
        {
            case CompanyState.Camped:
                return c.Def.Fee;
            case CompanyState.Leaving:
                // Walking home, it turns round for its fee, unless its captain fell or it is coming home from a raid.
                return !c.Mourning && c.Captain != 0 && OwnerOut(c) != Simulation.WildPlayer ? c.Def.Fee : -1;
            case CompanyState.Hired:
                if (c.Holder == player)
                    return c.Until - _sim.Tick + c.Def.ContractTicks > 2L * c.Def.ContractTicks ? -1 : c.Def.Fee;
                return RoundUp(Math.Max(c.Def.Fee, c.Paid) * OutbidPercent / 100);
            default:
                return -1;
        }
    }

    private static int RoundUp(int gold) => (gold + 4) / 5 * 5;

    // Who the company's units out belong to now (the wild while raiding or coming home from a raid).
    private int OwnerOut(MercCompany c)
    {
        foreach (int id in c.Ids)
            if (U.IndexOf(id) is >= 0 and var i) return U.Owner[i];
        return c.Holder;
    }

    /// <summary>True if the player can hire the company now and has the gold for it.</summary>
    public bool CanHire(int player, MercCompany c) =>
        PriceFor(player, c) is > 0 and var price && _sim.Economy.Stockpile(player)[(int)Good.Gold] >= price;

    /// <summary>Seconds left on the company's contract (while hired), or 0.</summary>
    public int SecondsLeft(MercCompany c) =>
        c.State == CompanyState.Hired ? (int)Math.Max(0, (c.Until - _sim.Tick + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond) : 0;

    /// <summary>How many of the player's units serve in companies they hired (they need no housing).</summary>
    public int Serving(int player)
    {
        int n = 0;
        foreach (var c in _companies)
            if (c.State is CompanyState.Hired or CompanyState.Leaving)
                foreach (int id in c.Ids)
                    if (U.IndexOf(id) is >= 0 and var i && U.Owner[i] == player) n++;
        return n;
    }

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(_companies.Count);
        foreach (var c in _companies)
        {
            Mix(c.X); Mix(c.Y); Mix(c.Z); Mix(c.Def.Index); Mix((int)c.State); Mix(c.Holder); Mix(c.Paid); Mix(c.Until);
            Mix(c.Wait); Mix(c.Army); Mix(c.Hires); Mix(c.Mourning ? 1 : 0); Mix(c.Captain); Mix(c.Warned ? 1 : 0);
            Mix(c.RaidStart); Mix(c.NextRefill);
            foreach (int s in c.Strength) Mix(s);
            Mix(c.Ids.Count);
            foreach (int id in c.Ids) Mix(id);
            foreach (bool k in c.Known) Mix(k ? 1 : 0);
        }
        return h;
    }

    // --- Setup -------------------------------------------------------------------------------------

    /// <summary>
    /// Match setup, after everything else is placed (so it moves nothing): <see cref="CompaniesPer512"/> camps for every
    /// two 512 by 512 blocks of map, on open, dry, level ground with no tree within <see cref="ClearRadius"/>, at least
    /// <see cref="StartGap"/> from every start, <see cref="CampGap"/> from each other and <see cref="FeatureGap"/> from the
    /// lairs, herds, towns, ruins, lost bands and quests. Each gets a company of its own, dealt from a shuffle of
    /// <c>data/companies.json</c> by the map's seed (round again once each is out). Returns the camps placed.
    /// </summary>
    public List<MercCompany> Place()
    {
        var placed = new List<MercCompany>();
        var world = _sim.World;
        if (_sim.Content.Companies.Count == 0 || world.SizeX < MinMapSize || world.SizeZ < MinMapSize) return placed;
        var defs = new List<CompanyDef>(_sim.Content.Companies);
        var rng = new DeterministicRandom(_sim.Map.Seed ^ 0x3E2C0A1F55D7B9UL);
        for (int k = defs.Count - 1; k > 0; k--)
        {
            int j = rng.Range(0, k + 1);
            (defs[k], defs[j]) = (defs[j], defs[k]);
        }
        int want = (int)((long)CompaniesPer512 * world.SizeX * world.SizeZ / (2L * 512L * 512L));
        for (int t = 0; t < want * Tries && placed.Count < want; t++)
        {
            int x = rng.Range(ClearRadius + 1, world.SizeX - ClearRadius - 1), z = rng.Range(ClearRadius + 1, world.SizeZ - ClearRadius - 1);
            if (!Fits(x, z, out int y)) continue;
            placed.Add(Add(x, y, z, defs[_companies.Count % defs.Count]));
        }
        return placed;
    }

    /// <summary>Puts a company's camp at (x, z), standing at level y (match setup and tests).</summary>
    public MercCompany Add(int x, int y, int z, CompanyDef def)
    {
        var c = new MercCompany(def) { Index = _companies.Count, X = x, Y = y, Z = z };
        _companies.Add(c);
        return c;
    }

    private bool Fits(int x, int z, out int y)
    {
        y = -1;
        var map = _sim.Map;
        if (map.BiomeAt(x, z) is not (Biome.Grassland or Biome.Forest)) return false;
        foreach (var s in map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < StartGap) return false;
        foreach (var c in _companies)
            if (IntMath.Distance(x, z, c.X, c.Z) < CampGap) return false;
        foreach (var r in map.Ruins)
            if (IntMath.Distance(x, z, r.X, r.Z) < FeatureGap) return false;
        foreach (var l in _sim.Monsters.Lairs)
            if (IntMath.Distance(x, z, l.X, l.Z) < FeatureGap) return false;
        foreach (var l in _sim.Monsters.Herds)
            if (IntMath.Distance(x, z, l.X, l.Z) < FeatureGap) return false;
        foreach (var town in _sim.Cities.Towns)
            if (IntMath.Distance(x, z, town.X, town.Z) < FeatureGap) return false;
        foreach (var b in _sim.Bands.Bands)
            if (IntMath.Distance(x, z, b.X, b.Z) < FeatureGap) return false;
        foreach (var q in _sim.Quests.Quests)
            if (IntMath.Distance(x, z, q.X, q.Z) < FeatureGap) return false;
        var w = _sim.World;
        int g = Walk.GroundLevel(w, x, z);
        if (g < 0) return false;
        for (int dz = -CampHalf; dz <= CampHalf; dz++)
        for (int dx = -CampHalf; dx <= CampHalf; dx++)
        {
            int cx = x + dx, cz = z + dz;
            int cy = Walk.NearestStandLevel(w, cx, cz, g, 1);
            if (cy < 0 || cy != Walk.GroundLevel(w, cx, cz)) return false;
            if (w.Get(cx, cy - 1, cz) is BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Quicksand) return false;
            if (HazardSystem.IsHazard(w, cx, cy, cz)) return false;
        }
        for (int dz = -ClearRadius; dz <= ClearRadius; dz++)
        for (int dx = -ClearRadius; dx <= ClearRadius; dx++)
        {
            int cx = x + dx, cz = z + dz;
            if (!w.InBounds(cx, 0, cz)) return false;
            int top = w.SurfaceHeight(cx, cz);
            if (top < 0 || w.Get(cx, top, cz) is var b && (BlockInfo.IsLeaves(b) || BlockInfo.IsTrunk(b) || BlockInfo.IsDuskTree(b))) return false;
        }
        y = g;
        return true;
    }

    // --- Hiring ------------------------------------------------------------------------------------

    /// <summary>
    /// The player hires the company (see <see cref="PriceFor"/>), paying gold from their storage nearest the camp: from its
    /// camp it stands up round the fire; walking home it turns round; hired by a rival it changes sides where it stands;
    /// hired by the player already, the contract runs on.
    /// </summary>
    internal void Apply(HireCompanyCommand c)
    {
        if (c.Company < 0 || c.Company >= _companies.Count) return;
        var co = _companies[c.Company];
        int p = c.PlayerId;
        int price = PriceFor(p, co);
        if (price <= 0 || !_sim.Plays(p)) return;
        if (!_sim.Economy.TrySpend(p, new[] { new GoodAmount(Good.Gold, price) }, co.X, co.Z)) return;
        long tick = _sim.Tick;
        co.Hires++;
        co.Warned = false;
        if (co.State == CompanyState.Hired && co.Holder == p)
        {
            co.Until = Math.Max(co.Until, tick) + co.Def.ContractTicks;
            co.Paid = price;
            _sim.Events.CompanyHired(p, co, renewed: true);
            return;
        }
        int old = co.Holder;
        bool away = co.State == CompanyState.Hired && old != p;
        if (co.State == CompanyState.Camped) StandUp(co, p);
        else TakeOver(co, p);
        co.State = CompanyState.Hired;
        co.Holder = p;
        co.Paid = price;
        co.Until = tick + co.Def.ContractTicks;
        FormArmy(co, p);
        if (away) _sim.Events.CompanyLost(old, co, p);
        _sim.Events.CompanyHired(p, co, renewed: false);
    }

    // The captain and the soldiers at the camp stand up round the fire as the player's.
    private void StandUp(MercCompany co, int p)
    {
        var u = U;
        co.Ids.Clear();
        co.Captain = 0;
        var defs = new List<UnitDef> { co.Def.Leader };
        for (int k = 0; k < co.Def.Troops.Length; k++)
            for (int n = 0; n < co.Strength[k]; n++) defs.Add(co.Def.Troops[k].Unit);
        int placed = 0;
        for (int ring = 1; ring <= CampHalf + 4 && placed < defs.Count; ring++)
        for (int dz = -ring; dz <= ring && placed < defs.Count; dz++)
        for (int dx = -ring; dx <= ring && placed < defs.Count; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
            int y = Walk.NearestStandLevel(_sim.World, co.X + dx, co.Z + dz, co.Y, 2);
            if (y < 0) continue;
            var def = defs[placed];
            int id = u.Spawn(p, def.Index, Fix64.FromInt(co.X + dx) + Fix64.Half, y, Fix64.FromInt(co.Z + dz) + Fix64.Half, _sim.Economy.MaxHp(p, def));
            if (id < 0) continue;
            u.Company[u.IndexOf(id)] = co.Index + 1;
            co.Ids.Add(id);
            if (placed == 0) co.Captain = id;
            placed++;
        }
        for (int k = 0; k < co.Strength.Length; k++) co.Strength[k] = 0;
    }

    // The company's units out in the field change to the player's side where they stand.
    private void TakeOver(MercCompany co, int p)
    {
        var u = U;
        if (co.Army != 0 && co.Holder >= 0) _sim.Issue(new ArmyCommand(co.Holder, co.Ids.ToArray(), -1));
        foreach (int id in co.Ids)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            u.Owner[i] = p;
            u.Company[i] = co.Index + 1;
            u.ClearCombat(i);
            u.ClearJob(i);
            u.ClearFormation(i);
            u.HitBy[i] = 0;
            u.Order[i] = UnitOrder.Idle;
        }
        co.Mourning = false;
    }

    // The company forms an army of its own for the player, fighting its own way, sent to defend their towns.
    private void FormArmy(MercCompany co, int p)
    {
        co.Army = 0;
        if (co.Ids.Count == 0) return;
        _sim.Issue(new ArmyCommand(p, co.Ids.ToArray(), 0));
        var army = _sim.Armies.Of(co.Captain != 0 ? co.Captain : co.Ids[0]);
        if (army == null || army.Owner != p) return;
        co.Army = army.Id;
        var d = co.Def;
        _sim.Issue(new ArmySetupCommand(p, army.Id, d.Formation, d.Stance, d.FallBack));
        if (d.Plan != BattlePlan.None) _sim.Issue(new ArmyPlanCommand(p, army.Id, d.Plan, Array.Empty<BattleRule>()));
        var (x, z) = Post(co, p);
        _sim.Issue(new ArmyGoalCommand(p, army.Id, x == co.X && z == co.Z ? ArmyGoal.Hold : ArmyGoal.DefendTowns, x, z));
        if (_sim.Armies.GeneralOf(p) != null) _sim.Issue(new ArmyGeneralCommand(p, new[] { army.Id }, true));
    }

    // Where a newly hired company waits: before the player's town hall nearest the camp, or at the camp with none.
    private (int X, int Z) Post(MercCompany co, int p)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != p || !b.Active || b.Def.Kind != BuildingKind.TownHall) continue;
            long d = b.CentreDistance2(co.X, co.Z);
            if (d < bestD) (best, bestD) = (b, d);
        }
        if (best == null) return (co.X, co.Z);
        int hx = best.X + best.Def.SizeX / 2, hz = best.Z + best.Def.SizeZ / 2;
        // Toward the camp from the hall, 8 columns out: the side the company comes from.
        long dist = Math.Max(1, IntMath.Distance(hx, hz, co.X, co.Z));
        return (hx + (int)((co.X - hx) * 8 / dist), hz + (int)((co.Z - hz) * 8 / dist));
    }

    // --- Step --------------------------------------------------------------------------------------

    /// <summary>Once a second for each company (spread over the ticks): see the notes on the class.</summary>
    public void Step()
    {
        if (_companies.Count == 0) return;
        long tick = _sim.Tick;
        foreach (var co in _companies)
        {
            if ((tick + co.Index * 7) % Simulation.TicksPerSecond != 0) continue;
            See(co);
            switch (co.State)
            {
                case CompanyState.Camped: Refill(co, tick); break;
                case CompanyState.Hired: StepHired(co, tick); break;
                case CompanyState.Raiding: StepRaid(co, tick); break;
                case CompanyState.Leaving: StepLeaving(co, tick); break;
                case CompanyState.Broken:
                    if (tick >= co.Wait)
                    {
                        co.State = CompanyState.Camped;
                        co.NextRefill = tick + RefillTicks;
                    }
                    break;
            }
        }
    }

    private void See(MercCompany co)
    {
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (!co.Known[p] && _sim.Plays(p) && _sim.Vision.Sees(p, co.X, co.Z)) co.Known[p] = true;
    }

    private void Refill(MercCompany co, long tick)
    {
        if (co.AtCamp >= co.Def.Soldiers) return;
        if (co.NextRefill == 0) co.NextRefill = tick + RefillTicks;
        if (tick < co.NextRefill) return;
        for (int k = 0; k < co.Strength.Length; k++)
            if (co.Strength[k] < co.Def.Troops[k].Count)
            {
                co.Strength[k]++;
                break;
            }
        co.NextRefill = tick + RefillTicks;
    }

    // Drops the units that are gone or were taken by someone else; true if the captain is still with the company.
    private bool Prune(MercCompany co, int owner)
    {
        var u = U;
        co.Ids.RemoveAll(id =>
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Hp[i] <= 0) return true;
            if (u.Owner[i] != owner || Math.Abs(u.Company[i]) != co.Index + 1)
            {
                if (Math.Abs(u.Company[i]) == co.Index + 1) u.Company[i] = 0; // tamed or taken: it is theirs now
                return true;
            }
            return false;
        });
        if (co.Captain != 0 && !co.Ids.Contains(co.Captain)) co.Captain = 0;
        return co.Captain != 0;
    }

    private void StepHired(MercCompany co, long tick)
    {
        if (!Prune(co, co.Holder))
        {
            // The captain fell: the company breaks and goes home.
            co.Mourning = true;
            _sim.Events.CompanyBroken(co.Holder, co);
            GoHome(co, tick);
            return;
        }
        if (!co.Warned && tick >= co.Until - WarnTicks)
        {
            co.Warned = true;
            _sim.Events.ContractEnding(co.Holder, co);
        }
        if (tick < co.Until) return;
        if (co.Def.Temper == CompanyTemper.Raid && co.Ids.Count > 0 && Target(co, co.Holder) is { } target)
        {
            StartRaid(co, target, tick);
            return;
        }
        _sim.Events.CompanyLeft(co.Holder, co);
        GoHome(co, tick);
    }

    // The company leaves its holder's service and walks home, taking no orders.
    private void GoHome(MercCompany co, long tick)
    {
        var u = U;
        int owner = OwnerOut(co);
        if (co.Army != 0 && owner >= 0 && owner < Simulation.WildPlayer) _sim.Issue(new ArmyCommand(owner, co.Ids.ToArray(), -1));
        co.Army = 0;
        co.State = CompanyState.Leaving;
        co.Wait = tick + HomeTicks;
        foreach (int id in co.Ids)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            u.Company[i] = -(co.Index + 1);
            u.ClearCombat(i);
            u.ClearJob(i);
            u.ClearFormation(i);
            _sim.SendUnit(i, co.X, co.Z, co.Y);
        }
    }

    private void StepLeaving(MercCompany co, long tick)
    {
        var u = U;
        Prune(co, OwnerOut(co));
        bool late = tick >= co.Wait;
        for (int k = co.Ids.Count - 1; k >= 0; k--)
        {
            int i = u.IndexOf(co.Ids[k]);
            if (i < 0) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (late || Math.Abs(x - co.X) <= HomeReach && Math.Abs(z - co.Z) <= HomeReach)
            {
                Home(co, i);
                co.Ids.RemoveAt(k);
                continue;
            }
            if (u.Order[i] == UnitOrder.Idle && u.Target[i] == 0) _sim.SendUnit(i, co.X, co.Z, co.Y);
        }
        if (co.Ids.Count > 0) return;
        co.Captain = 0;
        if (co.Mourning)
        {
            co.Mourning = false;
            co.State = CompanyState.Broken;
            co.Wait = tick + BrokenTicks;
        }
        else co.State = CompanyState.Camped;
        co.NextRefill = tick + RefillTicks;
    }

    // A soldier back at the camp sits down by the fire again (the captain is not counted: there is always one at home).
    private void Home(MercCompany co, int i)
    {
        int def = U.Def[i];
        for (int k = 0; k < co.Def.Troops.Length; k++)
            if (co.Def.Troops[k].Unit.Index == def && co.Strength[k] < co.Def.Troops[k].Count)
            {
                co.Strength[k]++;
                break;
            }
        U.Remove(U.Id[i]);
    }

    // The player's building the company raids: their nearest to the camp, town halls and storage first.
    private Building? Target(MercCompany co, int player)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        bool bestRich = false;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || !b.Active) continue;
            bool rich = b.Def.Storage || b.Def.Kind == BuildingKind.TownHall;
            long d = b.CentreDistance2(co.X, co.Z);
            if (rich == bestRich ? d < bestD : rich)
                (best, bestD, bestRich) = (b, d, rich);
        }
        return best;
    }

    private void StartRaid(MercCompany co, Building target, long tick)
    {
        var u = U;
        int holder = co.Holder;
        if (co.Army != 0) _sim.Issue(new ArmyCommand(holder, co.Ids.ToArray(), -1));
        co.Army = 0;
        co.State = CompanyState.Raiding;
        co.Wait = tick + RaidTicks;
        co.RaidStart = co.Ids.Count;
        foreach (int id in co.Ids)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            u.Owner[i] = Simulation.WildPlayer;
            u.ClearCombat(i);
            u.ClearJob(i);
            u.ClearFormation(i);
            u.HitBy[i] = 0;
            u.Order[i] = UnitOrder.Idle;
        }
        Charge(co, target);
        _sim.Events.CompanyRaids(holder, co, target);
    }

    private void Charge(MercCompany co, Building target)
    {
        _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, co.Ids.ToArray(), target.X + target.Def.SizeX / 2, target.Z + target.Def.SizeZ / 2));
    }

    private void StepRaid(MercCompany co, long tick)
    {
        bool captain = Prune(co, Simulation.WildPlayer);
        if (!captain) co.Mourning = true;
        // Done once the time is up, half of them have fallen, or the captain fell.
        if (!captain || tick >= co.Wait || co.Ids.Count * 2 < co.RaidStart || Target(co, co.Holder) is not { } target)
        {
            GoHome(co, tick);
            return;
        }
        var u = U;
        bool idle = false;
        foreach (int id in co.Ids)
            if (u.IndexOf(id) is >= 0 and var i && u.Order[i] == UnitOrder.Idle && u.Target[i] == 0) idle = true;
        if (idle) Charge(co, target);
    }
}
