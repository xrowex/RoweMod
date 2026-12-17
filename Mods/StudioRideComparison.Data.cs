using System;
using System.Collections.Generic;
using UnityEngine;

namespace rowemod.Mods
{
    internal sealed class StudioRideCaptureWindow
    {
        private int loopCycle = -1;
        private float exitFadeStarted = float.NaN;

        internal bool Allows(int phase, float progress, bool controllerActive, float stateWeight, float now)
        {
            if (!controllerActive)
            {
                if (phase != 3 || stateWeight <= .001f) return false;
                if (float.IsNaN(exitFadeStarted)) exitFadeStarted = now;
                // Preserve the native fade tail, with a bound on stale idle states.
                if (now - exitFadeStarted > .5f) return false;
            }
            else exitFadeStarted = float.NaN;
            if (phase != 1) return true;
            int cycle = (int)Math.Floor(progress);
            if (loopCycle < 0) loopCycle = cycle;
            return cycle == loopCycle;
        }
    }

    internal sealed class StudioRideSample
    {
        internal readonly Vector3[] Points;
        internal readonly bool[] Valid;
        internal float SampleTime;
        internal float RecordedAt;
        internal bool Mirrored;

        internal StudioRideSample(int pointCount)
        {
            Points = new Vector3[pointCount];
            Valid = new bool[pointCount];
        }
    }

    internal sealed class StudioRideHistory
    {
        private const int Capacity = 8;
        private readonly Dictionary<string, StudioRideTake> takes = new(StringComparer.Ordinal);
        private readonly LinkedList<string> order = new();

        internal bool TryGet(string variationId, out StudioRideTake take)
        {
            take = null;
            return variationId != null && takes.TryGetValue(variationId, out take);
        }

        internal void Store(StudioRideTake take)
        {
            if (take == null || take.Count == 0 || string.IsNullOrEmpty(take.VariationId)) return;
            if (takes.TryGetValue(take.VariationId, out var previous) && ReferenceEquals(previous, take)) return;
            takes[take.VariationId] = take;
            order.Remove(take.VariationId);
            order.AddLast(take.VariationId);
            if (order.Count <= Capacity) return;
            takes.Remove(order.First.Value);
            order.RemoveFirst();
        }
    }

    internal sealed class StudioRideTake
    {
        // Fixed normalized-time bins retain Enter and Exit during a long held trick.
        private const int SamplesPerPhase = 241;
        private readonly StudioRideSample[][] phases = new StudioRideSample[4][];
        private readonly StudioRideSample interpolated;
        private readonly Vector3 mirrorOrigin, mirrorNormal;
        internal readonly string VariationId, TrickKey, TrickName;
        internal readonly bool Mirrored;
        internal int Count { get; private set; }

        internal StudioRideTake(string variationId, string trickKey, string trickName, bool mirrored, int pointCount,
            Vector3 mirrorOrigin, Vector3 mirrorNormal)
        {
            VariationId = variationId;
            TrickKey = trickKey;
            TrickName = trickName;
            Mirrored = mirrored;
            this.mirrorOrigin = mirrorOrigin;
            this.mirrorNormal = mirrorNormal;
            interpolated = new StudioRideSample(pointCount);
            for (int phase = 0; phase < phases.Length; phase++) phases[phase] = new StudioRideSample[SamplesPerPhase];
        }

        internal void Record(int phase, float time, float recordedAt, Vector3[] points, bool[] valid)
        {
            if (phase < 0 || phase >= phases.Length || !Finite(time) || !Finite(recordedAt) || time < 0f || time > 1f ||
                points.Length != interpolated.Points.Length || valid.Length != points.Length) return;
            bool hasPoint = false;
            for (int i = 0; i < points.Length; i++)
                hasPoint |= valid[i] && Finite(points[i].x) && Finite(points[i].y) && Finite(points[i].z);
            if (!hasPoint) return;
            int index = (int)MathF.Round(time * (SamplesPerPhase - 1));
            var sample = phases[phase][index];
            if (sample == null)
            {
                sample = phases[phase][index] = new StudioRideSample(points.Length);
                Count++;
            }
            sample.SampleTime = time;
            sample.RecordedAt = recordedAt;
            sample.Mirrored = Mirrored;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 point = points[i];
                sample.Valid[i] = valid[i] && Finite(point.x) && Finite(point.y) && Finite(point.z);
                sample.Points[i] = sample.Valid[i] ? point : Vector3.zero;
            }
        }

        internal bool TrySample(int phase, float time, bool previewMirror, int[] mirrorIndexes, out StudioRideSample sample)
        {
            sample = null;
            if (phase < 0 || phase >= phases.Length || !Finite(time) || time < 0f || time > 1f) return false;
            bool reflect = Mirrored != previewMirror;
            if (reflect && mirrorNormal.sqrMagnitude < .99f) return false;
            StudioRideSample before = null, after = null;
            foreach (var candidate in phases[phase])
            {
                if (candidate == null) continue;
                if (candidate.SampleTime <= time && (before == null || candidate.SampleTime > before.SampleTime)) before = candidate;
                if (candidate.SampleTime >= time && (after == null || candidate.SampleTime < after.SampleTime)) after = candidate;
            }
            // A release can skip most of a phase. Leave its unobserved interval blank.
            if (before == null && (after == null || after.SampleTime - time > .05f)) return false;
            if (after == null && time - before.SampleTime > .05f) return false;
            before ??= after;
            after ??= before;
            if (Math.Abs(after.RecordedAt - before.RecordedAt) > .1f) return false;
            float span = after.SampleTime - before.SampleTime;
            float blend = span > .000001f ? (time - before.SampleTime) / span : 0f;
            for (int i = 0; i < interpolated.Points.Length; i++)
            {
                int from = reflect ? mirrorIndexes[i] : i;
                interpolated.Valid[i] = before.Valid[from] && after.Valid[from];
                Vector3 point = before.Points[from] + (after.Points[from] - before.Points[from]) * blend;
                if (reflect) point -= mirrorNormal * (2f * Vector3.Dot(point - mirrorOrigin, mirrorNormal));
                interpolated.Points[i] = point;
            }
            interpolated.SampleTime = span > .000001f ? time : before.SampleTime;
            interpolated.Mirrored = previewMirror;
            sample = interpolated;
            return true;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
