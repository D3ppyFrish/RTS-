using System;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// The dragon (<see cref="UnitDef.Dragon"/>; see "The dragon" under Monsters and taming in docs/rules.md). It is a roaming
/// boss (<see cref="LairDef.Rampage"/>, see <c>MonsterSystem.Rampage.cs</c>) that flies (<see cref="UnitDef.Flight"/>) and
/// fights with telegraphed moves (<see cref="BossDef"/>); on top of those, once a second:
/// <list type="bullet">
/// <item><b>The hoard</b>: it sleeps on <see cref="DragonDef.Hoard"/> gold. While it sleeps (or rests between rampages) a
/// player's worker standing within <see cref="DragonDef.Reach"/> of the den takes <see cref="DragonDef.Steal"/> of it a
/// second into its owner's storage nearest it. The first theft wakes it: it sets out <see cref="DragonDef.WakeTicks"/>
/// later, if it was not about to already, and goes for the thief's town first. Everyone is told who robbed it.</item>
/// <item><b>Fair warning</b>: <see cref="DragonDef.WarnTicks"/> before it sets out, every player with a storage is told it
/// is stirring (<see cref="GameEventKind.DragonStirs"/>); the player whose town it goes for is told again as it sets out
/// (<see cref="GameEventKind.BossRampage"/>).</item>
/// <item><b>Scorched forests</b>: out on a rampage and up in the air, each second it sets alight the tree under it with a
/// chance of <see cref="DragonDef.Scorch"/> percent (in weather a fire can be lit in), so its flight paths burn.</item>
/// </list>
/// It cannot be tamed: whoever kills it takes the reward and what is left of the hoard, Orcs too (see <see cref="Clear"/>).
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Gold stolen from dragons' hoards since the match began.</summary>
    public int DragonGoldStolen { get; private set; }

    /// <summary>Trees dragons set alight flying over them since the match began.</summary>
    public int DragonScorched { get; private set; }

    /// <summary>Once a second for a dragon's lair, before its rampage is driven: its hoard, the warning and its fire.</summary>
    private void Dragon(Lair lair, DragonDef dragon)
    {
        long tick = _sim.Tick;
        if (lair.Rampage is RampageState.Asleep or RampageState.Resting)
        {
            Slumber(lair, tick);
            if (dragon.Steal > 0 && lair.Hoard[(int)Good.Gold] > 0) Robbed(lair, dragon);
            if (!lair.Stirred && dragon.WarnTicks > 0 && tick >= lair.RampageTick - dragon.WarnTicks)
            {
                lair.Stirred = true;
                int seconds = (int)Math.Max(0, (lair.RampageTick - tick) / Simulation.TicksPerSecond);
                for (int p = 0; p < Simulation.WildPlayer; p++)
                    if (StorageNearest(lair.X, lair.Z, p) != null) _sim.Events.DragonStirs(p, lair, seconds);
            }
            return;
        }
        lair.Stirred = false;
        lair.Thief = -1;
        lair.Sleeping = false;
        if (dragon.Scorch > 0) Scorch(lair, dragon);
    }

    /// <summary>Seconds a dragon woken at its den by a hurt stays awake after its last fight before it lies down again.</summary>
    public const int DragonRousedSeconds = 30;

    /// <summary>
    /// Between rampages the dragon lies asleep on its hoard (<see cref="Lair.Sleeping"/>, <see cref="UnitStore.Asleep"/>),
    /// so a thief can creep in. A hurt wakes it (as any sleeper), and it fights at its den until it has had nobody to fight
    /// for <see cref="DragonRousedSeconds"/>; it wakes for good as it sets out.
    /// </summary>
    private void Slumber(Lair lair, long tick)
    {
        var u = U;
        bool setsOut = tick + Simulation.TicksPerSecond >= lair.RampageTick;
        foreach (int id in lair.PackIds)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            if (setsOut)
            {
                u.Asleep[i] = 0;
                lair.Sleeping = false;
                continue;
            }
            if (lair.Sleeping && u.Asleep[i] == 0)
            {
                lair.Sleeping = false; // something hurt it
                lair.RousedUntil = tick + DragonRousedSeconds * Simulation.TicksPerSecond;
            }
            if (u.Target[i] != 0) lair.RousedUntil = tick + DragonRousedSeconds * Simulation.TicksPerSecond;
            if (!lair.Sleeping && tick >= lair.RousedUntil && u.Target[i] == 0 && DenDistance2(i, lair) <= Fix64.FromInt(RestReach * RestReach))
                lair.Sleeping = true;
            if (lair.Sleeping) u.Asleep[i] = Math.Max(u.Asleep[i], 3 * Simulation.TicksPerSecond);
        }
    }

    /// <summary>Workers of the players' in the sleeping dragon's hoard each take some of its gold; the first theft wakes it.</summary>
    private void Robbed(Lair lair, DragonDef dragon)
    {
        var u = U;
        long reach2 = (long)dragon.Reach * dragon.Reach;
        for (int i = 0; i < u.Count && lair.Hoard[(int)Good.Gold] > 0; i++)
        {
            int p = u.Owner[i];
            if (p >= Simulation.WildPlayer || u.Hp[i] <= 0 || u.Subdued[i] || u.Aboard[i] != 0 || Def(i).Role != UnitRole.Worker) continue;
            long dx = u.X[i].FloorToInt() - lair.X, dz = u.Z[i].FloorToInt() - lair.Z;
            if (dx * dx + dz * dz > reach2 || Math.Abs(u.Y[i] - lair.Y) > GuardHeight * 2) continue;
            if (Economy.NearestStorage(p, u.X[i].FloorToInt(), u.Z[i].FloorToInt()) is not { } store) continue;
            int n = Math.Min(dragon.Steal, lair.Hoard[(int)Good.Gold]);
            store.Stock[(int)Good.Gold] += n;
            lair.Hoard[(int)Good.Gold] -= n;
            lair.Stolen += n;
            DragonGoldStolen += n;
            if (lair.Thief >= 0) continue;
            // The first theft: it wakes, and goes for the thief's town first (NextTown tries the player after RampagePlayer).
            lair.Thief = p;
            lair.RampagePlayer = (p + Simulation.WildPlayer - 1) % Simulation.WildPlayer;
            lair.RampageTick = Math.Min(lair.RampageTick, _sim.Tick + dragon.WakeTicks);
            lair.Stirred = true;
            for (int q = 0; q < Simulation.WildPlayer; q++)
                if (StorageNearest(lair.X, lair.Z, q) != null) _sim.Events.DragonRobbed(q, lair, p);
        }
    }

    /// <summary>Out on a rampage and up in the air, the dragon may set the tree under it alight.</summary>
    private void Scorch(Lair lair, DragonDef dragon)
    {
        var u = U;
        foreach (int id in lair.PackIds)
        {
            int i = u.IndexOf(id);
            if (i < 0 || !_sim.Movement.Aloft(i)) continue;
            ulong roll = (_sim.Seed ^ (ulong)_sim.Tick * 0x9E3779B97F4A7C15UL ^ (ulong)id * 0xC2B2AE3D27D4EB4FUL) >> 33;
            if ((int)(roll % 100) >= dragon.Scorch) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            int y = _sim.Movement.GroundUnder(x, z) - 1;
            if (!FireSystem.CanBurn(World.Get(x, y, z))) continue;
            if (_sim.Fire.IgniteAround(x, y, z, Simulation.WildPlayer) > 0) DragonScorched++;
        }
    }

    /// <summary>True if the lair is a dragon's (for the game's panels and the computer players).</summary>
    public bool IsDragon(Lair lair) => lair.Monster.Dragon != null;
    /// <summary>
    /// Where a dragon goes when nobody has robbed it: the storage nearest it of the player with the most gold in storage
    /// (it is drawn to gold), the last player it visited only if nobody else has storage; ties to the one who comes next in
    /// turn after the last. Null with nobody's storage on the map.
    /// </summary>
    private Building? RichestTown(Lair lair, int x, int z)
    {
        Span<long> gold = stackalloc long[Simulation.WildPlayer];
        Span<bool> has = stackalloc bool[Simulation.WildPlayer];
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner < 0 || b.Owner >= Simulation.WildPlayer || !b.Active || !b.Def.Storage) continue;
            has[b.Owner] = true;
            gold[b.Owner] += b.Stock[(int)Good.Gold];
        }
        int best = -1;
        for (int k = 1; k <= Simulation.WildPlayer; k++)
        {
            int p = ((lair.RampagePlayer < 0 ? -1 : lair.RampagePlayer) + k + Simulation.WildPlayer) % Simulation.WildPlayer;
            if (!has[p] || (p == lair.RampagePlayer && best >= 0)) continue;
            if (p == lair.RampagePlayer) { best = p; continue; }
            if (best < 0 || best == lair.RampagePlayer || gold[p] > gold[best]) best = p;
        }
        return best < 0 ? null : StorageNearest(x, z, best);
    }
}
