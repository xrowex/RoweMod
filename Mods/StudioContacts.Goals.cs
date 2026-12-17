using UnityEngine;

namespace rowemod.Mods
{
    internal static partial class StudioContacts
    {
        internal static Quaternion GoalFromBoneRotation(int limb, Quaternion rotation) =>
            limb < 2 ? rotation * Quaternion.AngleAxis(limb == 0 ? -90f : 90f, Vector3.up) : rotation;

        internal static Quaternion BoneRotationFromGoal(int limb, Quaternion rotation)
        {
            // Streets submits palm-space IK rotations. The BMX wrist bones are
            // quarter-turned around that goal's Y axis, in opposite directions.
            return limb < 2 ? rotation * Quaternion.AngleAxis(limb == 0 ? 90f : -90f, Vector3.up) : rotation;
        }

        internal static (Vector3 position, Quaternion rotation) TargetGoal(int limb, Transform target,
            Vector3 positionOffset, Vector3 rotationOffset) =>
            (target.TransformPoint(positionOffset), BoneRotationFromGoal(limb, target.rotation *
                Quaternion.Euler(rotationOffset.x, rotationOffset.y, rotationOffset.z)));

        internal static Vector3 AttachmentPosition(Transform attachment, Vector3 handAnchor, Quaternion boneRotation, Vector3 boneScale) =>
            attachment.position - boneRotation * Vector3.Scale(handAnchor, boneScale);

        internal static void RollWrist(Transform pivot, Quaternion basis, float offset, Transform elbow)
        {
            if (pivot == null || elbow == null) return;
            pivot.localRotation = basis;
            Vector3 axis = pivot.rotation * Vector3.forward;
            Vector3 forearm = Vector3.ProjectOnPlane(elbow.position - pivot.position, axis);
            float roll = Vector3.SignedAngle(forearm, -(pivot.rotation * Vector3.right), -axis) + offset;
            pivot.localRotation = basis * Quaternion.AngleAxis(roll, Vector3.forward);
        }
    }
}
