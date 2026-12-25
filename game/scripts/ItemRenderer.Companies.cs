using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The mercenary companies' camps (see <see cref="MercenarySystem"/>), where the player has seen them: three tents in the
/// company's colour round a fire, a rack of spears and a tall banner of its colour flying from a pole, with its name and
/// what it asks floating over it ("The Iron Ravens: 150 gold", "hired by Orcs", "mourning their captain"). While the company
/// is at its camp its captain and soldiers stand round the fire (as many as it has: the ring thins as it loses men and fills
/// as the camp takes them in again), drawn from their own models in the company's colour.
/// </summary>
public partial class ItemRenderer
{
    private sealed class MercCamp
    {
        public required Node3D Root;
        public required MeshInstance3D Flag;
        public required OmniLight3D Glow;
        public required MeshInstance3D Fire;
        public required Label3D Label;
        public readonly List<MeshInstance3D> Figures = new();
        public int Shown = -1;
    }

    private readonly List<MercCamp> _mercCamps = new();
    private static readonly Dictionary<string, ArrayMesh> FigureMeshes = new();
    private static Shader? _figureShader;

    /// <summary>The company's colour.</summary>
    public static Color CompanyColour(MercCompany c) => Color.FromHtml(c.Def.Colour);

    private void DrawCompanies()
    {
        float s = ChunkMesher.BlockSize;
        var mercs = _sim.Mercs;
        for (int k = 0; k < mercs.Companies.Count; k++)
        {
            var co = mercs.Companies[k];
            if (k == _mercCamps.Count) _mercCamps.Add(MakeMercCamp(co));
            var camp = _mercCamps[k];
            bool shown = co.Y * s <= _sliceY && _fog.HasSeen(co.X, co.Z);
            camp.Root.Visible = shown;
            if (!shown) continue;
            camp.Root.Position = new Vector3((co.X + 0.5f) * s, co.Y * s, (co.Z + 0.5f) * s);
            float flicker = 0.85f + 0.15f * MathF.Sin(_time * 11f + k) * MathF.Sin(_time * 7.3f);
            camp.Fire.Scale = new Vector3(1f, flicker, 1f);
            camp.Glow.LightEnergy = 2.4f * flicker;
            // The banner stirs in the wind.
            camp.Flag.Rotation = new Vector3(0, 0.25f * MathF.Sin(_time * 1.7f + k), 0.06f * MathF.Sin(_time * 2.9f + k));
            camp.Label.Text = Caption(co);
            // At the camp: the captain (unless mourning) and the soldiers it has, standing round the fire.
            int at = co.State == CompanyState.Camped ? co.AtCamp + 1 : co.State == CompanyState.Broken ? co.AtCamp : 0;
            if (at != camp.Shown) Muster(camp, co, at);
        }
    }

