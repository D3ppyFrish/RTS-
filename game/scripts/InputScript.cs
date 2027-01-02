using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Scripted mouse and keyboard input for automated screenshot tests (--input="..." or --input-file=PATH).
/// Steps are separated by ';' or new lines and run one after another, a frame at a time:
///   wait N               let N frames pass
///   draw on|off          in a run that draws every frame (--draw=all, to film it): stop drawing the frames, to pass
///                        quickly over a long wait, and start again
///   ticks N              let the simulation run N ticks, or until the match is over for you or a replay ends (gives up
///                        after a few seconds if paused)
///   untilmission WHAT [N] a story mission: until stage N starts (stage N), a force of the current stage is out (force),
///                        it is won (won) or over (over)
///   lookmission [YAW PITCH DISTANCE]   the camera where the mission panel's Look button takes it
///   lookconquest [YAW PITCH DISTANCE]  the camera on the honour guard a conquest battle started with
///   missionmarch         every soldier of yours on an attack-move to the mission's objective
///   intro TICK|SCENE[+S]|over   the intro film (--intro) skips ahead to that tick of its match, or S seconds into that
///                        scene (landfall, orcs, elves, dwarves, deepfolk, fey, gravebound, town, march, battle, dark,
///                        title), and waits until it is there; over: waits until it has ended and the start screen shows
///   waitmatch            wait until a match is running (after Start match on the start screen; gives up
///                        after a minute)
///   key SPEC[*N]         press and release a key N times: space, pagedown, t, 1, ctrl+1, minus, ...
///   type TEXT            type TEXT into the focused text box (the chat line after "key enter")
///   waitchat N           wait until a networked match's chat has N messages (gives up after a minute)
///   mouse X,Y            move the mouse (dragging if a button is held)
///   down X,Y [right]     press a mouse button (left by default); "here" for X,Y: where the mouse is
///   up X,Y [right]       release it
///   click X,Y [right] [ctrl] [shift] [alt]   press and release, optionally holding Ctrl, Shift or Alt
///   mouseworld X,Y,Z     move the mouse to the top of block (X, Y, Z) as the camera sees it now (a Y
///                        of g means the highest solid block in that column, g+N that many blocks above
///                        it: g+1 is the middle of a unit standing there)
///   clickworld X,Y,Z [right] [ctrl] [shift] [alt]   click the top of block (X, Y, Z)
///   clickmap X,Z [right] [ctrl]   click the minimap where block column (X, Z) is drawn
///   clickui NAME [right] click (right-click with right) the middle of the visible HUD control with that node name (tech_roads,
///                        train_worker, build_house, techs_button, ...)
///   select NAME N|TEXT   pick item N (from 0) of the visible option list with that node name, or the first
///                        whose text starts with TEXT (any case; _ for a space), as a click on it does
///   spin NAME V          set the visible number box or slider with that node name to V
///   drag X1,Y1 X2,Y2     left-drag from one point to another and release
///   dragworld X1,Y1,Z1 X2,Y2,Z2   left-drag from the top of one block to the top of another
///   place X1,Y1,Z1 X2,Y2,Z2   place stone in every empty block of the box, as the terrain tool's right
///                        click does (a Y of g+N counts from the highest solid block at X1, Z1)
///   blocks X1,Y1,Z1 X2,Y2,Z2 BLOCK   test mode: set every block of the box to BLOCK (Air, Water, Stone, ...),
///                        as the test panel's blocks do (a Y of g+N counts from the highest solid block at X1, Z1)
///   spawn UNIT X,Z [N] [OWNER]   test mode: put down N (1) units of that kind for OWNER (you) at column (X, Z)
///                        ("event" for X,Z: by the world event coming or on)
///   break OWNER                  test mode: every soldier of that player broken, on its last hit point (prisoners)
///   valor A,B,C                  your newest soldiers earn A, B, C valour (newest first) toward their veteran ranks
///   surrender [rivals]           you give up the match, or with "rivals" every other player in it does
///   tree X,Z [KIND]   test mode: grow a tree (broadleaf, or that kind) on column (X, Z)
///   building ID X,Z [OWNER]   test mode: put down that building, finished, for OWNER (you), its corner at column (X, Z)
///                        ("eventDX,DZ" for X,Z: that far off the world event coming or on)
///   clear X,Z RADIUS     test mode: take away every unit and building within RADIUS columns of (X, Z), nothing left behind
///   site ID X,Z          all your workers start building that building, its corner at column (X, Z)
///   repair X,Z           all your workers mend the building on column (X, Z)
///   upgrade X,Z          all your workers make the building on column (X, Z) into the next of its kind, paid for
///   camera X,Z [YAW PITCH DISTANCE]   move the camera focus to block column (X, Z); for X,Z also a place by name, as
///                        --focus takes (start0, lava, swamp, cavern, dusk, centre), or here (where the camera is)
///   lab YAW PITCH DISTANCE [SLOT [HEIGHT]]   look at the lab's row (--lab) from DISTANCE metres: at the model SLOT places
///                                     along it (0 the first; the row's middle without), HEIGHT metres up it (0.5)
///   lookomen [YAW PITCH DISTANCE]   move the camera focus to where the latest omen of the waking is
///   lookevent [YAW PITCH DISTANCE]  move the camera focus to where the world event coming or on is (its star's
///                        crater, the fair, the herd's first elk, a locust swarm's cloud)
///   lookwave [YAW PITCH DISTANCE]   move the camera focus to where Survival's next wave comes from, once told of it
///                        (else to the first monster of the last wave out)
///   hintsseen ID,ID      count those first-time hints seen already, so they never show
///   hint ID              show that first-time hint now (see HintPopup; ids in Rts.Sim.Tutorial.Hints)
///   lighting LEVEL       the Options panel's Lighting choice for this run: low, medium, high or ultra
///   hour H|off           light the world as at hour H (0 to 24) whatever the match's clock says (the look only)
///   sky WEATHER|off      show that weather's sky and light (clear, cloudy, rain, storm, fog), the look only
///   flash LEVEL|off      hold a flash of lightning at LEVEL (0 to 1) so that it can be looked at, the look only
///   env PROPERTY VALUE   set a property of the world's Environment (glow_intensity 0.4, sdfgi_enabled false, ...)
///   debugdraw MODE       draw one of the renderer's debug views (Sdfgi, SdfgiProbes, Ssao, Ssil, ...), or Disabled
///   shot PATH            save a screenshot (after the frame has been drawn; a scripted run draws only these
///                        frames, the land's meshes finished first, unless started with --draw=all)
///   print                print a "UI ..." line describing the selection, clock and slice
///   untiloil N           wait (up to 3600 frames) until N pools of boiling oil lie at the foot of the walls at once
///   untilstones N        wait (up to 3600 frames) until N stones in all have dropped through gates' murder holes
///   untilwave [warned|out|beaten N]  wait (up to 20000 frames) until Survival's next wave is told of, a wave is out, or
///                        N waves are beaten
///   untilbuilt [upgrades]  wait (up to 3600 frames) until none of your buildings is a site still being built (plans
///                        not yet started do not count; with upgrades, none being made into the next of its kind)
///   untilcoming door|grave|evolved|aboard|ashore|back [N]   wait (up to 1800 frames) until N units (1) have been drawn on their way
///                        out of a door or a grave, changing, or jumping aboard or ashore (UnitRenderer.Arrivals.cs)
///   untilspell rise|fall|open|close [N [FRAMES]]   wait (up to FRAMES frames, 1800 if not given) until the ground
///                        magic moves has begun, N times in all (1 if not given), to rise as an earth wall, to fall
///                        back as one crumbles, to open as a chasm or to close over one: for a picture of it on its way
///   waitnet paused|running   in a networked match, wait (up to 3600 frames) until a pause holds it, or until none does
///   waitnet away|back|caughtup   in a networked match, wait (up to 3600 frames) until a player's connection is lost,
///                        until no player is away, or until this PC, rejoining, has caught up with the match (issue #400)
///   waitfile PATH        wait (up to 3600 frames) until the file is there (another game window's screenshot, say)
///   quit                 exit (also happens after the last step)
/// Screen coordinates are viewport pixels (1600x900 by default).
/// </summary>
public sealed class InputScript
{
    private readonly Queue<string> _steps = new();
    // A clickui step whose control was scrolled out of view: it is scrolled into view and the step runs again next frame.
    private string? _again;
    private int _scrolledFor;
    private int _waitFrames;
    private long _waitUntilTick = -1;
    private int _tickTimeout;
    private int _waitForMatch;
    // A waitnet or waitfile step: what it waits for, and the frames left to wait.
    private Func<bool>? _until;
    private string _untilWhat = "";
    private int _untilLeft;
    // An "untilstones" step: the stones dropped it waits for (-1 for none), and the frames left to wait.
    private long _untilStones = -1;
    private int _untilFrames;
    private string? _pendingShot;
    /// <summary>Frames a "shot" step lets pass before it saves the picture, so that what it shows has been drawn.</summary>
    private const int ShotFrames = 3;
    private MouseButtonMask _held;
    private Vector2 _mouse;

    public bool Finished { get; private set; }

    /// <summary>
    /// Whether this frame has to be drawn: only the three before a "shot" step's screenshot is taken, the last
    /// of which is the one saved. A scripted run draws no other frame (see Main.HoldFrame).
    /// </summary>
    /// <summary>A run that draws every frame (--draw=all) has been told to stop drawing for now ("draw off").</summary>
    public bool DrawingOff { get; private set; }

    public bool WantsDrawing => _pendingShot != null && _waitFrames < ShotFrames;

    public InputScript(string text)
    {
        foreach (var raw in text.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var step = raw.Trim();
            if (step.Length > 0 && !step.StartsWith('#')) _steps.Enqueue(step);
        }
    }

    /// <summary>Runs the script for this frame. Call once per frame from the main node.</summary>
    public void Update(Main main)
    {
        if (Finished) return;
        if (_pendingShot != null)
        {
            // Give the frame with the latest input a chance to be drawn before grabbing it.
            if (_waitFrames-- > 0) return;
            main.SaveScreenshot(_pendingShot);
            _pendingShot = null;
        }
        if (_waitFrames > 0)
        {
            _waitFrames--;
            return;
        }
        if (_waitUntilTick >= 0)
        {
            if ((main.Sim?.Tick ?? 0) < _waitUntilTick && !main.MatchEnded && !main.ReplayEnded && _tickTimeout-- > 0) return;
            _waitUntilTick = -1;
        }
        if (_untilStones >= 0)
        {
            if ((main.Sim?.Combat.StonesDropped ?? 0) < _untilStones && !main.MatchEnded && _untilFrames-- > 0) return;
            if (_untilFrames < 0) GD.PrintErr($"Input script: {_untilStones} stones never dropped");
            _untilStones = -1;
        }
        if (_until != null)
        {
            if (!_until() && _untilLeft-- > 0) return;
            if (_untilLeft < 0) GD.PrintErr($"Input script: gave up waiting for {_untilWhat}");
            _until = null;
        }
        if (_waitForMatch > 0)
        {
            if (main.Sim == null && --_waitForMatch > 0) return;
            if (main.Sim == null) GD.PrintErr("Input script: no match started");
            _waitForMatch = 0;
        }
        while (_again != null || _steps.Count > 0)
        {
            var step = _again ?? _steps.Dequeue();
            _again = null;
            if (!Run(step, main)) return; // the step waits for later frames
        }
        Finished = true;
    }

    /// <summary>True if unit <paramref name="id"/> is out on a lair's raid.</summary>
    // Where lookgargoyle X,Z last asked to keep to (the gargoyles nearest there); none if X < 0.
    private static Vector2 _gargoylesAt = new(-1, -1);

    /// <summary>
    /// A living gargoyle (a unit with <c>Stone</c>) awake, or any: the nearest to <paramref name="near"/> when it is given
    /// (within 90 columns), else the one that woke last; -1 for none.
    /// </summary>
    /// <summary>Units with a basilisk's stone creeping over them now, not yet statues (CombatSystem.Gaze.cs).</summary>
    private static int Stoning(Rts.Sim.Simulation sim)
    {
        int n = 0;
        for (int i = 0; i < sim.Units.Count; i++)
            if (sim.Units.Hp[i] > 0 && sim.Units.Stoning[i] > 0 && sim.Units.Petrified[i] == 0) n++;
        return n;
    }

    private static int Gargoyles(Simulation sim, bool awake, Vector2 near = default)
    {
        var u = sim.Units;
        bool Fits(int i) => u.Hp[i] > 0 && sim.Content.Units[u.Def[i]].Stone != null && (!awake || u.Stone[i] == 0);
        if (near.X >= 0 && near != default)
        {
            int best = -1;
            float bestD = 90f * 90f;
            for (int i = 0; i < u.Count; i++)
            {
                if (!Fits(i)) continue;
                float dx = u.X[i].ToFloat() - near.X, dz = u.Z[i].ToFloat() - near.Y, d = dx * dx + dz * dz;
                if (d < bestD) (best, bestD) = (i, d);
            }
            return best;
        }
        var changes = sim.Monsters.Changes;
        for (int k = changes.Count - 1; k >= 0; k--)
            if (changes[k].Kind == StoneChangeKind.Woke && u.IndexOf(changes[k].Id) is >= 0 and var w && Fits(w))
                return w;
        for (int i = 0; i < u.Count; i++)
            if (Fits(i)) return i;
        return -1;
    }

    private static bool Raiding(Simulation sim, int id)
    {
        foreach (var l in sim.Monsters.Lairs)
            foreach (int r in l.Raiders)
                if (r == id) return true;
        return false;
    }

