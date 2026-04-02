namespace UnityMobileHaptics.Platforms {
    /// <summary>
    /// 非対応環境向けの no-op 実装
    /// </summary>
    internal sealed class UnsupportedMobileHapticsPlatform : IMobileHapticsPlatform {
        public bool IsSupported => false;

        /// <inheritdoc />
        public void Play(HapticType type) {
        }

        /// <inheritdoc />
        public void PlayPulse(float intensity, float durationSeconds, float sharpness, bool loop) {
        }

        /// <inheritdoc />
        public void PlayPattern(float[] timingsSeconds, float[] intensities, int repeatIndex) {
        }

        /// <inheritdoc />
        public void Stop() {
        }
    }
}
