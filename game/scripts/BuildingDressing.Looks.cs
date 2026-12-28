using System;
using Godot;
using K = Rts.Game.DressingKit;

namespace Rts.Game;

/// <summary>Each kind of building's dressing (see <see cref="BuildingDressing"/>), by its id in data/buildings.json.</summary>
public partial class BuildingDressing
{
    private static void Dress(Place p, string id)
    {
        switch (id)
        {
            case "house": House(p, false); break;
            case "large_house": House(p, true); break;
            case "manor": Manor(p); break;
            case "town_hall": Hall(p, 0); break;
            case "great_hall": Hall(p, 1); break;
            case "castle_keep": Hall(p, 2); break;
            case "citadel": Citadel(p); break;
            case "storehouse": Store(p, false); break;
            case "warehouse": Store(p, true); break;
            case "barracks": Barracks(p, false); break;
            case "great_barracks": Barracks(p, true); break;
            case "fortress": Barracks(p, true); TowerFlags(p); break;
            case "siege_workshop": SiegeWorkshop(p); break;
            case "dock": Dock(p); break;
            case "smelter": Smithy(p, false); break;
            case "foundry": Smithy(p, true); break;
            case "sawmill": Sawmill(p); break;
            case "mason_yard": MasonYard(p); break;
            case "shrine": Shrine(p, false); break;
            case "sanctum": Shrine(p, true); break;
            case "quarry": Quarry(p); break;
            case "mine": Mine(p); break;
            case "fishing_hut": FishingHut(p); break;
            case "forester_lodge": Forester(p); break;
            case "hunting_lodge": HuntingLodge(p); break;
            case "listening_post": ListeningPost(p); break;
            case "field_hospital": Hospital(p); break;
            case "crystal_lens": Lens(p); break;
            case "market": Market(p); break;
            case "wolf_lodge": WolfLodge(p); break;
            case "boar_pen": Trough(p); break;
            case "crab_pots": CrabPots(p); break;
            case "hall_of_legends": HallOfLegends(p); break;
            case "beast_throne": BeastThrone(p); break;
            case "mountain_hall": MountainHall(p); break;
            case "moonless_shrine": MoonlessShrine(p); break;
        }
    }

    // --- Shared pieces -------------------------------------------------------------------------------------

    /// <summary>Puts something down on the ground at (x, z) if there is ground there.</summary>
    private static void Put(Place p, float x, float z, Action<Vector3> put)
    {
        if (p.Foot(x, z, out var foot)) put(foot);
    }

    /// <summary>A stone step before the door, two if the ground falls away.</summary>
    private static void Step(Place p)
    {
        if (!p.Has(p.DoorX, 0, p.D - 1)) return;
        var g = p.Ground(p.DoorX + 0.5f, p.D + 0.25f);
        if (g == null) return;
        float y = g.Value;
        p.K.Slab(new Vector3(p.DoorX - 0.12f, y, p.D - 0.02f), new Vector3(p.DoorX + 1.12f, y + 0.12f, p.D + 0.42f), p.Hash(1));
        if (y < 0) p.K.Slab(new Vector3(p.DoorX - 0.05f, y, p.D - 0.02f), new Vector3(p.DoorX + 1.05f, y + 0.6f, p.D + 0.2f), p.Hash(2));
    }

    /// <summary>A lantern on an iron bracket over the door, lit at night.</summary>
    private static void DoorLantern(Place p)
    {
        if (p.H >= 3 && p.Has(p.DoorX, 2, p.D - 1))
        {
            var wall = new Vector3(p.DoorX + 0.5f, 2.3f, p.D);
            p.K.Beam(wall, wall + new Vector3(0, 0, 0.36f), 0.035f, K.Iron);
            p.K.Beam(wall + new Vector3(0, -0.2f, 0), wall + new Vector3(0, 0, 0.28f), 0.025f, K.Iron);
            p.K.Lantern(wall + new Vector3(0, -0.02f, 0.34f), 0.17f);
        }
        else Put(p, p.DoorX - 0.35f, p.D + 0.45f, f => p.K.LanternPost(f, 1.5f));
    }

    /// <summary>Banners in the owner's colour either side of the door.</summary>
    private static void Banners(Place p, float height, float apart = 0.9f)
    {
        Put(p, p.DoorX - apart + 0.05f, p.D + 0.6f, f => p.K.BannerPole(f, height, p.Team, p.Trim));
        Put(p, p.DoorX + 1 + apart - 0.05f, p.D + 0.6f, f => p.K.BannerPole(f, height, p.Team, p.Trim));
    }

    /// <summary>A flag in the owner's colour flying from the top of the roof.</summary>
    private static void RoofFlag(Place p, float height = 2.2f)
    {
        float top = p.RoofTop();
        if (top < 0) return;
        float cx = (p.W - 1) / 2 + 0.5f, cz = (p.D - 1) / 2 + 0.5f;
        p.K.Flagpole(new Vector3(cx, top - 0.35f, cz), height, p.Team);
    }

    /// <summary>A small open belfry on the roof's top, with a bell and a pyramid cap.</summary>
    private static void Belfry(Place p, Color cap)
    {
        float top = p.RoofTop();
        if (top < 0) return;
        float cx = (p.W - 1) / 2 + 0.5f, cz = (p.D - 1) / 2 + 0.5f;
        var k = p.K;
        float y0 = top - 0.3f, s = 0.42f;
        k.Box(new Vector3(cx - s - 0.05f, y0, cz - s - 0.05f), new Vector3(cx + s + 0.05f, y0 + 0.18f, cz + s + 0.05f), K.WoodDark);
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
            k.Beam(new Vector3(cx + sx * s, y0 + 0.1f, cz + sz * s), new Vector3(cx + sx * s, y0 + 1.0f, cz + sz * s), 0.09f, K.Wood);
        k.Rod(new Vector3(cx, y0 + 0.92f, cz), new Vector3(cx, y0 + 0.5f, cz), 0.06f, 8, K.Brass, K.Brass, 0.2f);
        k.Box(new Vector3(cx - s - 0.12f, y0 + 0.98f, cz - s - 0.12f), new Vector3(cx + s + 0.12f, y0 + 1.06f, cz + s + 0.12f), K.WoodDark);
        k.Cone(new Vector3(cx, y0 + 1.06f, cz), (s + 0.2f) * 1.414f, 0.75f, 4, cap, Mathf.Pi / 4);
        k.Flagpole(new Vector3(cx, y0 + 1.6f, cz), 1.2f, p.Team);
    }

    /// <summary>A stack of split firewood against a wall, along z on the left side (or the right).</summary>
    private static void Firewood(Place p, bool right, float z0, float z1)
    {
        float x = right ? p.W + 0.22f : -0.22f;
        if (!p.Has(right ? p.W - 1 : 0, 0, (int)z0)) return;
        Put(p, x, (z0 + z1) / 2, f =>
        {
            int rows = 3;
            for (int row = 0; row < rows; row++)
            for (float z = z0 + 0.1f; z < z1 - 0.05f; z += 0.17f)
            {
                uint h = p.Hash((int)(z * 31) + row * 7);
                var c = new Vector3(x, f.Y + 0.09f + row * 0.16f, z);
                p.K.Rod(c - new Vector3(0.2f, 0, 0), c + new Vector3(0.2f, 0, 0), 0.08f, 5, K.Vary(K.Bark, h), K.Vary(K.Heartwood, h));
            }
            p.K.Beam(new Vector3(x, f.Y + 0.56f, z0), new Vector3(x, f.Y + 0.56f, z1), 0.05f, K.WoodDark);
        });
    }

    /// <summary>A flower box under the window... or a planter against the front wall at x.</summary>
    private static void Planter(Place p, float x)
    {
        Put(p, x, p.D + 0.2f, f =>
        {
            p.K.Box(f + new Vector3(-0.3f, 0, -0.18f), f + new Vector3(0.3f, 0.25f, 0.18f), K.WoodDark);
            for (int i = 0; i < 4; i++)
            {
                uint h = p.Hash(40 + i + (int)(x * 5));
                var at = f + new Vector3(-0.2f + i * 0.13f, 0.25f, ((h & 3) - 1.5f) * 0.05f);
                p.K.Cone(at, 0.09f, 0.18f, 5, K.Vary(K.Leaf, h));
                var bloom = (h >> 4) % 3 == 0 ? new Color(0.9f, 0.3f, 0.3f) : (h >> 4) % 3 == 1 ? new Color(0.95f, 0.85f, 0.3f) : new Color(0.7f, 0.5f, 0.9f);
                p.K.Box(at + new Vector3(-0.04f, 0.15f, -0.04f), at + new Vector3(0.04f, 0.23f, 0.04f), bloom);
            }
        });
    }

