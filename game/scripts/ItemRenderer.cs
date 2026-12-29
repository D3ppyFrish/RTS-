using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Content;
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
/// Each quest giver you have seen (see <see cref="QuestSystem"/>) stands by a lantern on a post, a hooded figure in a
/// cloak, with a parchment scroll floating over them while their quest is open and not yet yours. A caravan quest's
/// stranded wagon lies on its side where it was lost. Over the goal of each quest you hold floats a gold mark,
/// bobbing in its own light, so you can find it again (for a relic, over the relic or its bearer; once your unit
/// bears it, over the giver it goes back to).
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
    private readonly List<(MeshInstance3D TentA, MeshInstance3D TentB, Node3D Fire, OmniLight3D Glow)> _camps = new();
    private readonly List<Node3D> _givers = new();
    private readonly List<Node3D> _wagons = new();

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
        _burning.Clear();
        DrawWarlords();
        DrawCompanies(); // the mercenary companies' camps (ItemRenderer.Companies.cs)
        DrawWardfires(); // the haunted ruins' wardfires (ItemRenderer.Haunts.cs)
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
        // The relics a hero bears: their icons in a small row over its head, turning slowly (see "Hero relics").
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (!u.BearsAnyRelic(i) || !_sim.Content.Units[u.Def[i]].Hero || !_fog.Shows(i)) continue;
            float y = u.Y[i] * s;
            if (y > _sliceY) continue;
            var borne = _sim.RelicsOf(i);
            for (int k = 0; k < borne.Count; k++)
            {
                if (shown == _pool.Count) _pool.Add(Make());
                var (sprite, light) = _pool[shown++];
                var r = borne[k];
                sprite.Texture = UiIcons.Get(string.IsNullOrEmpty(r.Icon) ? r.Id : r.Icon);
                sprite.PixelSize = ItemSize * 0.5f;
                float a = _time * 0.9f + k * MathF.Tau / borne.Count + u.Id[i];
                float bob = 0.05f * s * MathF.Sin(_time * 2.4f + k);
                sprite.Position = new Vector3(u.X[i].ToFloat() * s + 0.55f * s * MathF.Cos(a), y + 3.0f * s + bob, u.Z[i].ToFloat() * s + 0.55f * s * MathF.Sin(a));
                sprite.Visible = true;
                light.Visible = false;
            }
        }
        foreach (var ruin in _sim.Ruins.Ruins)
        {
            float bottom = (ruin.Y + 6) * s;
            // A vault in the deep caves only once you know of it, and only while the cut shows it (it is under the land).
            if (bottom > _sliceY || (ruin.Deep ? !_sim.Ruins.Knows(PlayerControl.LocalPlayer, ruin) : !_fog.HasSeen(ruin.X, ruin.Z))) continue;
            if (ruin.Deep && _sliceY > (ruin.Y + 14) * s) continue;
            if (ruin.Searched && (ruin.SearchedBy == PlayerControl.LocalPlayer || _fog.Sees(ruin.X, ruin.Z))) continue;
            if (shown == _pool.Count) _pool.Add(Make());
            var (sprite, light) = _pool[shown++];
            bool walks = HauntWalks(ruin); // a haunted ruin whose dead still walk: a pale shade, not the tablet
            sprite.Texture = UiIcons.Get(ruin.Deep ? "vault" : walks ? "restless_shade" : "ruin");
            sprite.PixelSize = RuinSize;
            float bob = 0.12f * s * MathF.Sin(_time * 1.4f + ruin.Index);
            sprite.Position = new Vector3((ruin.X + 0.5f) * s, bottom + bob, (ruin.Z + 0.5f) * s);
            light.Position = sprite.Position;
            light.LightColor = ruin.Deep ? new Color(0.7f, 0.85f, 1f) : walks ? new Color(0.62f, 0.86f, 1f) : new Color(1f, 0.92f, 0.65f);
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
            fire.Position = fireAt;
            _burning.Add((fireAt + new Vector3(0, 0.16f * s, 0), 0.55f, (band.Index * 0.618f + 0.2f) % 1f, false));
            glow.Position = fireAt + new Vector3(0, 0.8f * s, 0);
            glow.LightEnergy = 2.2f * flicker;
            tentA.Visible = tentB.Visible = fire.Visible = glow.Visible = true;
        }
        int givers = 0, wagons = 0;
        foreach (var q in _sim.Quests.Quests)
        {
            float bottom = q.Y * s;
            bool seen = _fog.HasSeen(q.X, q.Z);
            bool mine = q.Has(PlayerControl.LocalPlayer);
            if (seen && bottom <= _sliceY)
            {
                if (givers == _givers.Count) _givers.Add(MakeGiver());
                var giver = _givers[givers++];
                giver.Position = new Vector3((q.X + 0.5f) * s, bottom, (q.Z + 0.5f) * s);
                giver.Rotation = new Vector3(0, 0.6f * q.Index, 0);
                giver.Visible = true;
                if (q.Open && !mine)
                {
                    if (shown == _pool.Count) _pool.Add(Make());
                    var (sprite, light) = _pool[shown++];
                    sprite.Texture = UiIcons.Get("quest");
                    sprite.PixelSize = RuinSize * 0.6f;
                    float bob = 0.12f * s * MathF.Sin(_time * 1.6f + q.Index + 5);
                    sprite.Position = new Vector3((q.X + 0.5f) * s, bottom + 4.2f * s + bob, (q.Z + 0.5f) * s);
                    light.Position = sprite.Position;
                    light.LightColor = new Color(1f, 0.9f, 0.6f);
                    sprite.Visible = light.Visible = true;
                }
            }
            if (q.Def.Kind == QuestKind.Caravan && _fog.HasSeen(q.GoalX, q.GoalZ) && q.GoalY * s <= _sliceY
                && (q.Open || !_fog.Sees(q.GoalX, q.GoalZ) && q.DoneBy != PlayerControl.LocalPlayer))
            {
                if (wagons == _wagons.Count) _wagons.Add(MakeWagon());
                var wagon = _wagons[wagons++];
                wagon.Position = new Vector3((q.GoalX + 0.5f) * s, q.GoalY * s, (q.GoalZ + 0.5f) * s);
                wagon.Rotation = new Vector3(0, 0.9f + q.Index, 0);
                wagon.Visible = true;
            }
            if (mine && q.Open)
            {
                var (gx, gy, gz) = _sim.Quests.Goal(q, PlayerControl.LocalPlayer);
                if (gy * s > _sliceY) continue;
                if (shown == _pool.Count) _pool.Add(Make());
                var (sprite, light) = _pool[shown++];
                sprite.Texture = UiIcons.Get("quest_goal");
                sprite.PixelSize = RuinSize * 1.6f;
                float bob = 0.25f * s * MathF.Sin(_time * 2.4f + q.Index);
                sprite.Position = new Vector3((gx + 0.5f) * s, (gy + 8f) * s + bob, (gz + 0.5f) * s);
                light.Position = sprite.Position;
                light.LightColor = new Color(1f, 0.82f, 0.3f);
                sprite.Visible = light.Visible = true;
            }
        }
        // World events (see Rts.Sim.World.WorldEventSystem): the spot a great star will strike, and the travelling
        // fair, marked for everyone through the fog once they are announced; the fair's pavilions while it is open.
        bool fairShown = false;
        bool wreckShown = false;
        if (_sim.Happenings.Current is { X: >= 0 } we && we.Def.Kind is WorldEventKind.Starfall or WorldEventKind.Fair or WorldEventKind.Wreck
            && we.Y * s <= _sliceY && !(we.Def.Kind == WorldEventKind.Starfall && we.Landed))
        {
            bool fair = we.Def.Kind == WorldEventKind.Fair, wreck = we.Def.Kind == WorldEventKind.Wreck;
            if (shown == _pool.Count) _pool.Add(Make());
            var (sprite, light) = _pool[shown++];
            sprite.Texture = UiIcons.Get(fair ? "market" : wreck ? "gold" : "star");
            float pulse = fair ? 1f : 1f + 0.25f * MathF.Sin(_time * 5f);
            sprite.PixelSize = RuinSize * 1.3f * pulse;
            float bob = 0.2f * s * MathF.Sin(_time * 1.8f + we.Index);
            sprite.Position = new Vector3((we.X + 0.5f) * s, (we.Y + (fair ? 7f : 6f)) * s + bob, (we.Z + 0.5f) * s);
            light.Position = sprite.Position;
            light.LightColor = fair ? new Color(1f, 0.85f, 0.5f) : wreck ? new Color(1f, 0.8f, 0.35f) : new Color(1f, 0.5f, 0.25f);
            sprite.Visible = light.Visible = true;
            if (wreck && we.On)
            {
                // The wreck lies in the water; it settles lower as its hold is emptied.
                _wreck ??= MakeWreck();
                int total = 0;
                foreach (var g in we.Def.Lode) total += g.Amount;
                float sunk = total > 0 ? 1f - (float)we.Left / total : 1f;
                float rock = 0.04f * MathF.Sin(_time * 0.9f);
                _wreck.Position = new Vector3((we.X + 0.5f) * s, (we.Y - 0.7f - 0.6f * sunk) * s, (we.Z + 0.5f) * s);
                _wreck.Rotation = new Vector3(rock, 0.6f, 0.18f + rock * 0.5f);
                _wreck.Visible = wreckShown = true;
            }
            if (fair && we.On)
            {
                _fair ??= MakeFair();
                _fair.Position = new Vector3((we.X + 0.5f) * s, we.Y * s, (we.Z + 0.5f) * s);
                _fair.Visible = fairShown = true;
            }
        }
        if (!fairShown && _fair != null) _fair.Visible = false;
        if (!wreckShown && _wreck != null) _wreck.Visible = false;
        for (int k = givers; k < _givers.Count; k++) _givers[k].Visible = false;
        for (int k = wagons; k < _wagons.Count; k++) _wagons[k].Visible = false;
        for (int k = camps; k < _camps.Count; k++)
            _camps[k].TentA.Visible = _camps[k].TentB.Visible = _camps[k].Fire.Visible = _camps[k].Glow.Visible = false;
        for (int k = shown; k < _pool.Count; k++) _pool[k].Sprite.Visible = _pool[k].Light.Visible = false;
        UpdateBanners();
    }

    private readonly List<(Vector3 At, float Size, float Seed, bool Cold)> _burning = new();

    /// <summary>
    /// The fires of the camps and the wardfires that burn now, where they stand, how big, and whether their flame is a
    /// wardfire's pale blue: <see cref="Ambience"/> draws the flames.
    /// </summary>
    public IReadOnlyList<(Vector3 At, float Size, float Seed, bool Cold)> Fires => _burning;

    /// <summary>What a camp fire burns on: charred logs leaning together over glowing embers.</summary>
    private static Node3D Logs()
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D();
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.13f, 0.09f), Roughness = 1f };
        for (int k = 0; k < 4; k++)
        {
            float a = 0.4f + k * MathF.Tau / 4;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.07f * s, BottomRadius = 0.09f * s, Height = 0.75f * s, RadialSegments = 6 },
                MaterialOverride = wood,
                Position = new Vector3(0.2f * s * MathF.Cos(a), 0.17f * s, 0.2f * s * MathF.Sin(a)),
                Basis = new Basis(new Vector3(-MathF.Sin(a), 0, MathF.Cos(a)), 1.05f),
            });
        }
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.2f * s, BottomRadius = 0.32f * s, Height = 0.12f * s, RadialSegments = 7 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.9f, 0.3f, 0.08f), EmissionEnabled = true, Emission = new Color(1f, 0.3f, 0.05f), EmissionEnergyMultiplier = 1.6f,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(0, 0.06f * s, 0),
        });
        return root;
    }

    /// <summary>A lost band's camp: two tents of pale and brown canvas, a fire of embers and its warm light.</summary>
    private (MeshInstance3D, MeshInstance3D, Node3D, OmniLight3D) MakeCamp()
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
        var fire = Logs();
        var glow = new OmniLight3D { OmniRange = 6f * s, LightEnergy = 2.2f, LightColor = new Color(1f, 0.6f, 0.3f), ShadowEnabled = false };
        AddChild(tentA);
        AddChild(tentB);
        AddChild(fire);
        AddChild(glow);
        return (tentA, tentB, fire, glow);
    }

    private Node3D? _fair, _wreck;

    /// <summary>
    /// The treasure wreck: a galleon's stern castle and bow out of the water, listing, two masts at angles with torn sails
    /// and a broken yard, barrels and a chest bobbing round it, and the gleam of gold in its open hold.
    /// </summary>
    private Node3D MakeWreck()
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D { Scale = new Vector3(1.6f, 1.6f, 1.6f) };
        var hull = new Color(0.28f, 0.19f, 0.12f);
        var plank = new Color(0.42f, 0.3f, 0.19f);
        var sail = new Color(0.82f, 0.76f, 0.62f);
        // The hull: a long low box, the stern castle higher at one end, the bow pointing up out of the water.
        Box(root, new Vector3(2.4f * s, 1.2f * s, 7f * s), new Vector3(0, 0.2f * s, 0), hull);
        Box(root, new Vector3(2.6f * s, 1.4f * s, 2f * s), new Vector3(0, 0.9f * s, 2.6f * s), hull.Lightened(0.06f));
        Box(root, new Vector3(1.8f * s, 0.9f * s, 2.2f * s), new Vector3(0, 0.7f * s, -3.8f * s), hull, new Vector3(-0.45f, 0, 0));
        Box(root, new Vector3(2.5f * s, 0.12f * s, 6.6f * s), new Vector3(0, 0.82f * s, 0), plank);
        // Rails along the deck, stove in on one side.
        Box(root, new Vector3(0.12f * s, 0.4f * s, 5.5f * s), new Vector3(1.2f * s, 1.05f * s, -0.4f * s), plank.Darkened(0.2f));
        Box(root, new Vector3(0.12f * s, 0.4f * s, 2.2f * s), new Vector3(-1.2f * s, 1.05f * s, 1.2f * s), plank.Darkened(0.2f));
        // Two masts at angles, a broken yard, torn sails.
        Box(root, new Vector3(0.22f * s, 6.5f * s, 0.22f * s), new Vector3(0.2f * s, 4f * s, 1f * s), plank.Darkened(0.1f), new Vector3(0.12f, 0, -0.28f));
        Box(root, new Vector3(0.18f * s, 4.5f * s, 0.18f * s), new Vector3(-0.1f * s, 3f * s, -1.8f * s), plank.Darkened(0.1f), new Vector3(-0.2f, 0, 0.35f));
        Box(root, new Vector3(3.2f * s, 0.14f * s, 0.14f * s), new Vector3(0.9f * s, 5.6f * s, 1.2f * s), plank, new Vector3(0, 0, 0.5f));
        Box(root, new Vector3(2.6f * s, 1.8f * s, 0.05f * s), new Vector3(1f * s, 4.6f * s, 1.15f * s), sail, new Vector3(0.1f, 0, 0.42f));
        Box(root, new Vector3(1.6f * s, 1.2f * s, 0.05f * s), new Vector3(-0.6f * s, 3.3f * s, -1.85f * s), sail.Darkened(0.1f), new Vector3(-0.15f, 0.2f, 0.3f));
        // Gold in the open hold, glowing a little.
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.4f * s, 0.35f * s, 1.6f * s) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.78f, 0.25f), Metallic = 0.8f, Roughness = 0.35f,
                EmissionEnabled = true, Emission = new Color(1f, 0.7f, 0.2f), EmissionEnergyMultiplier = 0.6f,
            },
            Position = new Vector3(0.1f * s, 0.95f * s, 0.6f * s),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        // Barrels and a chest afloat round it.
        var wood = new Color(0.55f, 0.38f, 0.22f);
        (float X, float Z, float Turn)[] floats = { (2.8f, 1.5f, 0.3f), (-2.6f, -1f, 1.2f), (1.9f, -3.4f, 0.8f), (-2.2f, 3.2f, 2f) };
        foreach (var (x, z, turn) in floats)
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.35f * s, BottomRadius = 0.35f * s, Height = 0.9f * s, RadialSegments = 10 },
                MaterialOverride = Matte(wood),
                Position = new Vector3(x * s, 0.55f * s, z * s),
                Rotation = new Vector3(Mathf.Pi / 2, turn, 0),
            });
        Box(root, new Vector3(0.8f * s, 0.5f * s, 0.55f * s), new Vector3(-3f * s, 0.6f * s, 1.4f * s), wood.Darkened(0.25f), new Vector3(0.1f, 0.7f, 0));
        AddChild(root);
        return root;
    }

    /// <summary>
    /// The travelling fair: three round pavilions striped in bright cloth under pointed roofs, pennants on poles between
    /// them and a stack of crates and barrels in the middle, about the radius traders come to.
    /// </summary>
    private Node3D MakeFair()
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D { Scale = new Vector3(2f, 2f, 2f) };
        Color[] cloth = { new(0.78f, 0.2f, 0.18f), new(0.2f, 0.42f, 0.72f), new(0.86f, 0.66f, 0.18f) };
        var pale = new Color(0.92f, 0.88f, 0.78f);
        for (int k = 0; k < 3; k++)
        {
            float a = k * Mathf.Tau / 3f + 0.4f;
            var at = new Vector3(MathF.Cos(a) * 4.2f * s, 0, MathF.Sin(a) * 4.2f * s);
            float size = k == 0 ? 1.25f : 1f;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 1.5f * size * s, BottomRadius = 1.5f * size * s, Height = 1.8f * size * s, RadialSegments = 12 },
                MaterialOverride = Matte(pale),
                Position = at + new Vector3(0, 0.9f * size * s, 0),
            });
            // A band of the pavilion's colour round it, and its roof.
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 1.53f * size * s, BottomRadius = 1.53f * size * s, Height = 0.4f * size * s, RadialSegments = 12 },
                MaterialOverride = Matte(cloth[k]),
                Position = at + new Vector3(0, 1.55f * size * s, 0),
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.05f * s, BottomRadius = 1.8f * size * s, Height = 1.6f * size * s, RadialSegments = 12 },
                MaterialOverride = Matte(cloth[k]),
                Position = at + new Vector3(0, 2.6f * size * s, 0),
            });
            // Its pennant on a pole off its roof.
            Box(root, new Vector3(0.07f * s, 1f * s, 0.07f * s), at + new Vector3(0, 3.8f * size * s, 0), new Color(0.35f, 0.25f, 0.15f));
            Box(root, new Vector3(0.6f * s, 0.3f * s, 0.03f * s), at + new Vector3(0.3f * s, 4.1f * size * s, 0), cloth[(k + 1) % 3]);
        }
        var wood = new Color(0.55f, 0.38f, 0.22f);
        Box(root, new Vector3(0.8f * s, 0.8f * s, 0.8f * s), new Vector3(0.2f * s, 0.4f * s, -0.3f * s), wood, new Vector3(0, 0.3f, 0));
        Box(root, new Vector3(0.6f * s, 0.6f * s, 0.6f * s), new Vector3(0.3f * s, 1.1f * s, -0.2f * s), wood.Lightened(0.12f), new Vector3(0, -0.2f, 0));
        for (int k = 0; k < 2; k++)
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.32f * s, BottomRadius = 0.32f * s, Height = 0.8f * s, RadialSegments = 10 },
                MaterialOverride = Matte(wood.Darkened(0.2f)),
                Position = new Vector3((-0.8f + k * 0.15f) * s, 0.4f * s, (0.5f + k * 0.7f) * s),
            });
        root.AddChild(new OmniLight3D
        {
            OmniRange = 9f * s, LightEnergy = 1.4f, LightColor = new Color(1f, 0.78f, 0.45f), ShadowEnabled = false,
            Position = new Vector3(0, 2.5f * s, 0),
        });
        AddChild(root);
        return root;
    }

    private static StandardMaterial3D Matte(Color colour) => new() { AlbedoColor = colour, Roughness = 0.9f };

    private static MeshInstance3D Box(Node3D parent, Vector3 size, Vector3 at, Color colour, Vector3 turn = default)
    {
        var m = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = Matte(colour), Position = at, Rotation = turn };
        parent.AddChild(m);
        return m;
    }

    /// <summary>A quest giver: a hooded figure in a long cloak with a staff, beside a lantern hung on a post.</summary>
    private Node3D MakeGiver()
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D { Scale = new Vector3(1.5f, 1.5f, 1.5f) };
        var cloak = new Color(0.36f, 0.3f, 0.42f);
        var body = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.22f * s, BottomRadius = 0.42f * s, Height = 1.5f * s, RadialSegments = 8 },
            MaterialOverride = Matte(cloak),
            Position = new Vector3(0, 0.75f * s, 0),
        };
        root.AddChild(body);
        root.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.26f * s, Height = 0.52f * s, RadialSegments = 8, Rings = 4 },
            MaterialOverride = Matte(cloak.Darkened(0.2f)),
            Position = new Vector3(0, 1.62f * s, 0),
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.16f * s, Height = 0.32f * s, RadialSegments = 8, Rings = 4 },
            MaterialOverride = Matte(new Color(0.85f, 0.68f, 0.55f)),
            Position = new Vector3(0, 1.6f * s, 0.13f * s),
        });
        Box(root, new Vector3(0.08f * s, 2.1f * s, 0.08f * s), new Vector3(0.38f * s, 1.05f * s, 0.12f * s), new Color(0.42f, 0.3f, 0.18f), new Vector3(0, 0, -0.08f));
        // The lantern on its post, a block and a half to the side.
        var post = new Color(0.33f, 0.23f, 0.14f);
        Box(root, new Vector3(0.16f * s, 2.6f * s, 0.16f * s), new Vector3(-1.4f * s, 1.3f * s, 0), post);
        Box(root, new Vector3(0.7f * s, 0.1f * s, 0.1f * s), new Vector3(-1.1f * s, 2.5f * s, 0), post);
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.26f * s, 0.34f * s, 0.26f * s) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.8f, 0.4f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.7f, 0.3f),
                EmissionEnergyMultiplier = 2f,
            },
            Position = new Vector3(-0.85f * s, 2.25f * s, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        root.AddChild(new OmniLight3D
        {
            OmniRange = 5f * s, LightEnergy = 1.6f, LightColor = new Color(1f, 0.72f, 0.4f), ShadowEnabled = false,
            Position = new Vector3(-0.85f * s, 2.2f * s, 0),
        });
        AddChild(root);
        return root;
    }

    /// <summary>A stranded caravan's wagon: a plank bed tipped on its side, a broken wheel off it and spilled crates.</summary>
    private Node3D MakeWagon()
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D();
        var wood = new Color(0.5f, 0.35f, 0.2f);
        Box(root, new Vector3(3f * s, 0.25f * s, 1.6f * s), new Vector3(0, 0.55f * s, 0), wood, new Vector3(0.45f, 0, 0));
        Box(root, new Vector3(3f * s, 0.6f * s, 0.12f * s), new Vector3(0, 0.95f * s, -0.55f * s), wood.Darkened(0.15f), new Vector3(0.45f, 0, 0));
        var canvas = new Color(0.86f, 0.82f, 0.7f);
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.85f * s, BottomRadius = 0.85f * s, Height = 2.4f * s, RadialSegments = 10 },
            MaterialOverride = Matte(canvas),
            Position = new Vector3(0, 1.1f * s, -0.2f * s),
            Rotation = new Vector3(0.45f, 0, Mathf.Pi / 2),
            Scale = new Vector3(1f, 1f, 0.7f),
        });
        MeshInstance3D Wheel(Vector3 at, Vector3 turn)
        {
            var w = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.6f * s, BottomRadius = 0.6f * s, Height = 0.14f * s, RadialSegments = 10 },
                MaterialOverride = Matte(new Color(0.32f, 0.22f, 0.13f)),
                Position = at,
                Rotation = turn,
            };
            root.AddChild(w);
            return w;
        }
        Wheel(new Vector3(-1f * s, 0.65f * s, 0.75f * s), new Vector3(Mathf.Pi / 2 - 0.45f, 0, 0));
        Wheel(new Vector3(1f * s, 0.65f * s, 0.75f * s), new Vector3(Mathf.Pi / 2 - 0.45f, 0, 0));
        Wheel(new Vector3(2.2f * s, 0.08f * s, 1.4f * s), new Vector3(0, 0, 0)); // the broken one, lying flat
        Box(root, new Vector3(0.6f * s, 0.6f * s, 0.6f * s), new Vector3(-1.9f * s, 0.3f * s, 1.3f * s), wood.Lightened(0.15f), new Vector3(0, 0.4f, 0));
        Box(root, new Vector3(0.5f * s, 0.5f * s, 0.5f * s), new Vector3(-1.2f * s, 0.25f * s, 1.9f * s), wood.Lightened(0.05f), new Vector3(0, -0.3f, 0));
        AddChild(root);
        return root;
    }

    /// <summary>The ancient sites' banners: see the class notes.</summary>
    private void UpdateBanners()
    {
        float s = ChunkMesher.BlockSize;
        int shown = 0;
        if (_sim.Sites.Active)
            foreach (var ruin in _sim.Ruins.Sites)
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
            label.Position = new Vector3(u.X[i].ToFloat() * s, (u.Y[i] + 4.9f) * s, u.Z[i].ToFloat() * s); // clear of the banner at his back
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
