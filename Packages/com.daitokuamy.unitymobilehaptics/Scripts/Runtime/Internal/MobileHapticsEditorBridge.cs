using System;

namespace UnityMobileHaptics.Internal {
    /// <summary>
    /// Runtime と Editor シミュレーション間の再生状態を中継
    /// </summary>
    internal static class MobileHapticsEditorBridge {
        private static bool s_hasPlaybackRequest;
        private static bool s_isPlaying;
        private static bool s_isSupported;
        private static bool s_isPulsePlayback;
        private static bool s_isPatternPlayback;
        private static bool s_isLoopingPulse;
        private static HapticType s_lastType;
        private static float s_pulseIntensity;
        private static float s_pulseDurationSeconds;
        private static float s_pulseSharpness;
        private static float[] s_patternTimingsSeconds = Array.Empty<float>();
        private static float[] s_patternIntensities = Array.Empty<float>();
        private static int s_patternRepeatIndex = -1;
        private static long s_lastUpdatedUtcTicks;

        /// <summary>
        /// シミュレーション状態が更新された時に発火
        /// </summary>
        internal static event Action StateChanged;

        /// <summary>一度でも再生要求を受け取った場合は true</summary>
        internal static bool HasPlaybackRequest => s_hasPlaybackRequest;

        /// <summary>現在再生中の場合は true</summary>
        internal static bool IsPlaying => s_isPlaying;

        /// <summary>実行経路が実機再生をサポートしている場合は true</summary>
        internal static bool IsSupported => s_isSupported;

        /// <summary>最後に要求された振動種別</summary>
        internal static HapticType LastType => s_lastType;

        /// <summary>最後の再生要求が可変制御振動の場合は true</summary>
        internal static bool IsPulsePlayback => s_isPulsePlayback;

        /// <summary>最後の可変制御振動がループ再生の場合は true</summary>
        internal static bool IsLoopingPulse => s_isLoopingPulse;

        /// <summary>最後の再生要求がパターン振動の場合は true</summary>
        internal static bool IsPatternPlayback => s_isPatternPlayback;

        /// <summary>最後に要求された可変制御振動の強度</summary>
        internal static float PulseIntensity => s_pulseIntensity;

        /// <summary>最後に要求された可変制御振動の時間</summary>
        internal static float PulseDurationSeconds => s_pulseDurationSeconds;

        /// <summary>最後に要求された可変制御振動の鋭さ</summary>
        internal static float PulseSharpness => s_pulseSharpness;

        /// <summary>最後に要求されたパターンの継続時間配列</summary>
        internal static float[] PatternTimingsSeconds => s_patternTimingsSeconds;

        /// <summary>最後に要求されたパターンの強度配列</summary>
        internal static float[] PatternIntensities => s_patternIntensities;

        /// <summary>最後に要求されたパターンのループ開始位置</summary>
        internal static int PatternRepeatIndex => s_patternRepeatIndex;

        /// <summary>最後に状態更新された UTC 時刻の ticks</summary>
        internal static long LastUpdatedUtcTicks => s_lastUpdatedUtcTicks;

        /// <summary>
        /// 再生要求をシミュレーション状態へ反映
        /// </summary>
        /// <param name="type">振動種別</param>
        /// <param name="isSupported">実行経路が実機再生に対応している場合は true</param>
        internal static void NotifyPlayed(HapticType type, bool isSupported) {
            s_hasPlaybackRequest = true;
            s_isPlaying = true;
            s_isSupported = isSupported;
            s_isPulsePlayback = false;
            s_isPatternPlayback = false;
            s_isLoopingPulse = false;
            s_lastType = type;
            s_pulseIntensity = 0f;
            s_pulseDurationSeconds = 0f;
            s_pulseSharpness = 0.5f;
            s_patternTimingsSeconds = Array.Empty<float>();
            s_patternIntensities = Array.Empty<float>();
            s_patternRepeatIndex = -1;
            s_lastUpdatedUtcTicks = DateTime.UtcNow.Ticks;
            StateChanged?.Invoke();
        }

        /// <summary>
        /// 可変制御振動の再生要求をシミュレーション状態へ反映
        /// </summary>
        /// <param name="intensity">振動強度</param>
        /// <param name="durationSeconds">振動時間</param>
        /// <param name="sharpness">振動の鋭さ</param>
        /// <param name="loop">ループ再生する場合は true</param>
        /// <param name="isSupported">実行経路が実機再生に対応している場合は true</param>
        internal static void NotifyPulsePlayed(float intensity, float durationSeconds, float sharpness, bool loop, bool isSupported) {
            s_hasPlaybackRequest = true;
            s_isPlaying = true;
            s_isSupported = isSupported;
            s_isPulsePlayback = true;
            s_isPatternPlayback = false;
            s_isLoopingPulse = loop;
            s_pulseIntensity = intensity;
            s_pulseDurationSeconds = durationSeconds;
            s_pulseSharpness = sharpness;
            s_patternTimingsSeconds = Array.Empty<float>();
            s_patternIntensities = Array.Empty<float>();
            s_patternRepeatIndex = -1;
            s_lastUpdatedUtcTicks = DateTime.UtcNow.Ticks;
            StateChanged?.Invoke();
        }

        /// <summary>
        /// パターン振動の再生要求をシミュレーション状態へ反映
        /// </summary>
        /// <param name="timingsSeconds">各セグメントの継続時間</param>
        /// <param name="intensities">各セグメントの強度</param>
        /// <param name="repeatIndex">ループ開始位置</param>
        /// <param name="isSupported">実行経路が実機再生に対応している場合は true</param>
        internal static void NotifyPatternPlayed(float[] timingsSeconds, float[] intensities, int repeatIndex, bool isSupported) {
            s_hasPlaybackRequest = true;
            s_isPlaying = true;
            s_isSupported = isSupported;
            s_isPulsePlayback = false;
            s_isPatternPlayback = true;
            s_isLoopingPulse = repeatIndex >= 0;
            s_pulseIntensity = 0f;
            s_pulseDurationSeconds = 0f;
            s_pulseSharpness = 0.5f;
            s_patternTimingsSeconds = timingsSeconds != null ? (float[])timingsSeconds.Clone() : Array.Empty<float>();
            s_patternIntensities = intensities != null ? (float[])intensities.Clone() : Array.Empty<float>();
            s_patternRepeatIndex = repeatIndex;
            s_lastUpdatedUtcTicks = DateTime.UtcNow.Ticks;
            StateChanged?.Invoke();
        }

        /// <summary>
        /// 停止要求をシミュレーション状態へ反映
        /// </summary>
        /// <param name="isSupported">実行経路が実機再生に対応している場合は true</param>
        internal static void NotifyStopped(bool isSupported) {
            s_isPlaying = false;
            s_isSupported = isSupported;
            s_lastUpdatedUtcTicks = DateTime.UtcNow.Ticks;
            StateChanged?.Invoke();
        }
    }
}
