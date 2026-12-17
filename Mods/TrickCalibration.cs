using System;

namespace rowemod.Mods
{
    public sealed class TrickCalibration
    {
        public bool enabled;
        public int selected;
        public StickProfile[] profiles = { new(), new(), new() };

        internal void Normalize()
        {
            if (profiles == null || profiles.Length != 3) Array.Resize(ref profiles, 3);
            selected = Math.Clamp(selected, 0, profiles.Length - 1);
            for (int i = 0; i < profiles.Length; i++)
                (profiles[i] ??= new StickProfile()).Normalize();
        }

        internal StickProfile Current => profiles[selected];
    }

    // Angles use the game convention, counterclockwise from right.
    // Slots start at Up and advance clockwise through the eight trick directions.
    public sealed class StickProfile
    {
        public string name = "";
        public float horizontal = 45, vertical = 45;
        public float deadX = 90, deadY = 90;
        public float gainX = 100, gainY = 100;

        internal void Normalize()
        {
            name ??= "";
            if (name.Length > 22) name = name.Substring(0, 22);
            horizontal = Limit(horizontal, 10, 75, 45);
            vertical = Limit(vertical, 10, 75, 45);
            deadX = Limit(deadX, 1, 99, 90);
            deadY = Limit(deadY, 1, 99, 90);
            gainX = Limit(gainX, 50, 180, 100);
            gainY = Limit(gainY, 50, 180, 100);
        }

        private static float Limit(float value, float min, float max, float fallback) =>
            float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

        internal float Diagonal => 90f - (horizontal + vertical) * .5f;

        // Full travel must always activate, even with low sensitivity.
        internal float ThresholdX => MathF.Min(.99f, deadX / gainX);
        internal float ThresholdY => MathF.Min(.99f, deadY / gainY);

        internal bool Neutral(float x, float y)
        {
            float dx = x / ThresholdX, dy = y / ThresholdY;
            return !(dx * dx + dy * dy >= 1f);
        }

        internal int Resolve(float x, float y) => Neutral(x, y) ? -1 : Direction(x, y);

        internal int Direction(float x, float y)
        {
            float angle = MathF.Atan2(MathF.Abs(y * gainY), MathF.Abs(x * gainX)) * (180f / MathF.PI);
            if (angle < horizontal * .5f) return x > 0 ? 2 : 6;
            if (angle >= 90f - vertical * .5f) return y > 0 ? 0 : 4;
            return y > 0 ? (x > 0 ? 1 : 7) : (x > 0 ? 3 : 5);
        }
    }
}