    /// <summary>A shed roof over the door on two posts, its slope in <paramref name="roof"/>.</summary>
    private static void Porch(Place p, float halfWidth, float depth, Color roof, bool columns = false)
    {
        if (!p.Has(p.DoorX, 2, p.D - 1)) return;
        var k = p.K;
        float cx = p.DoorX + 0.5f, top = Math.Min(p.H - 0.4f, 2.55f), low = top - 0.35f;
        foreach (int s in new[] { -1, 1 })
        {
            var g = p.Ground(cx + s * (halfWidth - 0.1f), p.D + depth - 0.1f) ?? 0f;
            var foot = new Vector3(cx + s * (halfWidth - 0.12f), g, p.D + depth - 0.12f);
            if (columns)
            {
                k.Box(foot + new Vector3(-0.14f, 0, -0.14f), foot + new Vector3(0.14f, 0.16f, 0.14f), K.StonePale);
                k.Rod(foot + new Vector3(0, 0.16f, 0), foot with { Y = low - 0.1f }, 0.1f, 8, K.StonePale);
                k.Box(foot with { Y = low - 0.12f } + new Vector3(-0.14f, 0, -0.14f), foot with { Y = low } + new Vector3(0.14f, 0, 0.14f), K.StonePale);
            }
            else
            {
                k.Beam(foot, foot with { Y = low }, 0.11f, K.Wood);
                k.Beam(foot with { Y = low - 0.35f }, new Vector3(foot.X, low, p.D + depth - 0.45f), 0.06f, K.Wood);
            }
        }
        k.Beam(new Vector3(cx - halfWidth, low, p.D + depth - 0.12f), new Vector3(cx + halfWidth, low, p.D + depth - 0.12f), 0.1f, K.WoodDark);
        // The roof: a slab sloping down and out from the wall, a thin fascia along its edge.
        var a = new Vector3(cx - halfWidth - 0.1f, top, p.D);
        var b = new Vector3(cx + halfWidth + 0.1f, top, p.D);
        var c = new Vector3(cx + halfWidth + 0.1f, low + 0.02f, p.D + depth + 0.1f);
        var d = new Vector3(cx - halfWidth - 0.1f, low + 0.02f, p.D + depth + 0.1f);
        var up = new Vector3(0, 0.06f, 0);
        k.Quad(a + up, b + up, c + up, d + up, Vector3.Up + Vector3.Back * 0.3f, roof);
        k.Quad(a, b, c, d, Vector3.Down, roof * 0.55f);
        k.Quad(d, c, c + up, d + up, Vector3.Back, roof * 0.8f);
        k.Quad(a, d, d + up, a + up, Vector3.Left, roof * 0.8f);
        k.Quad(b, c, c + up, b + up, Vector3.Right, roof * 0.8f);
        // Ribs along the slope.
        for (float x = cx - halfWidth; x <= cx + halfWidth + 0.01f; x += halfWidth / 2)
            k.Beam(new Vector3(x, top + 0.07f, p.D), new Vector3(x, low + 0.09f, p.D + depth + 0.1f), 0.04f, roof * 0.8f);
    }

    /// <summary>A round shield in the owner's colour hung on the front wall at (x, y).</summary>
    private static void Shield(Place p, float x, float y)
    {
        if (!p.Has((int)x, (int)y, p.D - 1)) return;
        var c = new Vector3(x, y, p.D);
        var col = new Color(p.Team.R, p.Team.G, p.Team.B);
        p.K.Rod(c, c + new Vector3(0, 0, 0.05f), 0.26f, 10, K.WoodDark, K.WoodDark);
        p.K.Rod(c + new Vector3(0, 0, 0.04f), c + new Vector3(0, 0, 0.07f), 0.22f, 10, col, col);
        p.K.Rod(c + new Vector3(0, 0, 0.06f), c + new Vector3(0, 0, 0.12f), 0.07f, 6, K.Steel, K.Steel, 0.04f);
    }

    /// <summary>A rack of spears and a pair of swords leaning on the front wall between x0 and x1.</summary>
    private static void WeaponRack(Place p, float x0, float x1)
    {
        Put(p, (x0 + x1) / 2, p.D + 0.3f, f =>
        {
            var k = p.K;
            float z = p.D + 0.3f;
            k.Beam(new Vector3(x0, f.Y + 0.9f, z), new Vector3(x1, f.Y + 0.9f, z), 0.07f, K.WoodDark);
            k.Beam(new Vector3(x0, f.Y + 0.15f, z), new Vector3(x1, f.Y + 0.15f, z), 0.07f, K.WoodDark);
            k.Beam(new Vector3(x0, f.Y, z), new Vector3(x0, f.Y + 0.95f, z), 0.07f, K.WoodDark);
            k.Beam(new Vector3(x1, f.Y, z), new Vector3(x1, f.Y + 0.95f, z), 0.07f, K.WoodDark);
            for (float x = x0 + 0.15f; x < x1 - 0.05f; x += 0.17f)
            {
                var foot = new Vector3(x, f.Y + 0.05f, z + 0.05f);
                var tip = new Vector3(x + 0.02f, f.Y + 1.85f, p.D + 0.06f);
                k.Rod(foot, tip, 0.025f, 4, K.Wood);
                k.Cone(tip - new Vector3(0, 0.02f, 0), 0.05f, 0.2f, 4, K.Steel);
            }
        });
    }

    /// <summary>A straw training dummy on a post, with a crossbar for arms.</summary>
    private static void Dummy(Vector3 f, Place p, Color shirt)
    {
        var k = p.K;
        k.Beam(f, f + new Vector3(0, 1.1f, 0), 0.08f, K.WoodDark);
        k.Beam(f + new Vector3(-0.4f, 1.15f, 0), f + new Vector3(0.4f, 1.15f, 0), 0.07f, K.WoodDark);
        k.Rod(f + new Vector3(0, 0.6f, 0), f + new Vector3(0, 1.3f, 0), 0.2f, 6, shirt, K.Straw);
        k.Rod(f + new Vector3(0, 1.3f, 0), f + new Vector3(0, 1.58f, 0), 0.13f, 6, K.Sacking, K.Sacking, 0.08f);
        k.Cone(f + new Vector3(0, 0.6f, 0), 0.22f, -0.2f, 6, K.Straw);
    }

    /// <summary>A straw archery target on legs, facing +z.</summary>
    private static void Target(Vector3 f, Place p)
    {
        var k = p.K;
        k.Beam(f + new Vector3(-0.3f, 0, -0.25f), f + new Vector3(-0.15f, 1.0f, 0), 0.06f, K.WoodDark);
        k.Beam(f + new Vector3(0.3f, 0, -0.25f), f + new Vector3(0.15f, 1.0f, 0), 0.06f, K.WoodDark);
        var c = f + new Vector3(0, 0.85f, 0.04f);
        var tilt = new Vector3(0, 0.08f, 0.15f);
        k.Rod(c - tilt * 0.3f, c + tilt * 0.4f, 0.42f, 10, K.Straw, K.Straw);
        k.Rod(c + tilt * 0.4f, c + tilt * 0.45f, 0.3f, 10, new Color(0.85f, 0.85f, 0.8f), new Color(0.85f, 0.85f, 0.8f));
        k.Rod(c + tilt * 0.45f, c + tilt * 0.5f, 0.2f, 10, new Color(0.7f, 0.15f, 0.12f), new Color(0.7f, 0.15f, 0.12f));
        k.Rod(c + tilt * 0.5f, c + tilt * 0.55f, 0.08f, 8, K.Gold, K.Gold);
        k.Rod(c + new Vector3(0.1f, 0.05f, 0.1f), c + new Vector3(0.12f, 0.14f, 0.55f), 0.012f, 3, K.Wood);
    }

    /// <summary>A few crates, sacks and a barrel in a cluster round (x, z).</summary>
    private static void Goods(Place p, float x, float z, int k0, bool barrels = true)
    {
        Put(p, x, z, f =>
        {
            p.K.Crate(f, 0.5f, 0.2f, p.Hash(k0));
            p.K.Crate(f + new Vector3(0.05f, 0.5f, 0.02f), 0.38f, -0.3f, p.Hash(k0 + 1));
            p.K.Sack(f + new Vector3(0.5f, 0, 0.15f), 0.45f, K.Sacking, p.Hash(k0 + 2));
            p.K.Sack(f + new Vector3(0.35f, 0, 0.45f), 0.4f, K.Canvas, p.Hash(k0 + 3));
            if (barrels) p.K.Barrel(f + new Vector3(-0.5f, 0, 0.2f), 0.2f, 0.55f, p.Hash(k0 + 4));
        });
    }

    // --- Homes ---------------------------------------------------------------------------------------------

    private static void House(Place p, bool large)
    {
        Step(p);
        DoorLantern(p);
        Firewood(p, (p.Seed & 1) == 0, 0.5f, Math.Min(p.D - 0.5f, 2.6f));
        Put(p, p.W - 0.35f, p.D + 0.35f, f => p.K.Barrel(f, 0.2f, 0.55f, p.Hash(3)));
        if (large)
        {
            Porch(p, 1.0f, 0.9f, new Color(0.78f, 0.62f, 0.3f));
            Planter(p, 0.7f);
            Planter(p, p.W - 0.9f);
            Put(p, -0.45f, p.D - 0.6f, f => p.K.Trestle(f + new Vector3(0, 0.42f, -0.4f), f + new Vector3(0, 0.42f, 0.4f), 0.3f, K.Wood));
        }
        else
        {
            Planter(p, 0.55f);
            Put(p, p.W + 0.4f, p.D - 1.2f, f => p.K.Logs(f, 0.9f, false, 2, 0.09f, p.Hash(4)));
        }
    }

