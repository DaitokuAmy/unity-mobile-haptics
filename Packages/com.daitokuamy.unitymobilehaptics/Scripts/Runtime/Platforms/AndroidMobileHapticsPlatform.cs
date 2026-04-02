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
