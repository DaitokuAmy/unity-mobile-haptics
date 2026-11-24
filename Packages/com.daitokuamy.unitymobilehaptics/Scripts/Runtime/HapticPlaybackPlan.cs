namespace UnityMobileHaptics {
    /// <summary>端末に対する定義済み振動の再生指定</summary>
    public readonly struct HapticPlaybackPlan {
        /// <summary>振動種別</summary>
        public HapticType Type { get; }
        /// <summary>Android のモデル名</summary>
        public string DeviceModel { get; }
        /// <summary>Android の API レベル</summary>
        public int AndroidApiLevel { get; }
        /// <summary>最初に試す再生指定</summary>
        public HapticRequest Primary { get; }
        /// <summary>最初の指定で再生できない場合の代替指定</summary>
        public HapticRequest? Fallback { get; }
        /// <summary>端末の再生指定を取得できた場合は true</summary>
        public bool IsAvailable => AndroidApiLevel > 0;

        internal HapticPlaybackPlan(HapticType type, string deviceModel, int androidApiLevel,
            HapticRequest primary, HapticRequest? fallback = null) {
            Type = type;
            DeviceModel = deviceModel;
            AndroidApiLevel = androidApiLevel;
            Primary = primary;
            Fallback = fallback;
        }

        /// <inheritdoc />
        public override string ToString() {
            if (!IsAvailable) {
                return $"{Type} | Unavailable";
            }

            var description = $"{DeviceModel} (Android API {AndroidApiLevel}) | {Type} | {Primary}";
            return Fallback is HapticRequest fallback ? $"{description} | Fallback: {fallback}" : description;
        }
    }
}