    /// <summary>Runs one step; false if the script should continue on a later frame.</summary>
    private bool Run(string step, Main main)
    {
        var parts = step.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string cmd = parts[0].ToLowerInvariant();
        switch (cmd)
        {
            case "wait":
                _waitFrames = Int(parts, 1, 1);
                return false;
            case "skipfinale":
                main.SkipFinale();
                return true;
            case "draw":
                // draw on|off: in a run that draws every frame (--draw=all, a film), stop drawing and start again.
                DrawingOff = parts[1] == "off";
                return true;
            case "ticks":
                _waitUntilTick = (main.Sim?.Tick ?? 0) + Int(parts, 1, 1);
                _tickTimeout = 600;
                return false;
            case "untilstones":
                _untilStones = Int(parts, 1, 1);
                _untilFrames = 3600;
                return false;
            case "untilwave":
            {
                // Survival: wait until the next wave is told of (warned), a wave is out (out), or N waves are beaten (beaten N).
                string what = parts.Length > 1 ? parts[1] : "out";
                int beaten = parts.Length > 2 ? Int(parts, 2, 1) : 1;
                _until = () => main.Sim is { } sim && what switch
                {
                    "warned" => sim.Waves.Warned,
                    "beaten" => sim.Waves.Beaten >= beaten,
                    _ => sim.Waves.Out.Count > 0,
                };
                _untilWhat = $"Survival's waves: {what}";
                _untilLeft = 20000;
                return false;
            }
            case "untilmine":
            {
                // untilmine fired | brought | ended: wait until a mine gallery under a wall has its props fired, has brought its
                // wall down, or has come to an end any way (see EconomySystem.Galleries.cs).
                string what = parts.Length > 1 ? parts[1].ToLowerInvariant() : "fired";
                _until = () => main.Sim is { } sim && what switch
                {
                    "brought" => sim.Economy.GalleriesBrought > 0,
                    "ended" => sim.Economy.GalleryEnds.Count > 0,
                    _ => sim.Economy.Galleries.Any(g => g.Stage == Rts.Sim.Economy.GalleryStage.Burning),
                };
                _untilWhat = $"a mine gallery: {what}";
                _untilLeft = 20000;
                return false;
            }
            case "untiloil":
            {
                // untiloil N: wait until N pools of boiling oil lie at the foot of the walls at once (see CombatSystem.OilPools).
                int pools = Int(parts, 1, 1);
                _until = () => main.Sim is { } sim && sim.Combat.OilPools.Count >= pools;
                _untilWhat = $"{pools} pools of boiling oil";
                _untilLeft = 3600;
                return false;
            }
            case "untilcollapse":
            {
                // untilcollapse wreck [N] | over [N] | fallen N | down | bay [N] | roof [N] | hurt X,Z [PERCENT]: wait until N
                // wrecks are coming down at once, N pieces are going over, N buildings have fallen in all, everything has
                // come down, N stretches of wall have folded into standing buildings or N roofs have fallen into them in
                // all (see CombatSystem.Frames.cs), or the building on column X,Z has lost PERCENT (25) of what it can take
                // (see PhysicsSystem.BringDown).
                string what = parts.Length > 1 ? parts[1].ToLowerInvariant() : "wreck";
                if (what == "hurt" && parts.Length > 2)
                {
                    var at = Point(parts[2]);
                    int percent = parts.Length > 3 ? Int(parts, 3, 25) : 25;
                    _until = () => main.Sim is { } sim && sim.Buildings.AtColumn((int)at.X, (int)at.Y) is { } b
                        && (b.MaxHealth - b.Health) * 100 >= b.MaxHealth * percent;
                }
                else
                {
                    int n = parts.Length > 2 ? Int(parts, 2, 1) : 1;
                    _until = () => main.Sim is { } sim && what switch
                    {
                        "over" => sim.Physics.Toppling.Count >= n,
                        "fallen" => sim.Physics.Collapses.Sum() >= n,
                        "down" => sim.Physics.Settled,
                        "bay" => sim.Combat.BaysGivenWay >= n,
                        "roof" => sim.Combat.RoofsGivenWay >= n,
                        _ => sim.Physics.Wrecks.Count >= n,
                    };
                }
                _untilWhat = $"a collapse: {what}";
                _untilLeft = 6000;
                return false;
            }
            case "untilmission" when parts.Length > 1:
            {
                // untilmission stage N | force | won | over: a story mission's stage N started, one of the current stage's
                // forces out, the mission won, or over either way (see Rts.Sim.World.CampaignSystem).
                string what = parts[1].ToLowerInvariant();
                int stage = parts.Length > 2 ? Int(parts, 2, 1) : 1;
                _until = () => main.Sim is { } sim && sim.Mission != null && what switch
                {
                    "stage" => sim.Campaign.Stage >= stage,
                    "force" => sim.Campaign.Forces.Any(f => f.Came && f.Stage == sim.Campaign.Stage),
                    "won" => sim.Campaign.Won,
                    _ => sim.Campaign.Over,
                };
                _untilWhat = $"the story mission: {what}";
                _untilLeft = 20000;
                return false;
            }
            case "lookmission":
            {
                // lookmission [YAW PITCH DISTANCE]: the camera where the mission's Look button takes it.
                if (main.Sim is not { Campaign: var c }) return true;
                var m = c.Mark() ?? (c.StartX, c.StartZ);
                main.FocusCamera(m.X, m.Z, parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookconquest":
            {
                // lookconquest [YAW PITCH DISTANCE]: the camera on the honour guard a conquest battle started with.
                if (main.Sim is not { } sim || sim.Conquest.GuardIds.Count == 0) return true;
                int i = sim.Units.IndexOf(sim.Conquest.GuardIds[0]);
                if (i < 0) return true;
                main.FocusCamera(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt(), parts.Length > 3 ? (float?)Float(parts[1]) : 30f,
                    parts.Length > 3 ? Float(parts[2]) : 45f, parts.Length > 3 ? Float(parts[3]) : 34f);
                _waitFrames = 2;
                return false;
            }
            case "missionmarch":
            {
                // missionmarch: every soldier of yours on an attack-move to where the mission's objective is (as a player would).
                if (main.Sim is not { } sim || sim.Campaign.Mark() is not { } m) return true;
                var u = sim.Units;
                var ids = new List<int>();
                for (int i = 0; i < u.Count; i++)
                    if (u.Owner[i] == PlayerControl.LocalPlayer && sim.Content.Units[u.Def[i]].Role is not (Rts.Sim.Units.UnitRole.Worker
                        or Rts.Sim.Units.UnitRole.Trader or Rts.Sim.Units.UnitRole.Hauler or Rts.Sim.Units.UnitRole.Boat)) ids.Add(u.Id[i]);
                if (ids.Count > 0) sim.Schedule(sim.Tick, new AttackMoveCommand(PlayerControl.LocalPlayer, ids.ToArray(), m.X, m.Z));
                return true;
            }
            case "untilcombo":
            {
                // untilcombo KIND [N]: until N (1) elemental combos of that kind (conduct, freeze, shatter, melt) have gone off (CombatSystem.Elements.cs).
                string kind = parts.Length > 1 ? parts[1].ToLowerInvariant() : "conduct";
                int most = parts.Length > 2 ? Int(parts, 2, 1) : 1;
                _until = () => main.Sim is { } sim && kind switch
                {
                    "freeze" => sim.Combat.FrozenFast,
                    "shatter" => sim.Combat.Shattered,
                    "melt" => sim.Combat.Melted,
                    _ => sim.Combat.Conducted,
                } >= most;
                _untilWhat = $"{most} elemental combo(s): {kind}";
                _untilLeft = 3600;
                return false;
            }
            case "untilteam":
            {
                // untilteam KIND [N]: until N (1) combo moves of that kind (cover, check, charge, pincer, finisher; impact, bowled, wheel for cavalry charges) have been made
                // (CombatSystem.Combos.cs); kill: until a finisher that killed its mark is among those just made.
                string kind = parts.Length > 1 ? parts[1].ToLowerInvariant() : "finisher";
                int most = parts.Length > 2 ? Int(parts, 2, 1) : 1;
                static int Kills(Rts.Sim.Simulation sim)
                {
                    int n = 0;
                    foreach (var c in sim.Combat.Combos)
                        if (c.Kind == Rts.Sim.Units.ComboKind.Finisher && c.Killed) n++;
                    return n;
                }
                _until = () => main.Sim is { } sim && kind switch
                {
                    "cover" => sim.Combat.ShieldCovers,
                    "check" => sim.Combat.SpearChecks,
                    "charge" => sim.Combat.CounterCharges,
                    "pincer" => sim.Combat.Pincers,
                    "impact" => sim.Combat.ChargeImpacts, // a rider's charge landing (CombatSystem.Charges.cs)
                    "bowled" => sim.Combat.BowledOver,
                    "wheel" => sim.Combat.Wheels,
                    "kill" => Kills(sim),
                    _ => sim.Combat.ComboFinishers,
                } >= most;
                _untilWhat = $"{most} combo move(s): {kind}";
                _untilLeft = 3600;
                return false;
            }
            case "untilbuilt":
            {
                // How long a site takes goes by when its builders set out, which a script cannot time to the tick.
                // "untilbuilt upgrades": your buildings being made into the next of their kind too.
                bool upgrades = parts.Length > 1 && parts[1] == "upgrades";
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    foreach (var site in sim.Buildings.All)
                        if (site.Owner == PlayerControl.LocalPlayer && !site.Planned
                            && (site.State == Rts.Sim.Economy.BuildingState.Site || (upgrades && site.Active && site.Upgrade != null))) return false;
                    return true;
                };
                _untilWhat = upgrades ? "your building sites and upgrades to be finished" : "your building sites to be finished";
                _untilLeft = 3600;
                return false;
            }
            case "untilspell":
            {
                // When a wall crumbles or a chasm closes goes by when its casters were in reach to cast it; so with ice
                // thawing and a flood draining. grow: trees springing up, by a spell or a forester's sapling grown.
                SpellRenderer.Kind? kind = parts.Length > 1 ? parts[1] switch
                {
                    "rise" => SpellRenderer.Kind.WallRise,
                    "fall" => SpellRenderer.Kind.WallFall,
                    "open" => SpellRenderer.Kind.ChasmOpen,
                    "close" => SpellRenderer.Kind.ChasmClose,
                    "freeze" => SpellRenderer.Kind.IceForm,
                    "thaw" => SpellRenderer.Kind.IceThaw,
                    "flood" => SpellRenderer.Kind.FloodSink,
                    "drain" => SpellRenderer.Kind.FloodDrain,
                    "grow" => SpellRenderer.Kind.TreeGrow,
                    _ => null,
                } : null;
                if (kind is not { } k)
                {
                    GD.PrintErr($"Input script: untilspell takes rise, fall, open, close, freeze, thaw, flood, drain or grow: {step}");
                    return true;
                }
                long n = Int(parts, 2, 1);
                _until = () => main.GroundMagic is { } magic && magic.Count(k) >= n;
                _untilWhat = $"the ground to {parts[1]}";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilwarlord" when parts.Length > 1:
            {
                // untilwarlord STATE [TICKS]: until a warlord is doing that (mustering, hunting, fleeing, returning; MonsterSystem.Warlord.cs).
                string state = parts[1].ToLowerInvariant();
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    foreach (var l in sim.Monsters.Warlords)
                        if (!l.Cleared && l.Warlord.ToString().ToLowerInvariant() == state) return true;
                    return false;
                };
                _untilWhat = $"a warlord to be '{state}'";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "killboss":
            {
                // killboss: the newest living boss struck dead where it stands (test mode scripts only; UnitRenderer.BossFalls.cs).
                if (main.Sim is not { } sim) return true;
                int last = -1;
                for (int i = 0; i < sim.Units.Count; i++)
                    if (sim.Units.Hp[i] > 0 && sim.Combat.IsBoss(i)) last = i;
                if (last >= 0) sim.Schedule(sim.Tick, new SandboxUnitsCommand(PlayerControl.LocalPlayer, new[] { sim.Units.Id[last] }, SandboxAction.Kill));
                return true;
            }
            case "killcolossus":
            {
                // killcolossus: the newest living colossus struck dead, so it topples (test mode scripts only; CombatSystem.Colossi.cs).
                if (main.Sim is not { } sim) return true;
                int last = -1;
                for (int i = 0; i < sim.Units.Count; i++)
                    if (sim.Combat.IsColossus(i)) last = i;
                if (last >= 0) sim.Schedule(sim.Tick, new SandboxUnitsCommand(PlayerControl.LocalPlayer, new[] { sim.Units.Id[last] }, SandboxAction.Kill));
                return true;
            }
            case "untilcolossus" when parts.Length > 1:
            {
                // untilcolossus STATE [TICKS]: until a colossus has just come (arrived), is going over (toppling) or has
                // landed (landed) (CombatSystem.Colossi.cs).
                string state = parts[1].ToLowerInvariant();
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    var c = sim.Combat;
                    return state switch
                    {
                        "arrived" => c.Arrivals.Count > 0,
                        "toppling" => c.Topplings.Any(t => t.Lands > sim.Tick),
                        "landed" => c.Topplings.Any(t => t.Lands <= sim.Tick),
                        _ => true,
                    };
                };
                _untilWhat = $"a colossus to be '{state}'";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "hurtbounty":
            {
                // hurtbounty: the richest wanted monster down to a fifth of its hit points (test mode scripts only).
                if (main.Sim is not { } sim || sim.Bounties.Posted.Count == 0) return true;
                var top = sim.Bounties.Posted[0];
                foreach (var b in sim.Bounties.Posted)
                    if (b.Gold > top.Gold) top = b;
                sim.Schedule(sim.Tick, new SandboxUnitsCommand(PlayerControl.LocalPlayer, new[] { top.Target }, SandboxAction.Wound));
                return true;
            }
            case "untilnemesis":
            {
                // untilnemesis [N [FRAMES]]: until N monsters have become nemeses since the match began (Units/NemesisSystem.cs).
                int want = Int(parts, 1, 1);
                _until = () => main.Sim is { } sim && sim.Nemeses.Risen >= want;
                _untilWhat = $"{want} nemeses to rise";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilscarred":
            {
                // untilscarred PERCENT [FRAMES]: until the newest lair's biggest beast has lost PERCENT of its hit points.
                int percent = Int(parts, 1, 30);
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    for (int k = sim.Monsters.Lairs.Count - 1; k >= 0; k--)
                    {
                        var lair = sim.Monsters.Lairs[k];
                        if (lair.Pack.Count == 0 || sim.Units.IndexOf(lair.Pack[0]) is not (>= 0 and var g)) continue;
                        return sim.Units.Hp[g] * 100 <= sim.MaxHpOf(g) * (100 - percent);
                    }
                    return false;
                };
                _untilWhat = $"a lair's beast to lose {percent}% of its hit points";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "removeowner":
            {
                // removeowner OWNER [UNIT]: test mode takes all that player's units (of that kind) off the field at once.
                if (main.Sim is not { } sim || parts.Length < 2) return true;
                int owner = int.Parse(parts[1], CultureInfo.InvariantCulture);
                var ids = new List<int>();
                for (int k = 0; k < sim.Units.Count; k++)
                    if (sim.Units.Owner[k] == owner && (parts.Length < 3 || sim.Content.Units[sim.Units.Def[k]].Id == parts[2])) ids.Add(sim.Units.Id[k]);
                if (ids.Count > 0) sim.Schedule(sim.Tick, new SandboxUnitsCommand(PlayerControl.LocalPlayer, ids.ToArray(), SandboxAction.Remove));
                return true;
            }
            case "looknemesis":
            {
                // looknemesis [YAW PITCH DISTANCE]: the camera on the first nemesis (Units/NemesisSystem.cs).
                if (main.Sim is not { } sim || sim.Nemeses.All.Count == 0 || sim.Units.IndexOf(sim.Nemeses.All[0].Target) is not (>= 0 and var at)) return true;
                main.FocusCamera(sim.Units.X[at].FloorToInt(), sim.Units.Z[at].FloorToInt(), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "hurtwarlord":
            {
                // hurtwarlord: the newest warlord down to a fifth of his hit points, so he runs (test mode scripts only).
                if (main.Sim is not { } sim) return true;
                Rts.Sim.Units.Lair? last = null;
                foreach (var l in sim.Monsters.Warlords)
                    if (!l.Cleared && l.Pack.Count > 0) last = l;
                if (last == null) return true;
                sim.Schedule(sim.Tick, new SandboxUnitsCommand(PlayerControl.LocalPlayer, new[] { last.Pack[0] }, SandboxAction.Wound));
                return true;
            }
            case "lookbounty":
            {
                // lookbounty [YAW PITCH DISTANCE]: the camera on the first wanted monster, or else where the last bounty
                // was claimed (Units/BountySystem.cs).
                if (main.Sim is not { } sim) return true;
                int x, z;
                if (sim.Bounties.Posted.Count > 0 && sim.Units.IndexOf(sim.Bounties.Posted[0].Target) is >= 0 and var at)
                    (x, z) = (sim.Units.X[at].FloorToInt(), sim.Units.Z[at].FloorToInt());
                else if (sim.Bounties.Claims.Count > 0) (x, z) = (sim.Bounties.Claims[^1].X, sim.Bounties.Claims[^1].Z);
                else return true;
                main.FocusCamera(x, z, parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "killkraken":
            case "hurtkraken":
            {
                // killkraken, hurtkraken: the newest living kraken struck dead, or down to a fifth of its hit points, at which
                // it lets go and flees (test mode scripts only; MonsterSystem.Kraken.cs).
                if (main.Sim is not { } sim) return true;
                if (sim.Monsters.Krakens.LastOrDefault(k => !k.Done) is { } beast)
                    sim.Schedule(sim.Tick, new SandboxUnitsCommand(PlayerControl.LocalPlayer, new[] { beast.Unit }, parts[0] == "killkraken" ? SandboxAction.Kill : SandboxAction.Wound));
                return true;
            }
            case "lookkraken":
            {
                // lookkraken [YAW PITCH DISTANCE]: the camera on the newest kraken still alive: the ring its arms rise in
                // while it is up, the kraken itself under the water (MonsterSystem.Kraken.cs).
                if (main.Sim is not { } sim) return true;
                var k = sim.Monsters.Krakens.LastOrDefault(k => !k.Done);
                int i = k == null ? -1 : sim.Units.IndexOf(k.Unit);
                if (k == null || i < 0) return true;
                bool up = Rts.Sim.Units.MonsterSystem.Surfaced(k);
                int x = up ? k.RiseX.FloorToInt() : sim.Units.X[i].FloorToInt(), z = up ? k.RiseZ.FloorToInt() : sim.Units.Z[i].FloorToInt();
                main.FocusCamera(x, z, parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "untilkraken" when parts.Length > 1:
            {
                // untilkraken STATE [FRAMES]: until a kraken is doing that (slumber, hunting, rising, gripping, thrashing,
                // diving, resting), or has dragged a boat under (sunk), or is dead (dead) (MonsterSystem.Kraken.cs).
                string state = parts[1].ToLowerInvariant();
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    foreach (var k in sim.Monsters.Krakens)
                        if (state == "dead" ? k.Done : state == "sunk" ? k.Sunk > 0 : !k.Done && k.State.ToString().ToLowerInvariant() == state) return true;
                    return false;
                };
                _untilWhat = $"a kraken to be '{state}'";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "lookwarlord":
            {
                // lookwarlord [YAW PITCH DISTANCE]: the camera on the newest warlord and his warband (their middle).
                if (main.Sim is not { } sim) return true;
                Rts.Sim.Units.Lair? last = null;
                foreach (var l in sim.Monsters.Warlords)
                    if (!l.Cleared && l.Pack.Count > 0) last = l;
                if (last == null) return true;
                long sx = 0, sz = 0;
                int n = 0;
                foreach (int id in last.Pack.Concat(last.Band))
                {
                    int i = sim.Units.IndexOf(id);
                    if (i < 0) continue;
                    sx += sim.Units.X[i].FloorToInt();
                    sz += sim.Units.Z[i].FloorToInt();
                    n++;
                }
                if (n == 0) return true;
                main.FocusCamera((int)(sx / n), (int)(sz / n), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "untilcross":
            {
                // untilcross [N] [TICKS]: until N (1) boarders have crossed onto an enemy deck (BoatSystem.Grapple.cs), to catch
                // them in mid-leap (UnitRenderer.Leap).
                int most = Int(parts, 1, 1);
                _until = () => main.Sim is { } sim && sim.Boats.BoardersCrossed >= most;
                _untilWhat = $"{most} boarder(s) to cross";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilduelend":
            {
                // untilduelend [TICKS]: until a hero duel has ended (CombatSystem.Duels.cs).
                _until = () => main.Sim is { } sim && sim.Combat.DuelEnds.Count > 0 && sim.Combat.Duels.Count == 0;
                _untilWhat = "a duel to end";
                _untilLeft = Int(parts, 1, 1800);
                return false;
            }
            case "hurtboss":
            {
                // hurtboss: every wild boss down to a fifth of its hit points, so that it is wounded and changes (test mode scripts only).
                if (main.Sim is not { } sim) return true;
                var bosses = Enumerable.Range(0, sim.Units.Count).Where(i => sim.Combat.IsBoss(i) && sim.Units.Owner[i] >= Simulation.WildPlayer).Select(i => sim.Units.Id[i]).ToArray();
                if (bosses.Length > 0) sim.Schedule(sim.Tick, new SandboxUnitsCommand(PlayerControl.LocalPlayer, bosses, SandboxAction.Wound));
                return true;
            }
            case "lookboss":
            {
                // lookboss [YAW PITCH DISTANCE]: the camera on the last boss winding up a move, or with none, on the last boss alive (CombatSystem.Bosses.cs).
                if (main.Sim is not { } sim) return true;
                int at = -1;
                for (int i = 0; i < sim.Units.Count; i++)
                    if (sim.Units.Hp[i] > 0 && sim.Combat.IsBoss(i)) at = i;
                foreach (var w in sim.Combat.Windups)
                    if (sim.Units.IndexOf(w.Boss) is >= 0 and var k) at = k;
                if (at < 0) return true;
                main.FocusCamera(sim.Units.X[at].FloorToInt(), sim.Units.Z[at].FloorToInt(), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookfall":
            {
                // lookfall [YAW PITCH DISTANCE]: the camera on where the last boss struck dead fell (UnitRenderer.BossFalls.cs).
                if (main.Sim is not { } sim) return true;
                var fell = sim.Combat.Deaths.LastOrDefault(d => sim.Content.Units[d.Def].Boss != null);
                if (fell.Def == 0 && fell.Id == 0) return true;
                main.FocusCamera(fell.X.FloorToInt(), fell.Z.FloorToInt(), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "untilboss" when parts.Length > 1:
            {
                // untilboss STATE [TICKS]: until a boss winds up a move (windup), a move has just landed (landed), a boss stands
                // cracked open (open), is wounded (wounded) or has just been struck dead (dead) (CombatSystem.Bosses.cs). windup:MOVE and landed:MOVE wait for
                // the move of that id (boulder, breath, ...).
                string[] asked = parts[1].ToLowerInvariant().Split(':', 2);
                string state = asked[0], which = asked.Length > 1 ? asked[1] : "";
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    var c = sim.Combat;
                    return state switch
                    {
                        "windup" => c.Windups.Any(w => which == "" || w.Move.Id == which),
                        "landed" => c.Landings.Any(l => which == "" || l.Move.Id == which),
                        "open" => Enumerable.Range(0, sim.Units.Count).Any(c.IsOpen),
                        "wounded" => Enumerable.Range(0, sim.Units.Count).Any(i => c.IsBoss(i) && c.IsWounded(i)),
                        "dead" => c.Deaths.Any(d => sim.Content.Units[d.Def].Boss != null),
                        _ => true,
                    };
                };
                _untilWhat = $"a boss to be '{parts[1]}'";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilcoven" when parts.Length > 1:
            {
                // untilcoven STATE: until a witch coven is brewing (brewing), has laid a curse (cursed) or had its ritual broken (broken; MonsterSystem.Covens.cs).
                string state = parts[1].ToLowerInvariant();
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    foreach (var l in sim.Monsters.Lairs)
                        if (l.Monster.Lair!.Coven != null && (state == "cursed" ? l.Curses > 0 : state == "broken" ? l.Broken > 0 : !l.Cleared && l.Coven.ToString().ToLowerInvariant() == state)) return true;
                    return false;
                };
                _untilWhat = $"a witch coven to be '{state}'";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilnecro" when parts.Length > 1:
            {
                // untilnecro STATE: until a necromancer is doing that (home, going, raising, returning; MonsterSystem.Necromancers.cs).
                string state = parts[1].ToLowerInvariant();
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    foreach (var l in sim.Monsters.Lairs)
                        if (l.Monster.Lair!.Necro != null && !l.Cleared && l.Necro.ToString().ToLowerInvariant() == state) return true;
                    return false;
                };
                _untilWhat = $"a necromancer to be '{state}'";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilstoop":
            {
                // untilstoop [N [FRAMES]]: until gargoyles have stooped on N foes in all (MonsterSystem.Gargoyles.cs),
                // giving up after FRAMES frames.
                long want = Int(parts, 1, 1);
                _until = () => main.Sim is { } sim && sim.Monsters.Stoops >= want;
                _untilWhat = $"gargoyles to stoop {want} times";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilstone":
            {
                // untilstone stare|stoning|statue|freed|crumbled|dodged [N [FRAMES]]: until basilisks have fixed their stare N times (1),
                // N units have stone creeping over them now, N units have been turned to stone, had N statues chipped free or crumble, or had N units dodge out of their eyes (CombatSystem.Gaze.cs).
                string what = parts.Length > 1 ? parts[1] : "statue";
                long want = Int(parts, 2, 1);
                _until = () => main.Sim is { } sim && what switch
                {
                    "stare" => sim.Combat.Stares,
                    "freed" => sim.Combat.StatuesFreed,
                    "crumbled" => sim.Combat.StatuesCrumbled,
                    "dodged" => sim.Combat.GazesDodged,
                    "stoning" => Stoning(sim),
                    _ => sim.Combat.Petrifications,
                } >= want;
                _untilWhat = $"basilisks ({what}) {want} times";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilawake":
            {
                // untilawake [FRAMES]: until a gargoyle has cracked awake out of its stone (MonsterSystem.Gargoyles.cs).
                _until = () => main.Sim is { } sim && Gargoyles(sim, awake: true, _gargoylesAt) >= 0;
                _untilWhat = "a gargoyle to wake";
                _untilLeft = Int(parts, 1, 1800);
                return false;
            }
            case "untilloot":
            {
                // untilloot [N [FRAMES]]: until flyers (harpies) carry N loads of goods they stole or snatched
                // (MonsterSystem.Raids.cs, MonsterSystem.Flyers.cs), giving up after FRAMES frames.
                int want = Int(parts, 1, 1);
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    int got = 0;
                    foreach (var l in sim.Monsters.Lairs)
                        if (l.Monster.Flies) got += l.Loads.Count;
                    return got >= want;
                };
                _untilWhat = $"flyers to carry {want} loads";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untiltalons":
            {
                // untiltalons grab|carry|shot|drop|land [FRAMES]: until a harpy snatches a soldier up, is carrying one, is
                // shot so it lets go, drops one, or one lands from a fall (Units/CombatSystem.Talons.cs).
                string kind = parts.Length > 1 ? parts[1] : "grab";
                long since = main.Sim?.Tick ?? 0; // only what happens from now on
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    var c = sim.Combat;
                    if (kind == "carry") return Enumerable.Range(0, sim.Units.Count).Any(i => sim.Units.Clutched[i] != 0 && sim.Units.Y[i] > sim.Movement.GroundUnder(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt()) + 2);
                    var want = kind switch { "shot" => Rts.Sim.Units.TalonMoment.Shot, "drop" => Rts.Sim.Units.TalonMoment.Drop, "land" => Rts.Sim.Units.TalonMoment.Landed, _ => Rts.Sim.Units.TalonMoment.Grab };
                    return c.TalonMoments.Any(m => m.Kind == want && m.Tick >= since);
                };
                _untilWhat = $"a harpy's talons: {kind}";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "looktalons":
            {
                // looktalons [YAW PITCH DISTANCE]: the camera on the latest soldier in a harpy's talons or falling from them,
                // or on the latest talon moment.
                if (main.Sim is not { } sim) return true;
                int x = -1, z = -1;
                var held = sim.Combat.Taloned;
                if (held.Count > 0 && sim.Units.IndexOf(held[^1]) is var t and >= 0) (x, z) = (sim.Units.X[t].FloorToInt(), sim.Units.Z[t].FloorToInt());
                else if (sim.Combat.TalonMoments.Count > 0) (x, z) = (sim.Combat.TalonMoments[^1].X.FloorToInt(), sim.Combat.TalonMoments[^1].Z.FloorToInt());
                if (x < 0) return true;
                main.FocusCamera(x, z, parts.Length > 3 ? (float?)Float(parts[1]) : null, parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "untilaloft":
            {
                // untilaloft [N [FRAMES]]: until N of the players' flyers are up in the air (UnitMovement.Flight.cs).
                int want = Int(parts, 1, 1);
                _until = () => main.Sim is { } sim && Enumerable.Range(0, sim.Units.Count).Count(i =>
                    sim.Units.Owner[i] < Rts.Sim.Simulation.WildPlayer && sim.Combat.Aloft(i)) >= want;
                _untilWhat = $"{want} of the players' flyers aloft";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilmischief":
            {
                // untilmischief [N [FRAMES]]: until skinchangers have done N acts of mischief (MonsterSystem.Skinchangers.cs).
                int want = Int(parts, 1, 1);
                _until = () => main.Sim is { } sim && sim.Monsters.Mischiefs >= want;
                _untilWhat = $"skinchangers to do mischief {want} times";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilunmasked":
            {
                // untilunmasked [N [FRAMES]]: until N skinchangers have been unmasked.
                int want = Int(parts, 1, 1);
                _until = () => main.Sim is { } sim && sim.Monsters.Unmaskings >= want;
                _untilWhat = $"{want} skinchangers unmasked";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilsearched":
            {
                // untilsearched [FRAMES]: until the local player has searched a sealed vault (RuinSystem.Vaults) or a haunted
                // ruin (RuinSystem.Haunts), giving up after FRAMES frames.
                _until = () => main.Sim is { } sim && sim.Ruins.Vaults.Concat(sim.Ruins.Haunts).Any(v => v.SearchedBy == PlayerControl.LocalPlayer);
                _untilWhat = "a sealed vault or haunted ruin to be searched";
                _untilLeft = Int(parts, 1, 1800);
                return false;
            }
            case "untilburst":
            {
                // untilburst [N [FRAMES]]: until burrowers (rockmaws) have burst up out of the ground N times
                // (MonsterSystem.Burrows.cs), giving up after FRAMES frames.
                int want = Int(parts, 1, 1);
                _until = () => main.Sim is { } sim && sim.Monsters.Bursts >= want;
                _untilWhat = $"burrowers to burst up {want} times";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilooze" when parts.Length > 1:
            {
                // untilooze swallow|split|burn|free [N [FRAMES]]: until oozes (CombatSystem.Oozes.cs) have swallowed someone,
                // split, been burnt away or let someone out alive N times in all, giving up after FRAMES frames.
                var what = parts[1];
                int want = Int(parts, 2, 1);
                _until = () => main.Sim is { } sim && (what switch
                {
                    "swallow" => sim.Combat.UnitsSwallowed,
                    "split" => sim.Combat.OozesSplit,
                    "burn" => sim.Combat.OozesBurnt,
                    _ => sim.Combat.SwallowedFreed,
                }) >= want;
                _untilWhat = $"oozes to {what} {want} times";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilwound" when parts.Length > 1:
            {
                // untilwound bloodied|red|limping|clutching|spurts|necks [N [FRAMES]]: until N units (1) have been drawn at once bloody, with
                // blood on their blades, limping or holding a wound, or N bad wounds or beheaded necks have spurted, giving up after FRAMES frames.
                int want = Int(parts, 2, 1);
                string what = parts[1];
                _until = () => main.WoundsSeen(what) >= want;
                _untilWhat = $"{want} wounds ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untildown":
            {
                // untildown back|face|side|up|killed|now|any [N [FRAMES]]: until N units (1) have been knocked onto their backs, their
                // faces or their sides (beasts, riders), have got up again, been killed where they lay, or lie there now, giving up after FRAMES frames.
                string what = parts.Length > 1 ? parts[1] : "any";
                int want = Int(parts, 2, 1);
                _until = () => main.DownsSeen(what) >= want;
                _untilWhat = $"{want} units knocked down ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilpanic":
            {
                // untilpanic broke|rallied|cowered|wavered|now [N [FRAMES]]: until N units (1) have been seen to break, to rally, to cower
                // or to waver, or are running for their lives now (UnitRenderer.Panic.cs), giving up after FRAMES frames.
                string what = parts.Length > 1 ? parts[1] : "broke";
                int want = Int(parts, 2, 1);
                _until = () => main.PanicSeen(what) >= want;
                _untilWhat = $"{want} units losing their nerve ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilchore":
            {
                // untilchore binding|bound|bandaged|torches|thrown|kicked|searching|stones|found|prying|ducking|ease|attention [N [FRAMES]]: until so many
                // of what soldiers do between fights has been seen, or are at it now (UnitRenderer.Chores.cs), giving up after FRAMES frames.
                string what = parts.Length > 1 ? parts[1] : "bound";
                int want = Int(parts, 2, 1);
                _until = () => main.ChoreSeen(what) >= want;
                _untilWhat = $"{want} chores ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilhunt":
            {
                // untilhunt stalking|near|aiming|drawing|fetching|carrying|crept|knelt|shot|lifted [N [FRAMES]]: until a hunter drawn close up is at it now, or
                // N (1) of them have been seen to do it (UnitRenderer.Hunters.cs), giving up after FRAMES frames.
                string what = parts.Length > 1 ? parts[1] : "shot";
                int want = Int(parts, 2, 1);
                _until = () => main.HuntSeen(what) >= want;
                _untilWhat = $"{want} hunters ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilailing":
            {
                // untilailing reeled|breath|cough|reeling|winded|sick|cold|blind [N [FRAMES]]: until N units (1) have been drawn knocked off
                // balance, breathing out winded or coughing, or are at one of them now (UnitRenderer.Ails.cs), giving up after FRAMES frames.
                string what = parts.Length > 1 ? parts[1] : "reeled";
                int want = Int(parts, 2, 1);
                _until = () => main.AilSeen(what) >= want;
                _untilWhat = $"{want} units ailing ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilsnared":
            {
                // untilsnared web|roots|ice|sand|free|now [N [FRAMES]]: until N units (1) have been seen caught in a web, by roots, in ice
                // or in quicksand, or coming free of web or roots, or are held now (UnitRenderer.Snares.cs), giving up after FRAMES frames.
                string what = parts.Length > 1 ? parts[1] : "now";
                int want = Int(parts, 2, 1);
                _until = () => main.SnareSeen(what) >= want;
                _untilWhat = $"{want} units caught ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilcoming":
            {
                // untilcoming door|grave|evolved|aboard|ashore|back [N [FRAMES]]: until N units (1) have been drawn starting on their way out of
                // a door or their graves, changing, or jumping aboard or ashore (UnitRenderer.Arrivals.cs), giving up after FRAMES frames.
                string what = parts.Length > 1 ? parts[1] : "door";
                int want = Int(parts, 2, 1);
                _until = () => main.ComingSeen(what) >= want;
                _untilWhat = $"{want} units coming ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilburning":
            {
                // untilburning caught|out|doused|dead|now [N [FRAMES]]: until N units (1) have been seen catching fire, putting it out,
                // put out by water or burning to death, or are alight or smoking now (UnitRenderer.Burns.cs), giving up after FRAMES frames.
                string what = parts.Length > 1 ? parts[1] : "now";
                int want = Int(parts, 2, 1);
                _until = () => main.BurnSeen(what) >= want;
                _untilWhat = $"{want} units on fire ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilwork" when parts.Length > 1:
            {
                // untilwork WHAT [N [FRAMES]]: until N (1) of your workers are at work at WHAT, a job (Farm, Quarry) or a trade (Hoe, Sow) by name
                // (UnitRenderer.Trades.cs), craftsmen of the town at their benches with them (TownLife.Crafts.cs), giving up after FRAMES frames.
                string what = parts[1];
                int want = Int(parts, 2, 1);
                _until = () => main.Sim is { } sim && UnitRenderer.AtWorkOn(sim, what, PlayerControl.LocalPlayer).Count + TownLife.AtBench.FindAll(b => what.Equals(b.Work.ToString(), StringComparison.OrdinalIgnoreCase)).Count >= want;
                _untilWhat = $"{want} workers at work ({what})";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untiltail":
            {
                // untiltail [N [FRAMES]]: until N tails (1) have been shed since the start (CombatSystem.ShedTail.cs), giving up after FRAMES frames.
                int want = Int(parts, 1, 1);
                _until = () => main.Sim is { } sim && sim.Combat.TailsShed >= want;
                _untilWhat = $"{want} tails to be shed";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilmimic" when parts.Length > 1:
            {
                // untilmimic opened|sprung|bite|known|dead [N [FRAMES]]: until N real chests have been opened, mimics have sprung,
                // landed their first bite, been found out by your scouts or been killed (Units/MonsterSystem.Mimics.cs), giving
                // up after FRAMES frames.
                var what = parts[1];
                int want = Int(parts, 2, 1);
                _until = () => main.Sim is { } sim && (what switch
                {
                    "opened" => sim.Monsters.ChestsOpened,
                    "sprung" => sim.Monsters.MimicsSprung,
                    "bite" => sim.Monsters.MimicBites,
                    "known" => sim.Monsters.Chests.Count(c => c.IsMimic && c.Knows(PlayerControl.LocalPlayer)),
                    _ => sim.Monsters.Chests.Count(c => c.IsMimic && sim.Units.IndexOf(c.Mimic) < 0),
                }) >= want;
                _untilWhat = $"mimics: {what} {want} times";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilbounty" when parts.Length > 1:
            {
                // untilbounty posted|claimed [N [FRAMES]]: until N bounties have been posted, or claimed, since the match
                // began (Units/BountySystem.cs), giving up after FRAMES frames.
                var what = parts[1];
                int want = Int(parts, 2, 1);
                _until = () => main.Sim is { } sim && (what == "claimed" ? sim.Bounties.Claims.Count : sim.Bounties.PostedCount) >= want;
                _untilWhat = $"{want} bounties {what}";
                _untilLeft = Int(parts, 3, 1800);
                return false;
            }
            case "untilambush" when parts.Length > 1:
            {
                // untilambush STEP [FRAMES]: until an army of yours setting an ambush is at that step (hiding, waiting,
                // sprung, slipping; ArmySystem.Ambush.cs).
                var wanted = parts[1];
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    foreach (var a in sim.Armies.All)
                        if (a.Owner == PlayerControl.LocalPlayer && a.Ambush.ToString().Equals(wanted, StringComparison.OrdinalIgnoreCase)) return true;
                    return false;
                };
                _untilWhat = $"an army of yours to be {wanted} in its ambush";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilreserve":
            {
                // untilreserve STEP [FRAMES]: until an army of yours has its reserve at that step (trailing, flanking or striking;
                // ArmySystem.Reserve.cs).
                var want = parts.Length > 1 ? parts[1] : "striking";
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    foreach (var a in sim.Armies.All)
                        if (a.Owner == PlayerControl.LocalPlayer && a.Reserve.ToString().Equals(want, StringComparison.OrdinalIgnoreCase)) return true;
                    return false;
                };
                _untilWhat = $"an army of yours to have its reserve {want}";
                _untilLeft = Int(parts, 2, 1800);
                return false;
            }
            case "untilrest":
            {
                // untilrest [FRAMES]: until a soldier of an army of yours rests behind the line, swapped out (ArmySystem.Rotation.cs).
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    foreach (var a in sim.Armies.All)
                        if (a.Owner == PlayerControl.LocalPlayer && a.RestingCount > 0) return true;
                    return false;
                };
                _untilWhat = "a soldier of an army of yours to rest behind the line";
                _untilLeft = Int(parts, 1, 1800);
                return false;
            }
            case "untilacting":
            {
                // untilacting [FRAMES]: until an army of yours acts on a rule of its battle plan (ArmySystem.Plans.cs).
                _until = () =>
                {
                    if (main.Sim is not { } sim) return false;
                    foreach (var a in sim.Armies.All)
                        if (a.Owner == PlayerControl.LocalPlayer && Rts.Sim.Units.ArmySystem.ActingRule(a) != null) return true;
                    return false;
                };
                _untilWhat = "an army of yours to act on a rule of its plan";
                _untilLeft = Int(parts, 1, 1800);
                return false;
            }
            case "waitmatch":
                _waitForMatch = 3600;
                return false;
            case "intro" when parts.Length > 1:
                // intro TICK|SCENE[+SECONDS]|over [FRAMES]: the intro film skips ahead to that tick of its match, or to
                // that many seconds into a scene (landfall, orcs, ..., title), and the step waits until it is there, the film
                // held at that moment until the next intro step;
                // "over" waits until the film has ended and the start screen shows (IntroCinematic.cs).
                {
                    string to = parts[1];
                    main.IntroHold(false);
                    if (to == "over")
                    {
                        _until = () => !main.IntroOn;
                        _untilWhat = "the intro film to end";
                    }
                    else
                    {
                        long tick;
                        var bits = to.Split('+');
                        if (Enum.TryParse<Rts.Sim.Cinematics.IntroScene>(bits[0], ignoreCase: true, out var scene))
                            tick = Rts.Sim.Cinematics.IntroFilm.Shot(scene).Start + (bits.Length > 1
                                ? (long)(double.Parse(bits[1], CultureInfo.InvariantCulture) * Simulation.TicksPerSecond) : 0);
                        else tick = long.Parse(to, CultureInfo.InvariantCulture);
                        bool asked = false;
                        _until = () =>
                        {
                            if (main.Intro == null || main.Sim == null) return false; // still loading
                            if (!asked) { main.IntroHold(false); main.IntroSkipTo(tick); asked = true; }
                            if (main.Sim.Tick < tick && !main.Intro.Ending) return false;
                            main.IntroHold(true); // the moment held still for a screenshot, until the next intro step
                            return true;
                        };
                        _untilWhat = $"the intro film at tick {tick}";
                    }
                    _untilLeft = Int(parts, 2, 3600);
                }
                return false;
            case "untilfinale" when parts.Length > 1:
                // untilfinale SECONDS [FRAMES]: waits until the finale has played that long (or is over).
                {
                    double at = double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                    _until = () => main.FinaleTime < 0 || main.FinaleTime >= at;
                    _untilWhat = $"the finale at {at}s";
                    _untilLeft = Int(parts, 2, 3600);
                }
                return false;
            case "untilreel" when parts.Length > 1:
                // untilreel clip|card|done [INDEX] [FRAMES]: waits until the highlights reel shows a clip (or a card) of
                // that moment (any, without INDEX) or is over (HighlightReel.cs).
                {
                    string state = parts[1];
                    int index = parts.Length > 2 && parts[2] != "-" ? int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture) : -1;
                    _until = () => main.Reel is { } r && (state == "done" ? r.Done : !r.Done && r.OnCard == (state == "card") && (index < 0 || r.Index == index));
                    _untilWhat = $"the highlights reel to show {state} {index}";
                    _untilLeft = Int(parts, 3, 3600);
                }
                return false;
            case "untilend":
                // untilend [FRAMES]: waits until the match is over for you (the finale, if any, then starts).
                _until = () => main.MatchEnded;
                _untilWhat = "the match to end";
                _untilLeft = Int(parts, 1, 3600);
                return false;
            case "waitnet" when parts.Length > 1 && parts[1] is "away" or "back" or "caughtup":
                _until = parts[1] switch
                {
                    "away" => () => main.NetAway > 0,
                    "back" => () => main.NetAway == 0,
                    _ => () => main.NetCaughtUp,
                };
                _untilWhat = $"a networked match's '{parts[1]}'";
                _untilLeft = 3600;
                return false;
            case "waitnet":
            {
                bool paused = parts.Length > 1 && parts[1] == "paused";
                _until = () => main.NetPaused == paused;
                _untilWhat = paused ? "a networked match's pause" : "a networked match to run";
                _untilLeft = 3600;
                return false;
            }
            case "waitchat":
            {
                int n = Int(parts, 1, 1);
                _until = () => main.NetChatCount >= n;
                _untilWhat = $"{n} chat messages";
                _untilLeft = 3600;
                return false;
            }
            case "waitfile":
            {
                string path = parts.Length > 1 ? parts[1] : "";
                _until = () => System.IO.File.Exists(path);
                _untilWhat = path;
                _untilLeft = 3600;
                return false;
            }
            case "key":
                PressKey(parts[1]);
                return false;
            case "keydown":
            case "keyup":
            {
                // keydown KEY / keyup KEY: holds a key down until its keyup (the badge key, say).
                var held = KeyFromName(parts[1].ToLowerInvariant());
                Input.ParseInputEvent(new InputEventKey { Keycode = held, PhysicalKeycode = held, Pressed = parts[0] == "keydown" });
                return false;
            }
            case "type":
            {
                // Types the rest of the step into the focused text box, letter by letter (the chat line).
                string text = step.TrimStart()[4..].TrimStart();
                foreach (char ch in text)
                    foreach (bool pressed in new[] { true, false })
                        Input.ParseInputEvent(new InputEventKey { Unicode = ch, Pressed = pressed });
                return false;
            }
            case "mouse":
                MoveMouse(Point(parts[1]));
                return false;
            case "down":
                Button(parts[1] == "here" ? _mouse : Point(parts[1]), ButtonOf(parts), true);
                return false;
            case "up":
                Button(parts[1] == "here" ? _mouse : Point(parts[1]), ButtonOf(parts), false);
                return false;
            case "click":
                Button(Point(parts[1]), ButtonOf(parts), true, parts);
                Button(Point(parts[1]), ButtonOf(parts), false, parts);
                return false;
            case "mouseworld":
                MoveMouse(World(main, parts[1]));
                return false;
            case "clickworld":
            {
                var at = World(main, parts[1]);
                Button(at, ButtonOf(parts), true, parts);
                Button(at, ButtonOf(parts), false, parts);
                return false;
            }
            case "clickvault":
            {
                // clickvault N [right]: a click on the middle of vault N's floor (the sealed vaults in the deep caves).
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                int n = int.Parse(parts[1], CultureInfo.InvariantCulture);
                if (n < 0 || n >= sim.Ruins.Vaults.Count) return true;
                var v = sim.Ruins.Vaults[n];
                var at = main.BlockOnScreen(v.X, v.Y, v.Z);
                Button(at, ButtonOf(parts), true, parts);
                Button(at, ButtonOf(parts), false, parts);
                return false;
            }
            case "clickunit":
            {
                // clickunit [N]: a left click where your Nth newest unit (1 the newest) is drawn, as on its middle.
                var sim = main.Sim;
                if (sim == null) return true;
                int nth = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 1;
                var u = sim.Units;
                int found = -1;
                for (int i = u.Count - 1, seen = 0; i >= 0 && found < 0; i--)
                    if (u.Owner[i] == PlayerControl.LocalPlayer && ++seen == nth) found = i;
                if (found < 0)
                {
                    GD.PrintErr($"Input script: no unit {nth} to click");
                    return true;
                }
                var at = main.BlockOnScreen((int)MathF.Floor(u.X[found].ToFloat()), u.Y[found], (int)MathF.Floor(u.Z[found].ToFloat()));
                Button(at, ButtonOf(parts), true, parts);
                Button(at, ButtonOf(parts), false, parts);
                return false;
            }
            case "clickmap":
            {
                // A click on the minimap where column (X, Z) is drawn.
                if (main.FindChild("minimap", recursive: true, owned: false) is not Minimap { } map || !map.IsVisibleInTree())
                {
                    GD.PrintErr("Input script: no visible minimap");
                    return true;
                }
                var xz = Point(parts[1]);
                var at = map.ScreenPoint((int)xz.X, (int)xz.Y);
                Button(at, ButtonOf(parts), true, parts);
                Button(at, ButtonOf(parts), false, parts);
                return false;
            }
            case "hoveralert" when parts.Length > 1:
            {
                // hoveralert KIND: the mouse resting on the newest alert of that GameEventKind on the alerts column, wherever
                // it is in the column (clickalert WORDS below clicks one by its text).
                var feed = main.FindChild("idle_button", recursive: true, owned: false)?.GetParent() as Alerts;
                var b = Enum.TryParse<GameEventKind>(parts[1], out var kind) ? feed?.ButtonOf(kind) : null;
                if (b == null)
                {
                    GD.PrintErr($"Input script: no {parts[1]} alert on the column");
                    return true;
                }
                MoveMouse(b.GetGlobalRect().GetCenter());
                return false;
            }
            case "hoverui":
            {
                // hoverui NAME: the mouse rests on the middle of the visible control NAME (to show its tooltip).
                if (main.FindChild(parts[1], recursive: true, owned: false) is not Control { } hovered || !hovered.IsVisibleInTree())
                {
                    GD.PrintErr($"Input script: no visible control named '{parts[1]}'");
                    return true;
                }
                MoveMouse(hovered.GetGlobalRect().GetCenter());
                return false;
            }
            case "clickui":
            {
                if (main.FindChild(parts[1], recursive: true, owned: false) is not Control { } control || !control.IsVisibleInTree())
                {
                    GD.PrintErr($"Input script: no visible control named '{parts[1]}'");
                    return true;
                }
                // In a scrolled panel (the selection panel, when it holds more than the window has room for), a control
                // out of view is scrolled into it first, and clicked on the next frame once it has moved.
                for (Node? up = control.GetParent(); up != null; up = up.GetParent())
                    if (up is ScrollContainer scroll)
                    {
                        if (!scroll.GetGlobalRect().Encloses(control.GetGlobalRect()) && _scrolledFor++ < 3)
                        {
                            scroll.EnsureControlVisible(control);
                            _again = step;
                            return false;
                        }
                        break;
                    }
                _scrolledFor = 0;
                var at = control.GetGlobalRect().GetCenter();
                Button(at, ButtonOf(parts), true);
                Button(at, ButtonOf(parts), false);
                return false;
            }
            case "clickalert":
            {
                // clickalert WORDS: a left click on the first alert shown whose text holds WORDS (say "sealed vault"), so
                // a script can look at one alert however many others came in beside it.
                string words = step.TrimStart()["clickalert".Length..].Trim();
                for (int k = 0; k < 16; k++)
                    if (main.FindChild($"alert_{k}", recursive: true, owned: false) is Button { } b && b.IsVisibleInTree()
                        && b.Text.Contains(words, StringComparison.OrdinalIgnoreCase))
                    {
                        var at = b.GetGlobalRect().GetCenter();
                        Button(at, MouseButton.Left, true);
                        Button(at, MouseButton.Left, false);
                        return false;
                    }
                GD.PrintErr($"Input script: no alert saying '{words}'");
                return true;
            }
            case "showui":
            {
                // Scrolls a list until the named control is in view, for a clickui on a later frame.
                if (main.FindChild(parts[1], recursive: true, owned: false) is not Control { } control)
                {
                    GD.PrintErr($"Input script: no control named '{parts[1]}'");
                    return true;
                }
                for (Node? up = control.GetParent(); up != null; up = up.GetParent())
                    if (up is ScrollContainer scroll)
                    {
                        scroll.EnsureControlVisible(control);
                        break;
                    }
                return false;
            }
                        case "select" or "spin":
            {
                var found = main.FindChild(parts[1], recursive: true, owned: false) as Control;
                int value = -1;
                if (found is OptionButton list && parts.Length >= 3 && !int.TryParse(parts[2], out value))
                {
                    string text = parts[2].Replace('_', ' ');
                    for (int k = list.ItemCount - 1; k >= 0; k--)
                        if (list.GetItemText(k).StartsWith(text, StringComparison.OrdinalIgnoreCase)) value = k;
                }
                if (found == null || !found.IsVisibleInTree() || parts.Length < 3 || value < 0 && !int.TryParse(parts[2], out value))
                {
                    GD.PrintErr($"Input script: no visible control named '{parts[1]}'");
                    return true;
                }
                if (found is OptionButton o && value >= 0 && value < o.ItemCount)
                {
                    o.Select(value);
                    o.EmitSignal(OptionButton.SignalName.ItemSelected, value);
                }
                else if (found is Godot.Range r) r.Value = value;
                else GD.PrintErr($"Input script: cannot {parts[0]} {value} on '{parts[1]}'");
                return false;
            }
            case "drag":
            case "dragworld":
            {
                var a = cmd == "drag" ? Point(parts[1]) : World(main, parts[1]);
                var b = cmd == "drag" ? Point(parts[2]) : World(main, parts[2]);
                Button(a, MouseButton.Left, true);
                for (int k = 1; k <= 8; k++) MoveMouse(a.Lerp(b, k / 8f));
                Button(b, MouseButton.Left, false);
                return false;
            }
            case "place":
            {
                var sim = main.Sim;
                if (sim == null) return true;
                var (x1, y1, z1) = Block(sim, parts[1], null);
                var (x2, y2, z2) = Block(sim, parts[2], (x1, z1));
                for (int y = Math.Min(y1, y2); y <= Math.Max(y1, y2); y++)
                for (int z = Math.Min(z1, z2); z <= Math.Max(z1, z2); z++)
                for (int x = Math.Min(x1, x2); x <= Math.Max(x1, x2); x++)
                    sim.Schedule(sim.Tick, new PlaceCommand(PlayerControl.LocalPlayer, x, y, z, BlockType.Stone));
                return true;
            }
            case "blocks":
            {
                var sim = main.Sim;
                if (sim == null || parts.Length < 4 || !Enum.TryParse<BlockType>(parts[3], true, out var block)) return true;
                var (x1, y1, z1) = Block(sim, parts[1], null);
                var (x2, y2, z2) = Block(sim, parts[2], (x1, z1));
                sim.Schedule(sim.Tick, new SandboxBlocksCommand(PlayerControl.LocalPlayer, block, x1, y1, z1, x2, y2, z2));
                return true;
            }
            case "damage":
            {
                // damage x,z amount [kind [fromx,fromz]]: test mode knocks blocks out of the building on that column, as a
                // siege would; a blow of that kind (blow, blast, fire, crush, undermine) from that column, to see how it falls.
                var sim = main.Sim;
                if (sim == null || parts.Length < 3) return true;
                var xz = parts[1].Split(',');
                var kind = Rts.Sim.Economy.HitKind.Blow;
                if (parts.Length > 3 && !Enum.TryParse(parts[3], true, out kind)) return true;
                int fromX = int.MinValue, fromZ = int.MinValue;
                if (parts.Length > 4)
                {
                    var from = parts[4].Split(',');
                    (fromX, fromZ) = (int.Parse(from[0], CultureInfo.InvariantCulture), int.Parse(from[1], CultureInfo.InvariantCulture));
                }
                sim.Schedule(sim.Tick, new SandboxDamageCommand(PlayerControl.LocalPlayer, int.Parse(xz[0], CultureInfo.InvariantCulture),
                    int.Parse(xz[1], CultureInfo.InvariantCulture), int.Parse(parts[2], CultureInfo.InvariantCulture), kind, fromX, fromZ));
                return true;
            }
            case "lightning":
            {
                // lightning x,z: test mode calls down a bolt aimed at that column.
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                var xz = parts[1].Split(',');
                sim.Schedule(sim.Tick, new SandboxLightningCommand(PlayerControl.LocalPlayer, int.Parse(xz[0], CultureInfo.InvariantCulture),
                    int.Parse(xz[1], CultureInfo.InvariantCulture)));
                return true;
            }
            case "relic":
            {
                // relic ID: your first hero with room for it takes up the relic (scripted runs only; see "Hero relics").
                var sim = main.Sim;
                if (sim == null || parts.Length < 2 || !sim.Content.TryGetRelic(parts[1], out var relic)) return true;
                for (int i = 0; i < sim.Units.Count; i++)
                    if (sim.Units.Owner[i] == PlayerControl.LocalPlayer && sim.Heroes.IsHero(i) && sim.GiveRelic(i, relic)) break;
                return true;
            }
            case "teach":
            {
                // teach RIVAL ROLE N: your side remembers N of its soldiers killed by that rival's troops of ROLE (ranged,
                // cavalry, caster, siege, line_infantry, heavy_infantry), as if seen (ArmySystem.Learning.cs; scripted runs only).
                var sim = main.Sim;
                if (sim == null || parts.Length < 4) return true;
                var role = Enum.Parse<Rts.Sim.Units.UnitRole>(parts[2].Replace("_", ""), ignoreCase: true);
                sim.Armies.Teach(PlayerControl.LocalPlayer, int.Parse(parts[1], CultureInfo.InvariantCulture), role,
                    int.Parse(parts[3], CultureInfo.InvariantCulture));
                return true;
            }
            case "renown":
            {
                // renown N: your heroes earn N renown toward their hero levels (scripted runs only).
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                int amount = int.Parse(parts[1], CultureInfo.InvariantCulture);
                for (int i = 0; i < sim.Units.Count; i++)
                    if (sim.Units.Owner[i] == PlayerControl.LocalPlayer) sim.Heroes.Earn(i, amount);
                return true;
            }
            case "break":
            case "frighten":
            {
                // break OWNER: every soldier of that player (by number) broken and running on its last hit point, so the
                // next enemy blow takes it prisoner (test mode scripts only; Units/PrisonerSystem.cs).
                // frighten OWNER: their nerve goes, unhurt as they are, and they run by the rules (UnitRenderer.Panic.cs).
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                int owner = int.Parse(parts[1], CultureInfo.InvariantCulture);
                var ids = new System.Collections.Generic.List<int>();
                for (int i = 0; i < sim.Units.Count; i++)
                    if (sim.Units.Owner[i] == owner && sim.Combat.Soldier(i)) ids.Add(sim.Units.Id[i]);
                if (ids.Count > 0) sim.Schedule(sim.Tick, new SandboxUnitsCommand(PlayerControl.LocalPlayer, ids.ToArray(), parts[0] == "break" ? SandboxAction.Break : SandboxAction.Frighten));
                return true;
            }
            case "valor":
            {
                // valor A,B,C: your newest soldiers earn A, B, C valour, newest first (veteran ranks; scripted runs only).
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                var amounts = parts[1].Split(',');
                for (int i = sim.Units.Count - 1, k = 0; i >= 0 && k < amounts.Length; i--)
                    if (sim.Units.Owner[i] == PlayerControl.LocalPlayer && sim.Combat.Soldier(i))
                        sim.Combat.AddValor(i, int.Parse(amounts[k++], CultureInfo.InvariantCulture));
                return true;
            }
            case "spawnvault":
            {
                // spawnvault N UNIT [COUNT]: COUNT of your UNIT on the floor of the deep cave by vault N's walls, south of it
                // (the sealed vaults in the deep caves; scripted runs only), as a band that walked down there.
                var sim = main.Sim;
                if (sim == null || parts.Length < 3) return true;
                int n = int.Parse(parts[1], CultureInfo.InvariantCulture);
                if (n < 0 || n >= sim.Ruins.Vaults.Count) return true;
                var vault = sim.Ruins.Vaults[n];
                int count = parts.Length > 3 ? int.Parse(parts[3], CultureInfo.InvariantCulture) : 1;
                for (int k = 0, made = 0; k < 40 && made < count; k++)
                {
                    int x = vault.X - 2 + k % 5, z = vault.Z - Rts.Sim.World.RegionGenerator.VaultHalf - 2 - k / 5;
                    int y = Rts.Sim.Units.Walk.NearestStandLevel(sim.World, x, z, vault.Y + 1, 3);
                    if (y >= 0 && sim.SpawnUnit(PlayerControl.LocalPlayer, parts[2], x, z, y) > 0) made++;
                }
                return true;
            }
            case "spawnhaunt":
            {
                // spawnhaunt N UNIT [COUNT] [OUT]: COUNT of your UNIT in rows OUT columns (24 by default) south of haunted ruin N
                // (World/RuinSystem.Haunts.cs; scripted runs only), as a band that marched there.
                var sim = main.Sim;
                if (sim == null || parts.Length < 3) return true;
                int n = int.Parse(parts[1], CultureInfo.InvariantCulture);
                if (n < 0 || n >= sim.Ruins.Haunts.Count) return true;
                var ruin = sim.Ruins.Haunts[n];
                int count = parts.Length > 3 ? int.Parse(parts[3], CultureInfo.InvariantCulture) : 1;
                int off = parts.Length > 4 ? int.Parse(parts[4], CultureInfo.InvariantCulture) : 24;
                for (int k = 0, made = 0; k < 80 && made < count; k++)
                {
                    int x = ruin.X - 3 + k % 7, z = ruin.Z + off + k / 7;
                    int y = Rts.Sim.Units.Walk.NearestStandLevel(sim.World, x, z, ruin.Y + 1, 8);
                    if (y >= 0 && sim.SpawnUnit(PlayerControl.LocalPlayer, parts[2], x, z, y) > 0) made++;
                }
                return true;
            }
            case "spawn":
            {
                var sim = main.Sim;
                if (sim == null || parts.Length < 3) return true;
                var xz = parts[2].Split(',');
                int n = parts.Length > 3 ? int.Parse(parts[3], CultureInfo.InvariantCulture) : 1;
                int owner = parts.Length > 4 ? int.Parse(parts[4], CultureInfo.InvariantCulture) : PlayerControl.LocalPlayer;
                // "event" for X,Z: a few columns off the world event coming or on (the fair, the star's crater).
                if (parts[2] == "event")
                {
                    if (sim.Happenings.Current is not { X: >= 0 } we) return true;
                    xz = new[] { (we.X + 3).ToString(CultureInfo.InvariantCulture), (we.Z + 3).ToString(CultureInfo.InvariantCulture) };
                }
                // "impostor" for X,Z: a few columns off the last skinchanger out on a raid (MonsterSystem.Skinchangers.cs).
                if (parts[2] == "impostor")
                {
                    if (sim.Monsters.Impostors.Count == 0 || sim.Units.IndexOf(sim.Monsters.Impostors[^1].Id) is not (>= 0 and var at)) return true;
                    xz = new[] { (sim.Units.X[at].FloorToInt() + 3).ToString(CultureInfo.InvariantCulture), sim.Units.Z[at].FloorToInt().ToString(CultureInfo.InvariantCulture) };
                }
                // "statue" for X,Z: right by the last unit turned to stone that still stands (CombatSystem.Gaze.cs).
                if (parts[2] == "statue")
                {
                    int st = -1;
                    for (int i = 0; i < sim.Units.Count; i++)
                        if (sim.Units.Hp[i] > 0 && sim.Units.Petrified[i] > 0) st = i;
                    if (st < 0) return true;
                    xz = new[] { sim.Units.X[st].FloorToInt().ToString(CultureInfo.InvariantCulture), sim.Units.Z[st].FloorToInt().ToString(CultureInfo.InvariantCulture) };
                }
                // "bounty" for X,Z: a few columns off the first wanted monster (Units/BountySystem.cs).
                if (parts[2] == "bounty")
                {
                    if (sim.Bounties.Posted.Count == 0 || sim.Units.IndexOf(sim.Bounties.Posted[0].Target) is not (>= 0 and var at)) return true;
                    xz = new[] { (sim.Units.X[at].FloorToInt() - 4).ToString(CultureInfo.InvariantCulture), sim.Units.Z[at].FloorToInt().ToString(CultureInfo.InvariantCulture) };
                }
                sim.Schedule(sim.Tick, new SandboxUnitCommand(PlayerControl.LocalPlayer, owner, parts[1],
                    int.Parse(xz[0], CultureInfo.InvariantCulture), int.Parse(xz[1], CultureInfo.InvariantCulture), n));
                return true;
            }
            case "building":
            {
                // building ID X,Z [OWNER] [TOX,TOZ]: test mode puts up a finished building (you by default) at once
                // (SandboxSystem.Building); with TOX,TOZ one in every column from X,Z to there, as a wall is laid.
                var sim = main.Sim;
                if (sim == null || parts.Length < 3) return true;
                // "eventDX,DZ" for X,Z: that far off the world event coming or on (where a locust swarm rises).
                var from = parts[2].StartsWith("event") && sim.Happenings.Current is { X: >= 0 } at
                    ? Point(parts[2][5..]) + new Vector2(at.X, at.Z) : Point(parts[2]);
                int owner = parts.Length > 3 ? int.Parse(parts[3], CultureInfo.InvariantCulture) : PlayerControl.LocalPlayer;
                var to = parts.Length > 4 ? Point(parts[4]) : from;
                for (int x = (int)Math.Min(from.X, to.X); x <= (int)Math.Max(from.X, to.X); x++)
                for (int z = (int)Math.Min(from.Y, to.Y); z <= (int)Math.Max(from.Y, to.Y); z++)
                    sim.Schedule(sim.Tick, new SandboxBuildingCommand(PlayerControl.LocalPlayer, owner, parts[1], x, z));
                return true;
            }
            case "clear":
            {
                // clear X,Z RADIUS: test mode takes away every unit and building within RADIUS columns of X,Z at
                // once, leaving nothing behind (SandboxSystem.Clear).
                var sim = main.Sim;
                if (sim == null || parts.Length < 3) return true;
                var at = Point(parts[1]);
                sim.Schedule(sim.Tick, new SandboxClearCommand(PlayerControl.LocalPlayer, (int)at.X, (int)at.Y, int.Parse(parts[2], CultureInfo.InvariantCulture)));
                return true;
            }
            case "grant":
            {
                // grant TECH [OWNER]: test mode gives the player (you by default) the tech at once (SandboxSystem.Tech).
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                int owner = parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : PlayerControl.LocalPlayer;
                sim.Schedule(sim.Tick, new SandboxTechCommand(PlayerControl.LocalPlayer, owner, parts[1]));
                return true;
            }
            case "goods":
            {
                // goods N [OWNER]: test mode gives the player (you by default) N of every good (SandboxSystem).
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                int owner = parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : PlayerControl.LocalPlayer;
                sim.Schedule(sim.Tick, new SandboxGoodsCommand(PlayerControl.LocalPlayer, owner, int.Parse(parts[1], CultureInfo.InvariantCulture)));
                return true;
            }
            case "lair":
            {
                // lair MONSTER X,Z: test mode puts a lair of the monster there, its pack round the den (SandboxSystem.Lair).
                var sim = main.Sim;
                if (sim == null || parts.Length < 3) return true;
                var xz = parts[2].Split(',');
                sim.Schedule(sim.Tick, new SandboxLairCommand(PlayerControl.LocalPlayer, parts[1],
                    int.Parse(xz[0], CultureInfo.InvariantCulture), int.Parse(xz[1], CultureInfo.InvariantCulture)));
                return true;
            }
            case "board":
            {
                // board OWNER: that player's units that are not boats and not aboard walk aboard their newest boat with seats
                // within 16 columns of it (a scripted crew for another side's ship, for boarding-action scenes).
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                int owner = int.Parse(parts[1], CultureInfo.InvariantCulture);
                var u = sim.Units;
                int boat = 0;
                var crew = new System.Collections.Generic.List<int>();
                for (int i = 0; i < u.Count; i++)
                {
                    if (u.Owner[i] != owner) continue;
                    var def = sim.Content.Units[u.Def[i]];
                    if (def.IsBoat) { if (def.Seats > 0) boat = u.Id[i]; }
                    else if (u.Aboard[i] == 0 && def.CanAttack) crew.Add(u.Id[i]);
                }
                int b = u.IndexOf(boat);
                if (b >= 0)
                    crew.RemoveAll(id => u.IndexOf(id) is var c && Rts.Sim.Fix64.Abs(u.X[c] - u.X[b]) + Rts.Sim.Fix64.Abs(u.Z[c] - u.Z[b]) > Rts.Sim.Fix64.FromInt(16));
                if (boat == 0 || crew.Count == 0) GD.PrintErr($"Input script: no boat or no crew for player {owner} to board");
                else sim.Schedule(sim.Tick, new BoardCommand(owner, crew.ToArray(), boat));
                return true;
            }
            case "charge":
            {
                // charge OWNER X,Z TOX,TOZ: that player's fighting units within 8 columns of X,Z attack-move to TOX,TOZ
                // (another side's soldiers sent at yours, for field works and other battle scenes).
                var sim = main.Sim;
                if (sim == null || parts.Length < 4) return true;
                int owner = int.Parse(parts[1], CultureInfo.InvariantCulture);
                var from = parts[2].Split(',');
                var to = parts[3].Split(',');
                int fx = int.Parse(from[0], CultureInfo.InvariantCulture), fz = int.Parse(from[1], CultureInfo.InvariantCulture);
                var u = sim.Units;
                var ids = new System.Collections.Generic.List<int>();
                for (int i = 0; i < u.Count; i++)
                    if (u.Owner[i] == owner && u.Hp[i] > 0 && sim.Content.Units[u.Def[i]].CanAttack
                        && Math.Abs(u.X[i].FloorToInt() - fx) <= 8 && Math.Abs(u.Z[i].FloorToInt() - fz) <= 8)
                        ids.Add(u.Id[i]);
                if (ids.Count == 0) GD.PrintErr($"Input script: no units of player {owner} near {parts[2]} to charge");
                else sim.Schedule(sim.Tick, new AttackMoveCommand(owner, ids.ToArray(),
                    int.Parse(to[0], CultureInfo.InvariantCulture), int.Parse(to[1], CultureInfo.InvariantCulture)));
                return true;
            }
            case "tree":
            {
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                var xz = parts[1].Split(',');
                var kind = parts.Length > 2 && Enum.TryParse<Rts.Sim.World.TreeKind>(parts[2], true, out var k) ? k : Rts.Sim.World.TreeKind.Broadleaf;
                sim.Schedule(sim.Tick, new SandboxTreeCommand(PlayerControl.LocalPlayer, kind,
                    int.Parse(xz[0], CultureInfo.InvariantCulture), int.Parse(xz[1], CultureInfo.InvariantCulture)));
                return true;
            }
            case "ripen":
                // ripen: the wheat on every field grown, its rows a little one after the other (FieldRenderer.cs).
                main.RipenFields();
                return true;
            case "work" when parts.Length > 1:
            {
                // work BUILDING [N]: the N (1) newest of your workers with nothing to do work at your newest building of that id (in its job, or building it).
                // work gather|clean|prospect|salvage|repair N X,Z, work ramp N X,Z TOX,TOZ: they do that there instead.
                if (main.Sim is not { } sim) return true;
                Rts.Sim.Economy.Building? at = null;
                foreach (var b in sim.Buildings.All)
                    if (b.Owner == PlayerControl.LocalPlayer && b.Def.Id == parts[1]) at = b;
                var crew = new System.Collections.Generic.List<int>();
                for (int i = sim.Units.Count - 1; i >= 0 && crew.Count < Int(parts, 2, 1); i--)
                    if (sim.Units.Owner[i] == PlayerControl.LocalPlayer && sim.Units.Job[i] == Rts.Sim.Units.UnitJob.None
                        && sim.Content.Units[sim.Units.Def[i]].Role == Rts.Sim.Units.UnitRole.Worker) crew.Add(sim.Units.Id[i]);
                if (parts.Length > 3)
                {
                    int me = PlayerControl.LocalPlayer, x = (int)Point(parts[3]).X, z = (int)Point(parts[3]).Y, top = sim.World.SizeY - 1;
                    var hands = crew.ToArray();
                    while (top > 0 && sim.World.Get(x, top, z) == BlockType.Air) top--;
                    int there = sim.Buildings.AtColumn(x, z)?.Id ?? 0;
                    var to = Point(parts[^1]);
                    sim.Schedule(sim.Tick, parts[1] switch
                    {
                        "gather" => new GatherCommand(me, hands, x, top, z),
                        "clean" => new CleanCommand(me, hands, x, z),
                        "prospect" => new ProspectCommand(me, hands, x, z),
                        "salvage" => new SalvageCommand(me, hands, there),
                        "repair" => new RepairCommand(me, hands, there),
                        _ => new RampCommand(me, hands, x, z, (int)to.X, (int)to.Y),
                    });
                    return true;
                }
                if (at == null) GD.PrintErr($"Input script: no {parts[1]} of yours to work at");
                else sim.Schedule(sim.Tick, new WorkCommand(PlayerControl.LocalPlayer, crew.ToArray(), at.Id));
                return true;
            }
            case "trainat" when parts.Length > 2:
            {
                // trainat BUILDING UNIT [N]: your newest building of that id trains N (1) of UNIT.
                if (main.Sim is not { } sim) return true;
                Rts.Sim.Economy.Building? at = null;
                foreach (var b in sim.Buildings.All)
                    if (b.Owner == PlayerControl.LocalPlayer && b.Def.Id == parts[1]) at = b;
                if (at == null) GD.PrintErr($"Input script: no {parts[1]} of yours to train at");
                else for (int k = Int(parts, 3, 1); k > 0; k--) sim.Schedule(sim.Tick, new TrainCommand(PlayerControl.LocalPlayer, at.Id, parts[2]));
                return true;
            }
            case "site":
            {
                // site id x,z: your workers start building it there, its corner at that column (see BuildingDressing's scaffolding).
                var sim = main.Sim;
                if (sim == null || parts.Length < 3) return true;
                var xz = parts[2].Split(',');
                var u = sim.Units;
                var workers = new System.Collections.Generic.List<int>();
                for (int i = 0; i < u.Count; i++)
                    if (u.Owner[i] == PlayerControl.LocalPlayer && sim.Content.Units[u.Def[i]].Role == Rts.Sim.Units.UnitRole.Worker) workers.Add(u.Id[i]);
                sim.Schedule(sim.Tick, new BuildCommand(PlayerControl.LocalPlayer, workers.ToArray(), parts[1],
                    int.Parse(xz[0], CultureInfo.InvariantCulture), int.Parse(xz[1], CultureInfo.InvariantCulture)));
                return true;
            }
            case "repair" or "upgrade":
            {
                // repair x,z: your workers mend the building on that column; upgrade x,z: they make it into the next
                // of its kind, paying for it (see ConstructionRenderer: blocks set back, scaffolding rising round it).
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                var xz = parts[1].Split(',');
                if (sim.Buildings.AtColumn(int.Parse(xz[0], CultureInfo.InvariantCulture), int.Parse(xz[1], CultureInfo.InvariantCulture)) is not { } target) return true;
                var u = sim.Units;
                var workers = new System.Collections.Generic.List<int>();
                for (int i = 0; i < u.Count; i++)
                    if (u.Owner[i] == PlayerControl.LocalPlayer && sim.Content.Units[u.Def[i]].Role == Rts.Sim.Units.UnitRole.Worker) workers.Add(u.Id[i]);
                sim.Schedule(sim.Tick, cmd == "repair"
                    ? new RepairCommand(PlayerControl.LocalPlayer, workers.ToArray(), target.Id)
                    : new UpgradeCommand(PlayerControl.LocalPlayer, workers.ToArray(), target.Id, Stretch: false));
                return true;
            }
            case "lookomen":
            {
                // The camera on the latest omen of the waking (where its star falls, its pack makes its den, its folk camp).
                if (main.Sim == null || main.Sim.Omens.Past.Count == 0) return true;
                var omen = main.Sim.Omens.Past[^1];
                if (omen.X < 0) return true;
                main.FocusCamera(omen.X, omen.Z, parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookevent":
            {
                // The camera on the world event coming or on: where its star falls, the fair, the herd's first elk.
                if (main.Sim?.Happenings.Current is not { } we) return true;
                int ex = we.X, ez = we.Z;
                if (we.On && we.Swarm64X >= 0) (ex, ez) = (we.SwarmX, we.SwarmZ); // a locust swarm's cloud
                if (we.Herd.Count > 0 && main.Sim.Units.IndexOf(we.Herd[0]) is int hi and >= 0)
                    (ex, ez) = (main.Sim.Units.X[hi].FloorToInt(), main.Sim.Units.Z[hi].FloorToInt());
                if (ex < 0) return true;
                main.FocusCamera(ex, ez, parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookflyers":
            {
                // lookflyers [YAW PITCH DISTANCE]: the camera on the middle of the flyers out raiding (the harpies), or with
                // none raiding, of the players' flyers up in the air (gliders and skyreavers).
                if (main.Sim is not { } sim) return true;
                long sx = 0, sz = 0;
                int n = 0;
                for (int pass = 0; pass < 2 && n == 0; pass++)
                    for (int i = 0; i < sim.Units.Count; i++)
                    {
                        if (!sim.Content.Units[sim.Units.Def[i]].Flies) continue;
                        if (pass == 0 ? !Raiding(sim, sim.Units.Id[i]) : sim.Units.Owner[i] >= Simulation.WildPlayer || !sim.Combat.Aloft(i)) continue;
                        sx += sim.Units.X[i].FloorToInt();
                        sz += sim.Units.Z[i].FloorToInt();
                        n++;
                    }
                if (n == 0) return true;
                main.FocusCamera((int)(sx / n), (int)(sz / n), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "chest":
            {
                // chest X,Z mimic|real: test mode puts a treasure chest there, a mimic posing as one or a real one
                // (Units/MonsterSystem.Mimics.cs, SandboxChestCommand).
                var sim = main.Sim;
                if (sim == null || parts.Length < 2) return true;
                var xz = parts[1].Split(',');
                sim.Schedule(sim.Tick, new SandboxChestCommand(PlayerControl.LocalPlayer, int.Parse(xz[0], CultureInfo.InvariantCulture),
                    int.Parse(xz[1], CultureInfo.InvariantCulture), parts.Length > 2 && parts[2] == "mimic"));
                return true;
            }
            case "lookchest":
            {
                // lookchest N [YAW PITCH DISTANCE]: the camera on treasure chest N (counted from the newest if N is
                // negative: -1 the newest, -2 the one before), or on its mimic wherever it is once it has sprung.
                if (main.Sim is not { } sim || sim.Monsters.Chests.Count == 0) return true;
                int n = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : -1;
                int count = sim.Monsters.Chests.Count;
                var c = sim.Monsters.Chests[Math.Clamp(n < 0 ? count + n : n, 0, count - 1)];
                var (cx, _, cz) = sim.Monsters.ChestAt(c);
                main.FocusCamera(cx.FloorToInt(), cz.FloorToInt(), parts.Length > 4 ? (float?)Float(parts[2]) : null,
                    parts.Length > 4 ? Float(parts[3]) : 0, parts.Length > 4 ? Float(parts[4]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookbasilisk":
            {
                // lookbasilisk [statue] [YAW PITCH DISTANCE]: the camera on a basilisk (CombatSystem.Gaze.cs), the one staring if any;
                // "statue" for the last unit turned to stone that still stands.
                if (main.Sim is not { } sim) return true;
                int a = 1, b = -1;
                if (parts.Length > 1 && parts[1] == "statue")
                {
                    a = 2;
                    for (int i = 0; i < sim.Units.Count; i++)
                        if (sim.Units.Hp[i] > 0 && sim.Units.Petrified[i] > 0) b = i;
                }
                else
                {
                    // The first one staring, else the last one (the one spawned last).
                    for (int i = 0; i < sim.Units.Count; i++)
                        if (sim.Units.Hp[i] > 0 && sim.Content.Units[sim.Units.Def[i]].Gaze != null && (b < 0 || !sim.Combat.Staring(b))) b = i;
                }
                if (b < 0) return true;
                main.FocusCamera(sim.Units.X[b].FloorToInt(), sim.Units.Z[b].FloorToInt(), parts.Length > a + 2 ? (float?)Float(parts[a]) : null,
                    parts.Length > a + 2 ? Float(parts[a + 1]) : 0, parts.Length > a + 2 ? Float(parts[a + 2]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookgargoyle":
            {
                // lookgargoyle [YAW PITCH DISTANCE]: the camera on a gargoyle (MonsterSystem.Gargoyles.cs): the one that
                // stooped last if it is still awake, else any awake, else any at all.
                if (main.Sim is not { } sim) return true;
                // "stoop" first: where the last stoop knocked its prey flat.
                if (parts.Length > 1 && parts[1] == "stoop")
                {
                    var stoops = sim.Monsters.Changes.Where(c => c.Kind == StoneChangeKind.Stoop).ToList();
                    if (stoops.Count == 0) return true;
                    main.FocusCamera(stoops[^1].X.FloorToInt(), stoops[^1].Z.FloorToInt(), parts.Length > 4 ? (float?)Float(parts[2]) : null,
                        parts.Length > 4 ? Float(parts[3]) : 0, parts.Length > 4 ? Float(parts[4]) : 0);
                    _waitFrames = 2;
                    return false;
                }
                // "X,Z" first: from now on the gargoyles nearest there (one roost) rather than any.
                int a = 1;
                if (parts.Length > 1 && parts[1].Contains(','))
                {
                    _gargoylesAt = Point(parts[1]);
                    a = 2;
                }
                int g = Gargoyles(sim, awake: true, _gargoylesAt);
                if (g < 0) g = Gargoyles(sim, awake: false, _gargoylesAt);
                if (g < 0) return true;
                main.FocusCamera(sim.Units.X[g].FloorToInt(), sim.Units.Z[g].FloorToInt(), parts.Length > a + 2 ? (float?)Float(parts[a]) : null,
                    parts.Length > a + 2 ? Float(parts[a + 1]) : 0, parts.Length > a + 2 ? Float(parts[a + 2]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookdragon":
            {
                // lookdragon [YAW PITCH DISTANCE]: the camera on the last dragon alive (MonsterSystem.Dragon.cs), over its feet.
                if (main.Sim is not { } sim) return true;
                int d = -1;
                for (int i = 0; i < sim.Units.Count; i++)
                    if (sim.Units.Hp[i] > 0 && sim.Content.Units[sim.Units.Def[i]].Dragon != null) d = i;
                if (d < 0) return true;
                main.FocusCamera(sim.Units.X[d].FloorToInt(), sim.Units.Z[d].FloorToInt(), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookimpostor":
            {
                // lookimpostor [YAW PITCH DISTANCE]: the camera on the last skinchanger out on a raid (MonsterSystem.Skinchangers.cs).
                if (main.Sim is not { } sim || sim.Monsters.Impostors.Count == 0) return true;
                int i = sim.Units.IndexOf(sim.Monsters.Impostors[^1].Id);
                if (i < 0) return true;
                main.FocusCamera(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt(), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookprisoners":
            {
                // lookprisoners [YAW PITCH DISTANCE]: the camera on the middle of the prisoners (Units/PrisonerSystem.cs).
                if (main.Sim is not { } sim || sim.Prisoners.All.Count == 0) return true;
                long sx = 0, sz = 0;
                int n = 0;
                foreach (var p in sim.Prisoners.All)
                {
                    int i = sim.Units.IndexOf(p.Id);
                    if (i < 0) continue;
                    sx += sim.Units.X[i].FloorToInt();
                    sz += sim.Units.Z[i].FloorToInt();
                    n++;
                }
                if (n == 0) return true;
                main.FocusCamera((int)(sx / n), (int)(sz / n), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookburrow":
            {
                // lookburrow [YAW PITCH DISTANCE]: the camera on the middle of the burrowers under the ground (rockmaws,
                // MonsterSystem.Burrows.cs), or with none under it, on where the last one came up.
                if (main.Sim is not { } sim) return true;
                long sx = 0, sz = 0;
                int n = 0;
                foreach (var d in sim.Monsters.Delves)
                {
                    int i = sim.Units.IndexOf(d.Id);
                    if (i < 0) continue;
                    sx += sim.Units.X[i].FloorToInt();
                    sz += sim.Units.Z[i].FloorToInt();
                    n++;
                }
                if (n == 0 && sim.Monsters.Ups.Count > 0) (sx, sz, n) = (sim.Monsters.Ups[^1].X, sim.Monsters.Ups[^1].Z, 1);
                if (n == 0) return true;
                main.FocusCamera((int)(sx / n), (int)(sz / n), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookwave":
            {
                // Survival: the camera on where the next wave comes from, or on the last wave out.
                if (main.Sim == null) return true;
                var waves = main.Sim.Waves;
                int x = -1, z = -1;
                if (waves.Warned && waves.NextX >= 0) (x, z) = (waves.NextX, waves.NextZ);
                else if (waves.Out.Count > 0 && main.Sim.Units.IndexOf(waves.Out[^1].Monsters[0]) is int i and >= 0)
                    (x, z) = (main.Sim.Units.X[i].FloorToInt(), main.Sim.Units.Z[i].FloorToInt());
                if (x < 0) return true;
                main.FocusCamera(x, z, parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookcurse":
            {
                // lookcurse [YAW PITCH DISTANCE]: the camera on where the newest witch coven's curse lies or is aimed (MonsterSystem.Covens.cs).
                if (main.Sim is not { } sim) return true;
                Rts.Sim.Units.Lair? last = null;
                foreach (var l in sim.Monsters.Lairs)
                    if (l.Monster.Lair!.Coven != null && !l.Cleared && l.HexPlayer >= 0) last = l;
                if (last == null) return true;
                main.FocusCamera(last.HexX, last.HexZ, parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "looklair" when parts.Length > 1:
            {
                // looklair MONSTER [YAW PITCH DISTANCE]: the camera on the newest den of that kind of monster still in the world.
                if (main.Sim is not { } sim) return true;
                Rts.Sim.Units.Lair? last = null;
                foreach (var l in sim.Monsters.Lairs)
                    if (l.Monster.Id == parts[1] && !l.Cleared) last = l;
                if (last == null) return true;
                main.FocusCamera(last.X, last.Z, parts.Length > 4 ? (float?)Float(parts[2]) : null,
                    parts.Length > 4 ? Float(parts[3]) : 0, parts.Length > 4 ? Float(parts[4]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookdown":
            {
                // lookdown YAW PITCH DISTANCE: the camera on the body of whoever was knocked off their feet last (UnitRenderer.Downs.cs).
                main.LookAtDown(Float(parts[1]), Float(parts[2]), Float(parts[3]));
                _waitFrames = 2;
                return false;
            }
            case "lookpanic":
            {
                // lookpanic YAW PITCH DISTANCE: the camera on whoever's nerve broke last (UnitRenderer.Panic.cs).
                main.LookAtPanic(Float(parts[1]), Float(parts[2]), Float(parts[3]));
                _waitFrames = 2;
                return false;
            }
            case "looksnared":
            {
                // looksnared YAW PITCH DISTANCE: the camera on whoever was caught last (UnitRenderer.Snares.cs).
                main.LookAtSnared(Float(parts[1]), Float(parts[2]), Float(parts[3]));
                _waitFrames = 2;
                return false;
            }
            case "lookchore":
            {
                // lookchore bind|bandaged|torch|hurl|kick|search|found|pry|duck|talk|whet|drink|watch|stretch|ease YAW PITCH DISTANCE: the
                // camera on a soldier at it now (UnitRenderer.Chores.cs).
                if (!main.LookAtChore(parts[1], Float(parts[2]), Float(parts[3]), Float(parts[4]))) GD.Print($"lookchore: nobody at {parts[1]}");
                _waitFrames = 2;
                return false;
            }
            case "lookhunt":
            {
                // lookhunt stalking|near|aiming|drawing|fetching|carrying YAW PITCH DISTANCE: the camera on a hunter at it now (UnitRenderer.Hunters.cs).
                if (!main.LookAtHunter(parts[1], Float(parts[2]), Float(parts[3]), Float(parts[4]))) GD.Print($"lookhunt: nobody {parts[1]}");
                _waitFrames = 2;
                return false;
            }
            case "lookburning":
            {
                // lookburning YAW PITCH DISTANCE [dead]: the camera on whoever caught fire last, or where the last one burnt to death (UnitRenderer.Burns.cs).
                main.LookAtBurning(Float(parts[1]), Float(parts[2]), Float(parts[3]), parts.Length > 4 && parts[4] == "dead");
                _waitFrames = 2;
                return false;
            }
            case "lookunit" when parts.Length > 1:
            {
                // lookunit UNIT [YAW PITCH DISTANCE]: the camera on the body of the newest unit of that type.
                if (main.Sim is not { } sim) return true;
                for (int i = sim.Units.Count - 1; i >= 0; i--)
                {
                    if (sim.Content.Units[sim.Units.Def[i]].Id != parts[1]) continue;
                    main.LookAtBody(i, parts.Length > 4 ? Float(parts[2]) : 30f, parts.Length > 4 ? Float(parts[3]) : 14f, parts.Length > 4 ? Float(parts[4]) : 3f);
                    _waitFrames = 2;
                    return false;
                }
                GD.PrintErr($"Input script: no {parts[1]} to look at");
                return true;
            }
            case "lookwounded":
            {
                // lookwounded [YAW PITCH DISTANCE [OWNER|neck]]: the camera on whoever is hurt the worst (of one player's, given one), a
                // bleeding one first, or on the neck of whoever's head was struck off last (UnitRenderer.Gore.cs).
                if (main.Sim is not { } sim) return true;
                if (parts.Length > 4 && parts[4] == "neck")
                {
                    main.LookAtNeck(Float(parts[1]), Float(parts[2]), Float(parts[3]));
                    _waitFrames = 2;
                    return false;
                }
                int worst = -1, most = 0, of = parts.Length > 4 ? int.Parse(parts[4], CultureInfo.InvariantCulture) : -1;
                for (int i = 0; i < sim.Units.Count; i++)
                {
                    if (of >= 0 && sim.Units.Owner[i] != of || sim.Units.Hp[i] <= 0) continue;
                    int hurt = sim.Units.Bleeding[i] != 0 ? 1000 : 0, max = Math.Max(1, sim.MaxHpOf(i));
                    for (int p = 0; p < Body.Parts; p++) hurt += sim.Units.Wound(i, (BodyPart)p) * 100 / max;
                    if (hurt > most) (worst, most) = (i, hurt);
                }
                if (worst < 0) return true;
                if (parts.Length > 3) main.LookAtBody(worst, Float(parts[1]), Float(parts[2]), Float(parts[3]));
                else main.FocusCamera(sim.Units.X[worst].FloorToInt(), sim.Units.Z[worst].FloorToInt(), null, 0, 0);
                _waitFrames = 2;
                return false;
            }
            case "lookwork" when parts.Length > 4:
            {
                // lookwork WHAT YAW PITCH DISTANCE: the camera on the newest of your workers at work at WHAT (see untilwork), YAW degrees round
                // from straight before its face.
                if (main.Sim is not { } sim) return true;
                int at = UnitRenderer.AtWorkOn(sim, parts[1], PlayerControl.LocalPlayer).Last;
                if (TownLife.AtBench.Find(b => parts[1].Equals(b.Work.ToString(), StringComparison.OrdinalIgnoreCase)) is { Id: < 0 } bench)
                {
                    main.LookAtBody(bench.At, Mathf.RadToDeg(bench.Yaw) + Float(parts[2]), Float(parts[3]), Float(parts[4]));
                    _waitFrames = 2;
                    return false;
                }
                if (at < 0)
                {
                    GD.PrintErr($"Input script: nobody at work at {parts[1]} to look at");
                    return true;
                }
                float faces = UnitRenderer.Facing(sim.Units.Id[at], out var dir) ? Mathf.RadToDeg(Mathf.Atan2(dir.X, dir.Z)) : 0f;
                main.LookAtBody(at, faces + Float(parts[2]), Float(parts[3]), Float(parts[4]));
                _waitFrames = 2;
                return false;
            }
            case "looktail":
            {
                // looktail [YAW PITCH DISTANCE]: the camera on the unit that shed its tail last (the one with the longest still to grow).
                if (main.Sim is not { } sim) return true;
                int last = -1;
                for (int i = 0; i < sim.Units.Count; i++)
                    if (sim.Units.TailWait[i] > (last < 0 ? 0 : sim.Units.TailWait[last])) last = i;
                if (last < 0) return true;
                main.FocusCamera(sim.Units.X[last].FloorToInt(), sim.Units.Z[last].FloorToInt(), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lookooze":
            {
                // lookooze [YAW PITCH DISTANCE]: the camera where the last thing befell an ooze (someone swallowed or freed, one split, burnt or fed).
                if (main.Sim is not { } sim || sim.Combat.OozeMoments.Count == 0) return true;
                var m = sim.Combat.OozeMoments[^1];
                main.FocusCamera(m.X.FloorToInt(), m.Z.FloorToInt(), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "looknecro":
            {
                // looknecro [YAW PITCH DISTANCE]: the camera on the newest necromancer's marching dead (their middle), else on him.
                if (main.Sim is not { } sim) return true;
                Rts.Sim.Units.Lair? last = null;
                foreach (var l in sim.Monsters.Lairs)
                    if (l.Monster.Lair!.Necro != null && !l.Cleared && l.Pack.Count > 0) last = l;
                if (last == null) return true;
                var ids = last.Marching.Count > 0 ? last.Marching : last.Pack;
                long sx = 0, sz = 0;
                int n = 0;
                foreach (int id in ids)
                {
                    int i = sim.Units.IndexOf(id);
                    if (i < 0) continue;
                    sx += sim.Units.X[i].FloorToInt();
                    sz += sim.Units.Z[i].FloorToInt();
                    n++;
                }
                if (n == 0) return true;
                main.FocusCamera((int)(sx / n), (int)(sz / n), parts.Length > 3 ? (float?)Float(parts[1]) : null,
                    parts.Length > 3 ? Float(parts[2]) : 0, parts.Length > 3 ? Float(parts[3]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "camera":
            {
                if (main.Sim == null) return true;
                // A named place (as --focus takes: start0, lava, swamp, cavern, dusk, centre) or here, where the camera is.
                var xz = parts[1].Contains(',') ? Point(parts[1]) : main.NamedFocus(parts[1]);
                main.FocusCamera((int)xz.X, (int)xz.Y,
                    parts.Length > 4 ? (float?)Float(parts[2]) : null,
                    parts.Length > 4 ? Float(parts[3]) : 0,
                    parts.Length > 4 ? Float(parts[4]) : 0);
                _waitFrames = 2;
                return false;
            }
            case "lab":
                // lab YAW PITCH DISTANCE [SLOT [HEIGHT]]: the camera on the lab's row (--lab), see Main.LookAtLab.
                main.LookAtLab(Float(parts[1]), Float(parts[2]), Float(parts[3]), parts.Length > 4 ? Float(parts[4]) : -1f,
                    parts.Length > 5 ? Float(parts[5]) : 0.5f);
                _waitFrames = 2;
                return false;
            case "hintsseen":
                // hintsseen ID,ID...: count those first-time hints seen already, so they don't show.
                foreach (var id in parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries)) GameSettings.SeeHint(id);
                return true;
            case "hint":
                // hint ID: show that first-time hint now, whatever the match says (for its screenshots).
                if (!HintPopup.ShowNow(parts[1])) GD.PrintErr($"Input script: no hint '{parts[1]}'");
                return true;
            case "lighting":
                // lighting LEVEL: the Options panel's Lighting choice, for this run.
                if (Enum.TryParse<LightingQuality>(parts[1], ignoreCase: true, out var quality)) GameSettings.ForceLighting(quality);
                else GD.PrintErr($"Input script: no lighting level '{parts[1]}'");
                return true;
            case "grade":
                // grade on|off: the colour grade and the vignette (WorldLighting.Grade.cs), to compare the picture with and without.
                main.Lighting?.SetGrading(parts[1] != "off");
                return true;
            case "softfocus":
                // softfocus on|off: the far distance out of focus with the camera in close (WorldLighting.Focus.cs).
                main.Lighting?.SetSoftFocus(parts[1] != "off");
                return true;
            case "hour":
                // hour H|off: light the world as at hour H whatever the match's clock says (the look only).
                if (main.Lighting != null) main.Lighting.Cycle.HourOverride = parts[1] == "off" ? null : Float(parts[1]);
                return true;
            case "sky":
                // sky WEATHER|off: show that weather's sky and light whatever the match's weather is (the look only).
                if (main.Lighting != null)
                    main.Lighting.Cycle.WeatherOverride = Enum.TryParse<Weather>(parts[1], ignoreCase: true, out var skyWeather) ? skyWeather : null;
                return true;
            case "flash":
                // flash LEVEL|off: hold a flash of lightning at that strength (the look only).
                if (main.Lighting != null) main.Lighting.FlashHeld = parts[1] == "off" ? null : Float(parts[1]);
                return true;
            case "env":
                // env PROPERTY VALUE: set one of the world's Environment properties (a number or true/false), to try a look.
                main.Lighting?.SetEnvironment(parts[1], parts[2]);
                return true;
            case "debugdraw":
                // debugdraw MODE: one of the renderer's debug views (Viewport.DebugDrawEnum: Sdfgi, Ssao, ...), or Disabled.
                if (Enum.TryParse<Viewport.DebugDrawEnum>(parts[1], ignoreCase: true, out var debugMode)) main.GetViewport().DebugDraw = debugMode;
                else GD.PrintErr($"Input script: no debug view '{parts[1]}'");
                return true;
            case "shot":
                _pendingShot = parts.Length > 1 ? parts[1] : main.ScreenshotPath ?? "user://shot.png";
                _waitFrames = ShotFrames;
                return false;
            case "print":
                GD.Print("UI " + main.DescribeUi());
                return true;
            case "surrender":
            {
                // surrender [rivals]: you give up the match, or with "rivals" every other player in it does (scripted runs only).
                var sim = main.Sim;
                if (sim == null) return true;
                bool rivals = parts.Length > 1 && parts[1] == "rivals";
                foreach (int p in sim.Match.Players)
                    if ((p == PlayerControl.LocalPlayer) != rivals && sim.Match.InPlay(p)) sim.Schedule(sim.Tick, new SurrenderCommand(p));
                return true;
            }
            case "quit":
                _steps.Clear();
                return true;
            default:
                GD.PrintErr($"Input script: unknown step '{step}'");
                return true;
        }
    }

    private void PressKey(string spec)
    {
        int times = 1;
        int star = spec.IndexOf('*');
        if (star > 0)
        {
            times = int.Parse(spec[(star + 1)..], CultureInfo.InvariantCulture);
            spec = spec[..star];
        }
        bool ctrl = false, shift = false, alt = false;
        var names = spec.ToLowerInvariant().Split('+');
        var key = Key.None;
        foreach (var n in names)
        {
            switch (n)
            {
                case "ctrl": ctrl = true; break;
                case "shift": shift = true; break;
                case "alt": alt = true; break;
                default: key = KeyFromName(n); break;
            }
        }
        for (int t = 0; t < times; t++)
        {
            foreach (bool pressed in new[] { true, false })
            {
                Input.ParseInputEvent(new InputEventKey
                {
                    Keycode = key,
                    PhysicalKeycode = key,
                    Pressed = pressed,
                    CtrlPressed = ctrl,
                    ShiftPressed = shift,
                    AltPressed = alt,
                });
            }
        }
    }

    private static Key KeyFromName(string n) => n switch
    {
        "space" => Key.Space,
        "enter" or "return" => Key.Enter,
        "pagedown" or "pgdn" => Key.Pagedown,
        "pageup" or "pgup" => Key.Pageup,
        "home" => Key.Home,
        "end" => Key.End,
        "tab" => Key.Tab,
        "delete" or "del" => Key.Delete,
        "escape" or "esc" => Key.Escape,
        "minus" => Key.Minus,
        "equal" or "plus" => Key.Equal,
        "bracketleft" or "[" => Key.Bracketleft,
        "bracketright" or "]" => Key.Bracketright,
        "apostrophe" or "'" => Key.Apostrophe,
        "comma" or "," => Key.Comma,
        "period" or "." => Key.Period,
        "semicolon" or ";" => Key.Semicolon,
        "slash" or "/" => Key.Slash,
        "backslash" => Key.Backslash,
        "backtick" or "`" => Key.Quoteleft,
        "f1" => Key.F1,
        "f2" => Key.F2,
        "f3" => Key.F3,
        "f4" => Key.F4,
        "f5" => Key.F5,
        "f6" => Key.F6,
        "f7" => Key.F7,
        "f8" => Key.F8,
        "f9" => Key.F9,
        "f10" => Key.F10,
        "f11" => Key.F11,
        "f12" => Key.F12,
        _ when n.Length == 1 && char.IsDigit(n[0]) => Key.Key0 + (n[0] - '0'),
        _ when n.Length == 1 && char.IsLetter(n[0]) => Key.A + (char.ToUpperInvariant(n[0]) - 'A'),
        _ => throw new FormatException($"Input script: unknown key '{n}'"),
    };

    private void MoveMouse(Vector2 to)
    {
        var relative = to - _mouse;
        _mouse = to;
        Input.WarpMouse(to);
        Input.ParseInputEvent(new InputEventMouseMotion
        {
            Position = to,
            GlobalPosition = to,
            Relative = relative,
            ButtonMask = _held,
        });
    }

    private void Button(Vector2 at, MouseButton button, bool pressed, string[]? parts = null)
    {
        if (at != _mouse) MoveMouse(at);
        var mask = button == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left;
        _held = pressed ? _held | mask : _held & ~mask;
        Input.ParseInputEvent(new InputEventMouseButton
        {
            Position = at,
            GlobalPosition = at,
            ButtonIndex = button,
            Pressed = pressed,
            ButtonMask = _held,
            CtrlPressed = parts != null && Has(parts, "ctrl"),
            ShiftPressed = parts != null && Has(parts, "shift"),
            AltPressed = parts != null && Has(parts, "alt"),
        });
    }

    private static MouseButton ButtonOf(string[] parts) => Has(parts, "right") ? MouseButton.Right : MouseButton.Left;

    /// <summary>True if one of the step's words after the position is <paramref name="word"/>.</summary>
    private static bool Has(string[] parts, string word)
    {
        for (int k = 2; k < parts.Length; k++)
            if (parts[k].Equals(word, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>The screen point of block "X,Y,Z"; a Y of "g" means the highest solid block in the column.</summary>
    private static Vector2 World(Main main, string xyz)
    {
        var p = xyz.Split(',');
        int x = int.Parse(p[0], CultureInfo.InvariantCulture), z = int.Parse(p[2], CultureInfo.InvariantCulture);
        int y = p[1].StartsWith('g')
            ? main.Sim!.World.SurfaceHeight(x, z) + (p[1].Length > 1 ? int.Parse(p[1][1..], CultureInfo.InvariantCulture) : 0)
            : int.Parse(p[1], CultureInfo.InvariantCulture);
        return main.BlockOnScreen(x, y, z);
    }

    /// <summary>Block X,Y,Z, where a Y of g+N counts from the highest solid block in column <paramref name="ground"/> (or its own).</summary>
    private static (int X, int Y, int Z) Block(Simulation sim, string xyz, (int X, int Z)? ground)
    {
        var p = xyz.Split(',');
        int x = int.Parse(p[0], CultureInfo.InvariantCulture), z = int.Parse(p[2], CultureInfo.InvariantCulture);
        var (gx, gz) = ground ?? (x, z);
        int y = p[1].StartsWith('g')
            ? sim.World.SurfaceHeight(gx, gz) + (p[1].Length > 1 ? int.Parse(p[1][1..], CultureInfo.InvariantCulture) : 0)
            : int.Parse(p[1], CultureInfo.InvariantCulture);
        return (x, y, z);
    }

    private static Vector2 Point(string s)
    {
        var xy = s.Split(',');
        return new Vector2(Float(xy[0]), Float(xy[1]));
    }

    private static float Float(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    private static int Int(string[] parts, int index, int fallback) =>
        parts.Length > index ? int.Parse(parts[index], CultureInfo.InvariantCulture) : fallback;
}
