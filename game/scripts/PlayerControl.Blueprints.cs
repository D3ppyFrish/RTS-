using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// Town blueprints (see <see cref="BlueprintCommand"/>): the Blueprints panel (Shift+B) lists the ready-made ones for your
/// faction and the ones you saved; Place picks one up to lay down with a click (T turns it a quarter, Shift+click lays
/// another), Save part of a town draws a box round your buildings to keep them as a new blueprint. What does not fit
/// where you point shows red, with the reason in the tool hint. Your town governors build the ones ticked for them.
/// </summary>
public partial class PlayerControl
{
    /// <summary>One blueprint in the panel: its key for the governors' choice, the blueprint and its words.</summary>
    public readonly record struct BlueprintChoice(string Key, Blueprint Blueprint, string Text, bool ReadyMade);

    /// <summary>The Blueprints panel (Shift+B) is open.</summary>
    public bool BlueprintsOpen { get; private set; }

    /// <summary>The blueprint the blueprint tool lays down, or null.</summary>
    public Blueprint? PlacingBlueprint { get; private set; }

    /// <summary>Quarter turns clockwise the blueprint is laid at (T).</summary>
    public int BlueprintTurns { get; private set; }

    /// <summary>Where each building of the blueprint would go under the cursor, and whether it fits.</summary>
    public IReadOnlyList<BlueprintSpot> BlueprintSpots => _blueprintSpots;

    /// <summary>Your buildings in the box being drawn with the save tool: what the blueprint would keep.</summary>
    public IReadOnlyList<Building> BlueprintPicked => _blueprintPicked;

    /// <summary>The name the next blueprint is saved under.</summary>
    public string SaveName { get; set; } = "";

    /// <summary>The name of the blueprint saved last this match, or null.</summary>
    public string? LastSaved { get; private set; }

    private readonly List<BlueprintSpot> _blueprintSpots = new();
    private readonly List<Building> _blueprintPicked = new();
    private (int X, int Z, int Turns, long Tick) _blueprintAt = (int.MinValue, 0, 0, 0);
    private string _governorSent = "";

    public void ToggleBlueprints()
    {
        BlueprintsOpen = !BlueprintsOpen;
        if (BlueprintsOpen) TechTreeOpen = PrioritiesOpen = EmpireOpen = false;
        Changed?.Invoke();
    }

    /// <summary>Your blueprints, newest last, then the ready-made ones for your faction.</summary>
    public List<BlueprintChoice> BlueprintChoices()
    {
        var list = new List<BlueprintChoice>();
        var faction = _sim.FactionOf(LocalPlayer);
        foreach (var bp in BlueprintBook.Saved)
            list.Add(new BlueprintChoice(BlueprintBook.SavedKey(bp.Name), bp, BlueprintText(bp), false));
        foreach (var def in _sim.Content.Blueprints)
            if (def.Faction == null || def.Faction == faction)
                list.Add(new BlueprintChoice(BlueprintBook.ReadyKey(def.Id), def.Blueprint, def.Text, true));
        return list;
    }

