using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What a blow, a shot or a spell looks like (see <see cref="CombatSystem.Shots"/>): every hit is taken up once as an
/// effect of its own that outlasts the rules' memory of it, and drawn from then on as light, dust and flying bits.
/// Light is drawn added to what is behind it: soft glows, rings running out over the ground, the streak a thing in
/// flight leaves, four-pointed flares. Dust and smoke are soft puffs laid over it. Shafts, stones, chips and blood
/// are small solid boxes. What a unit's shot looks like comes from its type (<see cref="LookOf"/>): an arrow, a
/// crossbow bolt, a dart, a throwing star, a sling stone, a harpoon, a gob of acid, a wisp's spark, a burning arrow,
/// a druid's bolt, a shadow caster's, a mage's orb in its caster's colour, a boulder, a cannonball. Nothing here is
/// part of the game state, and the dice are the shot's own (its tick and who struck), so a replay looks the same.
/// </summary>
public partial class CombatRenderer
{
    private const string FxShaderCode = @"
shader_type spatial;
render_mode unshaded, BLEND, depth_draw_never, cull_disabled, shadows_disabled;
uniform float slice_y = 100000.0;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;
varying float v_world_y;
varying float v_size;
varying vec4 v_fx;
void vertex() {
    v_fx = INSTANCE_CUSTOM; // x: the shape (0 a soft disc, 1 a ring, 2 a streak, 3 a flare, 4 an arc, 5 a blade's sweep, 6 an arrowhead, 7 a sight, 8 a shield, 9 a billow), y: how white hot its middle is, z: the shape's own number, w: a seed
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
    v_size = length(MODEL_MATRIX[0].xyz);
}
void fragment() {
    if (v_world_y > slice_y) discard;
    vec2 p = UV * 2.0 - 1.0;
    float d = length(p);
    float a = 0.0;
    float core = 0.0;
    float tone = 1.0;
    float veil = 1.0;
    if (v_fx.x < 0.5) {
        // A soft disc: z is how fast it falls away from the middle. With a seed its edge is uneven, so a puff is not a coin.
        float f = clamp(1.0 - d, 0.0, 1.0);
        float lump = 1.0 + 0.18 * sin(atan(p.y, p.x) * 5.0 + v_fx.w * 6.283) * (1.0 - f) * step(0.001, v_fx.w);
        a = pow(clamp(f * lump, 0.0, 1.0), v_fx.z);
        core = smoothstep(0.6, 0.98, f);
    } else if (v_fx.x < 1.5) {
        // A ring: z is how much of its radius the band takes.
        float w = max(0.02, v_fx.z);
        float r = (d - (1.0 - w)) / w;
        float f = clamp(1.0 - abs(r * 2.0 - 1.0), 0.0, 1.0);
        a = f * f * (3.0 - 2.0 * f);
        core = a * a;
    } else if (v_fx.x < 2.5) {
        // A streak: bright and round at its head (UV.x = 1), thinning away to nothing at its tail.
        float along = UV.x;
        float across = clamp(1.0 - abs(p.y) / max(0.15, along), 0.0, 1.0);
        float head = clamp(1.0 - max(0.0, along - 0.86) / 0.14, 0.0, 1.0);
        a = pow(across, 1.4) * along * along * sqrt(head);
        core = smoothstep(0.55, 1.0, across) * along;
    } else if (v_fx.x < 3.5) {
        // A four-pointed flare.
        vec2 q = abs(p);
        float spikes = clamp(1.0 - (q.x * q.y * 60.0 + d), 0.0, 1.0);
        float f = clamp(1.0 - d, 0.0, 1.0);
        a = spikes * spikes + 0.5 * pow(f, 3.0);
        core = smoothstep(0.5, 0.95, f);
    } else if (v_fx.x < 4.5) {
        // An arc: the part of a ring about +x, z the band's share of its radius, w the share of a half turn it reaches
        // to each side. It thins to a point at each end.
        float w = max(0.02, v_fx.z);
        float end = clamp(1.0 - abs(atan(p.y, p.x)) / (3.14159 * max(0.02, v_fx.w)), 0.0, 1.0);
        float r = (d - (1.0 - w)) / w;
        float f = clamp(1.0 - abs(r * 2.0 - 1.0) / max(0.08, sqrt(end)), 0.0, 1.0) * step(d, 1.0);
        a = f * f * (3.0 - 2.0 * f) * smoothstep(0.0, 0.2, end);
        core = a * a;
    } else if (v_fx.x < 5.5) {
        // The sweep of a blade: a crescent about +x with a hard outer edge that fades inwards, thinning to its tips.
        // z is how wide it is at its middle (a share of the radius), w the share of a half turn it reaches to each side.
        float end = clamp(1.0 - abs(atan(p.y, p.x)) / (3.14159 * max(0.02, v_fx.w)), 0.0, 1.0);
        float wide = max(0.02, v_fx.z) * (0.12 + 0.88 * end);
        float r = (1.0 - d) / wide;
        float f = smoothstep(0.0, 0.14, r) * clamp(1.0 - r, 0.0, 1.0);
        a = pow(f, 1.2) * smoothstep(0.0, 0.1, end) * 1.6;
        core = smoothstep(0.45, 0.95, f);
    } else if (v_fx.x < 6.5) {
        // An arrowhead pointing along +x: two arms, z how thick they are.
        float k = abs(p.y) + p.x;
        float arm = clamp(1.0 - abs(k - 0.4) / max(0.05, v_fx.z), 0.0, 1.0);
        a = smoothstep(0.0, 0.6, arm) * (1.0 - smoothstep(0.62, 0.86, abs(p.y)));
        core = arm * arm;
    } else if (v_fx.x < 7.5) {
        // A sight: a ring broken at its four quarters, with a tick at each pointing in. z is the band's share of the
        // radius, w how much of each quarter is left open.
        float w = max(0.02, v_fx.z);
        float r = (d - (1.0 - w)) / w;
        float band = clamp(1.0 - abs(r * 2.0 - 1.0), 0.0, 1.0);
        float seg = abs(fract(atan(p.y, p.x) / 1.5708 + 0.5) - 0.5) * 2.0;
        float ring = band * band * (3.0 - 2.0 * band) * smoothstep(v_fx.w, v_fx.w + 0.14, seg);
        float tick = (1.0 - smoothstep(0.035, 0.08, min(abs(p.x), abs(p.y)))) * smoothstep(0.42, 0.52, d) * (1.0 - smoothstep(0.86, 0.98, d));
        a = max(ring, tick);
        core = a * a;
    } else if (v_fx.x < 8.5) {
        // A shield: flat across the top, its sides drawn in to a point below; a bright rim, a faint field and a boss.
        float hw = p.y > 0.0 ? 0.62 : 0.62 * (1.0 - pow(clamp(-p.y / 0.94, 0.0, 1.0), 1.7));
        float e = max(abs(p.x) - hw, p.y - 0.74);
        float inside = 1.0 - smoothstep(-0.03, 0.0, e);
        float rim = smoothstep(-2.6 * max(0.03, v_fx.z), -0.6 * max(0.03, v_fx.z), e);
        float boss = 1.0 - smoothstep(0.1, 0.17, length(p - vec2(0.0, 0.08)));
        a = inside * max(0.22 + 0.78 * rim, boss);
        core = inside * max(rim * rim, boss);
    } else {
        // A billow of thick dust: a full body with a lumpy edge (z is how fast it falls away from the middle, w a seed),
        // light on top and dark underneath, that thins away where it meets the ground or a wall standing in it: a body
        // this full cut off by them would be a pane of glass.
        float f = clamp(1.0 - d, 0.0, 1.0);
        float turn = atan(p.y, p.x);
        float lump = 1.0 + (0.2 * sin(turn * 5.0 + v_fx.w * 6.283) + 0.12 * sin(turn * 8.0 - v_fx.w * 17.0)) * (1.0 - f);
        a = pow(clamp(f * lump, 0.0, 1.0), v_fx.z);
        tone = 0.84 + 0.24 * smoothstep(-0.8, 0.8, p.y + 0.3 * p.x);
        float z = textureLod(depth_tex, SCREEN_UV, 0.0).r;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
        z = z * 2.0 - 1.0;
#endif
        vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, z, 1.0);
        veil = clamp((VERTEX.z - behind.z / behind.w) / (0.14 * v_size), 0.0, 1.0);
    }
    float hot = core * v_fx.y;
    ALBEDO = mix(COLOR.rgb, vec3(1.0), hot) * (1.0 + hot * GLARE) * tone;
    ALPHA = clamp(a, 0.0, 1.0) * COLOR.a * veil;
}
";

    /// <summary>Solid bits (shafts, stones, chips, blood): flat colour, each face a little lighter or darker by the way it faces, so a tumbling stone reads as a stone.</summary>
    private const string SolidShaderCode = @"
