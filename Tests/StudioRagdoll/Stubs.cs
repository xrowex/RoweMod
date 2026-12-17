using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public struct JointDrive { public float positionSpring, positionDamper, maximumForce; }
    public enum ConfigurableJointMotion { Locked, Limited, Free }
    public struct SoftJointLimit { public float limit, bounciness, contactDistance; }
    public static class Mathf
    {
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
    }
    public sealed class ConfigurableJoint
    {
        private JointDrive drive;
        private SoftJointLimit low, high, side, twist;
        private ConfigurableJointMotion x, y, z;
        public int Writes;
        public JointDrive slerpDrive { get => drive; set { drive = value; Writes++; } }
        public SoftJointLimit lowAngularXLimit { get => low; set { low = value; Writes++; } }
        public SoftJointLimit highAngularXLimit { get => high; set { high = value; Writes++; } }
        public SoftJointLimit angularYLimit { get => side; set { side = value; Writes++; } }
        public SoftJointLimit angularZLimit { get => twist; set { twist = value; Writes++; } }
        public ConfigurableJointMotion angularXMotion { get => x; set { x = value; Writes++; } }
        public ConfigurableJointMotion angularYMotion { get => y; set { y = value; Writes++; } }
        public ConfigurableJointMotion angularZMotion { get => z; set { z = value; Writes++; } }
    }
    public sealed class Rigidbody
    {
        public bool isKinematic;
        public int Wakes;
        public void WakeUp() => Wakes++;
    }
    public class Transform
    {
        public string Name;
        public Transform parent;
        public int HierarchyReads;
        public bool IsChildOf(Transform root)
        {
            root.HierarchyReads++;
            for (var current = parent; current != null; current = current.parent)
                if (current == root) return true;
            return false;
        }
    }
    public sealed class Animator
    {
        public Il2CppMashBox.Addons.PhysicsDrivenAnimation.AnimatedRagdoll Rig;
        public readonly Dictionary<string, Transform> Bones = new();
        public T GetComponentInParent<T>() where T : class => Rig as T;
    }
}

namespace Il2CppMashBox.Addons.PhysicsDrivenAnimation
{
    public sealed class PhysicsJointUpdateSettings { }
    public sealed class AnimatedRagdoll
    {
        public bool Kinematic, _releasedToRagdoll;
        public JointArray _animatedPhysicsJoints;
    }
    public sealed class JointArray : IEnumerable<AnimatedRagdollJoint>
    {
        private static int nextPointer;
        public readonly IntPtr Pointer = new(++nextPointer);
        private readonly AnimatedRagdollJoint[] joints;
        private JointArray(AnimatedRagdollJoint[] values) => joints = values;
        public static implicit operator JointArray(AnimatedRagdollJoint[] values) => new(values);
        public IEnumerator<AnimatedRagdollJoint> GetEnumerator() => ((IEnumerable<AnimatedRagdollJoint>)joints).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
    public sealed class AnimatedRagdollJoint
    {
        private static int nextPointer;
        public readonly IntPtr Pointer = new(++nextPointer);
        public UnityEngine.Transform AnimatedBone;
        public UnityEngine.ConfigurableJoint ConfigurableJoint;
        public UnityEngine.Rigidbody JointBody;
        public float _lowAngularXLimit = -45, _highAngularXLimit = 90, _angularYLimit = 60, _angularZLimit = 60;
        public float PositionalStrength = .7f;
        public bool _broken, _jointDrivesNeedResetting;
        public int Resets, TargetUpdates;
        public void ResetPIDErrors() => Resets++;
    }
}

namespace rowemod.Mods
{
    internal static class Main { internal static readonly object StudioHarmony = new(); }
    internal static partial class LateNativeHooks
    {
        private static readonly HashSet<string> ReadyGroups = new();
        private static void InstallGroup(object harmony, string name, params Hook[] hooks) => ReadyGroups.Add(name);
        private sealed class Hook
        {
            internal Hook(Type type, string method, long rva, Type patch, params Type[] arguments) { }
        }
    }
    internal static class StudioRuntimePlayer
    {
        internal static int TargetLookups;
        internal static UnityEngine.Transform Target(UnityEngine.Animator rider, UnityEngine.Animator bike, string target)
        {
            TargetLookups++;
            return rider.Bones.TryGetValue(target, out var bone) ? bone : null;
        }
    }
}