    /// <summary>What a saved blueprint holds: "2 houses, a storehouse and 12 walls".</summary>
    public string BlueprintText(Blueprint bp)
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var piece in bp.Pieces)
        {
            if (!_sim.Content.TryGetBuilding(piece.Building, out var def)) continue;
            string name = _sim.FactionOf(LocalPlayer).Own(def).Name.ToLowerInvariant();
            counts[name] = counts.GetValueOrDefault(name) + 1;
        }
        var parts = new List<string>();
        foreach (var (name, n) in counts) parts.Add(n == 1 ? $"a {name}" : $"{n} {name}s");
        if (parts.Count == 0) return "Nothing your faction can build.";
        string text = parts.Count == 1 ? parts[0] : string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[^1];
        return char.ToUpperInvariant(text[0]) + text[1..] + ".";
    }

    /// <summary>Picks up a blueprint to lay down with the blueprint tool.</summary>
    public void StartBlueprint(Blueprint bp)
    {
        BlueprintsOpen = false;
        SetTool(ToolMode.Blueprint);
        PlacingBlueprint = bp;
        Changed?.Invoke();
    }

    /// <summary>Picks up the panel's blueprint by its key (for scripted input), if there is one.</summary>
    public void StartBlueprint(string key)
    {
        foreach (var c in BlueprintChoices())
            if (c.Key == key || c.Blueprint.Name == key) { StartBlueprint(c.Blueprint); return; }
    }

    /// <summary>Turns the blueprint being laid a quarter clockwise (T).</summary>
    public void TurnBlueprint()
    {
        BlueprintTurns = (BlueprintTurns + 1) & 3;
        Changed?.Invoke();
    }

    /// <summary>The save tool: a box drawn round your buildings keeps them as a blueprint named <paramref name="name"/>.</summary>
    public void StartSaveBlueprint(string name)
    {
        SaveName = name;
        BlueprintsOpen = false;
        SetTool(ToolMode.SaveBlueprint);
    }

    /// <summary>Whether your town governors build that blueprint; the choice is sent to the match at once.</summary>
    public void SetGovernorBlueprint(string key, bool on)
    {
        BlueprintBook.SetGovernor(key, on);
        SendGovernorBlueprints();
        Changed?.Invoke();
    }

    /// <summary>Tells the match which blueprints your governors build, if that changed since it was last told.</summary>
    private void SendGovernorBlueprints()
    {
        var chosen = new List<Blueprint>();
        foreach (var c in BlueprintChoices())
            if (BlueprintBook.ForGovernor(c.Key)) chosen.Add(c.Blueprint);
        string key = string.Join(";", chosen.ConvertAll(b => b.Name + "|" + b.PiecesText()));
        if (key == _governorSent) return;
        _governorSent = key;
        _sim.Schedule(_sim.Tick, new GovernorBlueprintsCommand(LocalPlayer, chosen.ToArray()));
    }

    /// <summary>Forgets a saved blueprint.</summary>
    public void DeleteBlueprint(string name)
    {
        BlueprintBook.Remove(name);
        SendGovernorBlueprints();
        Changed?.Invoke();
    }

    /// <summary>Takes away the plans of the selected building's blueprint that are not yet started.</summary>
    public void CancelBlueprint()
    {
        if (_sim.Buildings.Get(SelectedBuilding) is not { Blueprint: > 0 } b || b.Owner != LocalPlayer) return;
        _sim.Schedule(_sim.Tick, new CancelBlueprintCommand(LocalPlayer, b.Blueprint));
        Changed?.Invoke();
    }

    /// <summary>Where the blueprint under the cursor would go, worked out again when the cursor or turn changes and now and then.</summary>
    private void UpdateBlueprint()
    {
        if (Tool != ToolMode.SaveBlueprint || !_dragging) _blueprintPicked.Clear();
        else
        {
            _blueprintPicked.Clear();
            _blueprintPicked.AddRange(BuildingsInRect(DragRect));
        }
        if (Tool != ToolMode.Blueprint || PlacingBlueprint is not { } bp || !GroundUnder(_mousePos, out int x, out _, out int z))
        {
            _blueprintSpots.Clear();
            _blueprintAt = (int.MinValue, 0, 0, 0);
            return;
        }
        if (_blueprintAt.X == x && _blueprintAt.Z == z && _blueprintAt.Turns == BlueprintTurns && _sim.Tick - _blueprintAt.Tick < Simulation.TicksPerSecond) return;
        _blueprintAt = (x, z, BlueprintTurns, _sim.Tick);
        _blueprintSpots.Clear();
        _blueprintSpots.AddRange(_sim.Economy.LayOut(LocalPlayer, bp, x, z, BlueprintTurns));
    }

    /// <summary>A click with the blueprint tool lays it down there for the selected workers; Shift keeps the tool for another.</summary>
    private void PlaceBlueprint(bool keepPlacing)
    {
        if (PlacingBlueprint is not { } bp || _blueprintAt.X == int.MinValue || !BlueprintFits()) return;
        _sim.Schedule(_sim.Tick, new BlueprintCommand(LocalPlayer, OwnWorkers(OwnSelected()).ToArray(), bp, _blueprintAt.X, _blueprintAt.Z, BlueprintTurns));
        int y = Math.Max(0, World.SurfaceHeight(_blueprintAt.X, _blueprintAt.Z));
        _rings.ShowMarker(new Vector3(_blueprintAt.X + 0.5f, y, _blueprintAt.Z + 0.5f) * ChunkMesher.BlockSize, GhostRenderer.PlannedColor);
        if (!keepPlacing) SetTool(ToolMode.Select);
        else _blueprintAt = (int.MinValue, 0, 0, 0);
    }

    /// <summary>Some of the blueprint fits under the cursor.</summary>
    public bool BlueprintFits() => _blueprintSpots.Exists(s => s.Fits);

    /// <summary>Your finished buildings whose middle is inside the screen box, that a blueprint can hold.</summary>
    private List<Building> BuildingsInRect(Rect2 rect)
    {
        var cam = _rig.Camera;
        var found = new List<Building>();
        float bs = ChunkMesher.BlockSize;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != LocalPlayer || !b.Active || Blueprint.Root(b.Def, _sim.Content) == null) continue;
            var p = new Vector3(b.X + b.Def.SizeX / 2f, b.Y + 1, b.Z + b.Def.SizeZ / 2f) * bs;
            if (cam.IsPositionBehind(p) || !rect.HasPoint(cam.UnprojectPosition(p))) continue;
            found.Add(b);
        }
        return found;
    }

    /// <summary>Letting go of the save tool's box keeps the buildings in it as a blueprint; the panel opens on it.</summary>
    private void SaveBlueprintFrom(Rect2 rect)
    {
        var bp = Blueprint.Of(SaveName.Trim().Length > 0 ? SaveName : BlueprintBook.NextName(), BuildingsInRect(rect), _sim.Content);
        if (bp == null) return;
        if (BlueprintBook.Add(bp) is not { } kept) return;
        LastSaved = kept.Name;
        SaveName = "";
        SetTool(ToolMode.Select);
        BlueprintsOpen = true;
        Changed?.Invoke();
    }

    /// <summary>Scripted checks: the blueprint tool and what it would lay.</summary>
    private string DescribeBlueprints()
    {
        int fit = 0, left = 0;
        var why = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var s in _blueprintSpots)
        {
            if (s.Fits) fit++;
            else { left++; why.Add(s.Result.ToString().ToLowerInvariant()); }
        }
        int orders = 0, plans = 0;
        foreach (var o in _sim.Economy.Blueprints)
            if (o.Player == LocalPlayer) orders++;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && b.Blueprint != 0 && b.Planned) plans++;
        return $"blueprints_panel={(BlueprintsOpen ? 1 : 0)} blueprint_placing={PlacingBlueprint?.Name.Replace(' ', '_') ?? "none"} " +
               $"blueprint_turns={BlueprintTurns} blueprint_fit={fit} blueprint_left_out={left} " +
               $"blueprint_why={(why.Count > 0 ? string.Join(',', why) : "none")} blueprint_picked={_blueprintPicked.Count} " +
               $"blueprints_saved={BlueprintBook.Saved.Count} blueprint_saved={LastSaved?.Replace(' ', '_') ?? "none"} " +
               $"blueprint_orders={orders} blueprint_plans={plans} " +
               $"governor_blueprints={_sim.Automation.GovernorBlueprints(LocalPlayer).Count} ";
    }
}
