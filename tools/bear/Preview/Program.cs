// Lets the bear act a short scene without the game: Preview <folder Bear of the mod> <scene> <output.json>. page.html draws the result.
using System.Globalization;
using System.Numerics;
using System.Text;
using ExpandedCore;

const float Rate = 60f;
const float Scale = BearLook.Scale;
using var file = File.OpenRead(Path.Combine(args[0], "bear-moves.bin"));
var moves = BearMoves.Read(file);
using var model = File.OpenRead(Path.Combine(args[0], "grizzly.bin"));
var stretch = BearShape.Read(model).Stretch;
var feet = new[] { "LFLegDigit11", "RFLegDigit11", "LBLegDigit11", "RBLegDigit11" }.Select(n => Array.IndexOf(moves.Bones, n)).ToArray();
var hilly = args[1] == "hill";
float Ground(float x, float z) => hilly ? 0.32f * z * (z > 0f ? 1f : 0f) : 0f;
var motion = new BearMotion(moves, Ground, Scale);

var seconds = args[1] switch { "walk" => 6f, "run" => 9f, "attack" => 11.5f, "turn" => 7f, "hill" => 6f, "rest" => 24f, "die" => 4f, _ => 8f };
var (place, yaw, speed) = (Vector3.Zero, 0f, 0f);
var text = new StringBuilder("[");
var (slid, stood) = (0f, 0);
var before = new Vector3[4];
for (var i = 0; i < seconds * Rate; i++)
{
    var t = i / Rate;
    var (goal, turn, act, since, posture, looks) = (0f, 0f, BearAct.None, 0f, BearPosture.Up, (Vector3?)null);
    void Do(BearAct a, float from, float lasts) { if (t >= from && t < from + lasts) (act, since) = (a, t - from); }
    switch (args[1])
    {
        case "walk" or "hill": goal = 1.2f; break;
        case "run": goal = t < 2f ? 1f : t < 3.5f ? 3.6f : t < 6.5f ? 8f : 0.9f; turn = t is > 5f and < 6f ? 1.2f : 0f; break;
        case "turn": goal = t is > 1f and < 5f ? 1.3f : 0f; turn = t < 5f ? 0.9f : 0f; break;
        case "rest": posture = t is > 1f and < 8f ? BearPosture.Eats : t is > 9f and < 17f ? BearPosture.Lies : BearPosture.Up; break;
        case "die": goal = t < 1f ? 1.5f : 0f; posture = t > 1.4f ? BearPosture.Dead : BearPosture.Up; Do(BearAct.Flinches, 0.6f, 0.7f); break;
        case "attack":
            looks = new Vector3(0f, 1.6f, 14f);
            Do(BearAct.Roars, 0.6f, BearRules.RoarSeconds);
            goal = t is > 4.4f and < 6.6f ? 7f : 0f;
            Do(BearAct.Swipes, 6.3f, BearRules.SwipeSeconds);
            Do(BearAct.Swipes, 8.2f, BearRules.SwipeSeconds);
            Do(BearAct.Swipes, 9.9f, BearRules.SwipeSeconds);
            break;
    }

    speed += Math.Clamp(goal - speed, -6f / Rate, 4f / Rate);
    yaw += turn / Rate;
    place += new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * speed / Rate;
    place.Y = Ground(place.X, place.Z);
    motion.Step(new BearFrame { Place = place, Yaw = yaw, Act = act, ActSeconds = since, Side = t > 9.4f ? 1 : -1, Posture = posture, LooksAt = looks }, 1f / Rate);
    // A foot that is on the ground should stay where it is.
    for (var f = 0; f < 4; f++)
    {
        var toes = place + Vector3.Transform(motion.Places[feet[f]] * new Vector3(stretch[0], stretch[1], stretch[2]) * Scale, motion.Stands);
        if (i > 30 && toes.Y - place.Y < 0.06f && before[f].Y - place.Y < 0.06f)
            (slid, stood) = (slid + new Vector2(toes.X - before[f].X, toes.Z - before[f].Z).Length(), stood + 1);
        before[f] = toes;
    }

    text.Append(i == 0 ? "[" : ",[");
    text.Append(FormattableString.Invariant($"{place.X},{place.Y},{place.Z},{motion.Stands.X},{motion.Stands.Y},{motion.Stands.Z},{motion.Stands.W},"));
    text.AppendJoin(',', Enumerable.Range(0, moves.Bones.Length).SelectMany(b => new[] { motion.Places[b].X, motion.Places[b].Y, motion.Places[b].Z, motion.Turns[b].X, motion.Turns[b].Y, motion.Turns[b].Z, motion.Turns[b].W }).Select(v => v.ToString("0.####", CultureInfo.InvariantCulture)));
    text.Append(']');
}

File.WriteAllText(args[2], text.Append(']').ToString());
Console.WriteLine(FormattableString.Invariant($"{args[1]}: {seconds * Rate} frames, a foot on the ground slides {slid / Math.Max(1, stood) * Rate:0.00} metres a second"));