    private static void Manor(Place p)
    {
        Step(p);
        Porch(p, 1.3f, 1.1f, new Color(0.62f, 0.28f, 0.2f), columns: true);
        Banners(p, 2.6f, 1.7f);
        RoofFlag(p, 1.8f);
        // Clipped hedges along the front, a stone urn with flowers at each end.
        foreach (float x in new[] { 0.6f, p.W - 0.6f })
        {
            Put(p, x, p.D + 0.35f, f =>
            {
                p.K.Box(f + new Vector3(-0.5f, 0, -0.2f), f + new Vector3(0.5f, 0.5f, 0.2f), K.Vary(K.LeafDark, p.Hash((int)x)));
                p.K.Box(f + new Vector3(-0.45f, 0.5f, -0.16f), f + new Vector3(0.45f, 0.58f, 0.16f), K.Vary(K.Leaf, p.Hash((int)x + 1)));
            });
        }
        Firewood(p, true, 1, 3);
        Put(p, -0.5f, p.D - 1.5f, f =>
        {
            p.K.Rod(f, f + new Vector3(0, 0.3f, 0), 0.12f, 8, K.StonePale, K.StonePale, 0.22f);
            p.K.Cone(f + new Vector3(0, 0.3f, 0), 0.2f, 0.25f, 6, K.Leaf);
        });
    }

    // --- Town halls ----------------------------------------------------------------------------------------

    private static void Hall(Place p, int tier)
    {
        Step(p);
        DoorLantern(p);
        Banners(p, 2.4f + tier * 0.6f, 1.2f + tier * 0.4f);
        if (tier == 0) RoofFlag(p);
        else Belfry(p, new Color(0.35f, 0.42f, 0.5f));
        // A notice board by the door and a well-trodden bench.
        Put(p, p.DoorX - 2.2f, p.D + 0.35f, f =>
        {
            p.K.Beam(f + new Vector3(-0.35f, 0, 0), f + new Vector3(-0.35f, 1.4f, 0), 0.07f, K.WoodDark);
            p.K.Beam(f + new Vector3(0.35f, 0, 0), f + new Vector3(0.35f, 1.4f, 0), 0.07f, K.WoodDark);
            p.K.Box(f + new Vector3(-0.42f, 0.75f, -0.03f), f + new Vector3(0.42f, 1.3f, 0.03f), K.Wood);
            for (int i = 0; i < 3; i++)
            {
                uint h = p.Hash(60 + i);
                var at = f + new Vector3(-0.28f + i * 0.25f, 0.85f + (h & 7) * 0.03f, 0.04f);
                p.K.Box(at, at + new Vector3(0.16f, 0.2f, 0.01f), K.Canvas);
            }
        });
        Put(p, p.DoorX + 3.0f, p.D + 0.35f, f => p.K.Trestle(f + new Vector3(-0.5f, 0.4f, 0), f + new Vector3(0.5f, 0.4f, 0), 0.28f, K.Wood));
        if (tier >= 1)
        {
            Put(p, p.DoorX - 0.6f, p.D + 1.4f, f => p.K.Brazier(f));
            Put(p, p.DoorX + 1.6f, p.D + 1.4f, f => p.K.Brazier(f));
        }
        if (tier >= 2)
        {
            // Turrets' flags at the corners of the keep's roof.
            foreach (var (x, z) in new[] { (0.5f, 0.5f), (p.W - 0.5f, 0.5f), (0.5f, p.D - 0.5f), (p.W - 0.5f, p.D - 0.5f) })
                if (p.Has((int)x, p.H, (int)z)) p.K.Flagpole(new Vector3(x, p.H + 0.6f, z), 1.6f, p.Team);
        }
        Goods(p, p.W + 0.6f, 1.0f, 70);
    }

    /// <summary>The citadel: the keep's door, banners and braziers, and a flag on every tower.</summary>
    private static void Citadel(Place p)
    {
        Step(p);
        DoorLantern(p);
        Banners(p, 4.2f, 2.4f);
        Put(p, p.DoorX - 0.6f, p.D + 1.4f, f => p.K.Brazier(f));
        Put(p, p.DoorX + 1.6f, p.D + 1.4f, f => p.K.Brazier(f));
        TowerFlags(p);
        Goods(p, p.W + 0.6f, 1.0f, 70);
    }

    /// <summary>A flag in the owner's colour on top of each of the building's towers (its parts) whose top still stands.</summary>
    private static void TowerFlags(Place p)
    {
        foreach (var part in p.B.Shape.Parts)
        {
            int x = part.X + part.SizeX / 2, z = part.Z + part.SizeZ / 2;
            if (!p.Has(x, part.Top - 1, z)) continue;
            p.K.Flagpole(new Vector3(x + 0.5f, part.Top, z + 0.5f), 1.6f, p.Team);
        }
    }

    // --- Storage -------------------------------------------------------------------------------------------

    private static void Store(Place p, bool large)
    {
        Step(p);
        var k = p.K;
        // A hoist: a beam out from the top of the front wall, a pulley, rope and a crate on the hook.
        int hy = p.H - 1;
        float hx = p.DoorX + 0.5f;
        if (p.Has(p.DoorX, hy, p.D - 1))
        {
            var root = new Vector3(hx, hy + 0.55f, p.D - 0.1f);
            var end = root + new Vector3(0, 0, 1.15f);
            k.Beam(root, end, 0.14f, K.WoodDark);
            k.Beam(root + new Vector3(0, -0.6f, 0.1f), end + new Vector3(0, 0, -0.45f), 0.08f, K.Wood);
            k.Rod(end + new Vector3(-0.06f, -0.12f, -0.08f), end + new Vector3(0.06f, -0.12f, -0.08f), 0.11f, 8, K.Iron);
            float hang = Math.Max(1.0f, hy - 0.7f);
            k.Beam(end + new Vector3(0, -0.2f, -0.08f), new Vector3(hx, hang + 0.4f, end.Z - 0.08f), 0.02f, K.Rope);
            k.Crate(new Vector3(hx, hang - 0.05f, end.Z - 0.08f), 0.42f, 0.4f, p.Hash(11));
            k.Beam(new Vector3(hx, hang + 0.4f, end.Z - 0.08f), new Vector3(hx - 0.18f, hang + 0.38f, end.Z - 0.08f), 0.02f, K.Rope);
        }
        Goods(p, 0.7f, p.D + 0.5f, 20);
        Goods(p, p.W - 0.7f, p.D + 0.55f, 30, barrels: !large);
        Put(p, p.W + 0.45f, 0.8f, f =>
        {
            for (int i = 0; i < 3; i++) k.Barrel(f + new Vector3(0, 0, i * 0.45f), 0.2f, 0.55f, p.Hash(40 + i));
            k.Barrel(f + new Vector3(0, 0.55f, 0.22f), 0.2f, 0.55f, p.Hash(44));
        });
        if (large)
        {
            Put(p, -0.6f, p.D - 1.5f, f => Cart(p, f, p.Hash(50)));
            Put(p, p.W + 0.5f, p.D - 1.2f, f => k.Logs(f, 1.2f, false, 3, 0.1f, p.Hash(51)));
        }
    }

    /// <summary>A handcart with two wheels and a few sacks in it, its shafts on the ground.</summary>
    private static void Cart(Place p, Vector3 f, uint seed)
    {
        var k = p.K;
        var bed = f + new Vector3(0, 0.45f, 0);
        k.Box(bed + new Vector3(-0.3f, 0, -0.5f), bed + new Vector3(0.3f, 0.08f, 0.5f), K.Wood);
        k.Box(bed + new Vector3(-0.32f, 0.08f, -0.5f), bed + new Vector3(-0.27f, 0.3f, 0.5f), K.WoodLight);
        k.Box(bed + new Vector3(0.27f, 0.08f, -0.5f), bed + new Vector3(0.32f, 0.3f, 0.5f), K.WoodLight);
        k.Wheel(f + new Vector3(-0.38f, 0.32f, 0.05f), 0.32f, Vector3.Right, K.WoodDark);
        k.Wheel(f + new Vector3(0.38f, 0.32f, 0.05f), 0.32f, Vector3.Right, K.WoodDark);
        k.Beam(bed + new Vector3(-0.22f, 0, 0.5f), f + new Vector3(-0.22f, 0.02f, 1.2f), 0.05f, K.Wood);
        k.Beam(bed + new Vector3(0.22f, 0, 0.5f), f + new Vector3(0.22f, 0.02f, 1.2f), 0.05f, K.Wood);
        k.Sack(bed + new Vector3(-0.08f, 0.08f, -0.2f), 0.4f, K.Sacking, seed);
        k.Sack(bed + new Vector3(0.1f, 0.08f, 0.2f), 0.36f, K.Canvas, seed + 1);
    }

    // --- Soldiers ------------------------------------------------------------------------------------------

