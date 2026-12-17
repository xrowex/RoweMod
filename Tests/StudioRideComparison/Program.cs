using rowemod.Mods;
using UnityEngine;

int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    checks++;
}
bool Near(float actual, float expected) => MathF.Abs(actual - expected) < .0001f;
var mirrorIndexes = new[] { 1, 0, 2 };
var take = new StudioRideTake("variation-one", "Superman", "My Superman", false, 3, Vector3.zero, Vector3.right);
var points = new[] { new Vector3(-1, 2, 0), new Vector3(1, 2, 0), new Vector3(0, 0, 3) };
var valid = new[] { true, true, false };
take.Record(0, .2f, .02f, points, valid);
points[0].y = 4;
points[1].y = 4;
take.Record(0, .8f, .08f, points, valid);
Check(take.TrySample(0, .5f, false, mirrorIndexes, out var middle) && Near(middle.Points[0].y, 3),
    "physical samples are copied and interpolate within the same recorded phase");
Check(!middle.Valid[2] && middle.Valid[0], "an unavailable physical bone remains unavailable in the interpolated sample");
Check(!take.TrySample(2, .5f, false, mirrorIndexes, out _) && !take.TrySample(0, 0, false, mirrorIndexes, out _),
    "a phase or leading interval never observed in the ride has no comparison pose");
Check(!take.TrySample(0, 1, false, mirrorIndexes, out _), "an early exit does not extrapolate the rest of the phase");
take.Record(2, .5f, .25f, points, valid);
take.Record(2, .5f, .3f, points, valid);
Check(take.Count == 3, "held phase samples replace the same normalized bin");
for (int phase = 0; phase < 4; phase++)
    for (int i = 0; i <= 10000; i++) take.Record(phase, i / 10000f, i / 10000f, points, valid);
Check(take.Count <= 4 * 241 && take.TrySample(0, .2f, false, mirrorIndexes, out _),
    "a long take stays bounded while retaining the initial phase");
var reflected = new StudioRideTake("variation-two", "Superman", "Mirrored Superman", true, 3,
    new Vector3(0, 0, 1), Vector3.forward);
points[0] = new Vector3(1, 2, 4);
points[1] = new Vector3(3, 4, 5);
reflected.Record(2, .5f, .5f, points, valid);
Check(reflected.TrySample(2, .5f, false, mirrorIndexes, out var swapped) && Near(swapped.Points[0].x, 3) &&
    Near(swapped.Points[0].z, -3) && Near(swapped.Points[1].x, 1) && Near(swapped.Points[1].z, -2),
    "opposite-handed replay swaps limbs and reflects about the physical chassis plane");
Check(reflected.TrySample(2, .5f, true, mirrorIndexes, out var unchanged) && Near(unchanged.Points[0].z, 4),
    "the recorded handedness keeps its physical coordinates");
var missingMirror = new StudioRideTake("variation-three", "Superman", "Unknown chassis axes", true, 3, Vector3.zero, Vector3.zero);
missingMirror.Record(2, .5f, .5f, points, valid);
Check(!missingMirror.TrySample(2, .5f, false, mirrorIndexes, out _) &&
    missingMirror.TrySample(2, .5f, true, mirrorIndexes, out _), "an unknown chassis plane rejects ambiguous opposite-handed projection");
points[0].x = float.NaN;
take.Record(3, 1f, 1f, points, valid);
Check(take.TrySample(3, 1f, false, mirrorIndexes, out var finite) && !finite.Valid[0],
    "non-finite physical samples cannot enter the overlay");
Check(reflected.VariationId == "variation-two" && take.VariationId == "variation-one", "recording identity belongs to one applied variation");
var interrupted = new StudioRideTake("interrupted", "Superman", "Interrupted ride", false, 3, Vector3.zero, Vector3.right);
interrupted.Record(2, .05f, 0f, points, valid);
interrupted.Record(2, .95f, 1f, points, valid);
Check(!interrupted.TrySample(2, .5f, false, mirrorIndexes, out _), "a capture pause leaves the missing interior interval blank");
interrupted.Record(2, .95f, .04f, points, valid);
Check(interrupted.TrySample(2, .5f, false, mirrorIndexes, out _), "short native clips interpolate adjacent captures despite a large normalized step");
var history = new StudioRideHistory();
history.Store(take);
history.Store(reflected);
Check(history.TryGet("variation-one", out var first) && ReferenceEquals(first, take) &&
    history.TryGet("variation-two", out var second) && ReferenceEquals(second, reflected), "performances from different variations stay separate");
history.Store(new StudioRideTake("variation-one", "Superman", "Empty retry", false, 3, Vector3.zero, Vector3.right));
Check(history.TryGet("variation-one", out first) && ReferenceEquals(first, take), "an empty retry preserves the previous valid performance");
for (int i = 0; i < 7; i++)
{
    var entry = new StudioRideTake("additional-" + i, "Superman", "Later ride", false, 3, Vector3.zero, Vector3.right);
    entry.Record(2, .5f, .5f, points, valid);
    history.Store(entry);
}
Check(!history.TryGet("variation-one", out _) && history.TryGet("variation-two", out _), "the bounded ride history evicts the oldest distinct variation");
var window = new StudioRideCaptureWindow();
Check(window.Allows(1, .1f, true, 1f, 0f) && window.Allows(1, .9f, true, 1f, .1f) &&
    !window.Allows(1, 1.1f, true, 1f, .2f), "later Loop laps cannot replace the first recorded cycle");
Check(window.Allows(3, .8f, true, 1f, .3f) && window.Allows(3, 1f, false, .5f, .4f) &&
    window.Allows(3, 1f, false, .1f, .5f), "native Exit capture continues through its weighted idle fade");
Check(!window.Allows(3, 1f, false, 0f, .6f) && !window.Allows(3, 1f, false, 1f, 1.1f),
    "an absent or stale idle Exit cannot overwrite the final recorded pose forever");
Console.WriteLine($"PASS: {checks} ride sample bounds, phase coverage, interpolation, and physical mirror checks.");
