using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>A monster of the waves bursting as it fell (Survival's Blasting powder), for the game to draw: where, and how far it reached.</summary>
public readonly record struct WaveBlast(long Tick, Fix64 X, int Y, Fix64 Z, int Radius);

/// <summary>
/// Survival's boons and twists (see "Survival" in docs/rules.md): what makes each run its own. Every wave beaten deals the
/// survivor three boons (<see cref="Offer"/>, rare ones after a boss wave) to pick one from; what they hold
/// (<see cref="Held"/>) lasts the run, and boons of a kind add up. The waves' twists (<see cref="TwistsOf"/>) are dealt by
/// the seed alone, so the player can be told them ahead.
/// </summary>
public sealed partial class SurvivalSystem
{
    /// <summary>Boons dealt each time.</summary>
    public const int Dealt = 3;
    /// <summary>Ticks a burst stays in <see cref="Blasts"/>.</summary>
    public const int BlastTicks = 20;
    /// <summary>Most percent the Headsman's boons add up to, and the Stone ward's.</summary>
    public const int MostHeadsman = 40, MostWard = 50, MostOath = 30;
    /// <summary>The most a monster's burst deals, however many bursting boons are held.</summary>
    public const int MostBurst = 50;
    /// <summary>Percent more monsters in every wave for each boon held: the horde grows with the town.</summary>
    public const int HordePerBoon = 6;
    /// <summary>Up to this wave a boon is dealt after every wave; after it, after every second wave.</summary>
    public const int EveryWaveTo = 10;
    /// <summary>Most times one boon is held: it is not dealt again after.</summary>
    public const int MostOfABoon = 2;
    /// <summary>The wave from which waves have two twists.</summary>
    public const int TwoTwistsFrom = 16;

    private readonly List<SurvivalBoonDef> _held = new();
    private SurvivalBoonDef[] _offer = Array.Empty<SurvivalBoonDef>();
    private readonly List<WaveTwistDef[]> _twistMemo = new();
    private readonly List<int> _raised = new();
    // Those Call to arms called up for the waves out now, by id.
    private readonly List<int> _mustered = new();
    private readonly List<WaveBlast> _blasts = new();
    private readonly List<int> _near = new();
    private long _deathsSeen = -1;
    private long _nextBolt;
    private int _graveTally;

    /// <summary>The boons the survivor holds, in the order taken.</summary>
    public IReadOnlyList<SurvivalBoonDef> Held => _held;
    /// <summary>The boons dealt to pick one from, or none.</summary>
    public IReadOnlyList<SurvivalBoonDef> Offer => _offer;
    /// <summary>The wave whose beating dealt the <see cref="Offer"/>.</summary>
    public int OfferedAfter { get; private set; }
    /// <summary>Bursts of the last <see cref="BlastTicks"/> ticks, oldest first, for drawing.</summary>
    public IReadOnlyList<WaveBlast> Blasts => _blasts;

    /// <summary>Gold the survivor's Head money paid so far.</summary>
    public int Bounty { get; private set; }
    /// <summary>Monsters of the waves that burst as they fell.</summary>
    public int Burst { get; private set; }
    /// <summary>Skeletons raised by the survivor's Gravecaller.</summary>
    public int Raised { get; private set; }
    /// <summary>Monsters of the waves that came over to the survivor (Beast-binder).</summary>
    public int Turned { get; private set; }
    /// <summary>Soldiers called up by the survivor's Call to arms.</summary>
    public int Mustered { get; private set; }
    /// <summary>Bolts called down by the survivor's Storm-caller.</summary>
    public int Bolts { get; private set; }
    /// <summary>Units the survivor's Hearth fires healed whole.</summary>
    public int Rested { get; private set; }

    /// <summary>The numbers of the boons held of one kind, added up.</summary>
    public int Sum(SurvivalBoonKind kind, Func<SurvivalBoonDef, int> of)
    {
        int n = 0;
        foreach (var b in _held)
            if (b.Kind == kind) n += of(b);
        return n;
    }

    /// <summary>How many times the survivor holds this boon.</summary>
    public int HeldOf(SurvivalBoonDef boon)
    {
        int n = 0;
        foreach (var b in _held)
            if (b == boon) n++;
        return n;
    }

    /// <summary>True if the survivor holds a boon of this kind.</summary>
    public bool Holds(SurvivalBoonKind kind)
    {
        foreach (var b in _held)
            if (b.Kind == kind) return true;
        return false;
    }

    /// <summary>Percent of hit points at or under which the survivor's blows finish off the waves' monsters (Headsman), 0 for none.</summary>
    public int HeadsmanPercent => Math.Min(MostHeadsman, Sum(SurvivalBoonKind.Headsman, b => b.Percent));
    /// <summary>Percent of the damage dealt to the waves the survivor's units drink back (Blood oath).</summary>
    public int OathPercent => Math.Min(MostOath, Sum(SurvivalBoonKind.BloodOath, b => b.Percent));
    /// <summary>Percent less the survivor's buildings take from the waves (Stone ward).</summary>
    public int WardPercent => Math.Min(MostWard, Sum(SurvivalBoonKind.Bulwark, b => b.Percent));

    /// <summary>True if the unit with this id is a monster of a wave out now.</summary>
    public bool IsWaveMonster(int id) => _waveOf.ContainsKey(id);
    /// <summary>Percent more the unit with this id deals for its wave's twists (0 if not of a wave).</summary>
    public int EdgeOf(int id) => _waveOf.TryGetValue(id, out var w) ? w.Edge : 0;
    /// <summary>Damage of a boon's blast on a monster of the waves, less its wave's guard (ironhide, hardening).</summary>
    private int Hardened(int id, int damage) => Math.Max(1, damage * (100 - GuardOf(id)) / 100);

    /// <summary>Percent less the unit with this id takes for its wave's twists and hardening (0 if not of a wave).</summary>
    public int GuardOf(int id) => _waveOf.TryGetValue(id, out var w) ? w.Guard : 0;

    /// <summary>Ticks before wave <paramref name="number"/> that the player is told of it: twice as long with Long horns, half Out of the near woods.</summary>
    public long WarnFor(int number)
    {
        long warn = WarnTicks;
        if (Holds(SurvivalBoonKind.Respite)) warn *= 2;
        if (Has(TwistsOf(number), WaveTwistKind.Close)) warn /= 2;
        return warn;
    }

    internal static bool Has(IReadOnlyList<WaveTwistDef> twists, WaveTwistKind kind)
    {
        foreach (var t in twists)
            if (t.Kind == kind) return true;
        return false;
    }

    /// <summary>
    /// The twists of wave <paramref name="number"/>: none for the first two and for boss waves, else one (two from
    /// <see cref="TwoTwistsFrom"/>) of those whose first wave it has reached, never one the wave before had if another
    /// will do, picked by the seed.
    /// </summary>
    public IReadOnlyList<WaveTwistDef> TwistsOf(int number)
    {
        if (number < 1) return Array.Empty<WaveTwistDef>();
        while (_twistMemo.Count < number) _twistMemo.Add(DealTwists(_twistMemo.Count + 1));
        return _twistMemo[number - 1];
    }

    private WaveTwistDef[] DealTwists(int number)
    {
        var all = _sim.Content.WaveTwists;
        if (number < 3 || all.Count == 0 || _sim.Content.Waves.Count == 0 || WaveOf(number).Def.Boss) return Array.Empty<WaveTwistDef>();
        var before = number >= 2 ? _twistMemo[number - 2] : Array.Empty<WaveTwistDef>();
        var pool = new List<WaveTwistDef>();
        foreach (var t in all)
            if (t.From <= number && Array.IndexOf(before, t) < 0) pool.Add(t);
        if (pool.Count == 0)
            foreach (var t in all)
                if (t.From <= number) pool.Add(t);
        int count = Math.Min(pool.Count, number >= TwoTwistsFrom ? 2 : 1);
        var rng = new DeterministicRandom(_sim.Seed ^ 0x7A15E5C0FFEE1234UL ^ (ulong)number * 0xD1B54A32D192ED03UL);
        var picked = new WaveTwistDef[count];
        for (int k = 0; k < count; k++)
        {
            int at = rng.Range(0, pool.Count);
            picked[k] = pool[at];
            pool.RemoveAt(at);
        }
        return picked;
    }

    /// <summary>
    /// What comes in wave <paramref name="number"/>, as it will come now: its monsters (<see cref="WaveOf"/>), twice as many
    /// of the smallest kind if it is Teeming, those its twists bring, and more of every kind for every boon held
    /// (<see cref="HordePerBoon"/> percent each) and with the Gilded horde.
    /// </summary>
    public (UnitDef Unit, int Count)[] UnitsOf(int number)
    {
        var (_, baseUnits) = WaveOf(number);
        var list = new List<(UnitDef Unit, int Count)>(baseUnits);
        var twists = TwistsOf(number);
        if (Has(twists, WaveTwistKind.Teeming) && list.Count > 0)
        {
            int small = 0;
            for (int k = 1; k < list.Count; k++)
                if (list[k].Unit.MaxHp < list[small].Unit.MaxHp) small = k;
            list[small] = (list[small].Unit, Math.Min(MostOfAKind, list[small].Count * 2));
        }
        foreach (var t in twists)
            foreach (var (u, n) in t.Units)
            {
                int at = list.FindIndex(e => e.Unit == u);
                if (at >= 0) list[at] = (u, Math.Min(MostOfAKind, list[at].Count + n));
                else list.Add((u, n));
            }
        int greed = Sum(SurvivalBoonKind.Greed, b => b.Percent) + HordePerBoon * _held.Count;
        if (greed > 0)
            for (int k = 0; k < list.Count; k++)
                list[k] = (list[k].Unit, Math.Min(MostOfAKind, (list[k].Count * (100 + greed) + 99) / 100));
        return list.ToArray();
    }

    /// <summary>The survivor takes one of the boons dealt (see <see cref="PickBoonCommand"/>).</summary>
    internal void Apply(PickBoonCommand c)
    {
        if (c.PlayerId != _sim.Survival || _sim.Match.Over) return;
        foreach (var b in _offer)
        {
            if (b.Index != c.Boon) continue;
            _held.Add(b);
            _offer = Array.Empty<SurvivalBoonDef>();
            _sim.Events.BoonTaken(c.PlayerId, b.Index, _held.Count);
            return;
        }
    }

    /// <summary>
    /// Wave <paramref name="wave"/> is beaten: the survivor is dealt <see cref="Dealt"/> boons (the rare ones after a boss
    /// wave), unless still to pick from those dealt before (a boss wave's deal takes their place). None held
    /// <see cref="MostOfABoon"/> times, or once if it is "once".
    /// </summary>
    /// <summary>
    /// Whether a boon is dealt after wave <paramref name="number"/> is beaten: every wave up to <see cref="EveryWaveTo"/>,
    /// every second wave after (boss waves always deal a rare one).
    /// </summary>
    public static bool DealsAfter(int number) => number <= EveryWaveTo || number % 2 == 0;

    private void Deal(int p, Wave wave)
    {
        bool rare = wave.Def.Boss;
        if (!rare && (_offer.Length > 0 || !DealsAfter(wave.Number))) return;
        var pool = new List<SurvivalBoonDef>();
        foreach (var b in _sim.Content.SurvivalBoons)
            if (b.Rare == rare && HeldOf(b) < (b.Once ? 1 : MostOfABoon)) pool.Add(b);
        if (pool.Count == 0) return;
        var rng = new DeterministicRandom(_sim.Seed ^ 0xB0015D3A1EUL ^ (ulong)wave.Number * 0x9E3779B97F4A7C15UL);
        var dealt = new SurvivalBoonDef[Math.Min(Dealt, pool.Count)];
        for (int k = 0; k < dealt.Length; k++)
        {
            int at = rng.Range(0, pool.Count);
            dealt[k] = pool[at];
            pool.RemoveAt(at);
        }
        _offer = dealt;
        OfferedAfter = wave.Number;
        _sim.Events.BoonOffered(p, wave.Number, dealt.Length, rare);
    }

    /// <summary>
    /// The waves' monsters that fell last tick (from <see cref="CombatSystem.Deaths"/>): with Head money each pays its gold,
    /// with Blasting powder each bursts on the monsters round it, and with a Gravecaller every so many rise on the
    /// survivor's side.
    /// </summary>
    private void Fallen(int p)
    {
        long t = _sim.Tick;
        int b = 0;
        while (b < _blasts.Count && _blasts[b].Tick <= t - BlastTicks) b++;
        if (b > 0) _blasts.RemoveRange(0, b);
        if (_held.Count == 0 || _out.Count == 0)
        {
            _deathsSeen = t - 1;
            return;
        }
        var deaths = _sim.Combat.Deaths;
        int first = deaths.Count;
        while (first > 0 && deaths[first - 1].Tick > _deathsSeen) first--;
        int bounty = Sum(SurvivalBoonKind.Bounty, x => x.Percent);
        int burst = Math.Min(MostBurst, Sum(SurvivalBoonKind.Burst, x => x.Damage)), radius = 0, every = 0, cap = Sum(SurvivalBoonKind.Grave, x => x.Count);
        UnitDef? grave = null;
        foreach (var h in _held)
        {
            if (h.Kind == SurvivalBoonKind.Burst) radius = Math.Max(radius, h.Radius);
            if (h.Kind == SurvivalBoonKind.Grave && (every == 0 || h.Every < every)) (every, grave) = (h.Every, h.Unit);
        }
        if (cap > 0) _raised.RemoveAll(id => _sim.Units.IndexOf(id) < 0 || _sim.Units.Owner[_sim.Units.IndexOf(id)] != p);
        var hall = _sim.Economy.TownHall(p);
        var u = _sim.Units;
        for (int k = first; k < deaths.Count; k++)
        {
            var f = deaths[k];
            if (f.Tick >= t || f.Owner != Simulation.WildPlayer || !_waveOf.ContainsKey(f.Id)) continue;
            var def = _sim.Content.Units[f.Def];
            if (bounty > 0 && hall != null)
            {
                int gold = Math.Max(1, def.MaxHp / 10) * bounty / 100;
                hall.Stock[(int)Good.Gold] += gold;
                Bounty += gold;
            }
            if (burst > 0)
            {
                Burst++;
                _blasts.Add(new WaveBlast(t, f.X, f.Y, f.Z, radius));
                Fix64 r = Fix64.FromInt(radius) + Fix64.Half;
                foreach (var w in _out)
                    foreach (int id in w.MonsterIds)
                    {
                        int i = u.IndexOf(id);
                        if (i < 0 || id == f.Id || u.Hp[i] <= 0 || Math.Abs(u.Y[i] - f.Y) > radius + 2) continue;
                        Fix64 dx = u.X[i] - f.X, dz = u.Z[i] - f.Z;
                        if (dx * dx + dz * dz > r * r) continue;
                        _sim.Combat.Crush(i, Hardened(id, burst));
                    }
            }
            if (grave != null && every > 0 && ++_graveTally % every == 0 && _raised.Count < cap)
            {
                int id = _sim.SpawnUnit(p, grave.Id, f.X.FloorToInt(), f.Z.FloorToInt(), f.Y);
                if (id > 0)
                {
                    _raised.Add(id);
                    Raised++;
                }
            }
        }
        _deathsSeen = t - 1;
    }

    /// <summary>Once a second: with a Storm-caller, every so many seconds a wave is out, a bolt on its biggest monster, crushing the waves round it.</summary>
    private void CallStorm(int p)
    {
        if (_out.Count == 0 || _sim.Tick < _nextBolt) return;
        int every = 0, damage = 0, radius = 0;
        foreach (var h in _held)
            if (h.Kind == SurvivalBoonKind.Storm)
            {
                every = every == 0 ? h.Every : Math.Min(every, h.Every);
                damage += h.Damage;
                radius = Math.Max(radius, h.Radius);
            }
        if (every == 0) return;
        var u = _sim.Units;
        int best = -1;
        foreach (var w in _out)
            foreach (int id in w.MonsterIds)
            {
                int i = u.IndexOf(id);
                if (i < 0 || u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
                if (best < 0 || u.Hp[i] > u.Hp[best] || u.Hp[i] == u.Hp[best] && u.Id[i] < u.Id[best]) best = i;
            }
        if (best < 0) return;
        _nextBolt = _sim.Tick + (long)every * Tps;
        Bolts++;
        Fix64 bx = u.X[best], bz = u.Z[best];
        int by = u.Y[best];
        _sim.Lightning.Bolt(bx.FloorToInt(), by, bz.FloorToInt());
        Fix64 r = Fix64.FromInt(radius) + Fix64.Half;
        foreach (var w in _out)
            foreach (int id in w.MonsterIds)
            {
                int i = u.IndexOf(id);
                if (i < 0 || u.Hp[i] <= 0 || Math.Abs(u.Y[i] - by) > radius + 2) continue;
                Fix64 dx = u.X[i] - bx, dz = u.Z[i] - bz;
                if (dx * dx + dz * dz <= r * r) _sim.Combat.Crush(i, Hardened(id, damage));
            }
    }

    /// <summary>With Call to arms, as wave <paramref name="number"/> comes so many of the survivor's own soldiers join at the town hall.</summary>
    private void Muster(int p, Building hall, int number)
    {
        int count = 0;
        UnitDef? unit = null;
        foreach (var h in _held)
            if (h.Kind == SurvivalBoonKind.Muster)
            {
                count += h.Count;
                unit ??= h.Unit;
            }
        if (count == 0 || unit == null) return;
        count += number / 10;
        var own = _sim.FactionOf(p).Own(unit);
        var w = _sim.World;
        int placed = 0;
        for (int ring = 2; ring <= 8 && placed < count; ring++)
            for (int z = hall.Z - ring; z <= hall.MaxZ + ring && placed < count; z++)
            for (int x = hall.X - ring; x <= hall.MaxX + ring && placed < count; x++)
            {
                bool edge = x == hall.X - ring || x == hall.MaxX + ring || z == hall.Z - ring || z == hall.MaxZ + ring;
                if (!edge || !w.InBounds(x, 0, z)) continue;
                int y = Walk.GroundLevel(w, x, z);
                if (y < 0 || _sim.Walkable.Node(x, z, y) < 0 || _sim.Buildings.At(x, y, z) != null) continue;
                int id = _sim.SpawnUnit(p, own.Id, x, z, y);
                if (id <= 0) continue;
                _mustered.Add(id);
                placed++;
                Mustered++;
            }
    }

    /// <summary>Once the waves are all beaten, those Call to arms called up go home and the beasts bound to the survivor slink back into the wild (both leave the map).</summary>
    private void SendHome(int p)
    {
        foreach (int id in _mustered)
        {
            int i = _sim.Units.IndexOf(id);
            if (i >= 0 && _sim.Units.Owner[i] == p) _sim.Units.Remove(id);
        }
        _mustered.Clear();
    }

    /// <summary>With Hearth fires, every unit of the survivor's healed whole once a wave is beaten.</summary>
    private void Rest(int p)
    {
        if (!Holds(SurvivalBoonKind.Hearth)) return;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == p && u.Hp[i] > 0 && _sim.Combat.HealWhole(i)) Rested++;
    }

    private void MixBoons(Action<long> mix)
    {
        foreach (var b in _held) mix(b.Index);
        mix(-1);
        foreach (var b in _offer) mix(b.Index);
        mix(OfferedAfter); mix(_graveTally); mix(_nextBolt); mix(Bounty); mix(Burst); mix(Raised); mix(Turned); mix(Mustered); mix(Bolts); mix(Rested);
        foreach (int id in _raised) mix(id);
        mix(-2);
        foreach (int id in _mustered) mix(id);
    }
}
