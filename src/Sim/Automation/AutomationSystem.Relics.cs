using System;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Heroes fetching relics (see "Hero relics" in docs/rules.md): for a player who lets the game pick their heroes'
/// skills (<see cref="HeroSystem.Auto"/>, the hero row's Auto skills button), once a second each of their heroes that
/// stands idle, out of the fight and not badly hurt walks onto the nearest dropped relic it can take up
/// (<see cref="DroppedItemSystem.CanTake"/>) lying where the player sees within <see cref="RelicFetchReach"/> columns,
/// unless an enemy fighter stands within <see cref="RelicDanger"/> columns of it.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Columns from a hero within which it goes for a dropped relic on its own.</summary>
    public const int RelicFetchReach = 20;
    /// <summary>It leaves a relic alone while an enemy fighter stands within this many columns of it.</summary>
    public const int RelicDanger = 8;

    private void StepHeroRelics()
    {
        var items = _sim.Items.Items;
        if (items.Count == 0 || _sim.Tick % Tps != 3) return;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            int p = u.Owner[i];
            if (p >= Simulation.WildPlayer || !_sim.Heroes.Auto(p) || !_sim.Heroes.IsHero(i)) continue;
            if (!Idle(i) || u.Target[i] != 0 || u.TargetBuilding[i] != 0 || u.Aboard[i] != 0 || u.Held[i]) continue;
            if ((long)u.Hp[i] * 2 < _sim.MaxHpOf(i)) continue;
            DroppedItem? best = null;
            long bestD = (long)RelicFetchReach * RelicFetchReach + 1;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            foreach (var item in items)
            {
                if (item.Relic == null || !_sim.Items.CanTake(i, item)) continue;
                long dx = item.X - x, dz = item.Z - z, d = dx * dx + dz * dz;
                if (d >= bestD || !_sim.Vision.Sees(p, item.X, item.Z) || EnemyFighterNear(p, item.X, item.Z)) continue;
                best = item;
                bestD = d;
            }
            if (best != null) Issue(new MoveCommand(p, new[] { u.Id[i] }, best.X, best.Z, best.Y));
        }
    }

    private bool EnemyFighterNear(int player, int x, int z)
    {
        var u = U;
        long r2 = (long)RelicDanger * RelicDanger;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Hp[j] <= 0 || !_sim.Truces.Hostile(player, u.Owner[j])) continue;
            var def = _sim.Content.Units[u.Def[j]];
            if (!def.CanAttack || def.Role == UnitRole.Worker) continue;
            long dx = u.X[j].FloorToInt() - x, dz = u.Z[j].FloorToInt() - z;
            if (dx * dx + dz * dz <= r2) return true;
        }
        return false;
    }
}