    /// <summary>What floats over the camp: its name, and what it asks or where it is.</summary>
    private string Caption(MercCompany co)
    {
        string name = Capital(co.Def.Name);
        int me = PlayerControl.LocalPlayer;
        return co.State switch
        {
            CompanyState.Camped => $"{name}\n{co.Def.Fee} gold for {co.Def.ContractTicks / Simulation.TicksPerSecond / 60f:0.#} min",
            CompanyState.Hired when co.Holder == me => $"{name}\nfighting for you, {_sim.Mercs.SecondsLeft(co)}s left",
            CompanyState.Hired => $"{name}\nhired by {$"player {co.Holder + 1}"}" + (_sim.Mercs.PriceFor(me, co) is > 0 and var p ? $", buy away for {p} gold" : ""),
            CompanyState.Leaving => $"{name}\non the way home",
            CompanyState.Raiding => $"{name}\nraiding {(co.Holder == me ? "you" : $"player {co.Holder + 1}")}",
            _ => $"{name}\nmourning their captain",
        };
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private MercCamp MakeMercCamp(MercCompany co)
    {
        float s = ChunkMesher.BlockSize;
        var colour = CompanyColour(co);
        var root = new Node3D();
        AddChild(root);
        // Three tents round the fire, in the company's colour, the middle one bigger (the captain's), each standing
        // taller than the soldiers round the fire, its door, a dark flap, toward the fire and a ridge pole along the top.
        var wood = new Color(0.42f, 0.3f, 0.18f);
        void Tent(Vector3 at, float size, float turn, Color c)
        {
            float w = 2.4f * size * s, h = 2.2f * size * s, d = 3f * size * s;
            var tent = new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(w, h, d) },
                MaterialOverride = Matte(c),
                Position = at + new Vector3(0, h / 2, 0),
                Rotation = new Vector3(0, turn, 0),
            };
            root.AddChild(tent);
            tent.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(0.42f * w, 0.55f * h, 0.06f * s) },
                MaterialOverride = Matte(c.Darkened(0.65f)),
                Position = new Vector3(0, -0.225f * h, d / 2 + 0.03f * s),
            });
            Box(tent, new Vector3(0.1f * s, 0.1f * s, d + 0.5f * s), new Vector3(0, h / 2 + 0.02f * s, 0), wood.Darkened(0.2f));
            foreach (float end in new[] { -1f, 1f })
                Box(tent, new Vector3(0.1f * s, h + 0.3f * s, 0.1f * s), new Vector3(0, 0.15f * s, end * (d / 2 + 0.2f * s)), wood);
        }
        Tent(new Vector3(0, 0, -5.4f * s), 1.3f, 0f, colour);
        Tent(new Vector3(-5.2f * s, 0, -1.7f * s), 1f, 1.1f, colour.Darkened(0.2f));
        Tent(new Vector3(5.2f * s, 0, -1.7f * s), 1f, -1.1f, colour.Lightened(0.15f));
        // A ring of stones and the fire.
        for (int k = 0; k < 6; k++)
        {
            float a = k * MathF.Tau / 6;
            Box(root, new Vector3(0.3f * s, 0.2f * s, 0.3f * s), new Vector3(0.55f * s * MathF.Cos(a), 0.1f * s, 0.55f * s * MathF.Sin(a)), new Color(0.5f, 0.5f, 0.48f));
        }
        var fire = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.6f * s, 0.45f * s, 0.6f * s) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.55f, 0.15f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.45f, 0.1f),
                EmissionEnergyMultiplier = 2.5f,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(0, 0.22f * s, 0),
        };
        root.AddChild(fire);
        var glow = new OmniLight3D { OmniRange = 7f * s, LightEnergy = 2.4f, LightColor = new Color(1f, 0.6f, 0.3f), ShadowEnabled = false, Position = new Vector3(0, 0.9f * s, 0) };
        root.AddChild(glow);
        // A rack of spears and a pair of shields in the company's colour beside the captain's tent.
        Box(root, new Vector3(2.2f * s, 0.12f * s, 0.12f * s), new Vector3(-2.6f * s, 1.1f * s, -3.4f * s), wood);
        for (int k = 0; k < 4; k++)
            Box(root, new Vector3(0.08f * s, 2.6f * s, 0.08f * s), new Vector3((-3.4f + 0.5f * k) * s, 1.3f * s, -3.3f * s), wood, new Vector3(0.12f, 0, 0));
        Box(root, new Vector3(0.9f * s, 0.9f * s, 0.12f * s), new Vector3(2.4f * s, 0.5f * s, -3.6f * s), colour, new Vector3(-0.3f, 0, 0));
        Box(root, new Vector3(0.9f * s, 0.9f * s, 0.12f * s), new Vector3(3.3f * s, 0.5f * s, -3.5f * s), colour.Darkened(0.25f), new Vector3(-0.3f, 0.2f, 0));
        // The banner: a tall pole, a cross-bar, and the flag hanging from it in the company's colour with a pale border.
        Box(root, new Vector3(0.16f * s, 7f * s, 0.16f * s), new Vector3(2.5f * s, 3.5f * s, -5f * s), wood.Darkened(0.2f));
        var flagRoot = new Node3D { Position = new Vector3(2.5f * s, 6.8f * s, -5f * s) };
        root.AddChild(flagRoot);
        var flag = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.9f * s, 2.6f * s, 0.06f * s) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = colour, Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
            Position = new Vector3(1f * s, -1.3f * s, 0),
        };
        flagRoot.AddChild(flag);
        Box(flag, new Vector3(2f * s, 0.18f * s, 0.08f * s), new Vector3(0, -1.25f * s, 0), colour.Lightened(0.55f));
        Box(flag, new Vector3(0.6f * s, 0.6f * s, 0.08f * s), new Vector3(0, 0.2f * s, 0), colour.Lightened(0.55f), new Vector3(0, 0, MathF.PI / 4));
        Box(flagRoot, new Vector3(2.1f * s, 0.12f * s, 0.12f * s), new Vector3(1f * s, 0, 0), wood);
        var label = new Label3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            PixelSize = 0.009f * s,
            FontSize = 44,
            OutlineSize = 12,
            NoDepthTest = true,
            Modulate = colour.Lightened(0.45f),
            Position = new Vector3(0, 8.6f * s, -2f * s),
        };
        root.AddChild(label);
        return new MercCamp { Root = root, Flag = flag, Glow = glow, Fire = fire, Label = label };
    }

    // The company as it stands at the camp: the captain (unless mourning) and the soldiers it has, in a ring round the fire.
    private void Muster(MercCamp camp, MercCompany co, int count)
    {
        foreach (var f in camp.Figures) f.QueueFree();
        camp.Figures.Clear();
        camp.Shown = count;
        var models = new List<string>();
        if (co.State == CompanyState.Camped) models.Add(co.Def.Leader.Model);
        for (int k = 0; k < co.Def.Troops.Length; k++)
            for (int n = 0; n < co.StrengthOf(k); n++) models.Add(co.Def.Troops[k].Unit.Model);
        float s = ChunkMesher.BlockSize;
        var colour = CompanyColour(co);
        _figureShader ??= new Shader
        {
            Code = """
                shader_type spatial;
                uniform vec3 team : source_color;
                void fragment() {
                    ALBEDO = COLOR.a < 0.5 ? team * COLOR.r : COLOR.rgb;
                    ROUGHNESS = 0.9;
                }
                """,
        };
        var material = new ShaderMaterial { Shader = _figureShader };
        material.SetShaderParameter("team", colour);
        for (int k = 0; k < models.Count; k++)
        {
            if (!FigureMeshes.TryGetValue(models[k], out var mesh)) FigureMeshes[models[k]] = mesh = UnitModels.Build(models[k]);
            // The captain stands before the big tent; the rest in a ring, facing the fire.
            float a = k == 0 && co.State == CompanyState.Camped ? MathF.PI * 1.5f : MathF.PI * 1.5f + (k + 0.5f) * MathF.Tau / (models.Count + 1);
            float r = (k == 0 && co.State == CompanyState.Camped ? 2.2f : 2.9f) * s;
            var at = new Vector3(r * MathF.Cos(a), 0, r * MathF.Sin(a));
            var fig = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = at };
            camp.Root.AddChild(fig);
            fig.LookAt(camp.Root.GlobalPosition + new Vector3(0, 0, 0), Vector3.Up, useModelFront: true);
            camp.Figures.Add(fig);
        }
    }
}
