using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace rowemod.Mods
{
    internal sealed partial class StudioPreviewStage
    {
        private static StudioPose RebasePose(Transform node, Vector3 position, Quaternion rotation, StudioBikeGeometry bikeGeometry)
        {
            Quaternion delta = Quaternion.Inverse(node.localRotation) * rotation;
            if (bikeGeometry != null)
            {
                Quaternion basis = bikeGeometry.ControlBasis(node);
                Quaternion desiredWorld = node.parent.rotation * rotation;
                delta = Quaternion.Inverse(basis) * desiredWorld * Quaternion.Inverse(node.rotation) * basis;
                Vector3 bikeAngles = delta.eulerAngles;
                bikeGeometry.Apply(node, new StudioPose(new StudioVector(bikeAngles.x, bikeAngles.y, bikeAngles.z), default), 1f);
            }
            Vector3 angles = delta.eulerAngles;
            Vector3 offset = position - node.localPosition;
            if (bikeGeometry == null)
            {
                node.localPosition = position;
                node.localRotation = rotation;
            }
            else
            {
                // Apply translation through the bearing so frame followers move too.
                bikeGeometry.Apply(node, new StudioPose(default, new StudioVector(offset.x, offset.y, offset.z)), 1f);
            }
            return new StudioPose(new StudioVector(Mathf.DeltaAngle(0f, angles.x), Mathf.DeltaAngle(0f, angles.y),
                Mathf.DeltaAngle(0f, angles.z)), new StudioVector(offset.x, offset.y, offset.z));
        }
        internal sealed class PoseFrame
        {
            internal readonly List<(string target, Vector3 position, Quaternion rotation)> Poses = new();
            internal readonly StudioContactKey[] Contacts = new StudioContactKey[4];
        }

        internal PoseFrame CaptureFrame(StudioSource source, StudioVariation variation, int phase, float time,
            string draftTarget = null, StudioPose? draft = null)
        {
            Sample(source, variation, phase, time, draftTarget, draft);
            var frame = new PoseFrame();
            foreach (string target in StudioTargets.Rider.Concat(StudioTargets.Bike))
            {
                var node = Target(target);
                if (node != null) frame.Poses.Add((target, node.localPosition, node.localRotation));
            }
            for (int limb = 0; limb < frame.Contacts.Length; limb++)
            {
                var contact = variation?.ContactKeyAt(phase, limb, time);
                frame.Contacts[limb] = new StudioContactKey
                {
                    Limb = limb,
                    Mode = contact != null && contact.Mode != StudioContactMode.Auto ? contact.Mode :
                        ContactWeights[limb] >= .95f ? StudioContactMode.Locked : StudioContactMode.Free,
                    UseBikeTarget = contact?.UseBikeTarget == true,
                    TargetId = contact != null && (contact.HasAnchor || contact.UseBikeTarget) ? contact.TargetId : SampledContactTarget(limb)
                };
            }
            return frame;
        }

        internal void PasteFrame(StudioSource source, StudioVariation variation, int phase, float time, PoseFrame frame,
            float? restoreContactTime = null)
        {
            float restoreTime = restoreContactTime ?? time;
            for (int limb = 0; limb < StudioTargets.Effectors.Length; limb++)
            {
                var previous = variation.ContactKeyAt(phase, limb, restoreTime);
                if (restoreTime > time + .00001f && !variation.Contacts.Any(key => key.Phase == phase && key.Limb == limb &&
                    key.Time > time + .00001f && key.Time <= restoreTime + .00001f))
                {
                    variation.SetContact(phase, limb, restoreTime, previous?.Mode ?? StudioContactMode.Auto);
                    var restore = variation.ContactKeyAt(phase, limb, restoreTime);
                    restore.UseBikeTarget = previous?.UseBikeTarget == true;
                    restore.TargetId = previous?.TargetId ?? 0;
                    if (previous?.HasAnchor == true)
                    {
                        restore.HasAnchor = true;
                        restore.TargetId = previous.TargetId;
                        restore.AnchorPosition = previous.AnchorPosition;
                        restore.AnchorRotation = previous.AnchorRotation;
                    }
                }
                var copied = frame.Contacts[limb];
                variation.SetContact(phase, limb, time, copied.Mode);
                var pasted = variation.ContactKeyAt(phase, limb, time);
                pasted.UseBikeTarget = copied.UseBikeTarget;
                pasted.TargetId = copied.TargetId;
            }

            SampleClips(source, phase, time);
            geometry?.ConstrainNativeBike();
            var poses = frame.Poses;
            var blend = variation.BlendInto(phase);
            float blendWeight = blend?.Weight(blend.FromPhase, time) ?? 0f;
            if (blendWeight > 0f)
            {
                foreach (var (target, position, rotation) in poses)
                {
                    var node = Target(target);
                    if (node == null) continue;
                    node.localPosition = position;
                    node.localRotation = rotation;
                }
                // Remove the destination's blend from the desired pose before baking its keys.
                // Reverse the original application order, including translation before rotation.
                foreach (var offset in blend.Offsets.AsEnumerable().Reverse())
                {
                    var node = Target(offset.Target);
                    if (node == null) continue;
                    var inverse = Quaternion.Inverse(Quaternion.Slerp(Quaternion.identity,
                        Quaternion.Euler(offset.Rotation.X, offset.Rotation.Y, offset.Rotation.Z), blendWeight));
                    if (geometry != null && offset.Target.StartsWith("Bike:", StringComparison.Ordinal))
                    {
                        geometry.Apply(node, new StudioPose(default,
                            new StudioVector(-offset.Position.X, -offset.Position.Y, -offset.Position.Z)), blendWeight);
                        var angles = inverse.eulerAngles;
                        geometry.Apply(node, new StudioPose(new StudioVector(angles.x, angles.y, angles.z), default), 1f);
                    }
                    else
                    {
                        node.localPosition -= new Vector3(offset.Position.X, offset.Position.Y, offset.Position.Z) * blendWeight;
                        node.localRotation *= inverse;
                    }
                }
                poses = new List<(string target, Vector3 position, Quaternion rotation)>();
                foreach (var pose in frame.Poses)
                {
                    var node = Target(pose.target);
                    if (node != null) poses.Add((pose.target, node.localPosition, node.localRotation));
                }
                SampleClips(source, phase, time);
                geometry?.ConstrainNativeBike();
            }
            // Rebase the copied local pose against the destination clip at its playhead.
            // Bike keys rotate around the physical bearing in its control basis.
            foreach (var (target, position, rotation) in poses)
            {
                var node = Target(target);
                if (node == null) continue;
                var bikeGeometry = target.StartsWith("Bike:", StringComparison.Ordinal) ? geometry : null;
                variation.SetKey(phase, target, time, RebasePose(node, position, rotation, bikeGeometry));
            }

            SamplePose(source, variation, phase, time, null, null, false);
            // Measure the planted contacts against the rebased frame. Unkeyed parent
            // transforms can differ between clips even when the copied local pose matches.
            for (int limb = 0; limb < StudioTargets.Effectors.Length; limb++)
            {
                var key = variation.ContactKeyAt(phase, limb, time);
                if (key.Mode == StudioContactMode.Locked) CaptureContact(key, key.TargetId);
            }
        }
        internal void CopyEndToExit(StudioSource source, StudioVariation variation, int fromPhase, float nextExitFrame) =>
            PasteFrame(source, variation, 3, 0f, CaptureFrame(source, variation, fromPhase, 1f), nextExitFrame);
    }
}
