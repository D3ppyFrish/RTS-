using System;
using System.Linq;
using Rts.Sim.Cinematics;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Issue #757: the intro film, a staged match the core directs tick by tick (<see cref="IntroFilm"/>) and the game
/// films. What the film shows has to really happen in it: the landing, the six peoples before their halls, the town,
/// the battle and the dark power waking.
/// </summary>
public class IntroFilmTests
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>One play of the film from start to end, with what was seen on the way.</summary>
    private sealed class Played
    {
        public readonly IntroFilm Film = new();
        public readonly ulong Hash;
        public readonly long Ticks;
        public int ShipsAtStart, AshoreByTownScene, CampAtStart, HallAtTownScene, ArmyAtMarch, HostAtMarch;
        public int MostRituals, DarkBeforeItsScene, DarkAtEnd, ArmyAtBattle, HostAtBattle;
        public bool HostileInBattle;
        public readonly int[] CourtsAtStart = new int[IntroFilm.Factions.Length];
        public readonly int[] HallsAtStart = new int[IntroFilm.Factions.Length];

        public Played()
        {
            var sim = Film.Sim;
            var u = sim.Units;
            ShipsAtStart = Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == IntroFilm.Settlers && sim.Content.Units[u.Def[i]].IsBoat);
            CampAtStart = sim.Landings.Camp(IntroFilm.Settlers) != null ? 1 : 0;
            for (int p = 1; p < IntroFilm.Factions.Length; p++)
            {
                HallsAtStart[p] = sim.Economy.TownHall(p) != null ? 1 : 0;
                CourtsAtStart[p] = Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == p);
            }
            var playback = Film.Playback();
            long town = IntroFilm.Shot(IntroScene.Town).Start, march = IntroFilm.Shot(IntroScene.March).Start;
            long battle = IntroFilm.Shot(IntroScene.Battle).Start, dark = IntroFilm.Shot(IntroScene.Dark).Start;
            while (playback.Step())
            {
                long t = sim.Tick;
                if (t == town)
                {
                    HallAtTownScene = sim.Economy.TownHall(IntroFilm.Settlers) != null ? 1 : 0;
                    // Those who came in the ships and are on dry land now.
                    AshoreByTownScene = Film.Landing.Count(id => u.IndexOf(id) is >= 0 and var i
                        && !sim.Content.Units[u.Def[i]].IsBoat && u.Aboard[i] == 0);
                }
                if (t == march) (ArmyAtMarch, HostAtMarch) = (Film.Left(Film.Army), Film.Left(Film.Host));
                if (t == battle)
                {
                    (ArmyAtBattle, HostAtBattle) = (Film.Left(Film.Army), Film.Left(Film.Host));
                    HostileInBattle = sim.Truces.Hostile(IntroFilm.Settlers, IntroFilm.Orcs);
                }
                if (t == dark) DarkBeforeItsScene = sim.DarkPower.Stage;
                MostRituals = Math.Max(MostRituals, sim.GrandSpells.Rituals.Count);
            }
            Ticks = sim.Tick;
            DarkAtEnd = sim.DarkPower.Stage;
            Hash = sim.StateHash();
        }
    }

    private static readonly Lazy<Played> Once = new(() => new Played());

    [Fact]
    public void The_scenes_follow_one_another_without_a_gap_and_the_film_is_about_a_minute_long()
    {
        long at = 0;
        foreach (var shot in IntroFilm.Shots)
        {
            Assert.Equal(at, shot.Start);
            Assert.True(shot.End > shot.Start);
            Assert.Equal(shot.Scene, IntroFilm.ShotAt(shot.Start).Scene);
            Assert.Equal(shot.Scene, IntroFilm.ShotAt(shot.End - 1).Scene);
            at = shot.End;
        }
        Assert.Equal(at, IntroFilm.End);
        Assert.Equal(Enum.GetValues<IntroScene>().Length, IntroFilm.Shots.Count);
        Assert.InRange(IntroFilm.End, 45 * Tps, 90 * Tps);
        Assert.Equal(IntroScene.Title, IntroFilm.ShotAt(IntroFilm.End + 100).Scene);
    }

    [Fact]
    public void The_film_plays_to_its_end_and_twice_the_same()
    {
        var first = Once.Value;
        Assert.Equal(IntroFilm.End, first.Ticks);
        var second = new Played();
        Assert.Equal(first.Hash, second.Hash);
    }

    [Fact]
    public void The_settlers_come_by_sea_to_a_camp_and_are_ashore_with_a_hall_by_the_town_scene()
    {
        var p = Once.Value;
        Assert.True(p.ShipsAtStart >= 1);
        Assert.Equal(1, p.CampAtStart);
        Assert.True(p.Film.Landing.Count >= 12);
        Assert.Equal(p.Film.Landing.Count, p.AshoreByTownScene);
        Assert.Equal(1, p.HallAtTownScene);
        Assert.True(p.Film.TownBuildings >= 12, $"the town has {p.Film.TownBuildings} buildings");
    }

    [Fact]
    public void Each_of_the_six_peoples_there_before_them_has_a_hall_and_its_soldiers_drawn_up()
    {
        var p = Once.Value;
        for (int k = 1; k < IntroFilm.Factions.Length; k++)
        {
            Assert.Equal(1, p.HallsAtStart[k]);
            Assert.True(p.CourtsAtStart[k] >= 20, $"{IntroFilm.Factions[k]} drew up {p.CourtsAtStart[k]}");
        }
    }

    [Fact]
    public void The_two_armies_march_whole_meet_on_an_open_field_and_both_lose_soldiers()
    {
        var p = Once.Value;
        Assert.True(p.Film.FieldRoughness >= 0, "a field was found");
        Assert.True(p.Film.Army.Count >= 40 && p.Film.Host.Count >= 40);
        Assert.Equal(p.Film.Army.Count, p.ArmyAtMarch);
        Assert.Equal(p.Film.Host.Count, p.HostAtMarch);
        Assert.Equal(p.Film.Army.Count, p.ArmyAtBattle);
        Assert.Equal(p.Film.Host.Count, p.HostAtBattle);
        Assert.True(p.HostileInBattle);
        Assert.True(p.Film.Left(p.Film.Army) < p.Film.Army.Count, "the army lost nobody");
        Assert.True(p.Film.Left(p.Film.Host) < p.Film.Host.Count - 8, "the host lost too few");
        // Nobody is wiped out: the film leaves the war undecided.
        Assert.True(p.Film.Left(p.Film.Army) > 0 && p.Film.Left(p.Film.Host) > 0);
    }

    [Fact]
    public void A_grand_spell_is_worked_over_the_battle()
    {
        Assert.True(Once.Value.MostRituals >= 1);
    }

    [Fact]
    public void The_dark_power_sleeps_until_its_scene_and_is_fully_awake_at_the_end()
    {
        var p = Once.Value;
        Assert.Equal(0, p.DarkBeforeItsScene);
        Assert.Equal(World.AwakeningSystem.Stages, p.DarkAtEnd);
    }
}
