using System;
using System.Collections.Generic;
using Rts.Sim.Automation;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Enchanted sleep (the Fey's enchanters, see "The Fey" in docs/rules.md), at every level. Each of its ready enchanters
// with the mana for it casts a sleep on the rival soldiers it sees within its range: on the one of them whose sleep would
// catch the most of them, if that is at least SleepLeast (RichSleepLeast with mana to spare, see AiPlayer.Surplus.cs). Asleep, they neither strike nor walk, and the Fey's light
// troops cut them down one by one.
public sealed partial class AiPlayer
{
    /// <summary>Fewest rival soldiers a sleep must catch for its enchanter to cast it.</summary>
    public const int SleepLeast = 3;

    /// <summary>
    /// Columns past its range a ready enchanter looks for a bunch to put to sleep: one there, and none in range, has it
    /// step up to within its range of them (at most once every SleepStepTicks), to cast the moment it gets there. Without
    /// it enchanters stood 10 to 25 columns behind the rivals coming at their army, out of range, until the rivals were
    /// in the fight and a sleep would only be broken by the next blow.
    /// </summary>
    public const int SleepStep = 12, SleepStepTicks = 3 * Tps;
    private readonly SortedDictionary<int, long> _sleepStep = new();
    /// <summary>Times its enchanters stepped up to cast a sleep.</summary>
    public int SleepSteps { get; private set; }

    /// <summary>
    /// True while caster <paramref name="id"/> is stepping up to cast a sleep, or (see AiPlayer.Surplus.cs) a pall or a
    /// curse: no other errand takes it off it.
    /// </summary>
    private bool SteppingToSleep(Simulation sim, int id) =>
        (_sleepStep.TryGetValue(id, out long at) && sim.Tick - at < SleepStepTicks) || SteppingToCast(sim, id);

    /// <summary>Sleeps its enchanters have cast on rival soldiers.</summary>
    public int SleepsCast { get; private set; }

    /// <summary>Has its ready enchanters cast a sleep on the rival soldiers they see bunched within their range.</summary>
    private void Slumber(Simulation sim, Action<Command> issue)
    {
        var u = sim.Units;
        var combat = sim.Combat;
        var rules = sim.Content.Combat.Slumber;
        int mana = sim.Economy.Player(Player).Mana;
        if (mana < rules.Mana) return;
        int least = ManaRich(sim) ? RichSleepLeast : SleepLeast;
        List<int>? soldiers = null;
        for (int i = 0; i < u.Count && mana >= rules.Mana; i++)
        {
            if (u.Owner[i] != Player || !combat.ReadyToSlumber(i)) continue;
            if (soldiers == null)
            {
                // Its own fighters, to leave out the rival soldiers already locked with them: blows wake sleepers.
                var own = new List<int>();
                for (int f = 0; f < u.Count; f++)
                    if (u.Owner[f] == Player && u.Rout[f] == 0 && CastSense.Fighter(sim, f) && !combat.IsIllusion(f)) own.Add(f);
                // The rival soldiers it sees that could fall asleep, are awake and are not in the fight yet.
                soldiers = new List<int>();
                for (int e = 0; e < u.Count; e++)
                {
                    if (!Rival(u.Owner[e]) || combat.IsAsleep(e) || !combat.Sleepable(e)) continue;
                    var def = sim.Content.Units[u.Def[e]];
                    if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) continue;
                    if (!sim.Vision.SeesUnit(Player, e) || CastSense.Engaged(sim, e, own)) continue;
                    soldiers.Add(e);
                }
            }
            if (soldiers.Count < least) return;
            int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
            long range2 = (long)rules.Range * rules.Range, radius2 = (long)rules.Radius * rules.Radius;
            long reach2 = (long)(rules.Range + SleepStep) * (rules.Range + SleepStep);
            int best = 0, bx = 0, bz = 0, far = 0, fx = 0, fz = 0;
            foreach (int s in soldiers)
            {
                int sx = u.X[s].FloorToInt(), sz = u.Z[s].FloorToInt();
                long d2 = Dist2(cx, cz, sx, sz);
                if (d2 > reach2) continue;
                int caught = 0;
                foreach (int o in soldiers)
                    if (Math.Abs(u.Y[o] - u.Y[s]) <= rules.Height && Dist2(sx, sz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) <= radius2) caught++;
                if (d2 <= range2) { if (caught > best) (best, bx, bz) = (caught, sx, sz); }
                else if (caught > far) (far, fx, fz) = (caught, sx, sz);
            }
            if (best < least)
            {
                // None in range, but a bunch a little further off: it steps up to the edge of its range of them.
                if (far >= least && (sim.Tick - _sleepStep.GetValueOrDefault(u.Id[i], long.MinValue / 2)) >= SleepStepTicks)
                {
                    _sleepStep[u.Id[i]] = sim.Tick;
                    long dx = cx - fx, dz = cz - fz, d = Math.Max(1, IntMath.ISqrt(dx * dx + dz * dz));
                    int keep = rules.Range - 2;
                    issue(new MoveCommand(Player, new[] { u.Id[i] }, fx + (int)(dx * keep / d), fz + (int)(dz * keep / d)));
                    SleepSteps++;
                }
                continue;
            }
            issue(new SlumberCommand(Player, new[] { u.Id[i] }, bx, bz));
            mana -= rules.Mana;
            SleepsCast++;
            Note(sim, $"casts an enchanted sleep on {Math.Min(best, rules.Most)} rival soldiers");
            // Those it puts to sleep are taken off the list, so the next enchanter picks others.
            soldiers.RemoveAll(o => Dist2(bx, bz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) <= radius2);
        }
    }
}
