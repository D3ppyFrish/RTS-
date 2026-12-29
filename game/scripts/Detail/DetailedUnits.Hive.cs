using System;
using Godot;

namespace Rts.Game.Detail;

// What the Deepfolk's own do that no one else does. They burst up out of the ground (the core's UnitStore.BurstLeft): flung
// out of the hole with their legs wide and their front ones reaching, down in a crouch, and reared up with their jaws
// open. And they molt (UnitStore.Molting): one backs up a step, sets its feet and strains until its shell splits down the
// back; heave by heave it works its new body, soft and pale, up out of the old one, wrenches its legs free and steps out in
// front of it, and stands there trembling while it fills out. The shell it leaves is a figure of its own (Motion.Shell):
// the same model, dry and hollow with a slit down its back, rocking as the one inside it heaves, knocked back as that kicks
// free, and in the end crumbling to nothing. What is where and when is UnitRenderer.Hive.cs's say, the earth and the
// scraps of shell CombatRenderer.Hive.cs's.
public partial class DetailedUnits
{
    /// <summary>
    /// How far through a molt (0..1) one has set its feet, its shell splits, it begins to wrench its legs free, it stands
    /// before the empty shell, and it has the last of its strength back.
    /// </summary>
    public const float MoltSet = 0.05f, MoltSplit = 0.17f, MoltFree = 0.64f, MoltOut = 0.73f, MoltDone = 0.93f;
    /// <summary>The heaves it takes to get out.</summary>
    private const int MoltHeaves = 6;

    /// <summary>How long (seconds) one flung out of the ground is in the air, and takes over it in all.</summary>
    public const float SprungAir = 0.58f, SprungSeconds = 1.7f;

    /// <summary>For scripted tests: the crawlers drawn leaping out of the ground, the heaves made inside a splitting shell, and the most empty shells drawn in one frame.</summary>
    private int _leapsDrawn, _moltHeaves, _shells, _shellsNow;
    public string DescribeHive() => $"hive_leaps={_leapsDrawn} molt_heaves={_moltHeaves} shells_most={_shells}";

    /// <summary>Whether <paramref name="model"/> has the bones to climb out of its own shell.</summary>
    public bool Sheds(string model) => RigOf(model)?.Crawler != null;

    /// <summary>How far (metres) behind it one drawn as <paramref name="model"/> leaves its shell.</summary>
    public float ShedRoom(string model) => RigOf(model)?.Crawler is { } c ? 1.15f * Math.Max(c.HalfWidth, 0.5f * c.LegLength) + 0.35f * c.Middle.Y : 0f;

    /// <summary>How far back (of <see cref="ShedRoom"/>, 0..1) one stands <paramref name="p"/> (0..1) through its molt: a step back, and forward again out of its shell.</summary>
    public static float MoltBack(float p) => Ease(Seg(p, 0f, MoltSet)) * (1f - Ease(Seg(p, MoltFree, MoltOut)));

    /// <summary>How hard it heaves (0..1) <paramref name="p"/> through its molt, how far out of the shell it is (0..1), and which heave this is.</summary>
    private static (float Pull, float Out, int Heave) Shedding(float p)
    {
        if (p <= MoltSplit) return (0f, 0f, 0);
        if (p >= MoltFree) return (0f, 1f, MoltHeaves);
        float at = Seg(p, MoltSplit, MoltFree) * MoltHeaves;
        int n = Math.Min((int)at, MoltHeaves - 1);
        float u = at - n, pull = Ease(Seg(u, 0.1f, 0.42f)) * (1f - Ease(Seg(u, 0.62f, 0.9f)));
        // Each heave wins a little more than it keeps.
        return (pull, Math.Min(1f, (n + Ease(Seg(u, 0.12f, 0.5f))) / MoltHeaves * 0.94f + 0.06f * pull), n);
    }

