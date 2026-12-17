using System;
using System.Reflection;
using Il2CppMashBox.Addons.PhysicsDrivenAnimation;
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
    private static object Invoke(Type patch, string method, params object[] args) =>
        patch.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
    private static bool Near(float a, float b) => Math.Abs(a - b) < .00001f;

    private static AnimatedRagdollJoint Joint(Transform bone) => new()
    {
        AnimatedBone = bone,
        JointBody = new Rigidbody(),
        ConfigurableJoint = new ConfigurableJoint
        {
            slerpDrive = new JointDrive { positionSpring = 100, positionDamper = 20, maximumForce = 80 },
            angularXMotion = ConfigurableJointMotion.Limited,
            angularYMotion = ConfigurableJointMotion.Limited,
            angularZMotion = ConfigurableJointMotion.Limited,
            lowAngularXLimit = new SoftJointLimit { limit = -20, bounciness = .2f },
            highAngularXLimit = new SoftJointLimit { limit = 60 },
            angularYLimit = new SoftJointLimit { limit = 30 },
            angularZLimit = new SoftJointLimit { limit = 40 }
        }
    };

    private static void NativeMotorPass(AnimatedRagdollJoint joint)
    {
        object[] args = { joint, 1f };
        Invoke(typeof(StudioRagdollMotorPatch), "Prefix", args);
        float weight = (float)args[1];
        joint.TargetUpdates++;
        joint.ConfigurableJoint.slerpDrive = new JointDrive
        {
            positionSpring = 100 * weight,
            positionDamper = 20 * weight,
            maximumForce = 80 * weight
        };
        joint.ConfigurableJoint.angularXMotion = ConfigurableJointMotion.Free;
        joint.ConfigurableJoint.angularYMotion = ConfigurableJointMotion.Free;
        joint.ConfigurableJoint.angularZMotion = ConfigurableJointMotion.Free;
        Invoke(typeof(StudioRagdollMotorPatch), "Postfix", joint);
    }

    private static void Main()
    {
        var lowerArm = new Transform { Name = "RightLowerArm" };
        var hand = new Transform { Name = "RightHand", parent = lowerArm };
        var leftArm = new Transform { Name = "LeftLowerArm" };
        var first = Joint(lowerArm);
        var child = Joint(hand);
        var other = Joint(leftArm);
        var rig = new AnimatedRagdoll { _animatedPhysicsJoints = new[] { first, child, other } };
        var rider = new Animator { Rig = rig };
        rider.Bones["RightLowerArm"] = lowerArm;
        rider.Bones["RightHand"] = hand;
        rider.Bones["LeftLowerArm"] = leftArm;
        var variation = new StudioVariation { Name = "Strength test", TrickKey = "Test" };
        variation.SetRagdollKey(2, "RightLowerArm", 0f, 0f);
        variation.SetRagdollKey(2, "RightLowerArm", 1f, 1f);
        StudioRagdoll.Sync(variation, 2, .5f, false, rider);
        Check(StudioRagdoll.Any && StudioRagdoll.FreeContact(1) && !StudioRagdoll.FreeContact(0),
            "partial ragdoll releases contact only for its own physical limb");
        Check(Near(StudioRagdoll.MotorWeight(first), .5f) && Near(StudioRagdoll.MotorWeight(child), .5f) &&
            StudioRagdoll.MotorWeight(other) == 1f, "partial strength reaches the selected branch and its descendants only");
        NativeMotorPass(first);
        NativeMotorPass(first);
        Check(Near(first.ConfigurableJoint.slerpDrive.positionSpring, 50f) && Near(first.ConfigurableJoint.slerpDrive.maximumForce, 40f) &&
            first.TargetUpdates == 2, "native target updates continue while drive scaling remains stable across passes");
        Check(first.ConfigurableJoint.lowAngularXLimit.limit == -20f && first.ConfigurableJoint.highAngularXLimit.limit == 60f &&
            first.ConfigurableJoint.angularXMotion == ConfigurableJointMotion.Limited, "equipped rotation limits survive native settings changes");
        var liveLimit = first.ConfigurableJoint.lowAngularXLimit;
        liveLimit.bounciness = .8f;
        first.ConfigurableJoint.lowAngularXLimit = liveLimit;
        StudioRagdoll.FinishMotor(first);
        Check(first.ConfigurableJoint.lowAngularXLimit.bounciness == .8f, "limiting an angle keeps current native bounce settings");
        int lookups = StudioRuntimePlayer.TargetLookups, hierarchyReads = lowerArm.HierarchyReads, writes = first.ConfigurableJoint.Writes;
        for (int i = 0; i < 100; i++) StudioRagdoll.Sync(variation, 2, .5f, false, rider);
        Check(StudioRuntimePlayer.TargetLookups == lookups && lowerArm.HierarchyReads == hierarchyReads &&
            first.ConfigurableJoint.Writes == writes, "constant strength reuses branch matches without repeated hierarchy scans or drive writes");

        object[] pid = { first, 0f };
        bool runPid = (bool)Invoke(typeof(StudioRagdollPidPatch), "Prefix", pid);
        Check(runPid && Near(first.PositionalStrength, .35f), "partial positional motor scales native strength");
        try { throw new InvalidOperationException("native failure fixture"); }
        catch (InvalidOperationException) { Invoke(typeof(StudioRagdollPidPatch), "Finalizer", first, pid[1]); }
        Check(Near(first.PositionalStrength, .7f), "the finalizer restores positional strength after a native exception");
        object[] reducer = { first, 2f, 3f };
        Check((bool)Invoke(typeof(StudioRagdollReducerPatch), "Prefix", reducer) && Near((float)reducer[1], 1f) &&
            Near((float)reducer[2], 1.5f), "optional native pose correction follows partial motor strength");

        StudioRagdoll.Sync(variation, 2, 1f, false, rider);
        NativeMotorPass(first);
        Check(first.ConfigurableJoint.slerpDrive.positionSpring == 0f && first.ConfigurableJoint.slerpDrive.maximumForce == 0f &&
            first.TargetUpdates == 3, "full release zeros the motor while keeping native target tracking");
        pid = new object[] { first, 0f };
        Check(!(bool)Invoke(typeof(StudioRagdollPidPatch), "Prefix", pid), "full release stops positional pulling");
        Invoke(typeof(StudioRagdollPidPatch), "Finalizer", first, pid[1]);
        Check(Near(first.PositionalStrength, .7f), "full release keeps the native positional setting intact");
        reducer = new object[] { first, 2f, 3f };
        Check(!(bool)Invoke(typeof(StudioRagdollReducerPatch), "Prefix", reducer), "full release stops native pose correction");
        first._jointDrivesNeedResetting = false;
        StudioRagdoll.Sync(variation, 2, .5f, false, rider);
        Check(first._jointDrivesNeedResetting, "returning from full release requests a fresh native motor drive");
        NativeMotorPass(first);
        Check(first.ConfigurableJoint.slerpDrive.positionSpring == 50f, "returning from release restores the partial drive");

        rig._releasedToRagdoll = true;
        Check(StudioRagdoll.MotorWeight(first) == 1f, "a native bail immediately bypasses authored motor control");
        StudioRagdoll.Sync(variation, 2, .5f, false, rider);
        Check(!StudioRagdoll.Any && !StudioRagdoll.FreeContact(1), "native bail clears tracked joints and contact overrides");
        rig._releasedToRagdoll = false;
        StudioRagdoll.Sync(variation, 2, .5f, false, rider);
        Check(StudioRagdoll.Any, "a recovered rig can reacquire its strength track");
        rig.Kinematic = true;
        StudioRagdoll.Sync(variation, 2, .5f, false, rider);
        Check(!StudioRagdoll.Any, "a kinematic rig releases authored motor state");
        rig.Kinematic = false;

        StudioRagdoll.Sync(variation, 2, 0f, false, rider);
        Check(!StudioRagdoll.Any && !StudioRagdoll.FreeContact(1), "zero ragdoll amount restores contact and native motor ownership");
        var waitingRider = new Animator();
        waitingRider.Bones["RightLowerArm"] = lowerArm;
        StudioRagdoll.Sync(variation, 2, .5f, false, waitingRider);
        waitingRider.Rig = rig;
        StudioRagdoll.Sync(variation, 2, .5f, false, waitingRider);
        Check(StudioRagdoll.Any, "an initially unavailable rig is retried once it becomes ready");
        var replacement = Joint(lowerArm);
        rig._animatedPhysicsJoints = new[] { replacement, child, other };
        StudioRagdoll.Sync(variation, 2, .5f, false, waitingRider);
        Check(StudioRagdoll.MotorWeight(first) == 1f && Near(StudioRagdoll.MotorWeight(replacement), .5f),
            "reinitialized native joint arrays invalidate matched branch caches");
        StudioRagdoll.Restore();
        rig._animatedPhysicsJoints = new[] { first, child, other };
        first._lowAngularXLimit = 0f;
        first._highAngularXLimit = 0f;
        StudioRagdoll.Sync(variation, 2, .5f, false, rider);
        Check(first.ConfigurableJoint.angularXMotion == ConfigurableJointMotion.Locked, "a zero anatomical angle remains locked");
        StudioRagdoll.Restore();
        var legacy = new StudioVariation { Name = "Legacy", TrickKey = "Test" };
        legacy.SetRagdollBranch(2, "RightLowerArm", true);
        StudioRagdoll.Sync(legacy, 2, .2f, true, rider);
        Check(StudioRagdoll.FreeContact(0) && !StudioRagdoll.FreeContact(1) && StudioRagdoll.MotorWeight(other) == 0f,
            "legacy phase releases and mirror routing remain supported");
        StudioRagdoll.Restore();
        int noTrackLookups = StudioRuntimePlayer.TargetLookups;
        StudioRagdoll.Sync(new StudioVariation(), 2, .5f, false, rider);
        Check(StudioRuntimePlayer.TargetLookups == noTrackLookups, "variations without ragdoll tracks skip native rig discovery");
        Console.WriteLine($"PASS: {checks} ragdoll strength, native motor contract and rotation-limit checks.");
    }
}
