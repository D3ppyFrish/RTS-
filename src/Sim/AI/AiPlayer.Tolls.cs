using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Pay, fight or go round (see "Armies at the troll bridge" in docs/rules.md). From Normal up, a wave on the march that comes
// to a toll town on its way (ArmySystem.TollAhead) chooses as an army does (ArmySystem.ChooseToll): strong enough, it storms
// the town, lighting firebrands first if the trolls heal, breaks the stone and marches on to where it was going; with gold
// to spare it pays as it goes; otherwise it goes round, and the toll ground is one of its dangers for its next marches too.
public sealed partial class AiPlayer
{
    // The toll town the wave last chose about (id, 0 for none), the wave it was (by _waves), what it chose and whether it lit firebrands.
    private int _tollTown, _tollWave = -1;
    private TollChoice _tollChoice;
    private bool _tollLit;
    // The toll towns it chose to go round, and until when (tick).
    private readonly List<(int Town, long Until)> _tollShun = new();

    /// <summary>What its wave last chose at a toll town on its way, and how often each way since the match began.</summary>
    public TollChoice WaveToll => _tollChoice;
    public int WaveTollsPaid { get; private set; }
    public int WaveTollsFought { get; private set; }
    public int WaveTollsGoneRound { get; private set; }

    /// <summary>The dangers it knows of (<see cref="ArmySystem.Perils"/>) and the toll grounds it chose to go round.</summary>
    private List<Peril> WavePerils(Simulation sim)
    {
        var perils = sim.Armies.Perils(Player);
        _tollShun.RemoveAll(s => s.Until <= sim.Tick);
        foreach (var (id, _) in _tollShun)
            if (sim.Cities.Get(id) is { } town && !sim.Armies.Shuns(Player, town)) perils.Add(ArmySystem.TollPeril(town));
        return perils;
    }

    /// <summary>
    /// The wave and a toll town on its way (see the top of this file): true while it storms the town, or when it has just
    /// been sent round it (its other orders wait).
    /// </summary>
    private bool TollWave(Simulation sim, Action<Command> issue)
    {
        if (Level < AiLevel.Normal || _wave.Count == 0) return false;
        if (_tollWave != _waves) (_tollWave, _tollTown, _tollChoice) = (_waves, 0, TollChoice.None);
        var u = sim.Units;
        var (cx, cz) = Centroid(sim, _wave);
        (int X, int Z)? goal = _stage;
        if (goal == null && sim.Buildings.Get(_waveBuilding) is { } b) goal = (b.X, b.Z);
        CityState? town = _tollChoice == TollChoice.Fight && _tollTown != 0 ? sim.Cities.Get(_tollTown) : null;
        if (town == null && goal is var (gx, gz)) town = sim.Armies.TollAhead(Player, cx, cz, gx, gz);
        if (town == null)
        {
            _tollTown = 0;
            return false;
        }
        var fit = new List<int>(_wave.Count);
        foreach (int id in _wave)
            if (u.IndexOf(id) is var i && i >= 0) fit.Add(i);
        if (_tollTown != town.Id)
        {
            _tollTown = town.Id;
            _tollLit = false;
            _tollChoice = sim.Armies.ChooseToll(Player, fit, town);
            string name = town.Def.Name.ToLowerInvariant();
            switch (_tollChoice)
            {
                case TollChoice.Pay:
                    WaveTollsPaid++;
                    Note(sim, $"pays the {name}'s toll for its wave");
                    break;
                case TollChoice.Fight:
                    WaveTollsFought++;
                    Note(sim, $"storms the {name} on its way");
                    break;
                case TollChoice.GoRound:
                    WaveTollsGoneRound++;
                    Note(sim, $"goes round the {name}");
                    _tollShun.Add((town.Id, sim.Tick + ArmySystem.ShunSeconds * Tps));
                    if (_stage is var (sx, sz))
                    {
                        _via = sim.Armies.Detour(WavePerils(sim), cx, cz, sx, sz, out _);
                        if (_via is var (vx, vz))
                        {
                            MarchLine(sim, vx, vz, cx, cz, issue);
                            return true;
                        }
                    }
                    break;
            }
        }
        if (_tollChoice != TollChoice.Fight) return false;
        if (town.Holder == Player || sim.Cities.Totem(town) is not { } totem)
        {
            // Taken: on to where it was going, free.
            _tollChoice = TollChoice.None;
            if (_stage is var (sx, sz)) MarchLine(sim, sx, sz, cx, cz, issue);
            else if (goal is var (ex, ez)) issue(new AttackMoveCommand(Player, _wave.ToArray(), ex, ez));
            return true;
        }
        if (!_tollLit)
        {
            _tollLit = true;
            var brands = new List<int>();
            bool heals = false;
            foreach (int id in town.Guards)
                if (u.IndexOf(id) is var g && g >= 0 && sim.Content.Units[u.Def[g]] is { Regen: > 0, SearTicks: > 0 }) heals = true;
            if (heals)
                foreach (int i in fit)
                    if (CombatSystem.CanBearBrand(sim.Content.Units[u.Def[i]]) && !sim.Combat.Brand(i)) brands.Add(u.Id[i]);
            if (brands.Count > 0) issue(new FirebrandCommand(Player, brands.ToArray()));
        }
        var go = new List<int>();
        foreach (int i in fit)
            if (u.TargetBuilding[i] != totem.Id && u.Target[i] == 0) go.Add(u.Id[i]);
        if (go.Count > 0) issue(new AttackBuildingCommand(Player, go.ToArray(), totem.Id));
        return true;
    }
}