    /// <summary>The pose of one that bursts up out of the ground, <see cref="Motion.Sprung"/> seconds ago, over what it is doing.</summary>
    private static void SpringCrawler(Crawler c, in Motion m, float time, int id, ref CrawlerPose j, ref Feel feel)
    {
        float t = m.Sprung;
        if (t <= 0f || t >= SprungSeconds) return;
        float air = t < SprungAir ? 1f : 0f, u = Math.Min(1f, t / SprungAir);
        if (air > 0f)
        {
            (feel.Legs, feel.LegsDamp, feel.Body, feel.Head, feel.Arms) = (40f, 0.8f, 34f, 26f, 20f);
            float side = Chance(id, 71) - 0.5f;
            j.Pitch = Mix(-0.85f, 0.42f, Ease(u));
            j.Roll = 0.5f * side * MathF.Sin(MathF.PI * u);
            j.Sway = 0.5f * side * (1f - u);
            j.Spread = 0.4f + 0.9f * MathF.Sin(MathF.PI * u);
            j.FrontLift = 0.75f * (1f - Ease(Seg(u, 0.55f, 1f)));
            j.FrontReach = 0.55f;
            j.HeadPitch = -0.35f;
            j.AbdomenPitch = Mix(-0.45f, 0.3f, u);
            (j.ClawLiftL, j.ClawLiftR, j.ClawSwingL, j.ClawSwingR) = (0.8f, 0.8f, 0.5f, 0.5f);
            return;
        }
        // Down on all its feet, its body sinking between them, and up again.
        float after = t - SprungAir, squash = MathF.Exp(-after * 7f) * MathF.Cos(after * 9f);
        j.Y -= 0.42f * c.Middle.Y * Math.Max(0f, squash);
        j.Spread += 0.9f * Math.Max(0f, squash);
        j.AbdomenPitch += 0.35f * squash;
        // Reared, jaws wide, if there is nobody to go for yet.
        float rear = Ease(Seg(after, 0.18f, 0.36f)) * (1f - Ease(Seg(after, 0.75f, 1.05f))) * (1f - Math.Clamp(m.Fight + m.Stride, 0f, 1f));
        if (rear > 0f)
        {
            float shake = MathF.Sin(time * 31f + id);
            j.Pitch = Mix(j.Pitch, -0.42f, rear);
            j.FrontLift = Mix(j.FrontLift, 0.9f + 0.1f * shake, rear);
            j.FrontReach = Mix(j.FrontReach, 0.2f, rear);
            j.HeadPitch = Mix(j.HeadPitch, -0.25f + 0.08f * shake, rear);
            j.AbdomenPitch = Mix(j.AbdomenPitch, -0.25f, rear);
        }
        (feel.Body, feel.BodyDamp) = (26f, 0.6f);
    }

    /// <summary>How high (metres) one is off the ground <paramref name="t"/> seconds after it burst out of it: from under it, up, and down on its feet.</summary>
    private static float SprungHeight(Crawler c, float t)
    {
        if (t <= 0f || t >= SprungAir) return 0f;
        float u = t / SprungAir, tall = c.Middle.Y + c.Back;
        return (0.35f + 1.5f * tall) * 4f * u * (1f - u) - 1.1f * tall * MathF.Pow(1f - u, 5f);
    }

    /// <summary>The pose of one that is getting out of its shell (<see cref="Motion.Molt"/>), over standing still.</summary>
    private static void MoltCrawler(Crawler c, in Motion m, float time, int id, ref CrawlerPose j, ref Feel feel)
    {
        float p = m.Molt, tall = c.Middle.Y + c.Back;
        var (pull, free, _) = Shedding(p);
        float strain = Ease(Seg(p, MoltSet * 0.7f, MoltSplit)) * (1f - Ease(Seg(p, MoltOut, MoltDone)));
        float tremble = MathF.Sin(time * 37f + id * 1.3f);
        float inside = Seg(p, MoltSplit, MoltSplit + 0.004f) * (1f - Ease(Seg(p, MoltFree + 0.01f, MoltOut)));
        if (p < MoltSplit)
        {
            // Feet set wide, body down, its abdomen pumping harder and harder and all of it shaking.
            float pump = MathF.Sin(MathF.Tau * (2.2f * time + 0.3f * id) );
            j.Spread += 0.75f * strain;
            j.Y -= 0.22f * c.Middle.Y * strain;
            j.AbdomenPitch += (0.18f + 0.26f * pump) * strain;
            j.HeadPitch += 0.35f * strain;
            j.HeadYaw *= 1f - strain;
            j.Pitch += (0.05f * pump + 0.018f * tremble) * strain;
            j.Roll += 0.03f * tremble * strain;
            return;
        }
        if (inside > 0f)
        {
            // Its legs still down in the old ones: it is drawn up out of the slit in its back, head and shoulders first,
            // writhing from side to side against it, sinking back a little between one heave and the next.
            float writhe = MathF.Sin(time * 5.2f + id), slow = MathF.Sin(time * 1.9f + id * 0.7f);
            j.Loose = Mix(j.Loose, 1f, inside);
            j.Curl = Mix(j.Curl, 0.95f - 0.4f * free, inside);
            j.Spread = 0f;
            j.FrontLift = j.FrontReach = 0f;
            j.X = 0.05f * c.HalfWidth * writhe * inside * (0.4f + pull);
            j.Y = Mix(j.Y, Mix(-0.10f, 0.92f, free) * tall, inside);
            j.Z = Mix(j.Z, (0.14f * free + 0.05f * pull) * tall, inside);
            j.Pitch = Mix(j.Pitch, -0.62f * MathF.Sin(MathF.PI * Math.Min(1f, 0.12f + 0.75f * free)) - 0.16f * pull, inside);
            j.Sway = (0.20f * writhe * (0.35f + pull) + 0.08f * slow) * inside;
            j.Roll = (0.12f * MathF.Cos(time * 5.2f + id) * (0.35f + pull) + 0.02f * tremble * pull) * inside;
            j.HeadPitch = Mix(j.HeadPitch, 0.5f - 0.75f * free - 0.35f * pull, inside);
            j.HeadYaw = 0.28f * slow * inside;
            j.AbdomenPitch = Mix(j.AbdomenPitch, -0.55f + 0.45f * free + 0.15f * pull, inside);
            j.AbdomenYaw = -0.25f * writhe * inside * (0.3f + pull);
            (feel.Body, feel.BodyDamp, feel.Head, feel.Legs) = (15f, 0.8f, 11f, 20f);
        }
        if (p <= MoltFree) return;
        // Out: its new legs too soft to hold it yet, splayed, shaking, taking its weight little by little.
        float weak = Ease(Seg(p, MoltFree, MoltOut)) * (1f - Ease(Seg(p, MoltOut, MoltDone)));
        j.Spread += 1.0f * weak;
        j.Y -= 0.30f * c.Middle.Y * weak;
        j.Roll += 0.035f * tremble * weak;
        j.Pitch += 0.02f * MathF.Sin(time * 29f + id) * weak;
        j.HeadPitch += 0.3f * weak;
        // It pumps itself up to fill its new shell.
        j.AbdomenPitch += 0.2f * MathF.Sin(MathF.Tau * 1.5f * time + id) * weak;
        // First one front leg and then the other lifted and tried.
        float step = Seg(p, MoltOut + 0.03f, MoltDone);
        if (step is > 0f and < 1f)
        {
            float lift = MathF.Max(0f, MathF.Sin(MathF.Tau * 2f * step));
            float other = MathF.Max(0f, -MathF.Sin(MathF.Tau * 2f * step));
            j.RaiseL += 0.35f * lift;
            j.RaiseR += 0.35f * other;
        }
        // And shakes the last of it off.
        float shed = MathF.Sin(MathF.PI * Seg(p, MoltDone, 1f));
        if (shed > 0f)
        {
            j.Roll += 0.24f * shed * MathF.Sin(time * 34f + id);
            j.AbdomenYaw += 0.4f * shed * MathF.Sin(time * 34f + id + 1f);
            j.HeadRoll += 0.3f * shed * MathF.Sin(time * 34f + id - 1f);
            (feel.Body, feel.BodyDamp, feel.Head, feel.HeadDamp) = (40f, 0.6f, 34f, 0.6f);
        }
    }

