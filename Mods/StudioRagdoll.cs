using System;
using System.Collections.Generic;
using Il2CppMashBox.Addons.PhysicsDrivenAnimation;
using UnityEngine;

namespace rowemod.Mods
{
    internal static partial class LateNativeHooks
    {
        private static bool ragdollAttempted;
        internal static bool EnsureRagdollMotors()
        {
            if (!ragdollAttempted)
            {
                ragdollAttempted = true;
                var joint = typeof(AnimatedRagdollJoint);
                InstallGroup(Main.StudioHarmony, "Studio ragdoll",
                    new Hook(joint, "UpdateInternal", 0x9EAE10, typeof(StudioRagdollMotorPatch), typeof(PhysicsJointUpdateSettings),
                        typeof(float), typeof(float), typeof(bool), typeof(float), typeof(float), typeof(bool)),
                    new Hook(joint, "UpdatePID", 0x9EB580, typeof(StudioRagdollPidPatch), typeof(float)),
                    new Hook(joint, "MoveAndRotateTowardsReducer", 0x9E9500, typeof(StudioRagdollReducerPatch), typeof(float), typeof(float)));
            }
            return ReadyGroups.Contains("Studio ragdoll");
        }
    }

    internal static class StudioRagdoll
    {
        private sealed class ReleasedJoint
        {
            internal readonly AnimatedRagdollJoint Joint;
            internal readonly JointDrive Drive;
            internal float Strength;
            private readonly ConfigurableJointMotion x, y, z;
            private readonly SoftJointLimit lowX, highX, swingY, swingZ;

            internal ReleasedJoint(AnimatedRagdollJoint joint)
            {
                Joint = joint;
                var motor = joint.ConfigurableJoint;
                Drive = motor.slerpDrive;
                x = motor.angularXMotion;
                y = motor.angularYMotion;
                z = motor.angularZMotion;
                lowX = motor.lowAngularXLimit;
                highX = motor.highAngularXLimit;
                swingY = motor.angularYLimit;
                swingZ = motor.angularZLimit;
            }

            private static SoftJointLimit WithAngle(SoftJointLimit limit, float angle)
            {
                limit.limit = angle;
                return limit;
            }

            internal void LimitRotation()
            {
                var motor = Joint.ConfigurableJoint;
                // Streets caches the equipped joint's original angles before widening them for riding.
                float low = Joint._lowAngularXLimit, high = Joint._highAngularXLimit;
                float side = Joint._angularYLimit, twist = Joint._angularZLimit;
                float lowLimit = x == ConfigurableJointMotion.Limited ? Mathf.Max(low, lowX.limit) : low;
                float highLimit = x == ConfigurableJointMotion.Limited ? Mathf.Min(high, highX.limit) : high;
                float sideLimit = y == ConfigurableJointMotion.Limited ? Mathf.Min(side, swingY.limit) : side;
                float twistLimit = z == ConfigurableJointMotion.Limited ? Mathf.Min(twist, swingZ.limit) : twist;
                if (motor.lowAngularXLimit.limit != lowLimit) motor.lowAngularXLimit = WithAngle(motor.lowAngularXLimit, lowLimit);
                if (motor.highAngularXLimit.limit != highLimit) motor.highAngularXLimit = WithAngle(motor.highAngularXLimit, highLimit);
                if (motor.angularYLimit.limit != sideLimit) motor.angularYLimit = WithAngle(motor.angularYLimit, sideLimit);
                if (motor.angularZLimit.limit != twistLimit) motor.angularZLimit = WithAngle(motor.angularZLimit, twistLimit);
                var desiredX = x == ConfigurableJointMotion.Locked || highLimit <= lowLimit ? ConfigurableJointMotion.Locked : ConfigurableJointMotion.Limited;
                var desiredY = y == ConfigurableJointMotion.Locked || sideLimit <= 0f ? ConfigurableJointMotion.Locked : ConfigurableJointMotion.Limited;
                var desiredZ = z == ConfigurableJointMotion.Locked || twistLimit <= 0f ? ConfigurableJointMotion.Locked : ConfigurableJointMotion.Limited;
                if (motor.angularXMotion != desiredX) motor.angularXMotion = desiredX;
                if (motor.angularYMotion != desiredY) motor.angularYMotion = desiredY;
                if (motor.angularZMotion != desiredZ) motor.angularZMotion = desiredZ;
            }

