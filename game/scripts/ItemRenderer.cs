using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Draws the unique items lying on the ground (see <see cref="DroppedItemSystem"/>): each relic or the Dusk
/// Staff as its pixel icon standing up over the block where its bearer fell, bobbing a little with a soft
/// light, so players can see something worth picking up. Only where the player can see. Over each old ruin you
/// have seen that still holds its find (see <see cref="RuinSystem"/>) floats a carved stone tablet, so the ruins
/// worth searching stand out; it is gone once you search it, or once you see that someone else has. With dominion on
/// (see <see cref="DominionSystem"/>) each ruin you have seen is an ancient site and flies a banner on a tall pole: in
/// its holder's colour, pale while nobody holds it, with a line over it while a side is taking it ("Orcs taking 40%").
/// Each lost band's camp you have seen (see <see cref="BandSystem"/>) has two canvas tents and a flickering fire, with
/// the band's sign (a tent by a fire) floating over it, until the band joins you or you see that it has gone.
/// </summary>
public partial class ItemRenderer : Node3D
{
    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private readonly List<(Sprite3D Sprite, OmniLight3D Light)> _pool = new();
    private float _sliceY = 100000f;
    private readonly List<(MeshInstance3D Pole, MeshInstance3D Flag, Label3D Label)> _banners = new();
    private static readonly Color Unheld = new(0.88f, 0.86f, 0.8f);
    private float _time;
    private readonly List<(MeshInstance3D TentA, MeshInstance3D TentB, MeshInstance3D Fire, OmniLight3D Glow)> _camps = new();