    /// <summary>How big (of itself) the soft new body is <paramref name="p"/> through the molt: smaller than the shell round it, until it has filled out.</summary>
    private static float MoltSize(float p) => p <= MoltSplit ? 1f : Mix(0.9f, 1f, Ease(Seg(p, MoltOut, MoltDone)));

    /// <summary>
    /// The pose of an empty shell (<see cref="Motion.Shell"/>): stood as it was set, its head and abdomen hanging; it rocks
    /// as the one inside heaves (<see cref="Motion.Molt"/>), is kicked back as that wrenches free, and goes down on its
    /// belly as it crumbles.
    /// </summary>
    private static void ShellCrawler(Crawler c, in Motion m, float time, int id, ref CrawlerPose j, ref Feel feel)
    {
        float gone = Math.Clamp(m.Crumbled, 0f, 1f), p = m.Molt, side = Chance(id, 72) < 0.5f ? -1f : 1f;
        j = default;
        j.Spread = 0.75f + 0.5f * gone;
        j.Y = -0.22f * c.Middle.Y - 0.5f * c.Middle.Y * Ease(gone);
        j.HeadPitch = 0.42f;
        j.AbdomenPitch = -0.12f;
        if (p > 0f && p < MoltFree)
        {
            var (pull, _, _) = Shedding(p);
            j.Roll = 0.06f * pull * MathF.Sin(time * 5.2f + id - 0.5f);
            j.Pitch = 0.05f * pull;
            j.Y += 0.05f * c.Middle.Y * pull;
        }
        else
        {
            // Kicked back, and left leaning on the legs of one side.
            float kick = p >= MoltFree && p < 1f ? Seg(p, MoltFree, MoltFree + 0.03f) * (1f - Ease(Seg(p, MoltFree + 0.04f, MoltOut + 0.02f))) : 0f;
            j.Pitch = -0.28f * kick + 0.05f;
            j.Roll = 0.13f * side;
            j.HeadRoll = 0.2f * side;
            j.AbdomenYaw = 0.16f * side;
            // Dry and light, the wind moves it.
            j.Roll += 0.012f * MathF.Sin(time * 2.3f + id);
        }
        feel = Feel.Alive;
        (feel.Body, feel.BodyDamp, feel.Legs) = (13f, 0.45f, 16f);
    }

    /// <summary>Counts what <see cref="DescribeHive"/> tells, for the crawler of <paramref name="puppet"/>.</summary>
    private void CountHive(Puppet puppet, in Motion m)
    {
        if (m.Shell > 0f) { _shells = Math.Max(_shells, ++_shellsNow); return; }
        bool leaps = m.Sprung > 0f && m.Sprung < SprungAir;
        if (leaps && !puppet.Leaping) _leapsDrawn++;
        puppet.Leaping = leaps;
        int heave = m.Molt > MoltSplit && m.Molt < MoltFree ? Shedding(m.Molt).Heave + 1 : 0;
        if (heave > puppet.Heave) _moltHeaves++;
        puppet.Heave = heave;
    }
}