            internal void SetStrength(float strength)
            {
                if (Strength == strength) return;
                bool wasReleased = Strength >= 1f;
                Strength = strength;
                if (wasReleased != (strength >= 1f))
                {
                    Joint._jointDrivesNeedResetting = true;
                    Joint.ResetPIDErrors();
                }
                LimitRotation();
                if (strength >= 1f) Joint.ConfigurableJoint.slerpDrive = default;
            }

            internal void RestoreLimits(ConfigurableJoint motor)
            {
                motor.lowAngularXLimit = lowX;
                motor.highAngularXLimit = highX;
                motor.angularYLimit = swingY;
                motor.angularZLimit = swingZ;
                motor.angularXMotion = x;
                motor.angularYMotion = y;
                motor.angularZMotion = z;
            }
        }
        private static readonly Dictionary<IntPtr, ReleasedJoint> released = new();
        private static readonly bool[] freeContacts = new bool[4];
        private static readonly HashSet<IntPtr> desired = new();
        private static readonly List<IntPtr> obsolete = new();
        private static readonly List<AnimatedRagdollJoint>[] branchJoints = { new(), new(), new(), new() };
        private static readonly string[] branchRoots = new string[4];
        private static readonly float[] strengths = new float[4];
        private static Animator owner;
        private static AnimatedRagdoll rig;
        private static IntPtr jointArray;
        private static StudioVariation active;
        private static int phase;
        private static bool mirrored;
        internal static bool Any => released.Count != 0;
        internal static bool FreeContact(int limb) => freeContacts[limb];

        internal static float MotorWeight(AnimatedRagdollJoint joint)
        {
            if (released.Count == 0 || !released.TryGetValue(joint.Pointer, out var state)) return 1f;
            if (rig == null || rig.Kinematic || rig._releasedToRagdoll || joint._broken) return 1f;
            return 1f - state.Strength;
        }

        internal static void FinishMotor(AnimatedRagdollJoint joint)
        {
            if (released.Count != 0 && released.TryGetValue(joint.Pointer, out var state) &&
                rig != null && !rig.Kinematic && !rig._releasedToRagdoll && !joint._broken)
            {
                state.LimitRotation();
                if (state.Strength >= 1f) joint.ConfigurableJoint.slerpDrive = default;
            }
        }