    private static void Barracks(Place p, bool large)
    {
        Step(p);
        DoorLantern(p);
        Banners(p, 2.5f, 1.1f);
        RoofFlag(p, 1.8f);
        WeaponRack(p, 0.35f, p.DoorX - 1.4f);
        for (float x = p.DoorX + 2.0f; x < p.W - 0.3f; x += 0.85f) Shield(p, x, 1.55f);
        Put(p, p.W + 0.8f, p.D - 1.0f, f => Dummy(f, p, new Color(p.Team.R * 0.7f, p.Team.G * 0.7f, p.Team.B * 0.7f)));
        Put(p, p.W + 0.8f, 1.0f, f => Dummy(f, p, K.Sacking));
        if (large)
        {
            Put(p, -0.9f, p.D * 0.5f, f => Target(f, p));
            Put(p, -0.6f, 0.8f, f => { p.K.Barrel(f, 0.22f, 0.6f, p.Hash(5)); for (int i = 0; i < 6; i++) p.K.Rod(f + new Vector3(-0.08f + i * 0.03f, 0.4f, (i % 2) * 0.05f), f + new Vector3(-0.1f + i * 0.04f, 1.05f, (i % 3) * 0.04f), 0.012f, 3, K.Wood); });
        }
    }

    private static void SiegeWorkshop(Place p)
    {
        Step(p);
        DoorLantern(p);
        var k = p.K;
        // A spare wheel against the wall, beams laid ready, and a catapult's arm on trestles.
        Put(p, 0.9f, p.D + 0.25f, f => k.Wheel(f + new Vector3(0, 0.5f, 0.05f), 0.5f, Vector3.Back + Vector3.Up * 0.15f, K.WoodDark));
        Put(p, p.W + 0.6f, p.D * 0.5f, f => k.Logs(f, 2.2f, false, 3, 0.11f, p.Hash(5)));
        Put(p, -0.8f, p.D * 0.5f, f =>
        {
            k.Trestle(f + new Vector3(0, 0.55f, -1.0f), f + new Vector3(0, 0.55f, -0.8f), 0.5f, K.WoodDark);
            k.Trestle(f + new Vector3(0, 0.55f, 0.8f), f + new Vector3(0, 0.55f, 1.0f), 0.5f, K.WoodDark);
            k.Beam(f + new Vector3(0, 0.68f, -1.3f), f + new Vector3(0, 0.68f, 1.3f), 0.16f, K.Wood);
            k.Rod(f + new Vector3(-0.2f, 0.8f, 1.2f), f + new Vector3(0.2f, 0.8f, 1.2f), 0.22f, 8, K.Wood, K.WoodLight, 0.18f);
        });
        Put(p, p.W - 0.8f, p.D + 0.5f, f => { k.Heap(f, 0.35f, K.Stone, p.Hash(9), 6); k.Rod(f + new Vector3(0.2f, 0, -0.2f), f + new Vector3(0.6f, 0.9f, -0.2f), 0.03f, 4, K.Rope); });
    }

    private static void Dock(Place p)
    {
        Step(p);
        DoorLantern(p);
        var k = p.K;
        Goods(p, 0.7f, p.D + 0.5f, 20);
        // Coils of rope, a stack of oars, a net hung on poles.
        Put(p, p.W - 0.6f, p.D + 0.5f, f =>
        {
            for (int i = 0; i < 3; i++) k.Rod(f + new Vector3(0, i * 0.06f, 0), f + new Vector3(0, i * 0.06f + 0.06f, 0), 0.24f - i * 0.03f, 8, K.Rope, K.Rope * 0.85f);
        });
        Put(p, p.W + 0.5f, 0.6f, f =>
        {
            for (int i = 0; i < 4; i++) k.Beam(f + new Vector3(-0.1f + i * 0.07f, 0, 0), f + new Vector3(-0.15f + i * 0.08f, 1.5f, 0.3f), 0.05f, K.WoodLight);
        });
        Put(p, -0.5f, p.D * 0.5f, f => Net(p, f, 1.4f));
    }

    /// <summary>A net hung to dry between two poles, along z.</summary>
    private static void Net(Place p, Vector3 f, float length)
    {
        var k = p.K;
        var a = f + new Vector3(0, 0, -length / 2);
        var b = f + new Vector3(0, 0, length / 2);
        k.Beam(a, a + new Vector3(0, 1.4f, 0), 0.07f, K.WoodDark);
        k.Beam(b, b + new Vector3(0, 1.4f, 0), 0.07f, K.WoodDark);
        k.Beam(a + new Vector3(0, 1.35f, 0), b + new Vector3(0, 1.35f, 0), 0.04f, K.Rope);
        var net = new Color(0.45f, 0.42f, 0.35f);
        for (int i = 0; i <= 6; i++)
        {
            float t = i / 6f;
            var top = a.Lerp(b, t) + new Vector3(0, 1.33f, 0);
            k.Beam(top, top + new Vector3(0.05f, -0.75f - 0.15f * Mathf.Sin(t * Mathf.Pi), 0), 0.015f, net);
        }
        for (int j = 1; j <= 3; j++)
            k.Beam(a + new Vector3(0, 1.33f - j * 0.22f, 0), b + new Vector3(0, 1.33f - j * 0.22f, 0), 0.015f, net);
        k.Rod(a.Lerp(b, 0.3f) + new Vector3(0.04f, 0.65f, 0), a.Lerp(b, 0.3f) + new Vector3(0.04f, 0.75f, 0), 0.06f, 6, new Color(0.85f, 0.75f, 0.5f));
    }

    // --- Workshops -----------------------------------------------------------------------------------------

    private static void Smithy(Place p, bool large)
    {
        Step(p);
        var k = p.K;
        // The furnace's mouth glowing in the front wall beside the door.
        float fx = p.DoorX == 0 ? p.W - 0.5f : p.DoorX - 0.5f;
        if (p.Has((int)fx, 0, p.D - 1))
        {
            var c = new Vector3(fx, 0.55f, p.D);
            k.Box(c + new Vector3(-0.38f, -0.5f, 0), c + new Vector3(0.38f, 0.45f, 0.12f), K.StoneDark);
            k.Box(c + new Vector3(-0.25f, -0.3f, 0.1f), c + new Vector3(0.25f, 0.15f, 0.13f), K.Glow(K.Ember));
            k.Cone(c + new Vector3(0, 0.15f, 0.12f), 0.32f, 0.3f, 4, K.StoneDark, Mathf.Pi / 4);
        }
        Put(p, p.W + 0.85f, p.D * 0.5f, f =>
        {
            // An anvil on a stump, a hammer on it, a quenching tub.
            k.Rod(f, f + new Vector3(0, 0.45f, 0), 0.24f, 7, K.Bark, K.Heartwood);
            var top = f + new Vector3(0, 0.45f, 0);
            k.Box(top + new Vector3(-0.12f, 0, -0.08f), top + new Vector3(0.12f, 0.12f, 0.08f), K.Iron);
            k.Box(top + new Vector3(-0.22f, 0.12f, -0.1f), top + new Vector3(0.18f, 0.24f, 0.1f), K.Iron);
            k.Cone(top + new Vector3(0.18f, 0.12f, 0), 0.1f, 0.06f, 4, K.Iron);
            k.Beam(top + new Vector3(-0.1f, 0.27f, -0.05f), top + new Vector3(0.08f, 0.27f, 0.2f), 0.025f, K.Wood);
            k.Box(top + new Vector3(-0.14f, 0.24f, -0.09f), top + new Vector3(-0.04f, 0.3f, -0.01f), K.Steel);
            k.Rod(f + new Vector3(0, 0, 0.75f), f + new Vector3(0, 0.38f, 0.75f), 0.22f, 8, K.Wood, new Color(0.2f, 0.28f, 0.32f));
        });
        Put(p, -0.7f, 0.9f, f => k.Heap(f, 0.45f, K.Ore, p.Hash(5), 8));
        Put(p, -0.7f, Math.Max(2.0f, p.D - 0.9f), f => k.Heap(f, 0.42f, K.Coal, p.Hash(6), 8));
        if (large)
        {
            Put(p, p.W - 0.6f, p.D + 0.5f, f =>
            {
                // Ingots stacked crosswise.
                for (int row = 0; row < 3; row++)
                for (int i = 0; i < 3; i++)
                {
                    var o = row % 2 == 0 ? new Vector3(i * 0.14f - 0.14f, row * 0.07f, 0) : new Vector3(0, row * 0.07f, i * 0.14f - 0.14f);
                    var size = row % 2 == 0 ? new Vector3(0.05f, 0.035f, 0.18f) : new Vector3(0.18f, 0.035f, 0.05f);
                    k.Box(f + o - size with { Y = 0 }, f + o + size + new Vector3(0, size.Y, 0), K.Vary(K.Steel, p.Hash(90 + row * 3 + i)));
                }
            });
            Put(p, 0.8f, p.D + 0.5f, f => k.Brazier(f, 0.8f));
        }
    }

