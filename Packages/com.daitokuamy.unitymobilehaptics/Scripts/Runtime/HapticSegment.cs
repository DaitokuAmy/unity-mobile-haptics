namespace UnityMobileHaptics {
    /// <summary>振動または停止の 1 区間</summary>
    public readonly struct HapticSegment {
        /// <summary>区間の長さをミリ秒で表した値</summary>
        public int DurationMs { get; }
        /// <summary>振動区間の場合は true</summary>
        public bool Vibrates { get; }

        internal HapticSegment(int durationMs, bool vibrates) {
            DurationMs = durationMs;
            Vibrates = vibrates;
        }

        /// <inheritdoc />
        public override string ToString() => $"{DurationMs} ms {(Vibrates ? "ON" : "OFF")}";
    }
}
