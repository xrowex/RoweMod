using System;
using rowemod.Mods;
using UnityEngine;

internal static class Program
{
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }
    private static bool Near(Vector3 a, Vector3 b) => (a - b).magnitude < .0001f;
    private static bool Near(Quaternion a, Quaternion b) => Near(a * Vector3.forward, b * Vector3.forward) && Near(a * Vector3.up, b * Vector3.up);
    private static void Main()
    {
        foreach (var orientation in new[] { Quaternion.identity, Quaternion.Euler(28, 149, -42) })
        {
            var physicalBike = new Transform { localPosition = new Vector3(8, -2, 5), localRotation = orientation, scale = 1.2f };
            var grip = new Transform { parent = physicalBike, localPosition = new Vector3(.32f, .6f, .4f), localRotation = Quaternion.Euler(12, -37, 8) };
            var animationJoint = new Transform { localPosition = new Vector3(-1, 3, 2), localRotation = Quaternion.Euler(44, 27, -16) };
            var captured = animationJoint.InverseTransformPoint(grip.position);
            animationJoint.localRotation *= Quaternion.Euler(35, 9, 0);
            var wrong = animationJoint.TransformPoint(captured);
            Check((wrong - grip.position).magnitude > .1f, "displaced animation joints reproduce a substantial transported-hand error");
            for (int limb = 0; limb < 4; limb++)
            {
                var goal = StudioContacts.TargetGoal(limb, grip, Vector3.zero, Vector3.zero);
                Check(Near(goal.position, grip.position), "named grip/seat/pedal lock stays on the physical target after animation-frame edits");
                Check(Near(StudioContacts.GoalFromBoneRotation(limb, goal.rotation), grip.rotation), "bone-to-IK conversion roundtrips for both hands and feet");
                var offset = new Vector3(.025f, -.012f, .008f);
                var rotationOffset = new Vector3(17, -8, 21);
                var offsetGoal = StudioContacts.TargetGoal(limb, grip, offset, rotationOffset);
                Check(Near(offsetGoal.position, grip.TransformPoint(offset)) && Near(StudioContacts.GoalFromBoneRotation(limb, offsetGoal.rotation),
                    grip.rotation * Quaternion.Euler(17, -8, 21)), "native limb offsets stay in target space on a rotated and scaled bike");
            }
            foreach (float side in new[] { -1f, 1f })
            {
                var anchor = new Vector3(side * .09f, -.03f, -.03f);
                var rotation = grip.rotation * Quaternion.Euler(21, -14, 5);
                foreach (var scale in new[] { new Vector3(1, 1, 1), new Vector3(1.2f, .9f, 1.1f) })
                {
                    var position = StudioContacts.AttachmentPosition(grip, anchor, rotation, scale);
                    Check(Near(position + rotation * Vector3.Scale(anchor, scale), grip.position),
                        "a named hand lock places the native physical palm anchor on the grip, including rotated and scaled hands");
                }
            }

            foreach (float offset in new[] { 180f, 0f, 193f, -13f })
            {
                var pivot = new Transform { parent = physicalBike, localPosition = new Vector3(.3f, .6f, .4f) };
                var basis = Quaternion.Euler(8, 33, -12);
                var elbow = new Transform { localPosition = pivot.position + orientation * new Vector3(.2f, .35f, -.1f) };
                var target = new Transform { parent = pivot, localRotation = Quaternion.Euler(13, -48, 19) };
                StudioContacts.RollWrist(pivot, basis, offset, elbow);
                var first = target.rotation;
                var firstPosition = pivot.position;
                pivot.localRotation = Quaternion.Euler(72, -18, 29);
                StudioContacts.RollWrist(pivot, basis, offset, elbow);
                Check(Near(first, target.rotation) && Near(firstPosition, pivot.position), "wrist roll is deterministic and preserves the grip anchor");
                elbow.localPosition += orientation * new Vector3(-.4f, .1f, .02f);
                StudioContacts.RollWrist(pivot, basis, offset, elbow);
                Check(!Near(first, target.rotation), "the wrist follows authored elbow motion for left and right roller offsets");
            }
        }
        Console.WriteLine($"PASS: {checks} physical target, native offset, wrist-roll and palm-space checks using synthetic transforms. Streets rendering is separate.");
    }
}