    private static void Sawmill(Place p)
    {
        Step(p);
        DoorLantern(p);
        var k = p.K;
        Put(p, -0.65f, p.D * 0.5f, f => k.Logs(f, 2.0f, false, 3, 0.13f, p.Hash(5)));
        // A sawpit trestle with a log on it and a long saw, a stack of sawn planks, a heap of sawdust.
        Put(p, p.W + 0.9f, p.D * 0.5f, f =>
        {
            foreach (float z in new[] { -0.6f, 0.6f })
            {
                k.Beam(f + new Vector3(-0.25f, 0, z), f + new Vector3(0, 0.7f, z), 0.06f, K.WoodDark);
                k.Beam(f + new Vector3(0.25f, 0, z), f + new Vector3(0, 0.7f, z), 0.06f, K.WoodDark);
            }
            k.Rod(f + new Vector3(0, 0.82f, -1.0f), f + new Vector3(0, 0.82f, 1.0f), 0.13f, 7, K.Bark, K.Heartwood);
            k.Box(f + new Vector3(-0.01f, 0.55f, 0.1f), f + new Vector3(0.01f, 1.25f, 0.35f), K.Steel);
            k.Beam(f + new Vector3(0, 1.3f, 0.22f), f + new Vector3(0, 1.3f, 0.23f) + new Vector3(0, 0, 0.01f), 0.2f, K.Wood);
        });
        Put(p, p.W - 0.8f, p.D + 0.55f, f =>
        {
            for (int row = 0; row < 4; row++)
                k.Box(f + new Vector3(-0.55f, row * 0.07f, -0.2f + (row % 2) * 0.03f), f + new Vector3(0.55f, row * 0.07f + 0.06f, 0.2f + (row % 2) * 0.03f), K.Vary(K.WoodLight, p.Hash(30 + row)));
        });
        Put(p, p.W + 0.5f, 0.5f, f => k.Cone(f, 0.35f, 0.25f, 7, new Color(0.88f, 0.75f, 0.5f)));
        // The great saw blade hung on the side wall.
        if (p.Has(p.W - 1, 1, 1))
        {
            var c = new Vector3(p.W + 0.03f, 1.6f, 1.0f);
            k.Rod(c, c + new Vector3(0.04f, 0, 0), 0.42f, 12, K.Steel, K.Steel);
            k.Rod(c + new Vector3(0.03f, 0, 0), c + new Vector3(0.07f, 0, 0), 0.08f, 6, K.Iron);
        }
    }

    private static void MasonYard(Place p)
    {
        Step(p);
        var k = p.K;
        // Cut blocks stacked square, rough boulders waiting, a banker with a block on it and a mallet.
        Put(p, p.W + 0.7f, p.D * 0.4f, f =>
        {
            for (int row = 0; row < 3; row++)
            for (int i = 0; i < 3 - row; i++)
            {
                var o = new Vector3(0, row * 0.3f, (i - (2 - row) / 2f) * 0.42f);
                k.Box(f + o + new Vector3(-0.2f, 0, -0.19f), f + o + new Vector3(0.2f, 0.28f, 0.19f), K.Vary(K.StonePale, p.Hash(10 + row * 3 + i)));
            }
        });
        Put(p, -0.8f, p.D * 0.5f, f => k.Heap(f, 0.55f, K.Stone, p.Hash(5), 6));
        Put(p, 0.8f, p.D + 0.6f, f =>
        {
            k.Box(f + new Vector3(-0.3f, 0, -0.25f), f + new Vector3(0.3f, 0.6f, 0.25f), K.WoodDark);
            k.Box(f + new Vector3(-0.2f, 0.6f, -0.18f), f + new Vector3(0.2f, 0.9f, 0.18f), K.StonePale);
            k.Beam(f + new Vector3(0.1f, 0.93f, 0.05f), f + new Vector3(0.35f, 0.93f, 0.3f), 0.03f, K.Wood);
            k.Box(f + new Vector3(0.0f, 0.9f, -0.05f), f + new Vector3(0.14f, 1.0f, 0.1f), K.Wood);
        });
        Put(p, p.W - 0.6f, p.D + 0.5f, f => k.Cone(f, 0.3f, 0.15f, 7, new Color(0.8f, 0.79f, 0.75f)));
    }

    // --- Sacred places -------------------------------------------------------------------------------------

    private static void Shrine(Place p, bool large)
    {
        Step(p);
        var k = p.K;
        // A glowing crystal on the roof's peak, candles on the step, standing stones round about.
        float top = p.RoofTop();
        if (top > 0)
        {
            float cx = (p.W - 1) / 2 + 0.5f, cz = (p.D - 1) / 2 + 0.5f;
            var crystal = new Color(0.45f, 0.75f, 1f);
            k.Cone(new Vector3(cx, top - 0.2f, cz), 0.2f, 0.9f, 5, K.Glow(crystal));
            k.Cone(new Vector3(cx, top - 0.2f, cz), 0.2f, -0.25f, 5, K.Glow(crystal * 0.8f));
        }
        for (int i = 0; i < 3; i++)
            Put(p, p.DoorX - 0.35f + (i % 2) * (1.7f), p.D + 0.25f + i * 0.08f, f => Candle(p, f, 0.15f + (i & 1) * 0.08f));
        int stones = large ? 6 : 4;
        for (int i = 0; i < stones; i++)
        {
            float a = Mathf.Tau * (i + 0.5f) / stones;
            float rx = p.W / 2f + 1.0f, rz = p.D / 2f + 1.0f;
            float x = p.W / 2f + Mathf.Cos(a) * rx, z = p.D / 2f + Mathf.Sin(a) * rz;
            if (z > p.D && Math.Abs(x - (p.DoorX + 0.5f)) < 1.2f) continue;
            Put(p, x, z, f =>
            {
                uint h = p.Hash(20 + i);
                float hgt = 0.8f + (h & 0xF) / 15f * 0.6f;
                k.Block(f + new Vector3(0, hgt / 2 - 0.05f, 0), new Vector3(0.16f, hgt / 2, 0.11f), new Basis(Vector3.Up, a) * new Basis(Vector3.Forward, ((h >> 4) & 7) * 0.02f - 0.07f), K.Vary(K.StoneDark, h, 0.1f));
                k.Box(f + new Vector3(-0.12f, hgt * 0.6f, -0.12f), f + new Vector3(0.12f, hgt * 0.6f + 0.05f, 0.12f), K.Glow(new Color(0.35f, 0.6f, 0.9f)) * 0.9f);
            });
        }
        if (large) Banners(p, 2.4f, 1.0f);
    }

    private static void Candle(Place p, Vector3 f, float h)
    {
        p.K.Rod(f, f + new Vector3(0, h, 0), 0.035f, 5, new Color(0.92f, 0.88f, 0.75f));
        p.K.Cone(f + new Vector3(0, h, 0), 0.025f, 0.08f, 4, K.Glow(new Color(1f, 0.8f, 0.35f)));
    }

    private static void Lens(Place p)
    {
        Step(p);
        float top = p.RoofTop();
        if (top < 0) return;
        float cx = (p.W - 1) / 2 + 0.5f, cz = (p.D - 1) / 2 + 0.5f;
        var k = p.K;
        // A brass ring on legs holding a great crystal lens, turned to the sky.
        var c = new Vector3(cx, top + 0.5f, cz);
        for (int i = 0; i < 3; i++)
        {
            float a = Mathf.Tau * i / 3;
            k.Beam(new Vector3(cx + Mathf.Cos(a) * 0.3f, top - 0.3f, cz + Mathf.Sin(a) * 0.3f), c + new Vector3(Mathf.Cos(a) * 0.45f, 0, Mathf.Sin(a) * 0.45f), 0.05f, K.Brass);
        }
        k.Rod(c - new Vector3(0, 0, 0.06f), c + new Vector3(0, 0.1f, 0.06f), 0.5f, 12, K.Brass, K.Glow(new Color(0.55f, 0.85f, 1f)));
    }

    // --- Gatherers -----------------------------------------------------------------------------------------

    private static void Quarry(Place p)
    {
        Step(p);
        var k = p.K;
        Put(p, p.W + 0.8f, p.D * 0.5f, f => k.Heap(f, 0.6f, K.Stone, p.Hash(5), 9));
        Put(p, -0.8f, p.D * 0.5f, f => Barrow(p, f));
        Put(p, p.W - 0.6f, p.D + 0.6f, f =>
        {
            k.Box(f + new Vector3(-0.25f, 0, -0.2f), f + new Vector3(0.25f, 0.35f, 0.2f), K.StonePale);
            Pick(p, f + new Vector3(0, 0.35f, 0));
        });
    }

    private static void Pick(Place p, Vector3 at)
    {
        p.K.Beam(at, at + new Vector3(0.15f, 0.6f, 0.1f), 0.035f, K.Wood);
        var head = at + new Vector3(0.15f, 0.6f, 0.1f);
        p.K.Beam(head + new Vector3(-0.22f, -0.06f, 0), head + new Vector3(0.22f, -0.06f, 0), 0.05f, K.Iron);
    }

