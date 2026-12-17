using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityEngine
{
    public struct Vector2 { public static Vector2 zero => default; }
    public static class Mathf
    {
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Clamp(float x, float min, float max) => Math.Clamp(x, min, max);
        public static float Clamp01(float x) => Math.Clamp(x, 0, 1);
        public static float Round(float x) => MathF.Round(x);
        public static float Abs(float x) => Math.Abs(x);
        public static float DeltaAngle(float a, float b) => (b - a + 540) % 360 - 180;
    }
    public class AnimationClip { public string name; public float length = 1, frameRate = 30; }
    public static class Application { public static string dataPath = Path.Combine(Path.GetTempPath(), "StudioClipboardFixture", "Game_Data"); }
    public static class Time { public static float unscaledDeltaTime = 1f / 60; }
    public static class Resources { public static T[] FindObjectsOfTypeAll<T>() => Array.Empty<T>(); }
}
namespace UnityEngine.EventSystems
{
    public class EventSystem
    {
        public bool enabled;
        public GameObject gameObject = new();
    }
    public class GameObject { public Scene scene = new(); }
    public class Scene { public bool IsValid() => true; public bool isLoaded = true; }
}
namespace UnityEngine.InputSystem
{
    public class KeyControl { public bool isPressed, wasPressedThisFrame; }
    public class Keyboard
    {
        public static Keyboard current;
        public KeyControl escapeKey = new(), leftCtrlKey = new(), rightCtrlKey = new(), sKey = new(), cKey = new(), vKey = new(),
            spaceKey = new(), kKey = new(), deleteKey = new(), leftArrowKey = new(), rightArrowKey = new(), homeKey = new(), endKey = new(),
            zKey = new(), leftShiftKey = new(), rightShiftKey = new();
    }
}
namespace rowemod.Utils { internal static class Log { internal static void Warning(string message) { } internal static void Msg(string message) { } } }
namespace rowemod
{
    internal static class Menu { internal static bool isOpen = true; }
    internal static class Main
    {
        internal static bool IsGameMainMenuActive = true, playableSceneLoaded;
        internal static void OpenRoweModMenu() => Menu.isOpen = true;
        internal static void CloseRoweModMenu() => Menu.isOpen = false;
    }
}
namespace rowemod.Mods
{
    internal static class RemoteKillSwitched { internal static bool isModEnabled = true; }
    internal static class ControllerMenuInput { internal static void SetGameplayInputBlocked(bool blocked) { } }
    internal static class TrickAnimationEditor
    {
        internal static List<StudioSource> StudioSources() => new();
        internal static void StudioUseStock(StudioSource source) { }
    }
    internal static class StudioRuntimePlayer { internal static void Restore() { } }
    internal sealed class StudioSource
    {
        internal string Key, Name;
        internal readonly AnimationClip[] Clips = Enumerable.Range(0, 8).Select(i => new AnimationClip { name = "clip" + i }).ToArray();
        internal AnimationClip Clip(int phase, bool bike) => Clips[phase + (bike ? 4 : 0)];
        internal readonly Dictionary<(int phase, string target), (Vector3 position, Quaternion rotation)> Native = new();
    }
    internal static partial class RuntimeAnimationStudio
    {
        private static void ReleaseGizmo() { }
        private static void SyncFields() { }
        private static string NiceTarget(string target) => target;
    }
    internal sealed class StudioBikeGeometry
    {
        private readonly Transform frame, bars;
        private readonly StudioBikeBearing steering;
        internal StudioBikeGeometry(Transform frame, Transform bars)
        {
            this.frame = frame; this.bars = bars;
            var pivot = frame.TransformPoint(new Vector3(0, .07f, .03f));
            steering = new StudioBikeBearing(frame, bars, pivot, pivot, frame.rotation * Vector3.up, frame.rotation * Quaternion.Euler(18, 0, 0));
        }
        internal void ConstrainNativeBike() { }
        internal Vector3 ControlPivot(Transform node) => steering.Pivot;
        internal Quaternion ControlBasis(Transform node) => steering.Basis;
        internal void Apply(Transform node, StudioPose pose, float weight) => StudioBikeBearing.Apply(node, ControlPivot(node), ControlBasis(node),
            new Vector3(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z), new Vector3(pose.Position.X, pose.Position.Y, pose.Position.Z), weight,
            node == frame ? bars : null);
    }
    internal sealed partial class StudioPreviewStage : IDisposable
    {
        internal const string SceneName = "ClipboardTest";
        internal readonly Dictionary<string, Transform> Nodes = new();
        internal readonly float[] ContactWeights = new float[4];
        private StudioBikeGeometry geometry;
        internal bool FailPaste;
        internal void Create() { }
        public void Dispose() => Nodes.Clear();
        internal Transform Target(string target) => Nodes.GetValueOrDefault(target);
        internal void SetGeometry() => geometry = new StudioBikeGeometry(Target("Bike:Frame"), Target("Bike:Bars"));
        internal bool HasContactTarget(int limb, int id) => true;
        internal int SampledContactTarget(int limb) => 0;
        internal void CaptureContact(StudioContactKey key) => CaptureContact(key, 0);
        private void CaptureContact(StudioContactKey key, int id)
        {
            key.HasAnchor = true; key.TargetId = id;
            var position = Target("Bike:Frame").InverseTransformPoint(Target("LeftHand").position);
            key.AnchorPosition = new StudioVector(position.x, position.y, position.z);
        }
        private void SampleClips(StudioSource source, int phase, float time)
        {
            if (FailPaste) throw new InvalidOperationException("Fixture sample failure");
            foreach (var item in Nodes)
            {
                var native = source.Native.GetValueOrDefault((phase, item.Key), (Vector3.zero, Quaternion.identity));
                item.Value.localPosition = native.Item1;
                item.Value.localRotation = native.Item2;
            }
        }
        private void ApplyPose(string target, StudioPose pose, float weight)
        {
            var node = Target(target); if (node == null) return;
            if (target.StartsWith("Bike:") && geometry != null) geometry.Apply(node, pose, weight);
            else
            {
                node.localPosition += new Vector3(pose.Position.X, pose.Position.Y, pose.Position.Z) * weight;
                node.localRotation *= Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z), weight);
            }
        }
        private void SamplePose(StudioSource source, StudioVariation variation, int phase, float time, string draftTarget, StudioPose? draft, bool solveContacts)
        {
            SampleClips(source, phase, time);
            foreach (var target in StudioTargets.Rider.Concat(StudioTargets.Bike))
                ApplyPose(target, draft.HasValue && target == draftTarget ? draft.Value : variation?.Evaluate(phase, target, time) ?? default, 1);
            var blend = variation?.BlendInto(phase);
            float weight = blend?.Weight(blend.FromPhase, time) ?? 0;
            if (weight > 0)
                foreach (var offset in blend.Offsets) ApplyPose(offset.Target, new StudioPose(offset.Rotation, offset.Position), weight);
            for (int limb = 0; limb < ContactWeights.Length; limb++)
                ContactWeights[limb] = variation?.Contact(phase, limb, time) == StudioContactMode.Free ? 0 : 1;
        }
        internal void Sample(StudioSource source, StudioVariation variation, int phase, float time, string draftTarget, StudioPose? draft) =>
            SamplePose(source, variation, phase, time, draftTarget, draft, true);
        internal StudioPhaseBlend BuildBlend(StudioSource source, StudioVariation variation, int fromPhase, int phase, float duration) =>
            new() { FromPhase = fromPhase, Phase = phase, Duration = duration };
    }
}