        internal static void Sync(StudioVariation variation, int nextPhase, float time, bool mirror, Animator rider)
        {
            if ((variation.RagdollBranches == null && variation.RagdollKeys == null) || rider == null) { Restore(); return; }
            bool anyStrength = false;
            for (int limb = 0; limb < strengths.Length; limb++)
            {
                strengths[limb] = variation.RagdollStrength(nextPhase, limb, time);
                anyStrength |= strengths[limb] > .0001f;
            }
            if (!anyStrength) { Restore(); return; }
            if (active != variation || phase != nextPhase || owner != rider || mirrored != mirror || rig == null ||
                (rig._animatedPhysicsJoints != null && jointArray != rig._animatedPhysicsJoints.Pointer))
            {
                Restore();
                rig = rider.GetComponentInParent<AnimatedRagdoll>();
                active = variation;
                phase = nextPhase;
                owner = rider;
                mirrored = mirror;
                jointArray = rig?._animatedPhysicsJoints?.Pointer ?? IntPtr.Zero;
            }
            if (rig == null) return;
            if (rig.Kinematic || rig._releasedToRagdoll || rig._animatedPhysicsJoints == null) { Restore(); return; }
            desired.Clear();
            Array.Clear(freeContacts, 0, freeContacts.Length);
            for (int limb = 0; limb < freeContacts.Length; limb++)
            {
                float strength = strengths[limb];
                if (strength <= .0001f || !LateNativeHooks.EnsureRagdollMotors()) continue;
                string target = variation.RagdollRoot(phase, limb);
                if (mirror) target = StudioTargets.Mirror(target);
                if (branchRoots[limb] != target)
                {
                    branchRoots[limb] = target;
                    branchJoints[limb].Clear();
                    var root = StudioRuntimePlayer.Target(rider, null, target);
                    if (root != null)
                        foreach (var joint in rig._animatedPhysicsJoints)
                        {
                            var bone = joint?.AnimatedBone;
                            if (bone != null && (bone == root || bone.IsChildOf(root))) branchJoints[limb].Add(joint);
                        }
                }
                foreach (var joint in branchJoints[limb])
                {
                    if (joint.ConfigurableJoint == null ||
                        joint.JointBody == null || joint.JointBody.isKinematic || joint._broken) continue;
                    if (!released.TryGetValue(joint.Pointer, out var state))
                    {
                        state = new ReleasedJoint(joint);
                        released.Add(joint.Pointer, state);
                        joint.ResetPIDErrors();
                        joint.JointBody.WakeUp();
                    }
                    state.SetStrength(strength);
                    desired.Add(joint.Pointer);
                    freeContacts[StudioTargets.BranchLimb(target)] = true;
                }
            }
            obsolete.Clear();
            foreach (var entry in released)
                if (!desired.Contains(entry.Key))
                {
                    RestoreJoint(entry.Value);
                    obsolete.Add(entry.Key);
                }
            foreach (var pointer in obsolete) released.Remove(pointer);
        }

        private static void RestoreJoint(ReleasedJoint entry)
        {
            var joint = entry.Joint;
            var motor = joint.ConfigurableJoint;
            if (motor == null || joint._broken || rig == null || rig._releasedToRagdoll) return;
            var drive = motor.slerpDrive;
            if (drive.positionSpring == 0 && drive.positionDamper == 0 && drive.maximumForce == 0)
                motor.slerpDrive = entry.Drive;
            entry.RestoreLimits(motor);
            joint._jointDrivesNeedResetting = true;
            joint.ResetPIDErrors();
        }

        internal static void Restore()
        {
            if (active == null && !Any && rig == null) return;
            foreach (var entry in released.Values) RestoreJoint(entry);
            released.Clear();
            desired.Clear();
            obsolete.Clear();
            Array.Clear(freeContacts, 0, freeContacts.Length);
            Array.Clear(branchRoots, 0, branchRoots.Length);
            foreach (var joints in branchJoints) joints.Clear();
            active = null;
            owner = null;
            rig = null;
            jointArray = IntPtr.Zero;
        }
    }

    internal static class StudioRagdollMotorPatch
    {
        private static void Prefix(AnimatedRagdollJoint __instance, ref float __2) =>
            __2 *= StudioRagdoll.MotorWeight(__instance);

        private static void Postfix(AnimatedRagdollJoint __instance) => StudioRagdoll.FinishMotor(__instance);
    }

    internal static class StudioRagdollPidPatch
    {
        private static bool Prefix(AnimatedRagdollJoint __instance, out float __state)
        {
            __state = float.NaN;
            float weight = StudioRagdoll.MotorWeight(__instance);
            if (weight >= 1f) return true;
            if (weight <= 0f) { __instance.ResetPIDErrors(); return false; }
            __state = __instance.PositionalStrength;
            __instance.PositionalStrength *= weight;
            return true;
        }

        private static void Finalizer(AnimatedRagdollJoint __instance, float __state)
        {
            if (!float.IsNaN(__state)) __instance.PositionalStrength = __state;
        }
    }

    internal static class StudioRagdollReducerPatch
    {
        private static bool Prefix(AnimatedRagdollJoint __instance, ref float __0, ref float __1)
        {
            float weight = StudioRagdoll.MotorWeight(__instance);
            __0 *= weight;
            __1 *= weight;
            return weight > 0f;
        }
    }
}