    /// <summary>A one-wheeled barrow, its handles toward -z.</summary>
    private static void Barrow(Place p, Vector3 f)
    {
        var k = p.K;
        k.Wheel(f + new Vector3(0, 0.18f, 0.5f), 0.18f, Vector3.Right, K.WoodDark);
        var a = f + new Vector3(-0.25f, 0.3f, -0.3f);
        var b = f + new Vector3(0.25f, 0.55f, 0.4f);
        k.Box(a, b, K.Wood);
        k.Heap(f + new Vector3(0, 0.55f, 0.05f), 0.2f, K.Stone, p.Hash(77), 4);
        k.Beam(f + new Vector3(-0.2f, 0.35f, -0.3f), f + new Vector3(-0.22f, 0.4f, -0.8f), 0.04f, K.Wood);
        k.Beam(f + new Vector3(0.2f, 0.35f, -0.3f), f + new Vector3(0.22f, 0.4f, -0.8f), 0.04f, K.Wood);
        k.Beam(f + new Vector3(-0.2f, 0.3f, -0.4f), f + new Vector3(-0.2f, 0, -0.45f), 0.04f, K.Wood);
        k.Beam(f + new Vector3(0.2f, 0.3f, -0.4f), f + new Vector3(0.2f, 0, -0.45f), 0.04f, K.Wood);
    }

    private static void Mine(Place p)
    {
        var k = p.K;
        // A timber portal round the door, a cart of ore on a short run of rails, a lamp.
        if (p.Has(p.DoorX, 0, p.D - 1))
        {
            float x0 = p.DoorX - 0.12f, x1 = p.DoorX + 1.12f, z = p.D + 0.08f;
            k.Beam(new Vector3(x0, 0, z), new Vector3(x0 + 0.04f, 2.15f, z), 0.18f, K.Bark);
            k.Beam(new Vector3(x1, 0, z), new Vector3(x1 - 0.04f, 2.15f, z), 0.18f, K.Bark);
            k.Beam(new Vector3(x0 - 0.2f, 2.2f, z), new Vector3(x1 + 0.2f, 2.2f, z), 0.2f, K.Bark);
            k.Lantern(new Vector3(x1 + 0.1f, 2.05f, z + 0.15f), 0.16f);
        }
        Put(p, p.DoorX + 0.5f, p.D + 1.0f, f =>
        {
            for (float s = -0.25f; s <= 0.26f; s += 0.5f)
                k.Box(f + new Vector3(s - 0.03f, 0, -0.9f), f + new Vector3(s + 0.03f, 0.06f, 0.9f), K.Iron);
            for (float z = -0.8f; z <= 0.81f; z += 0.4f)
                k.Box(f + new Vector3(-0.4f, 0, z - 0.06f), f + new Vector3(0.4f, 0.04f, z + 0.06f), K.WoodDark);
            var cart = f + new Vector3(0, 0.1f, 0.3f);
            k.Box(cart + new Vector3(-0.3f, 0.12f, -0.35f), cart + new Vector3(0.3f, 0.5f, 0.35f), K.Iron * 1.4f);
            k.Wheel(cart + new Vector3(-0.3f, 0.12f, -0.2f), 0.12f, Vector3.Right, K.Iron);
            k.Wheel(cart + new Vector3(0.3f, 0.12f, 0.2f), 0.12f, Vector3.Right, K.Iron);
            k.Wheel(cart + new Vector3(-0.3f, 0.12f, 0.2f), 0.12f, Vector3.Right, K.Iron);
            k.Wheel(cart + new Vector3(0.3f, 0.12f, -0.2f), 0.12f, Vector3.Right, K.Iron);
            k.Heap(cart + new Vector3(0, 0.45f, 0), 0.25f, K.Ore, p.Hash(4), 5);
        });
        Put(p, -0.7f, p.D * 0.5f, f => k.Heap(f, 0.5f, K.Ore, p.Hash(5), 8));
        Put(p, p.W + 0.7f, p.D * 0.5f, f => k.Heap(f, 0.5f, K.StoneDark, p.Hash(6), 8));
        Put(p, p.W - 0.5f, p.D + 0.4f, f => Pick(p, f));
    }

    private static void FishingHut(Place p)
    {
        Step(p);
        DoorLantern(p);
        var k = p.K;
        Put(p, -0.6f, p.D * 0.5f, f => Net(p, f, 1.5f));
        // A rack of fish drying, a basket, a little boat upturned.
        Put(p, p.W + 0.6f, p.D * 0.5f, f =>
        {
            k.Beam(f + new Vector3(0, 0, -0.6f), f + new Vector3(0, 1.1f, -0.6f), 0.06f, K.WoodDark);
            k.Beam(f + new Vector3(0, 0, 0.6f), f + new Vector3(0, 1.1f, 0.6f), 0.06f, K.WoodDark);
            k.Beam(f + new Vector3(0, 1.05f, -0.6f), f + new Vector3(0, 1.05f, 0.6f), 0.04f, K.Wood);
            for (int i = 0; i < 5; i++)
            {
                var at = f + new Vector3(0, 1.0f, -0.45f + i * 0.22f);
                k.Block(at + new Vector3(0, -0.18f, 0), new Vector3(0.03f, 0.16f, 0.06f), Basis.Identity, K.Vary(new Color(0.62f, 0.65f, 0.68f), p.Hash(i)));
                k.Cone(at + new Vector3(0, -0.36f, 0), 0.07f, 0.06f, 3, new Color(0.55f, 0.58f, 0.6f));
            }
        });
        Put(p, p.W - 0.6f, p.D + 0.4f, f => k.Rod(f, f + new Vector3(0, 0.35f, 0), 0.18f, 8, K.Straw, K.Straw * 0.7f, 0.22f));
        Put(p, 0.9f, p.D + 0.75f, f =>
        {
            var hull = f + new Vector3(0, 0.22f, 0);
            k.Block(hull, new Vector3(0.6f, 0.15f, 0.3f), Basis.Identity, K.Wood);
            k.Cone(hull + new Vector3(0.6f, -0.15f, 0), 0.3f, 0.3f, 4, K.Wood, Mathf.Pi / 4);
        });
    }

    private static void Forester(Place p)
    {
        Step(p);
        DoorLantern(p);
        var k = p.K;
        Put(p, -0.6f, p.D * 0.5f, f => k.Logs(f, 1.6f, false, 3, 0.12f, p.Hash(5)));
        // A row of saplings in pots, an axe in a chopping stump.
        for (int i = 0; i < 3; i++)
            Put(p, p.W + 0.5f, 0.6f + i * 0.6f, f =>
            {
                k.Rod(f, f + new Vector3(0, 0.25f, 0), 0.12f, 7, new Color(0.62f, 0.38f, 0.26f), new Color(0.3f, 0.22f, 0.15f), 0.15f);
                k.Beam(f + new Vector3(0, 0.25f, 0), f + new Vector3(0, 0.6f, 0), 0.03f, K.Bark);
                k.Cone(f + new Vector3(0, 0.45f, 0), 0.18f, 0.5f, 6, K.Vary(K.Leaf, p.Hash(30 + i)));
            });
        Put(p, p.W - 0.6f, p.D + 0.6f, f =>
        {
            k.Rod(f, f + new Vector3(0, 0.35f, 0), 0.25f, 7, K.Bark, K.Heartwood);
            var bite = f + new Vector3(0.05f, 0.35f, 0);
            k.Box(bite + new Vector3(-0.02f, -0.06f, -0.1f), bite + new Vector3(0.02f, 0.08f, 0.1f), K.Steel);
            k.Beam(bite + new Vector3(0, 0.05f, 0), bite + new Vector3(0.35f, 0.5f, 0.1f), 0.035f, K.Wood);
        });
    }

    private static void HuntingLodge(Place p)
    {
        Step(p);
        DoorLantern(p);
        var k = p.K;
        // Antlers over the door, a hide stretched on a frame, a rack of drying meat.
        if (p.H >= 3 && p.Has(p.DoorX, 2, p.D - 1)) Antlers(p, new Vector3(p.DoorX + 0.5f, 2.45f, p.D + 0.05f));
        else if (p.Has(p.DoorX, 1, p.D - 1)) Antlers(p, new Vector3(p.DoorX + 0.5f, 1.8f, p.D + 0.05f));
        Put(p, p.W + 0.6f, p.D * 0.5f, f =>
        {
            var a = f + new Vector3(0, 0, -0.55f);
            var b = f + new Vector3(0, 0, 0.55f);
            k.Beam(a, a + new Vector3(0, 1.3f, 0), 0.06f, K.WoodDark);
            k.Beam(b, b + new Vector3(0, 1.3f, 0), 0.06f, K.WoodDark);
            k.Beam(a + new Vector3(0, 1.25f, 0), b + new Vector3(0, 1.25f, 0), 0.05f, K.WoodDark);
            k.Beam(a + new Vector3(0, 0.25f, 0), b + new Vector3(0, 0.25f, 0), 0.05f, K.WoodDark);
            k.Sheet(a + new Vector3(0.02f, 1.15f, 0.12f), b + new Vector3(0.02f, 1.15f, -0.12f), b + new Vector3(0.02f, 0.35f, -0.18f), a + new Vector3(0.02f, 0.35f, 0.18f), K.Hide);
        });
        Put(p, -0.5f, p.D * 0.5f, f =>
        {
            k.Beam(f + new Vector3(0, 0, -0.5f), f + new Vector3(0, 1.0f, -0.5f), 0.05f, K.WoodDark);
            k.Beam(f + new Vector3(0, 0, 0.5f), f + new Vector3(0, 1.0f, 0.5f), 0.05f, K.WoodDark);
            k.Beam(f + new Vector3(0, 0.95f, -0.5f), f + new Vector3(0, 0.95f, 0.5f), 0.04f, K.Wood);
            for (int i = 0; i < 4; i++)
                k.Block(f + new Vector3(0, 0.78f, -0.35f + i * 0.23f), new Vector3(0.06f, 0.13f, 0.05f), Basis.Identity, new Color(0.55f, 0.2f, 0.15f));
        });
    }

