using System;
using Godot;
using Rts.Sim.Cinematics;

namespace Rts.Game;

/// <summary>
/// The intro film's part of the game (see "Intro film" in docs/playing.md): when it plays (before the start screen the
/// first time the game is started, every time with the option on, with <c>--intro</c>, and from the start screen's
/// Intro button), the black curtain while its world is made, the film itself (<see cref="IntroCinematic"/>) over its
/// staged match (<see cref="IntroFilm"/>, played like a replay: nothing can give it orders), and the start screen after.
/// </summary>
public partial class Main
{
    private MatchSetup? _introThen;
    private int _introFrames;
    private IntroFilm? _introFilm;
    private IntroCinematic? _intro;
    private CanvasLayer? _curtain;
    private int _introsPlayed, _introsSkipped;

    /// <summary>The intro film being shown, or null (scripted input waits on it).</summary>
    public IntroCinematic? Intro => _intro;
    /// <summary>The intro film is being loaded or shown.</summary>
    public bool IntroOn => _introThen != null;

    /// <summary>The start screen, or the intro film first if it is wanted now: <c>--intro</c>, the first start of the game, or the option.</summary>
    private void ShowStartScreenOrIntro(MatchSetup setup)
    {
        bool asked = _args.TryGetValue("intro", out var arg) && arg is not ("off" or "0" or "false");
        bool plain = _args.Count == 0; // started as a player starts it, not by a script
        if (asked || plain && (!GameSettings.IntroSeen || GameSettings.IntroAlways)) QueueIntro(setup);
        else ShowStartScreen(setup);
    }

    /// <summary>The film, then the start screen filled in with <paramref name="then"/>: first a black curtain for a frame or two, then its world.</summary>
    private void QueueIntro(MatchSetup then)
    {
        _startScreen?.QueueFree();
        _startScreen = null;
        _introThen = then;
        _introFrames = 3;
        ShowCurtain("");
    }

    private void ShowCurtain(string text)
    {
        _curtain?.QueueFree();
        _curtain = new CanvasLayer { Name = "IntroCurtain", Layer = 9 };
        var black = new ColorRect { Color = new Color(0, 0, 0, 1), MouseFilter = Control.MouseFilterEnum.Stop };
        black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _curtain.AddChild(black);
        if (text.Length > 0)
        {
            var label = Hud.MakeLabel(text, 14);
            label.Theme = UiStyle.Theme;
            label.ThemeTypeVariation = UiStyle.Dim;
            label.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
            label.GrowHorizontal = Control.GrowDirection.Begin;
            label.GrowVertical = Control.GrowDirection.Begin;
            label.OffsetRight = -28;
            label.OffsetBottom = -14;
            _curtain.AddChild(label);
        }
        AddChild(_curtain);
    }

    /// <summary>Makes the film's world and starts it, watched as a replay is.</summary>
    private void BeginIntro()
    {
        try
        {
            _introFilm = new IntroFilm(_content);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            // Game data the film cannot be staged with (a mod's, say): no film, on to the start screen.
            GD.PrintErr($"The intro film cannot be staged: {e.Message}");
            EndIntro(played: false);
            return;
        }
        _watching = _introFilm.Playback();
        _watchPath = null;
        _watchComment = "";
        StartMatch(new MatchSetup(IntroFilm.Seed, IntroFilm.Settlers, Computer: false, Fog: false, DayNight: true, Awakening: true,
            Factions: IntroFilm.Factions, Size: IntroFilm.Size, Players: IntroFilm.Factions.Length), fromMenu: true);
    }

    /// <summary>Called as the film's match is set up: the film takes over the screen.</summary>
    private void FilmIntro()
    {
        if (_introFilm is not { } film || _playback == null) return;
        _hud.Visible = false;
        if (_replayBar != null) _replayBar.Visible = false;
        _control.SetProcessUnhandledInput(false);
        _control.SetProcessInput(false);
        _rig.SetProcessUnhandledInput(false);
        UnitIcons.Hidden = true;
        CombatRenderer.Plain = true;
        _ghostRenderer.Visible = false; // the camp is a site with its scaffolding, not a plan's ghost
        _intro = new IntroCinematic { Name = "IntroCinematic" };
        _match!.AddChild(_intro);
        _intro.Init(film, _rig, _clock, _sounds);
        _intro.Finished += () => EndIntro(played: true);
        _curtain?.QueueFree();
        _curtain = null;
    }

    /// <summary>The film is over: the start screen, coming up out of the black the film ended on.</summary>
    private void EndIntro(bool played)
    {
        if (played)
        {
            if (_intro is { Skipped: true }) _introsSkipped++;
            else _introsPlayed++;
            GameSettings.SetIntroSeen();
        }
        var then = _introThen ?? _menuSetup ?? new MatchSetup(StartScreen.RandomSeed(), 0, Computer: true, Fog: true);
        _introThen = null;
        if (_match != null) LeaveMatch();
        ShowCurtain("");
        ShowStartScreen(then);
        // The curtain lifts off the start screen.
        var curtain = _curtain!;
        _curtain = null;
        var black = (ColorRect)curtain.GetChild(0);
        black.MouseFilter = Control.MouseFilterEnum.Ignore;
        var fade = curtain.CreateTween();
        fade.TweenProperty(black, "color:a", 0f, 0.7f).SetDelay(0.1f);
        fade.TweenCallback(Callable.From(curtain.QueueFree));
    }

    /// <summary>Scripted input: the film skips ahead to <paramref name="tick"/> of its match, as a replay does.</summary>
    public void IntroSkipTo(long tick)
    {
        if (_intro != null && _playback != null) _skipTo = Math.Min(_playback.End, tick);
    }

    /// <summary>Scripted input: the film's clock stopped (for a screenshot of one moment) or running again.</summary>
    public void IntroHold(bool hold)
    {
        if (_intro == null) return;
        if (hold) _clock.Pause();
        else if (_clock.Paused) _clock.TogglePause();
    }
}