shader_type spatial;
render_mode unshaded, shadows_disabled;
uniform float slice_y = 100000.0;
varying float v_world_y;
varying float v_light;
void vertex() {
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
    vec3 n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    v_light = 0.76 + 0.24 * dot(n, normalize(vec3(0.35, 0.85, 0.4)));
}
void fragment() {
    if (v_world_y > slice_y) discard;
    ALBEDO = COLOR.rgb * v_light;
}
";

    /// <summary>What a strike is drawn as.</summary>
    private enum Missile : byte
    {
        /// <summary>A blow close up.</summary>
        Blow,
        /// <summary>A blow close up that shakes the ground round it (a stone giant's fist).</summary>
        Slam,
        /// <summary>A powder keg going up.</summary>
        Boom,
        Arrow, Bolt, Dart, Star, Pebble, Harpoon,
        /// <summary>A gob of acid.</summary>
        Glob,
        /// <summary>A wisp's spark.</summary>
        Spark,
        /// <summary>A burning arrow.</summary>
        Flame,
        /// <summary>A druid's bolt of green light and leaves.</summary>
        Leaf,
        /// <summary>A bolt of shadow.</summary>
        Shade,
        /// <summary>A spell that bursts over what is round its mark.</summary>
        Orb,
        Boulder,
        /// <summary>A cannonball.</summary>
        Ball,
        /// <summary>A gob of spider silk.</summary>
        Silk,
        /// <summary>A stone dropped through a gate's murder holes.</summary>
        Stone,
        /// <summary>A stroke of work (see <c>CombatRenderer.Work.cs</c>): no missile, what the tool knocks off what it lands on.</summary>
        Work,
        /// <summary>A lizard's tail torn off (see <c>CombatRenderer.Tails.cs</c>).</summary>
        Tail,
        /// <summary>A building finished: the dust of the last of the work settling round it.</summary>
        Raised,
        /// <summary>A healer's heal (see <c>CombatRenderer.Heals.cs</c>): light from its staff to the one healed.</summary>
        Heal,
        /// <summary>Ground that magic moves (see <c>CombatRenderer.Spells.cs</c>): the dust and the light of it.</summary>
        Terrain,
    }

    /// <summary>What an orb is made of: what its burst throws out besides light.</summary>
    private enum Stuff : byte { Light, Fire, Water, Gold, Charm, Frost }

    private readonly record struct Look(Missile Kind, Color Tint, float Size = 1f, Stuff Stuff = Stuff.Light);

    private static readonly Color Arcane = new(0.66f, 0.45f, 1f), Ember = new(1f, 0.5f, 0.14f), Frost = new(0.62f, 0.86f, 1f),
        Rune = new(1f, 0.78f, 0.28f), Marsh = new(0.25f, 0.92f, 0.74f), Charm = new(1f, 0.5f, 0.86f), Acid = new(0.56f, 1f, 0.22f),
        Leaf = new(0.5f, 1f, 0.42f), Shade = new(0.6f, 0.26f, 0.98f), WispLight = new(0.84f, 1f, 0.66f), Blight = new(0.72f, 0.36f, 0.92f);
    private static readonly Color Shaft = new(0.6f, 0.47f, 0.33f), Steel = new(0.8f, 0.82f, 0.86f), Iron = new(0.2f, 0.2f, 0.22f),
        Rock = new(0.5f, 0.47f, 0.43f), RockDark = new(0.35f, 0.32f, 0.29f), BloodRed = new(0.62f, 0.04f, 0.04f), BloodDark = new(0.38f, 0.02f, 0.03f),
        DustTan = new(0.74f, 0.68f, 0.58f), Soot = new(0.24f, 0.22f, 0.21f), Powder = new(0.9f, 0.88f, 0.84f), Hot = new(1f, 0.93f, 0.7f), Night = new(0.05f, 0.02f, 0.1f),
        LeafGreen = new(0.3f, 0.62f, 0.2f), AcidGreen = new(0.45f, 0.8f, 0.15f);

    /// <summary>How fast flying bits fall (metres a second, a second).</summary>
    private const float Gravity = 8.5f;
    /// <summary>How far over the ground at its middle a ring or a pool of light lies (metres): clear of the ground's swell across it.</summary>
    private const float Lift = 0.045f;

    /// <summary>The look of each unit type's strikes, by its place in the content; the Orcs' mages throw fire.</summary>
    private Look[] _looks = Array.Empty<Look>();

    /// <summary>
    /// What a strike of a unit of type <paramref name="def"/> owned by <paramref name="owner"/> is drawn as.
    /// </summary>
    private Look LookOf(UnitDef def, int owner)
    {
        if (_looks.Length == 0)
        {
            _looks = new Look[_sim.Content.Units.Count];
            for (int k = 0; k < _looks.Length; k++) _looks[k] = LookOf(_sim.Content.Units[k]);
        }
        var look = _looks[def.Index];
        // The same spell in another people's hands: the Orcs' shamans throw fire.
        if (look.Kind == Missile.Orb && look.Stuff == Stuff.Light && def.Faction == null && owner >= 0 && _sim.FactionOf(owner).Id == "orcs")
            return look with { Tint = Ember, Stuff = Stuff.Fire };
        return look;
    }

    private static Look LookOf(UnitDef def)
    {
        if (def.Keg != null) return new Look(Missile.Boom, Ember, 1.25f);
        if (!def.IsRanged)
        {
            if (def.Splash <= Fix64.Zero) return new Look(Missile.Blow, Blow);
            return new Look(Missile.Slam, def.Id == "blight_horror" ? Blight : DustTan, def.Id == "blight_horror" ? 0.85f : 1f);
        }
        switch (def.Id)
        {
            case "crossbowman" or "raven_crossbow": return new Look(Missile.Bolt, Steel);
            case "blowpiper": return new Look(Missile.Dart, Acid);
            case "shuriken_thrower": return new Look(Missile.Star, Steel);
            case "goblin_slinger": return new Look(Missile.Pebble, Rock);
            case "merfolk_harpooner": return new Look(Missile.Harpoon, Frost);
            case "spitter": return new Look(Missile.Glob, Acid);
            case "wisp": return new Look(Missile.Spark, WispLight);
            case "druid": return new Look(Missile.Leaf, Leaf);
            case "shadow_caster": return new Look(Missile.Shade, Shade);
            case "seer": return new Look(Missile.Orb, Frost, 0.9f, Stuff.Frost);
            case "runesmith": return new Look(Missile.Orb, Rune, 0.95f, Stuff.Gold);
            case "marsh_shaman": return new Look(Missile.Orb, Marsh, 0.9f, Stuff.Water);
            case "enchanter": return new Look(Missile.Orb, Charm, 1f, Stuff.Charm);
            case "archmage": return new Look(Missile.Orb, Arcane, 1.25f);
            case "battle_mage": return new Look(Missile.Orb, Arcane, 1.1f);
            case "ogre_hurler": return new Look(Missile.Boulder, Rock, 0.7f);
        }
        if (def.Splash > Fix64.Zero)
        {
            if (def.Lobs) return def.Sails ? new Look(Missile.Ball, Ember, 1f) : new Look(Missile.Boulder, Rock, 1f);
            return new Look(Missile.Orb, Arcane);
        }
        if (def.Ignites) return new Look(Missile.Flame, Ember);
        if (def.Role == UnitRole.Caster) return new Look(Missile.Leaf, Arcane);
        return new Look(Missile.Arrow, Arrow);
    }

    /// <summary>
    /// Ticks a shot is drawn in flight before it lands: an arrow's, a spell's or a boulder's (<paramref name="splash"/>), none
    /// for a blow close up. What the struck do (flinch, block, fall) waits that long, so it happens as the thing arrives.
    /// </summary>
    public static float Flight(bool ranged, bool splash) => !ranged ? 0f : splash ? BlastTicks : ArrowTicks;

    /// <summary>A hit as it is drawn: the rules' record of it and what was worked out when it was taken up.</summary>
    private struct Fx
    {
        public Shot Shot;
        public Look Look;
        /// <summary>Where it starts and where it lands (metres), and the ground under where it lands.</summary>
        public Vector3 From, To;
        public float Ground;
        /// <summary>The level (blocks) of the ground it lands on.</summary>
        public int Level;
        /// <summary>Ticks it flies, ticks it is drawn in all, how high its path rises (metres), and how far its burst reaches (metres).</summary>
        public float Flight, Life, Arc, Radius;
        public uint Seed;
        /// <summary>It wounded a unit; that unit bleeds; it killed it; it struck no unit but a building.</summary>
        public bool Hit, Bleeds, Kill, Wall;
        /// <summary>The match time (ticks) it began at: a hit's own tick, or the moment between two ticks that a worker's stroke landed.</summary>
        public double Born;
        /// <summary>A stroke of work: what it landed on, the two colours of what flies off it, and the way that flies (level, length 1).</summary>
        public Matter Matter;
        public Color Chip, Dark;
        public Vector3 Way;
        /// <summary>A stroke at a standing tree: how far over the stroke its crown begins (metres; none if 0), and the colour of its leaves.</summary>
        public float Crown;
        public Color Leafy;
        /// <summary>A stroke on something hard enough to strike a spark from. A building finished: half its size (metres) along x and z, in <see cref="Way"/>.</summary>
        public bool Sparks;
        /// <summary>
        /// A blow in close stopped on the way (see <c>UnitRenderer.Meetings.cs</c>): how, where the weapons met (metres),
        /// and whether nothing is to be seen of it. <see cref="Sparks"/> says whether steel met steel there.
        /// </summary>
        public MeetKind Met;
        public Vector3 MeetAt;
        public bool Quiet;
        /// <summary>A heal that left the healed whole again.</summary>
        public bool Whole;
        /// <summary>Ground that magic moves: the shift it is the dust and the light of.</summary>
        public SpellRenderer.Shift? Spell;
    }

    /// <summary>A batch of the light or the dust: instances with a colour and four numbers of their own for the shader.</summary>
    private sealed class FxBatch
    {
        private const int Floats = 20; // 12 transform + 4 colour + 4 of its own
        public required MultiMesh Mesh;
        public float[] Buffer = Array.Empty<float>();
        public int Count;

        public void Add(Vector3 bx, Vector3 by, Vector3 bz, Vector3 o, Color c, float shape, float hot, float amount, float seed)
        {
            if (Mesh.InstanceCount < Count + 1)
            {
                int cap = Math.Max(64, Mesh.InstanceCount * 2);
                Mesh.InstanceCount = cap;
                var grown = new float[cap * Floats];
                Array.Copy(Buffer, grown, Math.Min(Buffer.Length, grown.Length));
                Buffer = grown;
            }
            int k = Count++ * Floats;
            var b = Buffer;
            b[k + 0] = bx.X; b[k + 1] = by.X; b[k + 2] = bz.X; b[k + 3] = o.X;
            b[k + 4] = bx.Y; b[k + 5] = by.Y; b[k + 6] = bz.Y; b[k + 7] = o.Y;
            b[k + 8] = bx.Z; b[k + 9] = by.Z; b[k + 10] = bz.Z; b[k + 11] = o.Z;
            b[k + 12] = c.R; b[k + 13] = c.G; b[k + 14] = c.B; b[k + 15] = c.A;
            b[k + 16] = shape; b[k + 17] = hot; b[k + 18] = amount; b[k + 19] = seed;
        }

        public void Upload()
        {
            if (Mesh.InstanceCount > 0) RenderingServer.MultimeshSetBuffer(Mesh.GetRid(), Buffer);
            Mesh.VisibleInstanceCount = Count;
        }
    }

    private const float Disc = 0f, Band = 1f, Line = 2f, Flare = 3f, Bow = 4f, Blade = 5f, Arrowhead = 6f, Sight = 7f, Shield = 8f, Thick = 9f;
    private const int FlashLights = 4;

    private readonly List<Fx> _fx = new();
    private long _fxSeen = -1, _fxTick = -1;
    private FxBatch _lights = null!, _puffs = null!;
    private ShaderMaterial _lightMaterial = null!, _puffMaterial = null!, _solidMaterial = null!;
    private readonly List<OmniLight3D> _lamps = new();
    private readonly List<(Vector3 P, Color C, float Energy, float Range)> _flashes = new();
    private UnitRenderer? _units;
    private Vector3 _right, _up, _back, _eye;
    /// <summary>For the effect being drawn: how much of it is left as it goes (1, then down to 0 over its last ticks), and how many of its bits are drawn (1 for all).</summary>
    private float _fade = 1f, _detail = 1f;
    private float _time;
    /// <summary>How far the frame being drawn is from the last tick to the next (0..1).</summary>
    private float _alpha;

    private long _taken;
    private int _pieces, _lit;
    private double _fxMs;
    private int _fxFrames;
    private readonly System.Diagnostics.Stopwatch _fxWatch = new();

    /// <summary>
    /// For <c>print</c> and the benchmark: the hits taken up as effects so far, those still being drawn, the pieces
    /// of light, dust and solid bits drawn for them last frame, the flashes lighting the ground, and the average
    /// time a frame's effects take to work out.
    /// </summary>
    public string Describe() =>
        $"effects={_taken} effects_alive={_fx.Count} effect_pieces={_pieces} effect_lights={_lit} effects_ms={(_fxFrames == 0 ? 0 : _fxMs / _fxFrames):F3} " +
        $"work_strokes={_strokes} work_kinds={WorkKinds()} raised={_raised} heals={_heals} heal_gathered={_gathered} spell_effects={_spellFx} " +
        $"mana_casts={_spells?.Casts.Found ?? 0} casts_drawn={_castsDrawn} " +
        $"held_arrows={_held[(int)Detail.DetailedUnits.Shaft.Arrow]} held_bolts={_held[(int)Detail.DetailedUnits.Shaft.Bolt]} " +
        $"held_darts={_held[(int)Detail.DetailedUnits.Shaft.Dart]} bowstrings={_held[(int)Detail.DetailedUnits.Shaft.String]} " +
        TreeCuts.Describe() + " " + DescribeCombos() + " " + DescribeTeamwork() + " " + DescribeCharges() + " " + TrollLooks + " " + DescribeCollapses() + " " + DescribeBossFalls();

    /// <summary>Lets the effects ask where a unit's staff or blade is as drawn (see <see cref="UnitRenderer.WeaponTip"/>).</summary>
    public void Follow(UnitRenderer units) => _units = units;

    /// <summary>Cuts everything drawn here away above <paramref name="y"/> (the slice view).</summary>
    public void SetSlice(float y)
    {
        _material.SetShaderParameter("slice_y", y);
        _lightMaterial.SetShaderParameter("slice_y", y);
        _puffMaterial.SetShaderParameter("slice_y", y);
        _solidMaterial.SetShaderParameter("slice_y", y);
    }

    private void InitEffects(Aabb worldBox)
    {
        _lightMaterial = new ShaderMaterial { Shader = new Shader { Code = FxShaderCode.Replace("BLEND", "blend_add").Replace("GLARE", "0.7") }, RenderPriority = 2 };
        _puffMaterial = new ShaderMaterial { Shader = new Shader { Code = FxShaderCode.Replace("BLEND", "blend_mix").Replace("GLARE", "0.0") }, RenderPriority = 1 };
        _solidMaterial = new ShaderMaterial { Shader = new Shader { Code = SolidShaderCode } };
        FxBatch Make(ShaderMaterial material)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = FxQuad() };
            AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = material, CustomAabb = worldBox, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            return new FxBatch { Mesh = mm };
        }
        _puffs = Make(_puffMaterial);
        _lights = Make(_lightMaterial);
        for (int k = 0; k < FlashLights; k++)
        {
            var lamp = new OmniLight3D { ShadowEnabled = false, OmniAttenuation = 1.4f, Visible = false };
            AddChild(lamp);
            _lamps.Add(lamp);
        }
    }

    /// <summary>A 1 by 1 square in the XY plane with its corners numbered for the shader (UV 0 to 1 along x and y).</summary>
    private static ArrayMesh FxQuad()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetColor(Colors.White);
        st.SetNormal(Vector3.Back);
        void V(float x, float y)
        {
            st.SetUV(new Vector2(x + 0.5f, y + 0.5f));
            st.AddVertex(new Vector3(x, y, 0));
        }
        V(-0.5f, -0.5f); V(0.5f, -0.5f); V(0.5f, 0.5f);
        V(-0.5f, -0.5f); V(0.5f, 0.5f); V(-0.5f, 0.5f);
        return st.Commit();
    }

    // ---- taking the rules' hits up ----

    /// <summary>Takes up the hits that have landed since last frame.</summary>
    private void TakeShots()
    {
        long tick = _sim.Tick;
        if (tick < _fxTick)
        {
            // Wound back (a replay): nothing of what was in the air is.
            _fx.Clear();
            _fxSeen = -1;
            _eventsSeen = 0;
            _healsSeen = -1;
        }
        _fxTick = tick;
        var shots = _sim.Combat.Shots;
        for (int k = 0; k < shots.Count; k++)
            if (shots[k].Tick > _fxSeen)
            {
                _fx.Add(Make(shots[k], k));
                _taken++;
            }
        if (shots.Count > 0) _fxSeen = Math.Max(_fxSeen, shots[^1].Tick);
    }

    private static uint Mix(uint h)
    {
        h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
        return h;
    }

    /// <summary>A number from 0 up to 1 that is always the same for <paramref name="seed"/> and <paramref name="k"/>.</summary>
    private static float Rand(uint seed, int k) => (Mix(seed + (uint)k * 0x9E3779B9u) & 0xFFFFFF) / 16777216f;

    private static Vector3 Flatly(Vector3 v) => new(v.X, 0f, v.Z);

    private static Vector3 Flat(Vector3 v)
    {
        v.Y = 0;
        return v.LengthSquared() > 1e-8f ? v.Normalized() : Vector3.Forward;
    }

    private static Color With(Color c, float a) => new(c.R, c.G, c.B, Math.Clamp(a, 0f, 1f));

    private Fx Make(in Shot shot, int k)
    {
        var s = shot;
        float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        var fx = new Fx { Shot = s, Born = s.Tick, Seed = Mix((uint)s.Tick * 2654435761u ^ (uint)s.Attacker * 40503u ^ (uint)k * 977u) };

        // Who struck: still standing, or among this tick's dead (a keg bomber goes up with its keg).
        UnitDef? by = null;
        int owner = -1;
        int a = s.Attacker > 0 ? u.IndexOf(s.Attacker) : -1;
        if (a >= 0) (by, owner) = (defs[u.Def[a]], u.Owner[a]);
        else if (s.Attacker > 0)
            foreach (var d in _sim.Combat.Deaths)
                if (d.Id == s.Attacker) (by, owner) = (defs[d.Def], d.Owner);
        fx.Look = s.Dropped ? new Look(Missile.Stone, Stone)
            : s.Web ? new Look(Missile.Silk, Silk)
            : by != null ? LookOf(by, owner)
            : !s.Ranged ? new Look(Missile.Blow, Blow)
            : s.Splash ? new Look(Missile.Orb, Arcane) : new Look(Missile.Arrow, Arrow);
        // A shot's look goes by how the rules sent it, whatever its unit's type says.
        if (!s.Dropped && !s.Web && s.Ranged != (fx.Look.Kind > Missile.Boom))
            fx.Look = !s.Ranged ? new Look(s.Splash ? Missile.Slam : Missile.Blow, s.Splash ? DustTan : Blow) : new Look(Missile.Arrow, Arrow);

        // A hunter's arrow: the rules have the deer dead of it and no more; it goes into its side.
        if (s.Target == 0 && s.Ranged && by is { Role: UnitRole.Worker })
            foreach (var d in _sim.Combat.Deaths)
                if (d.Killer == s.Attacker && d.Tick == s.Tick) s = s with { Target = d.Id, Part = BodyPart.Torso, Damage = 1 };
        fx.Shot = s;

        // Who was struck.
        int t = s.Target > 0 ? u.IndexOf(s.Target) : -1;
        UnitDef? struck = t >= 0 ? defs[u.Def[t]] : null;
        if (s.Target > 0)
            foreach (var d in _sim.Combat.Deaths)
                if (d.Id == s.Target && d.Tick == s.Tick)
                {
                    struck ??= defs[d.Def];
                    fx.Kill = d.Killer == s.Attacker;
                }
        fx.Hit = s.Target > 0 && s.Part != null && s.Damage > 0 && !s.Blocked;
        fx.Bleeds = struck?.Bleeds ?? true;
        // Stopped on a weapon or a shield: it draws no blood, and what is seen is where the two met.
        if (_units != null && _units.MeetingOf(s) is { Stopped: true } met)
        {
            (fx.Met, fx.MeetAt, fx.Sparks, fx.Quiet) = (met.Kind, met.Point, met.Sparks, met.Quiet);
            fx.Hit = false;
        }

        // (Where the two are drawn: one may have stepped aside to make room, UnitRenderer.Elbow.cs. A blast keeps to where the rules land it.)
        var off = s.Target > 0 && !s.Splash ? UnitRenderer.ShiftFor(s.Target) : Vector3.Zero;
        float tx = s.ToX.ToFloat() + off.X, tz = s.ToZ.ToFloat() + off.Z;
        float part = s.Part switch { BodyPart.Head => 1.65f, BodyPart.Legs => 0.55f, BodyPart.Arms => 1.2f, _ => 1.1f };
        fx.Level = s.ToY;
        fx.Ground = GroundAt(tx * bs, tz * bs, s.ToY);
        var to = new Vector3(tx, s.ToY + (s.Target > 0 ? part : 1f), tz) * bs;
        var from = new Vector3(s.FromX.ToFloat(), s.FromY + 1.3f, s.FromZ.ToFloat()) * bs;
        if (a >= 0) from += Flatly(UnitRenderer.ShiftFor(s.Attacker)) * bs;
        var kind = fx.Look.Kind;
        if (s.Target == 0 && !s.Dropped)
        {
            // No unit: a building's wall, or a miss into the ground beside its mark.
            fx.Wall = OnBuilding(tx, tz);
            if (!fx.Wall && s.Ranged) to.Y = fx.Ground + (kind is Missile.Orb or Missile.Boulder or Missile.Ball or Missile.Glob ? 0.2f * bs : 0f);
        }
        if (s.Ranged && !s.Dropped)
        {
            var way = Flat(to - from);
            if (by is { Sails: true, Lobs: true })
            {
                // A ship's gun: from its mouth over the bow, the way the ship lies.
                var (ahead, up) = UnitModels.BombardMouth;
                var bow = UnitRenderer.Facing(s.Attacker, out var facing) ? facing : way;
                from = _units != null && _units.WeaponTip(s.Attacker, out var mouth) ? mouth : new Vector3(s.FromX.ToFloat(), s.FromY + up, s.FromZ.ToFloat()) * bs + bow * (ahead * bs);
            }
            // The gun or the crossbow on the deck of a smaller one.
            else if (by is { IsBoat: true } && _units != null && _units.WeaponTip(s.Attacker, out var bore)) from = bore;
            // A catapult's stone: out of the cup, over the bar its arm slams up against.
            else if (by is { Machine: true, Lobs: true } && _units != null && _units.WeaponTip(s.Attacker, out var cup)) from = cup;
            else if (by is { Machine: true }) from += new Vector3(0, 0.9f * bs, 0) + way * 0.5f * bs;
            else if (kind is Missile.Orb or Missile.Leaf or Missile.Shade && _units != null && _units.WeaponTip(s.Attacker, out var tip)) from = tip;
            // A hunter's arrow: off the string, over its bow hand.
            else if (kind == Missile.Arrow && by is { Role: UnitRole.Worker } && _units != null && _units.WeaponTip(s.Attacker, out var bowHand)) from = bowHand;
            else from += way * 0.4f * bs;
        }
        (fx.From, fx.To) = (from, to);

        float reach = from.DistanceTo(to);
        fx.Flight = s.Dropped ? DropTicks : Flight(s.Ranged, s.Splash);
        fx.Arc = by is { Lobs: true } ? 0.22f * reach : kind switch { Missile.Orb => 0.05f, Missile.Spark => 0.02f, Missile.Shade => 0.03f, _ => 0.08f } * reach;
        fx.Radius = (by != null && by.Splash > Fix64.Zero ? by.Splash.ToFloat() : 1.5f) * bs;
        fx.Life = fx.Flight + kind switch
        {
            Missile.Blow => fx.Hit ? 30f : fx.Met != MeetKind.Through ? 16f : 8f,
            Missile.Slam => 34f,
            Missile.Boom or Missile.Ball => 50f,
            Missile.Orb => 26f,
            Missile.Boulder => 34f,
            Missile.Stone => 24f,
            Missile.Leaf => 26f,
            Missile.Silk => 14f,
            Missile.Glob => 22f,
            Missile.Spark or Missile.Shade => 12f,
            _ => 30f,
        };
        return fx;
    }

    /// <summary>
    /// The height (metres) of the ground of <paramref name="level"/> as drawn at (x, z) (metres), a hair over it: the
    /// smoothed ground swells and sinks a little about where the rules have it, and a mark laid flat has to lie on it.
    /// </summary>
    private static float GroundAt(float x, float z, int level)
    {
        float bs = ChunkMesher.BlockSize;
        float lift = ChunkRenderer.LowPoly ? LowPolyMesher.SwellAt(x / bs, z / bs) : ChunkRenderer.GroundDrop(x / bs, level, z / bs);
        return (level + lift) * bs + 0.025f;
    }

    /// <summary>Whether a building stands at (x, z) or right beside it (a hit on a building lands on its edge).</summary>
    private bool OnBuilding(float x, float z)
    {
        var b = _sim.Buildings;
        int x0 = Mathf.FloorToInt(x - 0.05f), x1 = Mathf.FloorToInt(x + 0.05f), z0 = Mathf.FloorToInt(z - 0.05f), z1 = Mathf.FloorToInt(z + 0.05f);
        return b.AtColumn(x0, z0) != null || b.AtColumn(x1, z0) != null || b.AtColumn(x0, z1) != null || b.AtColumn(x1, z1) != null;
    }

    // ---- the frame ----

    /// <summary>Draws every effect alive as it is now, <paramref name="alpha"/> of the way to the next tick.</summary>
    private void DrawEffects(float alpha)
    {
        _fxWatch.Restart();
        var cam = _camera.GlobalTransform;
        (_right, _up, _back, _eye) = (cam.Basis.X.Normalized(), cam.Basis.Y.Normalized(), cam.Basis.Z.Normalized(), cam.Origin);
        _lights.Count = _puffs.Count = 0;
        _flashes.Clear();
        _alpha = alpha;
        TakeShots();
        TakeWork();
        TakeHeals();
        TakeSpells();
        TakeTails(); // lizards' tails torn off (CombatRenderer.Tails.cs)
        double now = _sim.Tick - 1 + (double)alpha;
        // The match's own clock (an hour of it, round and round): what flickers stands still while the game does.
        _time = (float)(now / Simulation.TicksPerSecond % 3600.0);
        // A big fight: fewer bits to each hit, so the whole stays light to draw.
        float busy = Math.Clamp(120f / Math.Max(1, _fx.Count), 0.3f, 1f);
        // Those over are dropped and the rest kept in the order they came, so which puff lies over which never changes.
        int kept = 0;
        for (int k = 0; k < _fx.Count; k++)
        {
            var fx = _fx[k];
            float age = (float)(now - fx.Born);
            if (age >= fx.Life || age < -1f) continue;
            _fx[kept++] = fx;
            var s = fx.Shot;
            if (!_fog.Sees(s.FromX.FloorToInt(), s.FromZ.FloorToInt()) && !_fog.Sees(s.ToX.FloorToInt(), s.ToZ.FloorToInt())) continue;
            _fade = Math.Clamp((fx.Life - age) / 6f, 0f, 1f);
            _detail = busy * (_eye.DistanceSquaredTo(fx.To) > 45f * 45f ? 0.5f : 1f);
            DrawFx(in fx, Math.Max(0f, age));
        }
        _fx.RemoveRange(kept, _fx.Count - kept);
        DrawCharges();
        DrawCasts(now); // mana spells cast at a stroke, from the gesture to the last spark (CombatRenderer.Casts.cs)
        DrawLoaded();
        DrawPowers(); // faction powers coming down and landing (CombatRenderer.Powers.cs)
        DrawGrandSpells(); // grand spells channelled, landing and working (CombatRenderer.GrandSpells.cs)
        DrawTrolls(now); // firebrands, seared trolls, trolls' wounds closing and the bridge's toll changing hands (CombatRenderer.Trolls.cs)
        DrawReserves(); // armies' reserves going round the enemy and falling on them (CombatRenderer.Reserve.cs)
        DrawCovens(); // witch covens brewing, their curses landing and lying on towns, the hexed (CombatRenderer.Coven.cs)
        DrawColossi(); // colossi coming and toppling (CombatRenderer.Colossi.cs)
        DrawBossFalls(alpha); // bosses brought down: shock, dust, debris, what they are made of (CombatRenderer.BossFalls.cs)
        DrawGargoyles(); // gargoyles cracking awake and turning to stone (CombatRenderer.Gargoyles.cs)
        DrawBasilisks(); // basilisks staring, the stone creeping over those caught, statues freed and crumbling (CombatRenderer.Basilisks.cs)
        DrawTalons(); // harpies snatching soldiers up, shot so they let go, and the falls landing (CombatRenderer.Talons.cs)
        DrawDuels(); // hero duels: challenges, the ring, parries, the finishing move (CombatRenderer.Duels.cs)
        DrawBossMoves(); // bosses' warning rings, their moves landing, and a boss cracked open (CombatRenderer.Bosses.cs)
        DrawThrows(); // the boulders and the fire their moves throw (CombatRenderer.Throws.cs)
        DrawOozes(); // the steam and fire off an ooze burning away (CombatRenderer.Oozes.cs)
        DrawDowns(); // the dust of those knocked off their feet (CombatRenderer.Downs.cs)
        DrawAils(); // and of those something ails (CombatRenderer.Ails.cs)
        DrawChores(); // what soldiers do between fights: torches, linen, doors kicked in, ruins gone over (CombatRenderer.Chores.cs)
        DrawPanic(); // and of those running for their lives (CombatRenderer.Panic.cs)
        DrawAmbush(); // leaves and dirt thrown up by those leaping out of an ambush (CombatRenderer.Ambush.cs)
        DrawHive(); // the hive bursting out of the ground and out of its shells (CombatRenderer.Hive.cs)
        DrawArrivals(); // the dead and the trees that wake climbing out of the ground, the light up one that evolves (CombatRenderer.Arrivals.cs)
        DrawRooting(); // the roots of treants that stand their ground (CombatRenderer.Rooting.cs)
        DrawSnares(); // the silk, the roots and the sand that have hold of someone (CombatRenderer.Snares.cs)
        DrawBurns(); // the flames on those on fire, their smoke and light (CombatRenderer.Burns.cs)
        DrawGalleries(); // mines under walls: spoil, fire and smoke (CombatRenderer.Galleries.cs)
        DrawBurrows(); // the dust of burrowers digging, ploughing and bursting up (CombatRenderer.Burrows.cs)
        DrawRelicPowers(); // hero relics' quakes, wards, war horns and shrouds (CombatRenderer.Relics.cs)
        DrawTeamwork(now); // soldiers teaming up on combo moves: cover, checks, pincers, finishers (CombatRenderer.Teamwork.cs)
        DrawCombos(now); // elemental combos: lightning in the water, the frozen, shattering, steam (CombatRenderer.Reactions.cs)
        _collapseCost.Begin();
        DrawCollapses(now); // buildings coming down: dust, debris, fire and smoke (CombatRenderer.Collapse.cs)
        _collapseCost.End();
        _lights.Upload();
        _puffs.Upload();
        _pieces = _lights.Count + _puffs.Count + _shots.Count;

        // The brightest few flashes light the ground and the units round them.
        _lit = 0;
        for (int k = 0; k < _lamps.Count; k++)
        {
            int best = -1;
            for (int j = 0; j < _flashes.Count; j++)
                if (best < 0 || _flashes[j].Energy > _flashes[best].Energy) best = j;
            var lamp = _lamps[k];
            if (best < 0 || _flashes[best].Energy < 0.05f)
            {
                lamp.Visible = false;
                continue;
            }
            var f = _flashes[best];
            _flashes[best] = f with { Energy = 0f };
            (lamp.Visible, lamp.Position, lamp.LightColor, lamp.LightEnergy, lamp.OmniRange) = (true, f.P, f.C, f.Energy, f.Range);
            _lit++;
        }
        _fxMs += _fxWatch.Elapsed.TotalMilliseconds;
        _fxFrames++;
    }

    /// <summary>How many of <paramref name="n"/> bits are drawn for the effect in hand.</summary>
    private int N(int n) => Math.Max(1, (int)(n * _detail + 0.5f));

    // ---- what light, dust and solid bits are made of ----

    /// <summary>
    /// A soft glow <paramref name="radius"/> metres across its half, facing the camera: its middle white hot by
    /// <paramref name="hot"/>. Light added to a bright day washes out to white, so a glow that is to keep its colour
    /// has a <paramref name="body"/>: its colour laid over what is behind it first, that much of it.
    /// </summary>
    private void Glow(Vector3 p, float radius, Color c, float hot = 0.6f, float falloff = 2f, float body = 0f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        if (body > 0f) _puffs.Add(_right * (2 * radius), _up * (2 * radius), _back, p, With(c, c.A * body), Disc, 0f, falloff, 0f);
        _lights.Add(_right * (2 * radius), _up * (2 * radius), _back, p, c, Disc, hot, falloff, 0f);
    }

    /// <summary>A glow lying flat on the ground.</summary>
    private void Pool(Vector3 p, float radius, Color c, float hot = 0.2f, float falloff = 1.6f, float body = 0.6f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        if (body > 0f) _puffs.Add(Vector3.Right * (2 * radius), Vector3.Back * (2 * radius), Vector3.Up, p, With(c, c.A * body), Disc, 0f, falloff, 0f);
        _lights.Add(Vector3.Right * (2 * radius), Vector3.Back * (2 * radius), Vector3.Up, p, c, Disc, hot, falloff, 0f);
    }

    /// <summary>A four-pointed flare facing the camera, turned by <paramref name="turn"/> radians.</summary>
    private void Glint(Vector3 p, float radius, Color c, float turn = 0f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        float cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
        _lights.Add((_right * cs + _up * sn) * (2 * radius), (_up * cs - _right * sn) * (2 * radius), _back, p, c, Flare, 1f, 0f, 0f);
    }

    /// <summary>A ring of light flat on the ground, <paramref name="band"/> of its radius wide.</summary>
    private void Ring(Vector3 p, float radius, Color c, float band = 0.2f, float hot = 0.5f, float body = 0.7f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        if (body > 0f) _puffs.Add(Vector3.Right * (2 * radius), Vector3.Back * (2 * radius), Vector3.Up, p, With(c, c.A * body), Band, 0f, band, 0f);
        _lights.Add(Vector3.Right * (2 * radius), Vector3.Back * (2 * radius), Vector3.Up, p, c, Band, hot, band, 0f);
    }

    /// <summary>A ring of light facing the camera.</summary>
    private void Halo(Vector3 p, float radius, Color c, float band = 0.2f, float hot = 0.5f, float body = 0.7f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        if (body > 0f) _puffs.Add(_right * (2 * radius), _up * (2 * radius), _back, p, With(c, c.A * body), Band, 0f, band, 0f);
        _lights.Add(_right * (2 * radius), _up * (2 * radius), _back, p, c, Band, hot, band, 0f);
    }

    /// <summary>
    /// An arc of light flat on the ground: the part of a ring of that radius about p that lies towards
    /// <paramref name="towards"/> (level, length 1), reaching <paramref name="half"/> of a half turn to each side and
    /// thinning to a point at each end.
    /// </summary>
    private void GroundArc(Vector3 p, Vector3 towards, float radius, Color c, float half = 0.33f, float band = 0.2f, float hot = 0.5f, float body = 0.6f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        var side = towards.Cross(Vector3.Up) * (2 * radius);
        if (body > 0f) _puffs.Add(towards * (2 * radius), side, Vector3.Up, p, With(c, c.A * body), Bow, 0f, band, half);
        _lights.Add(towards * (2 * radius), side, Vector3.Up, p, c, Bow, hot, band, half);
    }

    /// <summary>
    /// The sweep a blade leaves, facing the camera: a crescent of that radius about p, its middle <paramref name="turn"/>
    /// radians round from the camera's right, reaching <paramref name="half"/> of a half turn to each side.
    /// </summary>
    private void Sweep(Vector3 p, float radius, float turn, Color c, float half = 0.3f, float wide = 0.34f, float hot = 0.8f, float body = 0.35f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        float cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
        Vector3 bx = (_right * cs + _up * sn) * (2 * radius), by = (_up * cs - _right * sn) * (2 * radius);
        if (body > 0f) _puffs.Add(bx, by, _back, p, With(c, c.A * body), Blade, 0f, wide, half);
        _lights.Add(bx, by, _back, p, c, Blade, hot, wide, half);
    }

    /// <summary>An arrowhead of light flat on the ground at p, pointing along <paramref name="dir"/> (level, length 1).</summary>
    private void Arrowmark(Vector3 p, Vector3 dir, float size, Color c, float thick = 0.22f, float hot = 0.5f, float body = 0.6f)
    {
        if (c.A <= 0.004f || size <= 0f) return;
        var side = dir.Cross(Vector3.Up) * (2 * size);
        if (body > 0f) _puffs.Add(dir * (2 * size), side, Vector3.Up, p, With(c, c.A * body), Arrowhead, 0f, thick, 0f);
        _lights.Add(dir * (2 * size), side, Vector3.Up, p, c, Arrowhead, hot, thick, 0f);
    }

    /// <summary>
    /// A sight flat on the ground: a ring broken at its quarters with a tick at each pointing in, turned by
    /// <paramref name="turn"/> radians, <paramref name="open"/> of each quarter left open.
    /// </summary>
    private void Reticle(Vector3 p, float radius, float turn, Color c, float band = 0.16f, float open = 0.3f, float hot = 0.5f, float body = 0.65f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        float cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
        Vector3 bx = new Vector3(cs, 0, sn) * (2 * radius), by = new Vector3(-sn, 0, cs) * (2 * radius);
        if (body > 0f) _puffs.Add(bx, by, Vector3.Up, p, With(c, c.A * body), Sight, 0f, band, open);
        _lights.Add(bx, by, Vector3.Up, p, c, Sight, hot, band, open);
    }

    /// <summary>A shield of light facing the camera, <paramref name="size"/> metres across its half.</summary>
    private void Emblem(Vector3 p, float size, Color c, float rim = 0.07f, float hot = 0.6f, float body = 0.5f)
    {
        if (c.A <= 0.004f || size <= 0f) return;
        if (body > 0f) _puffs.Add(_right * (2 * size), _up * (2 * size), _back, p, With(c, c.A * body), Shield, 0f, rim, 0f);
        _lights.Add(_right * (2 * size), _up * (2 * size), _back, p, c, Shield, hot, rim, 0f);
    }

    /// <summary>A streak of light from <paramref name="tail"/> to <paramref name="head"/>, turned to face the camera as far as it can.</summary>
    private void Streak(Vector3 tail, Vector3 head, float width, Color c, float hot = 0.6f, float body = 0f)
    {
        if (body > 0f) StreakOn(_puffs, tail, head, width, With(c, c.A * body), 0f);
        StreakOn(_lights, tail, head, width, c, hot);
    }

    private void StreakOn(FxBatch batch, Vector3 tail, Vector3 head, float width, Color c, float hot)
    {
        var along = head - tail;
        if (c.A <= 0.004f || along.LengthSquared() < 1e-8f) return;
        var mid = (head + tail) * 0.5f;
        var side = along.Cross(_eye - mid);
        side = side.LengthSquared() > 1e-10f ? side.Normalized() : _up;
        batch.Add(along, side * width, along.Cross(side).Normalized(), mid, c, Line, hot, 0f, 0f);
    }

    /// <summary>A soft puff of dust or smoke facing the camera.</summary>
    private void Puff(Vector3 p, float radius, Color c, float seed = 0f, float falloff = 1.3f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        _puffs.Add(_right * (2 * radius), _up * (2 * radius), _back, p, c, Disc, 0f, falloff, 1f + seed);
    }

    /// <summary>
    /// A billow of thick dust facing the camera: a full, lumpy body, light on top and dark underneath, that thins away
    /// where it meets the ground or a wall (the dust of a great building coming down, which a soft puff is too thin for).
    /// </summary>
    private void Billow(Vector3 p, float radius, Color c, float seed = 0f, float full = 0.6f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        _puffs.Add(_right * (2 * radius), _up * (2 * radius), _back, p, c, Thick, 0f, full, 1f + seed);
    }

    /// <summary>A splash of something wet lying on the ground: a filled spot with an uneven edge.</summary>
    private void Splat(Vector3 p, float radius, Color c, float seed)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        _puffs.Add(Vector3.Right * (2 * radius), Vector3.Back * (2 * radius), Vector3.Up, p, c, Disc, 0f, 0.35f, 1f + seed);
    }

    /// <summary>
    /// A ring of dust flat on the ground: a little over it, more the wider it is, since the smoothed ground swells
    /// and sinks under a wide ring and where it rose through one the ring would be cut off along the ground's facets.
    /// </summary>
    private void DustRing(Vector3 p, float radius, Color c, float band = 0.3f)
    {
        if (c.A <= 0.004f || radius <= 0f) return;
        p.Y += Math.Min(0.04f * radius, 0.16f);
        _puffs.Add(Vector3.Right * (2 * radius), Vector3.Back * (2 * radius), Vector3.Up, p, c, Band, 0f, band, 0f);
    }

    /// <summary>A flash that lights what is round it for a moment.</summary>
    private void Lamp(Vector3 p, Color c, float energy, float range)
    {
        if (energy > 0.05f) _flashes.Add((p, c, energy, range));
    }

    /// <summary>
    /// A box of the given size turned <paramref name="angle"/> radians about an axis picked by <paramref name="seed"/>:
    /// a cube, or (<paramref name="thin"/> under 1) a splinter that much as thick as a cube and as much longer.
    /// </summary>
    private void Tumble(Vector3 p, float size, Color c, float angle, uint seed, float thin = 1f)
    {
        var axis = new Vector3(Rand(seed, 91) - 0.5f, Rand(seed, 92) - 0.5f, Rand(seed, 93) - 0.5f);
        var b = new Basis(axis.LengthSquared() > 1e-4f ? axis.Normalized() : Vector3.Up, angle);
        _shots.Add(b.X * (size * (2f - thin)), b.Y * (size * thin), b.Z * (size * thin), p, c);
    }

    /// <summary>A shaft with a head and a tail, <paramref name="length"/> blocks long, its middle at p, flying along d.</summary>
    private void Shafted(Vector3 p, Vector3 d, float length, float thick, Color shaft, Color head, Color tail)
    {
        float bs = ChunkMesher.BlockSize;
        // Drawn stout enough to be seen from up where a battle is watched; close by, no bigger than it was in the hand.
        float far = Mathf.SmoothStep(7f, 18f, _eye.DistanceTo(p));
        (length, thick) = (length * Mathf.Lerp(0.72f, 1f, far), thick * Mathf.Lerp(0.62f, 1f, far));
        Stick(p, d, length * bs, thick * bs, shaft);
        Stick(p + d * (length * 0.5f * bs), d, 0.2f * bs, thick * 1.8f * bs, head);
        if (tail.A > 0f) Stick(p - d * (length * 0.4f * bs), d, 0.24f * bs, thick * 2.2f * bs, tail);
    }

    /// <summary>
    /// Drops of blood (or of anything: <paramref name="wet"/>, <paramref name="dark"/>) thrown from p on along
    /// <paramref name="dir"/> and up, <paramref name="t"/> seconds ago: each a streak of itself in the air, then a
    /// small splash where it came down.
    /// </summary>
    private void Droplets(Vector3 p, Vector3 dir, float t, uint seed, int n, float speed, float size, in Fx fx, Color wet, Color dark)
    {
        var side = dir.Cross(Vector3.Up);
        float h = Math.Max(0.02f, p.Y - fx.Ground);
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(seed, k * 5 + 1), r1 = Rand(seed, k * 5 + 2), r2 = Rand(seed, k * 5 + 3), r3 = Rand(seed, k * 5 + 4);
            var v = dir * (speed * (0.15f + 0.9f * r0 * r0)) + side * (speed * (r1 - 0.5f) * 0.8f) + Vector3.Up * (speed * (0.2f + 1.0f * r2));
            float land = (v.Y + Mathf.Sqrt(v.Y * v.Y + 2f * Gravity * h)) / Gravity;
            float sz = size * (0.6f + 0.8f * r3);
            if (t < land)
            {
                var q = p + v * t;
                q.Y -= 0.5f * Gravity * t * t;
                var vel = v;
                vel.Y -= Gravity * t;
                Stick(q, vel, sz * (1.2f + vel.Length() * 0.9f), sz, r3 > 0.45f ? wet : dark);
            }
            else
            {
                var q = p + v * land;
                q.Y = GroundAt(q.X, q.Z, fx.Level);
                // Spreading a little as it soaks in, then fading.
                Splat(q, sz * (1.3f + 1.1f * Math.Min(1f, (t - land) * 6f)), With(dark, 0.92f * Math.Min(1f, _fade * 1.6f)), r1);
            }
        }
    }

    /// <summary>
    /// Chips thrown from p <paramref name="t"/> seconds ago, tumbling, that lie where they come down: on along
    /// <paramref name="dir"/>, or (<paramref name="round"/>) out all round.
    /// </summary>
    private void Chips(Vector3 p, Vector3 dir, float t, uint seed, int n, float speed, float size, in Fx fx, Color a, Color b, bool round = false, float thin = 1f)
    {
        var side = dir.Cross(Vector3.Up);
        float h = Math.Max(0.02f, p.Y - fx.Ground);
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(seed, k * 5 + 11), r1 = Rand(seed, k * 5 + 12), r2 = Rand(seed, k * 5 + 13), r3 = Rand(seed, k * 5 + 14);
            Vector3 v;
            if (round)
            {
                float turn = (k + r1) * MathF.Tau / n;
                v = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * (speed * (0.3f + 0.7f * r0)) + Vector3.Up * (speed * (0.45f + 0.8f * r2));
            }
            else v = dir * (speed * (0.15f + 0.8f * r0)) + side * (speed * (r1 - 0.5f) * 1.2f) + Vector3.Up * (speed * (0.35f + 0.9f * r2));
            float sz = size * (0.6f + 0.9f * r3);
            float land = (v.Y + Mathf.Sqrt(v.Y * v.Y + 2f * Gravity * h)) / Gravity;
            var c = r3 > 0.5f ? a : b;
            if (t < land)
            {
                var q = p + v * t;
                q.Y -= 0.5f * Gravity * t * t;
                Tumble(q, sz, c, t * (9f + 10f * r1), seed + (uint)k, thin);
            }
            else
            {
                // A short skid, then still.
                float skid = Math.Min(t - land, 0.25f);
                var q = p + v * land + new Vector3(v.X, 0, v.Z) * (skid * (1f - skid * 2f));
                q.Y = GroundAt(q.X, q.Z, fx.Level) + sz * 0.4f * thin;
                Tumble(q, sz * _fade, c, land * (9f + 10f * r1), seed + (uint)k, thin);
            }
        }
    }

    /// <summary>Sparks of light thrown out all round from p <paramref name="t"/> seconds ago, slowing as they go.</summary>
    private void Shards(Vector3 p, float t, uint seed, int n, float speed, float width, Color c, float life, float fall = 3f, bool up = true)
    {
        if (t >= life) return;
        float left = 1f - t / life;
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(seed, k * 3 + 31), r1 = Rand(seed, k * 3 + 32), r2 = Rand(seed, k * 3 + 33);
            float turn = (k + r0) * MathF.Tau / n, rise = up ? 0.1f + 0.9f * r1 : r1 * 2f - 1f;
            var d = new Vector3(Mathf.Cos(turn) * Mathf.Sqrt(1f - rise * rise * 0.8f), rise, Mathf.Sin(turn) * Mathf.Sqrt(1f - rise * rise * 0.8f));
            float sp = speed * (0.45f + 0.75f * r2);
            // Slowing: the way it has gone by t, and a moment before.
            Vector3 At(float s) => p + d * (sp * (1f - Mathf.Exp(-3.2f * s)) / 3.2f) - Vector3.Up * (0.5f * fall * s * s);
            Streak(At(Math.Max(0f, t - 0.045f)), At(t), width, With(c, c.A * left), 0.8f);
        }
    }

    /// <summary>Motes of light drifting up from round p, twinkling out.</summary>
    private void Motes(Vector3 p, float t, uint seed, int n, float spread, float size, Color c, float life, float rise = 0.55f)
    {
        if (t >= life) return;
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(seed, k * 4 + 51), r1 = Rand(seed, k * 4 + 52), r2 = Rand(seed, k * 4 + 53), r3 = Rand(seed, k * 4 + 54);
            float own = life * (0.55f + 0.45f * r3);
            if (t >= own) continue;
            float turn = r0 * MathF.Tau, far = spread * Mathf.Sqrt(r1);
            var q = p + new Vector3(Mathf.Cos(turn) * far, rise * t * (0.6f + 0.8f * r2), Mathf.Sin(turn) * far)
                + new Vector3(Mathf.Sin(t * 5f + r0 * 9f), 0, Mathf.Cos(t * 4f + r1 * 9f)) * (0.04f * t);
            float f = 1f - t / own, twinkle = 0.65f + 0.35f * Mathf.Sin(t * 22f + r2 * 12f);
            Glow(q, size * (0.6f + 0.6f * r2), With(c, c.A * f * twinkle), 0.9f, 1.6f);
        }
    }
}