    // 12 picture pixels across a block and a half for an item, so it shows from the usual camera; three blocks for a ruin's tablet.
    private static readonly float ItemSize = 1.5f * ChunkMesher.BlockSize / (12f * UiIcons.Scale);
    private static readonly float RuinSize = 3f * ChunkMesher.BlockSize / (12f * UiIcons.Scale);

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
    }

    /// <summary>Items above the height slice are hidden, as the ground there is.</summary>
    public void SetSlice(float y) => _sliceY = y;

    /// <summary>The icon the item shows: its relic's, or the Dusk Bloom's for the staff.</summary>
    public static string IconOf(DroppedItem item) =>
        item.Relic is { } r ? (string.IsNullOrEmpty(r.Icon) ? r.Id : r.Icon) : "dusk_bloom";

    public void UpdateFrame(float delta)
    {
        _time += delta;
        DrawWarlords();
        float s = ChunkMesher.BlockSize;
        int shown = 0;
        foreach (var item in _sim.Items.Items)
        {
            float bottom = item.Y * s;
            if (bottom > _sliceY || !_fog.Sees(item.X, item.Z)) continue;
            if (shown == _pool.Count) _pool.Add(Make());
            var (sprite, light) = _pool[shown++];
            sprite.Texture = UiIcons.Get(IconOf(item));
            sprite.PixelSize = ItemSize;
            float bob = 0.08f * s * MathF.Sin(_time * 2.2f + item.Id);
            sprite.Position = new Vector3((item.X + 0.5f) * s, bottom + 0.9f * s + bob, (item.Z + 0.5f) * s);
            light.Position = sprite.Position;
            light.LightColor = item.Staff ? new Color(0.55f, 0.95f, 1f) : new Color(1f, 0.85f, 0.5f);
            sprite.Visible = light.Visible = true;
        }
        foreach (var ruin in _sim.Ruins.Ruins)
        {
            float bottom = (ruin.Y + 6) * s;
            if (bottom > _sliceY || !_fog.HasSeen(ruin.X, ruin.Z)) continue;
            if (ruin.Searched && (ruin.SearchedBy == PlayerControl.LocalPlayer || _fog.Sees(ruin.X, ruin.Z))) continue;
            if (shown == _pool.Count) _pool.Add(Make());
            var (sprite, light) = _pool[shown++];
            sprite.Texture = UiIcons.Get("ruin");
            sprite.PixelSize = RuinSize;
            float bob = 0.12f * s * MathF.Sin(_time * 1.4f + ruin.Index);
            sprite.Position = new Vector3((ruin.X + 0.5f) * s, bottom + bob, (ruin.Z + 0.5f) * s);
            light.Position = sprite.Position;
            light.LightColor = new Color(1f, 0.92f, 0.65f);
            sprite.Visible = light.Visible = true;
        }
        int camps = 0;
        foreach (var band in _sim.Bands.Bands)
        {
            float bottom = band.Y * s;
            if (bottom > _sliceY || !_fog.HasSeen(band.X, band.Z)) continue;
            if (band.Joined && (band.JoinedBy == PlayerControl.LocalPlayer || _fog.Sees(band.X, band.Z))) continue;
            if (shown == _pool.Count) _pool.Add(Make());
            var (sprite, light) = _pool[shown++];
            sprite.Texture = UiIcons.Get("band");
            sprite.PixelSize = RuinSize;
            float bob = 0.12f * s * MathF.Sin(_time * 1.4f + band.Index + 3);
            sprite.Position = new Vector3((band.X + 0.5f) * s, bottom + 5f * s + bob, (band.Z + 0.5f) * s);
            light.Position = sprite.Position;
            light.LightColor = new Color(1f, 0.8f, 0.55f);
            sprite.Visible = light.Visible = true;

            if (camps == _camps.Count) _camps.Add(MakeCamp());
            var (tentA, tentB, fire, glow) = _camps[camps++];
            var fireAt = new Vector3((band.X + 0.5f) * s, bottom, (band.Z + 0.5f) * s);
            tentA.Position = fireAt + new Vector3(-2f * s, 0.7f * s, -1.2f * s);
            tentB.Position = fireAt + new Vector3(1.6f * s, 0.6f * s, -2f * s);
            float flicker = 0.85f + 0.15f * MathF.Sin(_time * 11f + band.Index) * MathF.Sin(_time * 7.3f);
            fire.Position = fireAt + new Vector3(0, 0.2f * s, 0);
            fire.Scale = new Vector3(1f, flicker, 1f);
            glow.Position = fireAt + new Vector3(0, 0.8f * s, 0);
            glow.LightEnergy = 2.2f * flicker;
            tentA.Visible = tentB.Visible = fire.Visible = glow.Visible = true;
        }
        for (int k = camps; k < _camps.Count; k++)
            _camps[k].TentA.Visible = _camps[k].TentB.Visible = _camps[k].Fire.Visible = _camps[k].Glow.Visible = false;
        for (int k = shown; k < _pool.Count; k++) _pool[k].Sprite.Visible = _pool[k].Light.Visible = false;
        UpdateBanners();
    }

    /// <summary>A lost band's camp: two tents of pale and brown canvas, a fire of embers and its warm light.</summary>
    private (MeshInstance3D, MeshInstance3D, MeshInstance3D, OmniLight3D) MakeCamp()
    {
        float s = ChunkMesher.BlockSize;
        MeshInstance3D Tent(Color colour, float size, float turn) => new()
        {
            Mesh = new PrismMesh { Size = new Vector3(1.8f * size * s, 1.4f * size * s, 2.2f * size * s) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = colour, Roughness = 0.95f },
            Rotation = new Vector3(0, turn, 0),
        };
        var tentA = Tent(new Color(0.86f, 0.8f, 0.66f), 1f, 0.5f);
        var tentB = Tent(new Color(0.62f, 0.45f, 0.3f), 0.85f, -0.35f);
        var fire = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.6f * s, 0.4f * s, 0.6f * s) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.55f, 0.15f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.45f, 0.1f),
                EmissionEnergyMultiplier = 2.5f,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        var glow = new OmniLight3D { OmniRange = 6f * s, LightEnergy = 2.2f, LightColor = new Color(1f, 0.6f, 0.3f), ShadowEnabled = false };
        AddChild(tentA);
        AddChild(tentB);
        AddChild(fire);
        AddChild(glow);
        return (tentA, tentB, fire, glow);
    }

    /// <summary>The ancient sites' banners: see the class notes.</summary>
    private void UpdateBanners()
    {
        float s = ChunkMesher.BlockSize;
        int shown = 0;
        if (_sim.Sites.Active)
            foreach (var ruin in _sim.Ruins.Ruins)
            {
                float bottom = (ruin.Y + 1) * s;
                if (bottom > _sliceY || !_fog.HasSeen(ruin.X, ruin.Z)) continue;
                if (shown == _banners.Count) _banners.Add(MakeBanner());
                var (pole, flag, label) = _banners[shown++];
                // The pole stands in a corner of the floor, so the tablet over the middle stays clear.
                var foot = new Vector3((ruin.X - RuinSystem.Reach + 0.5f) * s, bottom, (ruin.Z - RuinSystem.Reach + 0.5f) * s);
                pole.Position = foot + new Vector3(0, 4f * s, 0);
                var colour = ruin.Holder >= 0 ? UnitRenderer.TeamColors[ruin.Holder & 7] : Unheld;
                ((StandardMaterial3D)flag.MaterialOverride).AlbedoColor = colour;
                float wave = 0.06f * MathF.Sin(_time * 3f + ruin.Index);
                flag.Position = foot + new Vector3(0.9f * s, 7.2f * s, 0);
                flag.Rotation = new Vector3(0, wave, 0);
                label.Position = foot + new Vector3(0.9f * s, 8.6f * s, 0);
                if (ruin.Claimant >= 0 && _fog.Sees(ruin.X, ruin.Z))
                {
                    string who = ruin.Claimant == PlayerControl.LocalPlayer ? "Taking" : _sim.Economy.Player(ruin.Claimant).Faction.Name + " taking";
                    label.Text = $"{who} {ruin.Claim * 100 / DominionSystem.ClaimTicks}%";
                    label.Modulate = UnitRenderer.TeamColors[ruin.Claimant & 7].Lightened(0.3f);
                    label.Visible = true;
                }
                else label.Visible = false;
                pole.Visible = flag.Visible = true;
            }
        for (int k = shown; k < _banners.Count; k++) _banners[k].Pole.Visible = _banners[k].Flag.Visible = _banners[k].Label.Visible = false;
    }

    // Over each warlord the player can see, his name, in the red of his banner (see MonsterSystem.Warlord.cs).
    private readonly List<Label3D> _names = new();

    private void DrawWarlords()
    {
        float s = ChunkMesher.BlockSize;
        var u = _sim.Units;
        int shown = 0;
        foreach (var camp in _sim.Monsters.Warlords)
        {
            if (camp.Cleared || camp.Pack.Count == 0) continue;
            int i = u.IndexOf(camp.Pack[0]);
            if (i < 0) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (u.Y[i] * s > _sliceY || !_fog.Sees(x, z)) continue;
            if (shown == _names.Count)
            {
                var made = new Label3D
                {
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    PixelSize = 0.011f * s,
                    FontSize = 48,
                    OutlineSize = 12,
                    NoDepthTest = true,
                    Modulate = new Color(1f, 0.55f, 0.42f),
                };
                AddChild(made);
                _names.Add(made);
            }
            var label = _names[shown++];
            var chief = MonsterSystem.ChiefOf(camp);
            label.Text = chief?.FullName ?? "Warlord";
            label.Position = new Vector3(u.X[i].ToFloat() * s, (u.Y[i] + 3.2f) * s, u.Z[i].ToFloat() * s);
            label.Visible = true;
        }
        for (int k = shown; k < _names.Count; k++) _names[k].Visible = false;
    }

    private (MeshInstance3D, MeshInstance3D, Label3D) MakeBanner()
    {
        float s = ChunkMesher.BlockSize;
        var pole = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.18f * s, 8f * s, 0.18f * s) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.25f, 0.16f) },
        };
        var flag = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.8f * s, 1.3f * s, 0.08f * s) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = Unheld },
        };
        var label = new Label3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            PixelSize = 0.009f * s,
            FontSize = 48,
            OutlineSize = 10,
            NoDepthTest = true,
            Visible = false,
        };
        AddChild(pole);
        AddChild(flag);
        AddChild(label);
        return (pole, flag, label);
    }

    private (Sprite3D, OmniLight3D) Make()
    {
        var sprite = new Sprite3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.FixedY,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false,
            AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
            PixelSize = ItemSize,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        var light = new OmniLight3D { OmniRange = 3f * ChunkMesher.BlockSize, LightEnergy = 1.5f, ShadowEnabled = false };
        AddChild(sprite);
        AddChild(light);
        return (sprite, light);
    }
}
