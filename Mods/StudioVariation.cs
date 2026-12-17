using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace rowemod.Mods
{
    // Runtime authoring data, independent of UnityEditor and native game objects.
    public sealed class StudioVariation
    {
        public int Version = 1;
        public string Id = Guid.NewGuid().ToString("N"), Name, TrickKey;
        public string[] RiderClips = new string[4], BikeClips = new string[4];
        public bool MirrorEdits = true;
        public List<StudioPoseKey> Keys = new();
        public List<StudioContactKey> Contacts = new();
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<StudioPhaseBlend> Blends;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<StudioRagdollBranch> RagdollBranches;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<StudioRagdollKey> RagdollKeys;

        public string Validate()
        {
            if ((Version != 1 && Version != 2) || !Guid.TryParseExact(Id, "N", out _)) return "Unsupported variation identity.";
            if (string.IsNullOrWhiteSpace(Name) || Name.Length > 100 || string.IsNullOrWhiteSpace(TrickKey) || TrickKey.Length > 256)
                return "Give the variation a name and a base trick.";
            if (RiderClips?.Length != 4 || BikeClips?.Length != 4 || Keys == null || Contacts == null ||
                Keys.Count + Contacts.Count + (RagdollKeys?.Count ?? 0) > 8192)
                return "Invalid animation tracks.";
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var ragdollRoots = new Dictionary<string, string>();
            if (RagdollKeys != null)
                foreach (var key in RagdollKeys)
                {
                    if (key == null || key.Phase < 0 || key.Phase > 3 || StudioTargets.BranchLimb(key.Target) < 0 ||
                        !Finite(key.Time) || key.Time < 0 || key.Time > 1 || !Finite(key.Strength) || key.Strength < 0 || key.Strength > 1)
                        return "Invalid ragdoll strength key.";
                    string track = key.Phase + "|" + StudioTargets.BranchLimb(key.Target);
                    if (!seen.Add("ragdollKey|" + track + "|" + key.Time.ToString("R", System.Globalization.CultureInfo.InvariantCulture)))
                        return "Two ragdoll strength keys occupy the same frame.";
                    if (ragdollRoots.TryGetValue(track, out string root) && root != key.Target)
                        return "A ragdoll strength track must use one limb root.";
                    ragdollRoots[track] = key.Target;
                }
            if (RagdollBranches != null)
                foreach (var branch in RagdollBranches)
                    if (branch == null || branch.Phase < 0 || branch.Phase > 3 ||
                        StudioTargets.BranchLimb(branch.Target) < 0 ||
                        !seen.Add("ragdoll|" + branch.Phase + "|" + StudioTargets.BranchLimb(branch.Target)))
                        return "Invalid ragdoll branch.";
            foreach (var key in Keys)
            {
                if (key == null || key.Phase < 0 || key.Phase > 3 || !Finite(key.Time) || key.Time < 0 || key.Time > 1 ||
                    !StudioTargets.Contains(key.Target) || !key.Rotation.Valid(1440) || !key.Position.Valid(2)) return "Invalid pose key.";
                if (!seen.Add(key.Phase + "|" + key.Target + "|" + key.Time.ToString("R", System.Globalization.CultureInfo.InvariantCulture)))
                    return "Two pose keys occupy the same frame.";
            }
            foreach (var key in Contacts)
            {
                if (key == null || key.Phase < 0 || key.Phase > 3 || key.Limb < 0 || key.Limb > 3 ||
                    !Finite(key.Time) || key.Time < 0 || key.Time > 1 || !Enum.IsDefined(typeof(StudioContactMode), key.Mode) ||
                    (key.HasAnchor && (key.TargetId < 0 || key.TargetId > 3 || !key.AnchorPosition.Valid(4) || !key.AnchorRotation.Valid(1440))) ||
                    (key.UseBikeTarget && (key.Mode != StudioContactMode.Locked ||
                        StudioTargets.ContactTargetName(key.Limb, key.TargetId) == null))) return "Invalid contact key.";
                if (!seen.Add("contact|" + key.Phase + "|" + key.Limb + "|" + key.Time.ToString("R", System.Globalization.CultureInfo.InvariantCulture))) return "Two contact keys occupy the same frame.";
            }
            if (Blends != null)
                foreach (var blend in Blends)
                {
                    if (blend == null || blend.FromPhase < 0 || blend.Phase > 3 || blend.FromPhase >= blend.Phase ||
                        !Finite(blend.Duration) || blend.Duration <= 0 || blend.Duration > 1 || blend.Offsets == null ||
                        !seen.Add("blend|" + blend.Phase)) return "Invalid phase blend.";
                    foreach (var offset in blend.Offsets)
                        if (offset == null || !StudioTargets.Contains(offset.Target) || !offset.Rotation.Valid(180) || !offset.Position.Valid(2) ||
                            !seen.Add("blend|" + blend.Phase + "|" + offset.Target)) return "Invalid phase blend offset.";
                }
            return null;
        }
        internal StudioPhaseBlend BlendInto(int phase) => Blends?.Find(blend => blend.Phase == phase);
        internal string RagdollRoot(int phase, int limb) =>
            RagdollKeys?.Find(key => key.Phase == phase && StudioTargets.BranchLimb(key.Target) == limb)?.Target ??
            RagdollBranches?.Find(branch => branch.Phase == phase && StudioTargets.BranchLimb(branch.Target) == limb)?.Target;
        internal StudioRagdollKey RagdollKeyAt(int phase, int limb, float time)
        {
            if (RagdollKeys == null || !Finite(time)) return null;
            StudioRagdollKey before = null, first = null;
            foreach (var key in RagdollKeys)
            {
                if (key.Phase != phase || StudioTargets.BranchLimb(key.Target) != limb) continue;
                if (first == null || key.Time < first.Time) first = key;
                if (key.Time <= time && (before == null || key.Time > before.Time)) before = key;
            }
            return before ?? first;
        }
        internal float RagdollStrength(int phase, int limb, float time)
        {
            if (!Finite(time)) return 0f;
            var before = RagdollKeyAt(phase, limb, time);
            if (before == null) return RagdollRoot(phase, limb) == null ? 0f : 1f;
            StudioRagdollKey after = null;
            foreach (var key in RagdollKeys)
                if (key.Phase == phase && StudioTargets.BranchLimb(key.Target) == limb && key.Time >= time &&
                    (after == null || key.Time < after.Time)) after = key;
            if (after == null || after.Time <= before.Time) return before.Strength;
            float blend = Math.Clamp((time - before.Time) / (after.Time - before.Time), 0f, 1f);
            blend = blend * blend * (3f - 2f * blend);
            return before.Strength + (after.Strength - before.Strength) * blend;
        }
        internal void SetRagdollKey(int phase, string target, float time, float strength)
        {
            int limb = StudioTargets.BranchLimb(target);
            if (limb < 0 || phase < 0 || phase > 3 || !Finite(time) || time < 0 || time > 1 ||
                !Finite(strength) || strength < 0 || strength > 1) throw new ArgumentOutOfRangeException();
            RagdollKeys ??= new();
            RagdollKeys.RemoveAll(key => key.Phase == phase && StudioTargets.BranchLimb(key.Target) == limb && Math.Abs(key.Time - time) < .00001f);
            foreach (var key in RagdollKeys)
                if (key.Phase == phase && StudioTargets.BranchLimb(key.Target) == limb) key.Target = target;
            RagdollKeys.Add(new StudioRagdollKey { Phase = phase, Target = target, Time = time, Strength = strength });
            RagdollKeys.Sort((a, b) => a.Time.CompareTo(b.Time));
            RagdollBranches?.RemoveAll(branch => branch.Phase == phase && StudioTargets.BranchLimb(branch.Target) == limb);
            if (RagdollBranches?.Count == 0) RagdollBranches = null;
        }
        internal bool RemoveRagdollKey(int phase, int limb, float time)
        {
            if (!Finite(time)) return false;
            int removed = RagdollKeys?.RemoveAll(key => key.Phase == phase && StudioTargets.BranchLimb(key.Target) == limb &&
                Math.Abs(key.Time - time) < .00001f) ?? 0;
            if (RagdollKeys?.Count == 0) RagdollKeys = null;
            return removed > 0;
        }
        internal void SetRagdollBranch(int phase, string target, bool enabled)
        {
            int limb = StudioTargets.BranchLimb(target);
            if (limb < 0 || phase < 0 || phase > 3) throw new ArgumentOutOfRangeException();
            RagdollBranches?.RemoveAll(branch => branch.Phase == phase && StudioTargets.BranchLimb(branch.Target) == limb);
            RagdollKeys?.RemoveAll(key => key.Phase == phase && StudioTargets.BranchLimb(key.Target) == limb);
            if (RagdollKeys?.Count == 0) RagdollKeys = null;
            if (enabled) (RagdollBranches ??= new()).Add(new StudioRagdollBranch { Phase = phase, Target = target });
            if (RagdollBranches?.Count == 0) RagdollBranches = null;
        }
        internal void SetBlend(int phase, StudioPhaseBlend blend)
        {
            Blends?.RemoveAll(existing => existing.Phase == phase);
            if (blend != null) (Blends ??= new List<StudioPhaseBlend>()).Add(blend);
            if (Blends?.Count == 0) Blends = null;
        }
        public StudioContactMode Contact(int phase, int limb, float time)
            => ContactKeyAt(phase, limb, time)?.Mode ?? StudioContactMode.Auto;
        public StudioContactKey ContactKeyAt(int phase, int limb, float time)
        {
            if (!Finite(time)) return null;
            StudioContactKey found = null;
            foreach (var key in Contacts)
                if (key.Phase == phase && key.Limb == limb && key.Time <= time + .00001f && (found == null || key.Time > found.Time)) found = key;
            return found;
        }
        internal IEnumerable<StudioContactSpan> ContactSpans(int phase, int limb)
        {
            float start = 0f;
            StudioContactKey active = null;
            foreach (var key in Contacts.Where(key => key.Phase == phase && key.Limb == limb).OrderBy(key => key.Time))
            {
                if (key.Time > start) yield return new StudioContactSpan(start, key.Time, active);
                start = key.Time;
                active = key;
            }
            if (start < 1f) yield return new StudioContactSpan(start, 1f, active);
        }
        public void SetContact(int phase, int limb, float time, StudioContactMode mode)
        {
            Version = 2;
            Contacts.RemoveAll(k => k.Phase == phase && k.Limb == limb && Math.Abs(k.Time - time) < .00001f);
            Contacts.Add(new StudioContactKey { Phase = phase, Limb = limb, Time = time, Mode = mode });
        }
        public float? AdjacentKey(int phase, float time, int direction, string target = null)
        {
            var times = Keys.Where(k => k.Phase == phase && (target == null || k.Target == target)).Select(k => k.Time)
                .Concat(Contacts.Where(k => k.Phase == phase && (target == null || StudioTargets.Effectors[k.Limb] == target)).Select(k => k.Time))
                .Concat((RagdollKeys ?? Enumerable.Empty<StudioRagdollKey>()).Where(k => k.Phase == phase &&
                    (target == null || StudioTargets.BranchLimb(k.Target) == StudioTargets.BranchLimb(target))).Select(k => k.Time));
            var candidates = times.Where(t => direction > 0 ? t > time + .00001f : t < time - .00001f).Distinct().OrderBy(t => t).ToArray();
            return candidates.Length == 0 ? null : direction > 0 ? candidates[0] : candidates[^1];
        }
        internal static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        public StudioVariation Copy() => JsonConvert.DeserializeObject<StudioVariation>(JsonConvert.SerializeObject(this));
        public StudioPose Evaluate(int phase, string target, float time)
        {
            if (!Finite(time)) return default;
            time = Math.Clamp(time, 0, 1);
            StudioPoseKey before = null, after = null;
            foreach (var key in Keys)
            {
                if (key.Phase != phase || key.Target != target) continue;
                if (key.Time <= time && (before == null || key.Time > before.Time)) before = key;
                if (key.Time >= time && (after == null || key.Time < after.Time)) after = key;
            }
            if (before == null && after == null) return default;
            // Native Loop repeats and Tweak can remain held at normalized time 1.
            // Neither should invent an unkeyed neutral pose at its boundaries.
            if (phase == 2)
            {
                if (before == null) return new StudioPose(after.Rotation, after.Position);
                if (after == null) return new StudioPose(before.Rotation, before.Position);
            }
            float wrapStart = 0, wrapEnd = 0;
            bool wrapped = false;
            if (phase == 1 && (before == null || after == null))
            {
                StudioPoseKey first = null, last = null;
                foreach (var key in Keys)
                    if (key.Phase == phase && key.Target == target)
                    {
                        if (first == null || key.Time < first.Time) first = key;
                        if (last == null || key.Time > last.Time) last = key;
                    }
                if (first == last) return new StudioPose(first.Rotation, first.Position);
                wrapStart = before == null ? last.Time - 1 : last.Time;
                wrapEnd = after == null ? first.Time + 1 : first.Time;
                before = last; after = first; wrapped = true;
            }
            if (before == after && before != null) return new StudioPose(before.Rotation, before.Position);
            float start = wrapped ? wrapStart : before?.Time ?? 0, end = wrapped ? wrapEnd : after?.Time ?? 1;
            float blend = end <= start ? 0 : (time - start) / (end - start);
            blend = blend * blend * (3 - 2 * blend);
            return new StudioPose(StudioVector.Lerp(before?.Rotation ?? default, after?.Rotation ?? default, blend),
                StudioVector.Lerp(before?.Position ?? default, after?.Position ?? default, blend));
        }
        public void SetKey(int phase, string target, float time, StudioPose pose)
        {
            Keys.RemoveAll(k => k.Phase == phase && k.Target == target && Math.Abs(k.Time - time) < .00001f);
            Keys.Add(new StudioPoseKey { Phase = phase, Target = target, Time = time, Rotation = pose.Rotation, Position = pose.Position });
            Keys.Sort((a, b) => a.Time.CompareTo(b.Time));
        }
        public bool MoveKey(int phase, string target, float from, float to)
        {
            if (!Finite(from) || !Finite(to)) return false;
            var key = Keys.FirstOrDefault(k => k.Phase == phase && k.Target == target && Math.Abs(k.Time - from) < .00001f);
            if (key == null || Keys.Any(k => k != key && k.Phase == phase && k.Target == target && Math.Abs(k.Time - to) < .00001f)) return false;
            key.Time = Math.Clamp(to, 0, 1); return true;
        }
    }
    public sealed class StudioRagdollBranch
    {
        public int Phase;
        public string Target;
    }
    public sealed class StudioRagdollKey
    {
        public int Phase;
        public string Target;
        public float Time, Strength;
    }
    public sealed class StudioPhaseBlend
    {
        public int FromPhase, Phase;
        public float Duration;
        public List<StudioBlendOffset> Offsets = new();

        internal float Weight(int fromPhase, float time)
        {
            if (fromPhase != FromPhase || !StudioVariation.Finite(time) || time >= Duration) return 0f;
            float t = Math.Clamp(time / Duration, 0f, 1f);
            return 1f - t * t * (3f - 2f * t);
        }
    }
    public sealed class StudioBlendOffset
    {
        public string Target;
        public StudioVector Rotation, Position;
    }

    internal sealed class StudioSequence
    {
        private readonly float[] durations, starts = new float[4];
        internal float Total { get; }

        internal StudioSequence(float[] durations)
        {
            this.durations = durations;
            for (int i = 0; i < starts.Length; i++)
            {
                starts[i] = Total;
                Total += durations[i];
            }
        }

        internal float Start(int phase) => starts[phase];
        internal float Length(int phase) => durations[phase];
        internal float Position(int phase, float time) => Total <= 0f ? 0f : (starts[phase] + time * durations[phase]) / Total;
        internal float TimeInPhase(int phase, float position)
        {
            if (durations[phase] <= 0f || !StudioVariation.Finite(position)) return 0f;
            float start = Position(phase, 0f), end = Position(phase, 1f);
            return end <= start ? 0f : Math.Clamp((position - start) / (end - start), 0f, 1f);
        }
        internal int Previous(int phase)
        {
            for (int i = phase - 1; i >= 0; i--)
                if (durations[i] > 0) return i;
            return -1;
        }

        internal (int phase, float time) At(float seconds)
        {
            seconds = Math.Clamp(seconds, 0f, Total);
            for (int i = 0; i < durations.Length; i++)
                if (durations[i] > 0 && seconds < starts[i] + durations[i])
                    return (i, (seconds - starts[i]) / durations[i]);
            return (Previous(durations.Length), 1f);
        }
    }
    public sealed class StudioPoseKey
    {
        public int Phase;
        public string Target;
        public float Time;
        public StudioVector Rotation, Position;
    }
    public enum StudioContactMode { Auto, Locked, Free }
    public sealed class StudioContactKey
    {
        public int Phase, Limb;
        public float Time;
        public StudioContactMode Mode;
        public bool HasAnchor;
        public bool UseBikeTarget;
        public int TargetId;
        public StudioVector AnchorPosition, AnchorRotation;
    }
    internal readonly struct StudioContactSpan
    {
        internal readonly float Start, End;
        internal readonly StudioContactKey Contact;

        internal StudioContactSpan(float start, float end, StudioContactKey contact)
        {
            Start = start;
            End = end;
            Contact = contact;
        }

        internal string Label
        {
            get
            {
                var mode = Contact?.Mode ?? StudioContactMode.Auto;
                if (mode == StudioContactMode.Auto) return "Inherited";
                if (mode != StudioContactMode.Locked || (!Contact.HasAnchor && !Contact.UseBikeTarget)) return mode.ToString();
                return "Locked · " + (StudioTargets.ContactTargetName(Contact.Limb, Contact.TargetId) ?? "Bike anchor");
            }
        }
    }
    public struct StudioVector
    {
        public float X, Y, Z;
        public StudioVector(float x, float y, float z) { X = x; Y = y; Z = z; }
        public bool Valid(float max) => StudioVariation.Finite(X) && StudioVariation.Finite(Y) && StudioVariation.Finite(Z) &&
            Math.Abs(X) <= max && Math.Abs(Y) <= max && Math.Abs(Z) <= max;
        public static StudioVector Lerp(StudioVector a, StudioVector b, float t) =>
            new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
    }
    public struct StudioPose
    {
        public StudioVector Rotation, Position;
        public StudioPose(StudioVector rotation, StudioVector position) { Rotation = rotation; Position = position; }
    }
    internal static class StudioTargets
    {
        internal static readonly string[] Effectors = { "LeftHand", "RightHand", "LeftFoot", "RightFoot" };
        private static readonly string[] BranchJoints = {
            "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm", "RightLowerArm", "RightHand",
            "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "RightUpperLeg", "RightLowerLeg", "RightFoot" };
        internal static int BranchLimb(string target)
        {
            int index = Array.IndexOf(BranchJoints, target);
            return index < 0 ? -1 : index / 3;
        }
        internal static bool InBranch(string root, string target)
        {
            int start = Array.IndexOf(BranchJoints, root), end = Array.IndexOf(BranchJoints, target);
            return start >= 0 && end >= start && start / 3 == end / 3;
        }
        private static readonly string[][] ContactTargets =
        {
            new[] { "Left grip", "Seat" },
            new[] { "Right grip", "Seat" },
            new[] { "Left pedal", "Rear tire", "Left peg", "Front tire" },
            new[] { "Right pedal", "Rear tire", "Right peg", "Front tire" }
        };
        internal static string ContactTargetName(int limb, int id) =>
            limb >= 0 && limb < ContactTargets.Length && id >= 0 && id < ContactTargets[limb].Length ? ContactTargets[limb][id] : null;
        internal static readonly string[] ContactPaths = {
            "Character_Reference/LeftHandIK/LeftHand_IKWeight", "Character_Reference/RightHandIK/RightHand_IKWeight",
            "Character_Reference/LeftFootIK/LeftFoot_IKWeight", "Character_Reference/RightFootIK/RightFoot_IKWeight" };
        internal static readonly string[] ContactIdPaths = {
            "Character_Reference/LeftHandIK/LeftHand_IKTarget_ID", "Character_Reference/RightHandIK/RightHand_IKTarget_ID",
            "Character_Reference/LeftFootIK/LeftFootIK_Target_ID", "Character_Reference/RightFootIK/RightFootIK_Target_ID" };
        internal static readonly string[] Rider = { "Hips", "Spine", "Chest", "Neck", "Head", "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand",
            "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand", "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "LeftToes", "RightUpperLeg", "RightLowerLeg", "RightFoot", "RightToes" };
        internal static readonly string[] Bike = { "Bike:Frame", "Bike:Bars", "Bike:Cranks", "Bike:LeftPedal", "Bike:RightPedal", "Bike:FrontWheel", "Bike:RearWheel" };
        internal static readonly string[] BikePaths = { "Joints/Frame_Joint", "Joints/Bars_Joint", "Joints/Frame_Joint/DriveTrain_Joint",
            "Joints/Frame_Joint/DriveTrain_Joint/LeftPedal_Joint", "Joints/Frame_Joint/DriveTrain_Joint/RightPedal_Joint",
            "Joints/Bars_Joint/FrontWheel_Joint", "Joints/Frame_Joint/BackWheel_Joint" };
        internal static bool Contains(string target) => Array.IndexOf(Rider, target) >= 0 || Array.IndexOf(Bike, target) >= 0;
        internal static string Mirror(string target) => target.StartsWith("Left", StringComparison.Ordinal) ? "Right" + target.Substring(4) :
            target.StartsWith("Right", StringComparison.Ordinal) ? "Left" + target.Substring(5) :
            target == "Bike:LeftPedal" ? "Bike:RightPedal" : target == "Bike:RightPedal" ? "Bike:LeftPedal" : target;
        internal static StudioPose Reflect(StudioPose pose) => new(new StudioVector(pose.Rotation.X, -pose.Rotation.Y, -pose.Rotation.Z),
            new StudioVector(-pose.Position.X, pose.Position.Y, pose.Position.Z));
    }
    internal sealed class StudioLibrary
    {
        private readonly string root;
        internal readonly List<StudioVariation> Variations = new();
        internal Dictionary<string, string> Bindings = new(StringComparer.Ordinal);
        private Dictionary<string, StudioVariation> applied = new(StringComparer.Ordinal);
        private bool assignmentsNeedUpgrade;
        private sealed class Assignments
        {
            public int Version = 1;
            public Dictionary<string, StudioVariation> Applied = new(StringComparer.Ordinal);
        }
        private const int MaxAssignmentBytes = 16 * 1024 * 1024;
        internal StudioLibrary(string folder) { root = Path.GetFullPath(folder); }
        private static readonly JsonSerializerSettings JsonSettings = new() { TypeNameHandling = TypeNameHandling.None, MaxDepth = 16 };
        internal void Load()
        {
            Variations.Clear(); Bindings.Clear(); applied.Clear(); assignmentsNeedUpgrade = false;
            if (!Directory.Exists(root)) return;
            foreach (string path in Directory.GetFiles(root, "*.variation.json").Take(1024))
            {
                try
                {
                    if (new FileInfo(path).Length > 4 * 1024 * 1024) continue;
                    var value = JsonConvert.DeserializeObject<StudioVariation>(File.ReadAllText(path), JsonSettings);
                    if (value?.Validate() == null && value != null && Path.GetFileName(path) == value.Id + ".variation.json" && !Variations.Any(v => v.Id == value.Id))
                        Variations.Add(value);
                }
                catch (JsonException) { }
            }
            string bindingsPath = Path.Combine(root, "assignments.json");
            if (File.Exists(bindingsPath) && new FileInfo(bindingsPath).Length <= MaxAssignmentBytes)
            {
                try
                {
                    var document = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(bindingsPath));
                    if (document["Version"] != null)
                    {
                        var entries = document.ToObject<Assignments>(JsonSerializer.Create(JsonSettings));
                        if (entries?.Version == 1 && entries.Applied != null)
                            foreach (var pair in entries.Applied)
                                if (pair.Value != null && pair.Value.Validate() == null && pair.Key == pair.Value.TrickKey &&
                                    Variations.Any(v => v.Id == pair.Value.Id && v.TrickKey == pair.Key))
                                { applied[pair.Key] = pair.Value.Copy(); Bindings[pair.Key] = pair.Value.Id; }
                    }
                    else
                    {
                        // Read the first prototype's ID-only assignments without changing its files.
                        var entries = document.ToObject<Dictionary<string, string>>(JsonSerializer.Create(JsonSettings));
                        if (entries != null) foreach (var pair in entries)
                        {
                            var value = Variations.FirstOrDefault(v => v.Id == pair.Value && v.TrickKey == pair.Key);
                            if (value != null) { applied[pair.Key] = value.Copy(); Bindings[pair.Key] = value.Id; }
                        }
                        assignmentsNeedUpgrade = true;
                    }
                }
                catch (JsonException) { }
            }
        }
        internal void Save(StudioVariation variation)
        {
            string error = variation.Validate(); if (error != null) throw new InvalidDataException(error);
            if (assignmentsNeedUpgrade) WriteAssignments(new Dictionary<string, StudioVariation>(applied, StringComparer.Ordinal));
            Write(Path.Combine(root, variation.Id + ".variation.json"), JsonConvert.SerializeObject(variation, Formatting.Indented));
            Variations.RemoveAll(v => v.Id == variation.Id); Variations.Add(variation.Copy());
        }
        internal void Assign(StudioVariation variation)
        {
            if (!Variations.Any(v => v.Id == variation.Id && v.TrickKey == variation.TrickKey)) throw new InvalidOperationException("Save the variation first.");
            var next = new Dictionary<string, StudioVariation>(applied, StringComparer.Ordinal) { [variation.TrickKey] = variation.Copy() };
            WriteAssignments(next);
        }
        internal void Reset(string key)
        {
            var next = new Dictionary<string, StudioVariation>(applied, StringComparer.Ordinal); next.Remove(key);
            WriteAssignments(next);
        }
        private void WriteAssignments(Dictionary<string, StudioVariation> next)
        {
            string document = JsonConvert.SerializeObject(new Assignments { Applied = next }, Formatting.Indented);
            if (System.Text.Encoding.UTF8.GetByteCount(document) > MaxAssignmentBytes) throw new InvalidDataException("Applied animation tracks exceed the library size limit.");
            Write(Path.Combine(root, "assignments.json"), document);
            applied = next; Bindings = next.ToDictionary(p => p.Key, p => p.Value.Id, StringComparer.Ordinal); assignmentsNeedUpgrade = false;
        }
        internal StudioVariation Active(string key) => applied.TryGetValue(key, out var value) ? value : null;
        private void Write(string path, string text)
        {
            Directory.CreateDirectory(root); string pending = path + ".tmp"; File.WriteAllText(pending, text);
            if (File.Exists(path)) File.Replace(pending, path, path + ".bak"); else File.Move(pending, path);
        }
    }
}
