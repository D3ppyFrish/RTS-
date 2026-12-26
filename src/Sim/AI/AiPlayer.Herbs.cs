using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.AI;

// Herbs from the swamps (issue #414), from Normal up. While it has a unit that heals and less than HerbsWanted herbs in
// storage, it keeps HerbPickers workers picking the herb plants it has seen within HerbReach columns of one of its storage
// buildings: the plant nearest that storage that nobody else is working, off the corrupted ground, with no rival soldier it sees within
// HerbDanger columns. It sends an idle worker first, else one digging stone, the nearest; it moves on to the rest of the
// clump by itself, and back to other work once the plants or the need run out. It looks for plants afresh at most every
// HerbLookTicks. The numbers are first guesses for playtesting.
public sealed partial class AiPlayer
{
    /// <summary>It picks herbs while it has fewer than this in storage (and a unit that heals).</summary>
    public const int HerbsWanted = 30;
    /// <summary>Most workers it keeps picking herbs.</summary>
    public const int HerbPickers = 1;
    /// <summary>Furthest (columns, either way) from one of its storage buildings a herb plant it sends a worker to may be.</summary>
    public const int HerbReach = 64;
    /// <summary>It sends no worker to a plant with a rival soldier it sees this close (columns).</summary>
    public const int HerbDanger = 12;
    /// <summary>Ticks between its looks for herb plants.</summary>
    public const int HerbLookTicks = 20 * Tps;

    // Workers it sent to pick herbs (by id), when it last sent any and when it last looked for plants.
    private readonly List<int> _herbalists = new();
    private long _herbsAt = long.MinValue / 2, _herbLookAt = long.MinValue / 2;

    /// <summary>Workers it has sent to pick herbs (by id; for the tests and the match runner).</summary>
    public IReadOnlyList<int> HerbalistIds => _herbalists;

    /// <summary>Times it has sent a worker to pick herbs.</summary>
    public int HerbSends { get; private set; }

    /// <summary>Keeps a worker on the herb plants near the town while it has a healer and few herbs.</summary>
    private void Herbs(Simulation sim, Action<Command> issue)
    {
        var u = sim.Units;
        if (sim.Tick - _herbsAt >= 2 * Tps)
            _herbalists.RemoveAll(id => !u.Exists(id) || !OnHerbs(u, u.IndexOf(id)));
        if (sim.Economy.Stock(Player, Good.Herbs) >= HerbsWanted) return;
        bool healer = false;
        int onHerbs = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player) continue;
            healer |= sim.Content.Units[u.Def[i]].Heal > 0;
            if (OnHerbs(u, i)) onHerbs++;
        }
        if (!healer || onHerbs >= HerbPickers || sim.Tick - _herbLookAt < HerbLookTicks) return;
        _herbLookAt = sim.Tick;
        if (HerbPlant(sim) is not var (hx, hy, hz)) return;

        // An idle worker first, then one digging stone; the nearest the plant.
        var near = new List<(int Rank, long D, int Id)>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || sim.Content.Units[u.Def[i]].Role != UnitRole.Worker || u.Rout[i] > 0) continue;
            if (_passMiners.Contains(u.Id[i]) || _woodSent.Contains(u.Id[i]) || _charcoalers.Contains(u.Id[i]) || AtHall(u.Id[i])) continue;
            bool idle = u.Job[i] == UnitJob.None && u.Order[i] == UnitOrder.Idle && !u.Held[i] && Free(sim, i);
            bool stone = u.Job[i] == UnitJob.Gather && u.JobBlock[i] == BlockType.Stone && u.CarryAmount[i] == 0;
            if (!idle && !stone) continue;
            near.Add((idle ? 0 : 1, Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz), u.Id[i]));
        }
        if (near.Count == 0) return;
        near.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.D != b.D ? a.D.CompareTo(b.D) : a.Id.CompareTo(b.Id));
        var ids = new int[Math.Min(HerbPickers - onHerbs, near.Count)];
        for (int k = 0; k < ids.Length; k++) ids[k] = near[k].Id;
        issue(new GatherCommand(Player, ids, hx, hy, hz));
        _herbalists.AddRange(ids);
        _herbsAt = sim.Tick;
        HerbSends++;
        Note(sim, $"sends a worker to pick herbs at {hx},{hz}");
    }

    /// <summary>True if unit i is picking herbs (or carrying them in).</summary>
    private static bool OnHerbs(UnitStore u, int i) => u.Job[i] == UnitJob.Gather && u.JobBlock[i] == BlockType.Herb;

    /// <summary>
    /// The herb plant to send a worker to: of the plants it has seen within <see cref="HerbReach"/> columns of one of its
    /// finished storage buildings (standing on the ground, open to the sky), the nearest such storage that nobody is working,
    /// off the corrupted ground, with no rival soldier it sees within <see cref="HerbDanger"/>; or null.
    /// </summary>
    public (int X, int Y, int Z)? HerbPlant(Simulation sim)
    {
        var w = sim.World;
        (int X, int Y, int Z)? best = null;
        long bestD = long.MaxValue;
        foreach (var store in sim.Buildings.All)
        {
            if (store.Owner != Player || !store.Active || !store.Def.Storage) continue;
            var (mx, mz) = Middle(store);
            for (int z = Math.Max(0, mz - HerbReach); z <= Math.Min(w.SizeZ - 1, mz + HerbReach); z++)
            for (int x = Math.Max(0, mx - HerbReach); x <= Math.Min(w.SizeX - 1, mx + HerbReach); x++)
            {
                long d = Dist2(x, z, mx, mz);
                if (d >= bestD || sim.Vision.At(Player, x, z) == Sight.Unseen) continue;
                int y = w.SurfaceHeight(x, z);
                if (y < 0 || w.Get(x, y, z) != BlockType.Herb || sim.Economy.Claimed(x, y, z) || KeepsOff(sim, x, z)) continue;
                if (NearestEnemy(sim, x, z, HerbDanger, soldiersOnly: true) >= 0) continue;
                (bestD, best) = (d, (x, y, z));
            }
        }
        return best;
    }
}
