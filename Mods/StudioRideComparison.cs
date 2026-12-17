using System;
using System.Linq;
using Il2CppMashBox.Addons.PhysicsDrivenAnimation;
using Il2CppMashBox.Core.Runtime.InverseKinematics;
using rowemod.Utils;
using UnityEngine;

namespace rowemod.Mods
{
    internal static class StudioRideComparison
    {
        internal static readonly string[] Targets = StudioTargets.Rider.Concat(new[] {
            "Bike:LeftGrip", "Bike:RightGrip", "Bike:Seat", "Bike:LeftPedal", "Bike:RightPedal", "Bike:FrontWheel", "Bike:RearWheel"
        }).ToArray();
        private static readonly int[] mirrorIndexes = Targets.Select(target => Array.IndexOf(Targets, MirrorTarget(target))).ToArray();
        private static readonly Transform[] physicalPoints = new Transform[Targets.Length];
        private static readonly Vector3[] localPoints = new Vector3[Targets.Length];
        private static readonly bool[] validPoints = new bool[Targets.Length];
        private static StudioRideTake take;
        private static readonly StudioRideHistory history = new();
        private static Animator riderOwner, bikeOwner;
        private static StudioVariation variationOwner;
        private static Transform frame;
        private static AnimatedRagdoll ragdoll;
        private static Vector3 mirrorOrigin, mirrorNormal;
        private static float lastFireElapsed, nextSampleAt;
        private static StudioRideCaptureWindow captureWindow;
        private static bool recording;
        private static string lastFailure;

        internal static string LastTrickName => take?.TrickName;
        internal static int SampleCount => take?.Count ?? 0;
        internal static bool HasTake(string variationId) => history.TryGet(variationId, out _);

        internal static bool TrySample(string variationId, int phase, float time, bool previewMirror, out StudioRideSample sample)
        {
            sample = null;
            return history.TryGet(variationId, out var recorded) && recorded.TrySample(phase, time, previewMirror, mirrorIndexes, out sample);
        }

        internal static Vector3 Project(StudioRideSample sample, int pointIndex, Transform previewFrame) =>
            previewFrame.TransformPoint(sample.Points[pointIndex]);

        private static string MirrorTarget(string target) => target switch {
            "Bike:LeftGrip" => "Bike:RightGrip", "Bike:RightGrip" => "Bike:LeftGrip", _ => StudioTargets.Mirror(target)
        };

        internal static void EndCapture()
        {
            recording = false;
            riderOwner = bikeOwner = null;
            variationOwner = null;
            frame = null;
            ragdoll = null;
            captureWindow = null;
            Array.Clear(physicalPoints, 0, physicalPoints.Length);
        }

        internal static void Observe(StudioVariation variation, StudioSource source, int phase, float time, float phaseProgress, bool mirror,
            Animator rider, Animator bike)
        {
            try
            {
                bool samePerformance = recording && riderOwner == rider && bikeOwner == bike && variationOwner == variation &&
                    take.TrickKey == source.Key && take.Mirrored == mirror && source.FireElapsed + .001f >= lastFireElapsed;
                if (bike == null || (!source.ControllerActive && !samePerformance))
                { EndCapture(); return; }
                float elapsed = source.FireElapsed;
                if (!samePerformance)
                {
                    EndCapture();
                    if (!Bind(rider, bike)) return;
                    take = new StudioRideTake(variation.Id, source.Key, variation.Name, mirror, Targets.Length, mirrorOrigin, mirrorNormal);
                    riderOwner = rider;
                    bikeOwner = bike;
                    variationOwner = variation;
                    recording = true;
                    nextSampleAt = 0f;
                    captureWindow = new StudioRideCaptureWindow();
                }
                lastFireElapsed = elapsed;
                if (frame == null || ragdoll == null || ragdoll.Kinematic || ragdoll._releasedToRagdoll)
                { EndCapture(); return; }
                float now = UnityEngine.Time.realtimeSinceStartup;
                float stateWeight = source.RiderState != null && source.RiderState.IsValid ? source.RiderState.EffectiveWeight : 0f;
                if (!captureWindow.Allows(phase, phaseProgress, source.ControllerActive, stateWeight, now))
                {
                    if (!source.ControllerActive) EndCapture();
                    return;
                }
                if (now < nextSampleAt) return;
                nextSampleAt = now + 1f / 60f;
                for (int i = 0; i < physicalPoints.Length; i++)
                {
                    var point = physicalPoints[i];
                    validPoints[i] = point != null;
                    localPoints[i] = point != null ? frame.InverseTransformPoint(point.position) : Vector3.zero;
                }
                take.Record(phase, time, now, localPoints, validPoints);
                history.Store(take);
                lastFailure = null;
            }
            catch (Exception ex)
            {
                if (lastFailure != ex.Message) Log.Warning("[AnimationStudio] Ride comparison capture stopped: " + ex.Message);
                lastFailure = ex.Message;
                EndCapture();
            }
        }

        private static bool Bind(Animator rider, Animator bike)
        {
            ragdoll = rider.GetComponentInParent<AnimatedRagdoll>();
            var physicalBike = bike.transform.parent;
            frame = physicalBike?.Find("Chassis Visuals");
            if (ragdoll?._animatedPhysicsJoints == null || ragdoll.Kinematic || ragdoll._releasedToRagdoll || frame == null) return false;
            var chassis = physicalBike.Find("Chassis Body");
            mirrorOrigin = chassis != null ? frame.InverseTransformPoint(chassis.position) : Vector3.zero;
            mirrorNormal = chassis != null ? Quaternion.Inverse(frame.rotation) * chassis.right : Vector3.zero;
            int riderPointCount = StudioTargets.Rider.Length;
            for (int i = 0; i < riderPointCount; i++)
            {
                var animated = rider.GetBoneTransform(Enum.Parse<HumanBodyBones>(Targets[i]));
                if (animated == null) continue;
                foreach (var joint in ragdoll._animatedPhysicsJoints)
                    if (joint != null && joint.AnimatedBone == animated && joint.PhysicsBone != null)
                    { physicalPoints[i] = joint.PhysicsBone; break; }
            }
            var human = rider.GetComponentInChildren<HumanIK>(true) ?? rider.GetComponentInParent<HumanIK>();
            var rightHand = StudioContacts.Limb(human?._rightHandIK?.UnityObject);
            physicalPoints[riderPointCount] = physicalBike.Find(StudioContacts.BikeTargets[0]);
            physicalPoints[riderPointCount + 1] = physicalBike.Find(StudioContacts.BikeTargets[1]);
            physicalPoints[riderPointCount + 2] = StudioContacts.NativeTarget(rightHand, 1)?.transform;
            physicalPoints[riderPointCount + 3] = physicalBike.Find(StudioContacts.BikeTargets[2]);
            physicalPoints[riderPointCount + 4] = physicalBike.Find(StudioContacts.BikeTargets[3]);
            var frontAssembly = physicalBike.Find("Front Wheel Front");
            if (frontAssembly != null)
                foreach (var node in frontAssembly.GetComponentsInChildren<Transform>(true))
                    if (node.name == "Wheel Mesh" && node.gameObject.activeInHierarchy) { physicalPoints[riderPointCount + 5] = node; break; }
            physicalPoints[riderPointCount + 6] = physicalBike.Find("Back Wheel Visuals");
            return physicalPoints.Take(riderPointCount).Count(point => point != null) >= 4;
        }
    }
}
