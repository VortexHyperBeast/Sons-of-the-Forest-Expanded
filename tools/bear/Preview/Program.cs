// Lets the bear act a short scene without the game: Preview <bear.bin> <scene> <output.json>. page.html draws the result.
using System.Globalization;
using System.Numerics;
using System.Text;
using ExpandedCore;

const float Rate = 60f;
const float Scale = BearRules.Scale;
using var file = File.OpenRead(args[0]);
var shape = BearShape.Read(file);
Vector3 At(float[] all, int i) => new(all[i * 3], all[i * 3 + 1], all[i * 3 + 2]);
var hilly = args[1] == "hill";
float Ground(float x, float z) => hilly ? 0.32f * z * (z > 0f ? 1f : 0f) : 0f;
var motion = new BearMotion(Enumerable.Range(0, shape.Bones.Length).Select(i => At(shape.Joints, i)).ToArray(), Enumerable.Range(0, 4).Select(i => At(shape.Toes, i)).ToArray(), Ground);

var seconds = args[1] switch { "walk" => 6f, "run" => 5f, "attack" => 9f, "turn" => 7f, "hill" => 6f, "rest" => 9f, "die" => 4f, _ => 8f };
var (place, yaw, speed) = (Vector3.Zero, 0f, 0f);
var text = new StringBuilder("[");
var worst = 0f;
var before = motion.Feet.ToList();
for (var i = 0; i < seconds * Rate; i++)
{
    var t = i / Rate;
    var (goal, turn, act, since, posture, looks) = (0f, 0f, BearAct.None, 0f, BearPosture.Up, (Vector3?)null);
    void Do(BearAct a, float from, float lasts) { if (t >= from && t < from + lasts) (act, since) = (a, t - from); }
    switch (args[1])
    {
        case "walk" or "hill": goal = 1.2f; break;
        case "run": goal = t < 1f ? 1.2f : t < 2f ? 2.6f : 8f; break;
        case "turn": goal = t is > 1f and < 5f ? 1.3f : 0f; turn = t < 5f ? 0.9f : 0f; break;
        case "rest": posture = t is > 0.5f and < 3.5f ? BearPosture.Eats : t > 4.5f ? BearPosture.Lies : BearPosture.Up; break;
        case "die": goal = t < 1f ? 1.5f : 0f; posture = t > 1.4f ? BearPosture.Dead : BearPosture.Up; Do(BearAct.Flinches, 0.6f, 0.7f); break;
        case "attack":
            looks = new Vector3(0f, 1.6f, 14f);
            Do(BearAct.Roars, 0.6f, BearRules.RoarSeconds);
            goal = t is > 3.6f and < 5.4f ? 5.5f : 0f;
            Do(BearAct.Swipes, 6.2f, BearRules.SwipeSeconds);
            Do(BearAct.Swipes, 7.7f, BearRules.SwipeSeconds);
            break;
    }

    speed += Math.Clamp(goal - speed, -6f / Rate, 4f / Rate);
    yaw += turn / Rate;
    place += new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * speed / Scale / Rate;
    place.Y = Ground(place.X, place.Z);
    motion.Step(new BearFrame { Place = place, Yaw = yaw, Act = act, ActSeconds = since, Side = t > 7f ? -1 : 1, Posture = posture, LooksAt = looks }, 1f / Rate);
    var feet = motion.Feet.ToList();
    for (var f = 0; f < 4; f++)
    {
        var slid = i > 0 && feet[f].Down && before[f].Down ? Vector3.Distance(feet[f].Toes, before[f].Toes) : 0f;
        if (slid > 0.01f)
            Console.WriteLine(FormattableString.Invariant($"foot {f} slid {slid:0.00} at {t:0.00} s"));
        worst = Math.Max(worst, slid);
    }

    before = feet;
    text.Append(i == 0 ? "[" : ",[");
    text.AppendJoin(',', Enumerable.Range(0, BearMotion.Count).SelectMany(b => new[] { motion.Places[b].X, motion.Places[b].Y, motion.Places[b].Z, motion.Turns[b].X, motion.Turns[b].Y, motion.Turns[b].Z, motion.Turns[b].W }).Select(v => v.ToString("0.####", CultureInfo.InvariantCulture)));
    text.Append(']');
}

File.WriteAllText(args[2], text.Append(']').ToString());
Console.WriteLine(FormattableString.Invariant($"{args[1]}: {seconds * Rate} frames, a standing foot moved at most {worst:0.0000}"));
