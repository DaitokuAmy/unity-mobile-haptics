namespace UnityMobileHaptics {
    /// <summary>Android への振動指定の方式</summary>
    public enum HapticRequestKind {
        /// <summary>指定なし</summary>
        None,
        /// <summary>View の操作フィードバック</summary>
        ViewFeedback,
        /// <summary>Android の定義済み振動効果</summary>
        PredefinedEffect,
        /// <summary>単発振動</summary>
        OneShot,
        /// <summary>振動と停止の波形</summary>
        Waveform,
    }
}