    private static void Antlers(Place p, Vector3 c)
    {
        var k = p.K;
        k.Box(c + new Vector3(-0.18f, -0.15f, -0.05f), c + new Vector3(0.18f, 0.12f, 0.02f), K.WoodDark);
        k.Block(c + new Vector3(0, 0, 0.08f), new Vector3(0.08f, 0.09f, 0.08f), Basis.Identity, K.Bone);
        foreach (int s in new[] { -1, 1 })
        {
            var root = c + new Vector3(s * 0.08f, 0.05f, 0.1f);
            var mid = root + new Vector3(s * 0.25f, 0.25f, 0.02f);
            var tip = mid + new Vector3(s * 0.12f, 0.25f, 0);
            k.Beam(root, mid, 0.04f, K.Bone);
            k.Beam(mid, tip, 0.035f, K.Bone);
            k.Beam(mid, mid + new Vector3(-s * 0.05f, 0.2f, 0.03f), 0.03f, K.Bone);
            k.Beam(root + new Vector3(s * 0.1f, 0.12f, 0), root + new Vector3(s * 0.12f, 0.3f, 0.05f), 0.03f, K.Bone);
        }
    }

    // --- Others --------------------------------------------------------------------------------------------

    private static void ListeningPost(Place p)
    {
        var k = p.K;
        // A great horn on a post by the hut, turned to listen, and a bell to sound.
        Put(p, p.W + 0.5f, p.D * 0.5f, f =>
        {
            k.Beam(f, f + new Vector3(0, 1.6f, 0), 0.09f, K.WoodDark);
            var mouth = f + new Vector3(0.5f, 1.75f, 0);
            k.Rod(f + new Vector3(-0.1f, 1.7f, 0), mouth, 0.06f, 8, K.Brass, K.Brass, 0.32f);
            k.Rod(mouth, mouth + new Vector3(0.02f, 0, 0), 0.3f, 8, K.Brass, K.Coal);
        });
        DoorLantern(p);
    }

    private static void Hospital(Place p)
    {
        Step(p);
        DoorLantern(p);
        var k = p.K;
        // A white banner with a green herb leaf, cots in the open air, herbs drying and a basin.
        Put(p, p.DoorX - 0.6f, p.D + 0.6f, f => k.BannerPole(f, 2.2f, new Color(0.92f, 0.92f, 0.88f), new Color(0.3f, 0.6f, 0.3f)));
        for (int i = 0; i < 2; i++)
            Put(p, p.W + 0.6f, 0.9f + i * 1.3f, f =>
            {
                k.Trestle(f + new Vector3(0, 0.35f, -0.55f), f + new Vector3(0, 0.35f, 0.55f), 0.5f, new Color(0.85f, 0.82f, 0.74f));
                k.Rod(f + new Vector3(0, 0.42f, -0.5f), f + new Vector3(0, 0.42f, -0.3f), 0.1f, 6, K.Canvas);
            });
        Put(p, -0.5f, p.D * 0.5f, f =>
        {
            k.Beam(f + new Vector3(0, 0, -0.5f), f + new Vector3(0, 1.1f, -0.5f), 0.05f, K.WoodDark);
            k.Beam(f + new Vector3(0, 0, 0.5f), f + new Vector3(0, 1.1f, 0.5f), 0.05f, K.WoodDark);
            k.Beam(f + new Vector3(0, 1.05f, -0.5f), f + new Vector3(0, 1.05f, 0.5f), 0.04f, K.Rope);
            for (int i = 0; i < 4; i++) k.Cone(f + new Vector3(0, 0.75f, -0.35f + i * 0.23f), 0.08f, 0.28f, 5, K.Vary(K.Leaf, p.Hash(i)));
        });
        Put(p, p.W - 0.5f, p.D + 0.45f, f => k.Rod(f, f + new Vector3(0, 0.4f, 0), 0.14f, 8, K.Wood, new Color(0.3f, 0.42f, 0.5f), 0.2f));
    }

    private static void Market(Place p)
    {
        Step(p);
        DoorLantern(p);
        var k = p.K;
        // Stalls with striped awnings either side of the door, goods heaped on them.
        var stripes = new[] { new Color(0.85f, 0.25f, 0.2f), new Color(0.2f, 0.45f, 0.75f), new Color(0.3f, 0.6f, 0.3f) };
        int n = 0;
        foreach (float x in new[] { 0.85f, p.W - 0.85f })
        {
            var a = stripes[(int)((p.Seed >> (n * 3)) % 3)];
            int stall = n++;
            Put(p, x, p.D + 0.75f, f => Stall(p, f, a, stall));
        }
        Goods(p, p.W + 0.6f, 1.0f, 40);
        Put(p, -0.6f, 1.2f, f => Cart(p, f, p.Hash(55)));
    }

    private static void Stall(Place p, Vector3 f, Color stripe, int n)
    {
        var k = p.K;
        float w = 0.65f, dz = 0.4f;
        k.Box(f + new Vector3(-w, 0.65f, -dz), f + new Vector3(w, 0.72f, dz), K.Wood);
        k.Box(f + new Vector3(-w + 0.05f, 0, dz - 0.08f), f + new Vector3(w - 0.05f, 0.65f, dz), K.WoodDark);
        foreach (int s in new[] { -1, 1 })
        {
            k.Beam(f + new Vector3(s * (w - 0.05f), 0, dz), f + new Vector3(s * (w - 0.05f), 1.3f, dz + 0.05f), 0.06f, K.WoodDark);
            k.Beam(f + new Vector3(s * (w - 0.05f), 0, -dz), f + new Vector3(s * (w - 0.05f), 1.65f, -dz), 0.06f, K.WoodDark);
        }
        // The awning: stripes from the back posts' tops sloping down over the front with a scalloped edge.
        const int strips = 6;
        for (int i = 0; i < strips; i++)
        {
            float x0 = -w - 0.08f + i * (2 * w + 0.16f) / strips, x1 = x0 + (2 * w + 0.16f) / strips;
            var col = i % 2 == 0 ? stripe : new Color(0.93f, 0.9f, 0.82f);
            var a = f + new Vector3(x0, 1.68f, -dz - 0.05f);
            var b = f + new Vector3(x1, 1.68f, -dz - 0.05f);
            var c = f + new Vector3(x1, 1.3f, dz + 0.3f);
            var d = f + new Vector3(x0, 1.3f, dz + 0.3f);
            k.Sheet(a, b, c, d, col);
            k.Sheet(d, c, c + new Vector3(0, -0.14f, 0.01f), d + new Vector3((x1 - x0) / 2, -0.2f, 0.01f), col);
        }
        // Wares: fruit, cloth, pots.
        for (int i = 0; i < 4; i++)
        {
            uint h = p.Hash(100 + n * 10 + i);
            var at = f + new Vector3(-w + 0.25f + i * 0.33f, 0.72f, 0.02f);
            switch ((h >> 3) % 3)
            {
                case 0:
                    k.Heap(at, 0.13f, (h & 1) == 0 ? new Color(0.85f, 0.25f, 0.15f) : new Color(0.95f, 0.65f, 0.15f), h, 4);
                    break;
                case 1:
                    k.Box(at + new Vector3(-0.12f, 0, -0.15f), at + new Vector3(0.12f, 0.1f, 0.15f), K.Vary(new Color(0.55f, 0.3f, 0.6f), h, 0.3f));
                    break;
                default:
                    k.Rod(at, at + new Vector3(0, 0.18f, 0), 0.08f, 6, new Color(0.7f, 0.42f, 0.28f), new Color(0.3f, 0.2f, 0.12f), 0.05f);
                    break;
            }
        }
    }

    // --- The Orcs' -----------------------------------------------------------------------------------------

    private static void WolfLodge(Place p)
    {
        var k = p.K;
        // Skulls on poles either side of the door, a pile of bones, a hide on the wall.
        foreach (float x in new[] { p.DoorX - 0.5f, p.DoorX + 1.5f })
            Put(p, x, p.D + 0.45f, f => SkullPole(p, f, 1.6f));
        Put(p, p.W + 0.5f, p.D * 0.5f, f => Bones(p, f));
        if (p.Has(0, 1, 1))
            k.Sheet(new Vector3(-0.03f, 1.6f, 0.6f), new Vector3(-0.03f, 1.6f, 1.6f), new Vector3(-0.03f, 0.6f, 1.5f), new Vector3(-0.03f, 0.7f, 0.7f), new Color(0.45f, 0.42f, 0.4f));
    }

