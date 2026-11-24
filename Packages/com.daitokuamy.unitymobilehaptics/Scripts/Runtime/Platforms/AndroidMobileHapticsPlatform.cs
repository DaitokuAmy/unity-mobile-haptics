using System.Globalization;
using UnityEngine;

namespace UnityMobileHaptics.Platforms {
    /// <summary>
    /// Android 向け振動実装
    /// </summary>
    internal sealed class AndroidMobileHapticsPlatform : IMobileHapticsPlatform {
#if UNITY_ANDROID && !UNITY_EDITOR
        private const string BridgeClassName = "com.daitokuamy.unitymobilehaptics.UnityMobileHapticsAndroidBridge";

        private static AndroidJavaClass s_bridgeClass;
#endif

        public bool IsSupported {
            get {
#if UNITY_ANDROID && !UNITY_EDITOR
                return SystemInfo.supportsVibration;
#else
                return false;
#endif
            }
        }

        /// <inheritdoc />
        public void Play(HapticType type) {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (TryInvokeBridge("play", (int)type)) {
                return;
            }
#endif
        }

        /// <summary>端末の定義済み振動の再生指定を取得</summary>
        internal HapticPlaybackPlan GetPlaybackPlan(HapticType type) {
#if UNITY_ANDROID && !UNITY_EDITOR
            try {
                var bridgeClass = s_bridgeClass ??= new AndroidJavaClass(BridgeClassName);
                var fields = bridgeClass.CallStatic<string[]>("getPlaybackPlan", (int)type);
                var request = ParseVibratorRequest(fields);
                var apiLevel = int.Parse(fields[1], CultureInfo.InvariantCulture);
                if (string.IsNullOrEmpty(fields[2])) {
                    return new HapticPlaybackPlan(type, fields[0], apiLevel, request);
                }

                var primary = new HapticRequest(HapticRequestKind.ViewFeedback, fields[2]);
                return new HapticPlaybackPlan(type, fields[0], apiLevel, primary, request);
            }
            catch (AndroidJavaException) {
                // An older native bridge may not expose the query.
            }
#endif
            return new HapticPlaybackPlan(type, string.Empty, 0, default);
        }

        /// <inheritdoc />
        public void PlayPulse(float intensity, float durationSeconds, float sharpness, bool loop) {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (TryInvokeBridge("playPulse", intensity, durationSeconds, sharpness, loop)) {
                return;
            }
#endif
        }

        /// <inheritdoc />
        public void PlayPattern(float[] timingsSeconds, float[] intensities, int repeatIndex) {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (TryInvokeBridge("playPattern", timingsSeconds, intensities, repeatIndex)) {
                return;
            }
#endif
        }

        /// <inheritdoc />
        public void Stop() {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (TryInvokeBridge("stop")) {
                return;
            }
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>ネイティブブリッジが返した Vibrator の再生指定を復元</summary>
        private static HapticRequest ParseVibratorRequest(string[] fields) {
            const int payloadIndex = 4;
            if (!string.IsNullOrEmpty(fields[3])) {
                return new HapticRequest(HapticRequestKind.PredefinedEffect, fields[3]);
            }

            if (fields.Length == payloadIndex + 2) {
                var duration = int.Parse(fields[payloadIndex], CultureInfo.InvariantCulture);
                int? amplitude = string.IsNullOrEmpty(fields[payloadIndex + 1])
                    ? (int?)null
                    : int.Parse(fields[payloadIndex + 1], CultureInfo.InvariantCulture);
                return new HapticRequest(HapticRequestKind.OneShot, new[] { new HapticSegment(duration, true) }, amplitude);
            }

            var segments = new HapticSegment[fields.Length - payloadIndex];
            for (var i = 0; i < segments.Length; i++) {
                var duration = int.Parse(fields[payloadIndex + i], CultureInfo.InvariantCulture);
                segments[i] = new HapticSegment(duration, i % 2 == 0);
            }

            return new HapticRequest(HapticRequestKind.Waveform, segments);
        }

        /// <summary>
        /// Android ネイティブブリッジを安全に呼び出す
        /// </summary>
        /// <param name="methodName">呼び出すメソッド名</param>
        /// <param name="args">メソッド引数</param>
        /// <returns>呼び出しに成功した場合は true</returns>
        private static bool TryInvokeBridge(string methodName, params object[] args) {
            try {
                var bridgeClass = s_bridgeClass ??= new AndroidJavaClass(BridgeClassName);
                bridgeClass.CallStatic(methodName, args);
                return true;
            }
            catch (AndroidJavaException) {
                return false;
            }
        }
#endif
    }
}