    private static void SkullPole(Place p, Vector3 f, float h)
    {
        var k = p.K;
        k.Beam(f, f + new Vector3(0, h, 0), 0.07f, K.Bark);
        var s = f + new Vector3(0, h, 0);
        k.Block(s + new Vector3(0, 0.08f, 0), new Vector3(0.1f, 0.09f, 0.11f), Basis.Identity, K.Bone);
        k.Box(s + new Vector3(-0.06f, 0.04f, 0.1f), s + new Vector3(-0.02f, 0.1f, 0.115f), K.Coal);
        k.Box(s + new Vector3(0.02f, 0.04f, 0.1f), s + new Vector3(0.06f, 0.1f, 0.115f), K.Coal);
        k.Beam(s + new Vector3(-0.08f, 0.14f, 0), s + new Vector3(-0.25f, 0.35f, 0.05f), 0.035f, K.Bone);
        k.Beam(s + new Vector3(0.08f, 0.14f, 0), s + new Vector3(0.25f, 0.35f, 0.05f), 0.035f, K.Bone);
    }

    private static void Bones(Place p, Vector3 f)
    {
        for (int i = 0; i < 6; i++)
        {
            uint h = p.Hash(200 + i);
            float a = (h & 0xFF) / 255f * Mathf.Tau;
            var c = f + new Vector3(((h >> 8) & 0xF) / 15f * 0.4f - 0.2f, 0.04f + i * 0.02f, ((h >> 12) & 0xF) / 15f * 0.4f - 0.2f);
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.22f;
            p.K.Rod(c - d, c + d, 0.035f, 4, K.Bone);
        }
    }

    private static void Trough(Place p)
    {
        Put(p, p.W + 0.45f, p.D * 0.5f, f =>
        {
            p.K.Box(f + new Vector3(-0.2f, 0, -0.6f), f + new Vector3(0.2f, 0.3f, 0.6f), K.Wood);
            p.K.Box(f + new Vector3(-0.15f, 0.3f, -0.55f), f + new Vector3(0.15f, 0.31f, 0.55f), new Color(0.45f, 0.35f, 0.2f));
        });
        Put(p, -0.5f, p.D * 0.5f, f => p.K.Rod(f, f + new Vector3(0, 0.5f, 0), 0.3f, 8, K.Straw, K.Straw, 0.2f));
    }

    private static void CrabPots(Place p)
    {
        for (int i = 0; i < 4; i++)
            Put(p, p.W + 0.45f, 0.4f + i * 0.5f, f =>
            {
                p.K.Rod(f, f + new Vector3(0, 0.35f, 0), 0.2f, 7, K.Straw * 0.8f, K.Coal, 0.12f);
                if (i % 2 == 0) p.K.Rod(f + new Vector3(0, 0.35f, 0), f + new Vector3(0, 0.7f, 0), 0.2f, 7, K.Straw * 0.8f, K.Coal, 0.12f);
            });
        Put(p, -0.5f, p.D * 0.5f, f => Net(p, f, 1.2f));
    }

    // --- Great works ---------------------------------------------------------------------------------------

    private static void HallOfLegends(Place p)
    {
        Step(p);
        Banners(p, 3.4f, 1.3f);
        Belfry(p, new Color(0.75f, 0.6f, 0.25f));
        var k = p.K;
        // Statues of heroes on plinths, braziers burning before them.
        foreach (float x in new[] { p.DoorX - 2.2f, p.DoorX + 3.2f })
            Put(p, x, p.D + 0.8f, f =>
            {
                k.Box(f + new Vector3(-0.35f, 0, -0.35f), f + new Vector3(0.35f, 0.5f, 0.35f), K.StonePale);
                var s = f + new Vector3(0, 0.5f, 0);
                k.Rod(s, s + new Vector3(0, 0.9f, 0), 0.22f, 6, K.Stone, K.Stone, 0.16f);
                k.Block(s + new Vector3(0, 1.05f, 0), new Vector3(0.12f, 0.14f, 0.12f), Basis.Identity, K.Stone);
                k.Beam(s + new Vector3(0.2f, 0.8f, 0), s + new Vector3(0.25f, 1.7f, 0.05f), 0.05f, K.Stone);
                k.Box(s + new Vector3(-0.32f, 0.35f, 0.1f), s + new Vector3(-0.12f, 0.85f, 0.18f), K.StoneDark);
            });
        Put(p, p.DoorX - 0.7f, p.D + 1.6f, f => k.Brazier(f));
        Put(p, p.DoorX + 1.7f, p.D + 1.6f, f => k.Brazier(f));
    }

    private static void BeastThrone(Place p)
    {
        Step(p);
        var k = p.K;
        // Great tusks arching over the door, skull poles and braziers.
        if (p.Has(p.DoorX, 0, p.D - 1))
            foreach (int s in new[] { -1, 1 })
            {
                var root = new Vector3(p.DoorX + 0.5f + s * 0.85f, 0, p.D + 0.35f);
                var mid = root + new Vector3(s * 0.15f, 1.6f, 0.35f);
                var tip = new Vector3(p.DoorX + 0.5f + s * 0.18f, 2.7f, p.D + 0.4f);
                k.Rod(root, mid, 0.16f, 7, K.Bone, K.Bone, 0.13f);
                k.Rod(mid, tip, 0.13f, 7, K.Bone, K.Bone, 0.02f);
            }
        foreach (float x in new[] { p.DoorX - 1.6f, p.DoorX + 2.6f })
            Put(p, x, p.D + 0.5f, f => SkullPole(p, f, 2.0f));
        Put(p, p.DoorX - 2.6f, p.D + 1.0f, f => k.Brazier(f));
        Put(p, p.DoorX + 3.6f, p.D + 1.0f, f => k.Brazier(f));
        Put(p, p.W + 0.6f, p.D * 0.5f, f => Bones(p, f));
        RoofFlag(p, 2.4f);
    }

    private static void MountainHall(Place p)
    {
        Step(p);
        var k = p.K;
        // Rune stones glowing either side of the door, braziers and a banner.
        foreach (float x in new[] { p.DoorX - 0.6f, p.DoorX + 1.6f })
            Put(p, x, p.D + 0.5f, f =>
            {
                k.Box(f + new Vector3(-0.28f, 0, -0.2f), f + new Vector3(0.28f, 1.6f, 0.2f), K.StoneDark);
                k.Cone(f + new Vector3(0, 1.6f, 0), 0.38f, 0.3f, 4, K.StoneDark, Mathf.Pi / 4);
                for (int i = 0; i < 3; i++)
                    k.Box(f + new Vector3(-0.1f, 0.4f + i * 0.4f, 0.2f), f + new Vector3(0.1f, 0.6f + i * 0.4f, 0.215f), K.Glow(new Color(0.95f, 0.65f, 0.25f)));
            });
        Put(p, p.DoorX - 2.0f, p.D + 1.2f, f => k.Brazier(f));
        Put(p, p.DoorX + 3.0f, p.D + 1.2f, f => k.Brazier(f));
        RoofFlag(p, 2.4f);
        Put(p, p.W + 0.7f, p.D * 0.5f, f => k.Heap(f, 0.5f, K.Gold, p.Hash(7), 7));
    }

    private static void MoonlessShrine(Place p)
    {
        Step(p);
        var k = p.K;
        // A gateway of two posts and a double lintel before the door, paper lanterns along the front.
        Put(p, p.DoorX + 0.5f, p.D + 1.4f, f =>
        {
            var red = new Color(0.62f, 0.14f, 0.12f);
            k.Rod(f + new Vector3(-0.9f, 0, 0), f + new Vector3(-0.85f, 2.4f, 0), 0.1f, 8, red);
            k.Rod(f + new Vector3(0.9f, 0, 0), f + new Vector3(0.85f, 2.4f, 0), 0.1f, 8, red);
            k.Box(f + new Vector3(-1.3f, 2.4f, -0.12f), f + new Vector3(1.3f, 2.55f, 0.12f), K.Coal);
            k.Box(f + new Vector3(-1.05f, 2.0f, -0.08f), f + new Vector3(1.05f, 2.12f, 0.08f), red);
        });
        for (int i = 0; i < 4; i++)
        {
            float x = 0.7f + i * (p.W - 1.4f) / 3f;
            if (Math.Abs(x - (p.DoorX + 0.5f)) < 0.9f) continue;
            Put(p, x, p.D + 0.4f, f =>
            {
                k.Beam(f, f + new Vector3(0, 1.3f, 0), 0.05f, K.Coal);
                k.Rod(f + new Vector3(0, 1.0f, 0), f + new Vector3(0, 1.32f, 0), 0.12f, 8, K.NightGlow(new Color(0.95f, 0.85f, 0.65f)), K.Coal, 0.12f);
            });
        }
        RoofFlag(p, 2.0f);
    }
}
