using System;
using UnityEngine;
using UnityMobileHaptics.Internal;

namespace UnityMobileHaptics.Editor {
    /// <summary>
    /// Editor シミュレーション表示用の状態
    /// </summary>
    internal sealed class MobileHapticsSimulationState {
        /// <summary>一度でも再生要求を受け取った場合は true</summary>
        public bool HasPlaybackRequest { get; private set; }

        /// <summary>現在再生中の場合は true</summary>
        public bool IsPlaying { get; private set; }

        /// <summary>実行経路が実機再生をサポートしている場合は true</summary>
        public bool IsSupported { get; private set; }

        /// <summary>最後に再生要求されたネイティブ振動種別</summary>
        public HapticType LastType { get; private set; }

        /// <summary>最後の再生要求が可変制御振動の場合は true</summary>
        public bool IsPulsePlayback { get; private set; }

        /// <summary>最後の再生要求がパターン振動の場合は true</summary>
        public bool IsPatternPlayback { get; private set; }

        /// <summary>最後の可変制御振動の強度</summary>
        public float PulseIntensity { get; private set; }

        /// <summary>最後の可変制御振動の時間</summary>
        public float PulseDurationSeconds { get; private set; }

        /// <summary>最後の可変制御振動の鋭さ</summary>
        public float PulseSharpness { get; private set; }

        /// <summary>最後のパターン振動の継続時間配列</summary>
        public float[] PatternTimingsSeconds { get; private set; } = Array.Empty<float>();

        /// <summary>最後のパターン振動の強度配列</summary>
        public float[] PatternIntensities { get; private set; } = Array.Empty<float>();

        /// <summary>最後のパターン振動のループ開始位置</summary>
        public int PatternRepeatIndex { get; private set; } = -1;

        /// <summary>ループ再生の場合は true</summary>
        public bool IsLoopMode { get; private set; }

        /// <summary>表示用の最後の振動名</summary>
        public string LastTypeText => !HasPlaybackRequest ? "None" : IsPatternPlayback ? "Pattern" : IsPulsePlayback ? "Pulse" : LastType.ToString();

        /// <summary>表示用の再生モード文字列</summary>
        public string PlayModeText => !HasPlaybackRequest ? "None" : IsLoopMode ? "Loop" : "OneShot";

        /// <summary>最後に状態更新された UTC 時刻</summary>
        public DateTime LastUpdatedUtc { get; private set; }

        /// <summary>現在の表示上で再生中の場合は true</summary>
        public bool IsActiveVisual { get; private set; }

        /// <summary>現在の表示用強度</summary>
        public float VisualIntensity { get; private set; }

        /// <summary>現在の進行率</summary>
        public float Progress { get; private set; }

        /// <summary>残り秒数</summary>
        public float RemainingSeconds { get; private set; }

        /// <summary>現在の種別に対する想定再生時間</summary>
        public float ExpectedDurationSeconds { get; private set; }

        /// <summary>表示アクセント色</summary>
        public Color AccentColor { get; private set; }

        /// <summary>
        /// Runtime 側の状態を読み取り直す
        /// </summary>
        public void Refresh() {
            HasPlaybackRequest = MobileHapticsEditorBridge.HasPlaybackRequest;
            IsPlaying = MobileHapticsEditorBridge.IsPlaying;
            IsSupported = MobileHapticsEditorBridge.IsSupported;
            LastType = MobileHapticsEditorBridge.LastType;
            IsPulsePlayback = MobileHapticsEditorBridge.IsPulsePlayback;
            IsPatternPlayback = MobileHapticsEditorBridge.IsPatternPlayback;
            IsLoopMode = MobileHapticsEditorBridge.IsLoopingPulse;
            PulseIntensity = MobileHapticsEditorBridge.PulseIntensity;
            PulseDurationSeconds = MobileHapticsEditorBridge.PulseDurationSeconds;
            PulseSharpness = MobileHapticsEditorBridge.PulseSharpness;
            PatternTimingsSeconds = (float[])MobileHapticsEditorBridge.PatternTimingsSeconds.Clone();
            PatternIntensities = (float[])MobileHapticsEditorBridge.PatternIntensities.Clone();
            PatternRepeatIndex = MobileHapticsEditorBridge.PatternRepeatIndex;
            LastUpdatedUtc = MobileHapticsEditorBridge.LastUpdatedUtcTicks > 0
                ? new DateTime(MobileHapticsEditorBridge.LastUpdatedUtcTicks, DateTimeKind.Utc)
                : DateTime.MinValue;
            ExpectedDurationSeconds = GetExpectedDuration();
            AccentColor = GetAccentColor();
            Tick(EditorTime());
        }

        /// <summary>
        /// 時間経過に応じた表示状態を更新する
        /// </summary>
        public void Tick(double nowUtcSeconds) {
            if (!HasPlaybackRequest || LastUpdatedUtc == DateTime.MinValue) {
                ResetVisualState();
                return;
            }

            var elapsedSeconds = Math.Max(0d, nowUtcSeconds - new DateTimeOffset(LastUpdatedUtc).ToUnixTimeMilliseconds() / 1000d);
            if (IsLoopMode) {
                UpdateLoop(elapsedSeconds);
                return;
            }

            UpdateOneShot(elapsedSeconds);
        }

        /// <summary>
        /// OneShot の表示状態を更新する
        /// </summary>
        private void UpdateOneShot(double elapsedSeconds) {
            if (!IsPlaying) {
                IsActiveVisual = false;
                VisualIntensity = 0f;
                Progress = 1f;
                RemainingSeconds = 0f;
                return;
            }

            if (IsPatternPlayback) {
                UpdatePatternOneShot(elapsedSeconds);
                return;
            }

            var duration = Mathf.Max(ExpectedDurationSeconds, 0.01f);
            var progress = Mathf.Clamp01((float)(elapsedSeconds / duration));
            var pulse = GetOneShotEnvelope(progress);
            var strength = GetBaseStrength();

            IsActiveVisual = progress < 1f;
            VisualIntensity = IsActiveVisual ? pulse * strength : 0f;
            Progress = progress;
            RemainingSeconds = IsActiveVisual ? Mathf.Max(0f, duration - (float)elapsedSeconds) : 0f;
        }

        /// <summary>
        /// Loop の表示状態を更新する
        /// </summary>
        private void UpdateLoop(double elapsedSeconds) {
            if (!IsPlaying) {
                ResetVisualState();
                return;
            }

            if (IsPatternPlayback) {
                UpdatePatternLoop(elapsedSeconds);
                return;
            }

            var pulseDuration = Mathf.Max(ExpectedDurationSeconds, 0.05f);
            var cycle = pulseDuration;
            var phaseSeconds = (float)(elapsedSeconds % cycle);
            var activeSeconds = Mathf.Min(phaseSeconds, pulseDuration);
            var activeProgress = Mathf.Clamp01(activeSeconds / pulseDuration);
            var pulse = Mathf.Sin(activeProgress * Mathf.PI);

            IsActiveVisual = phaseSeconds <= pulseDuration;
            VisualIntensity = IsActiveVisual ? pulse * GetBaseStrength() : 0f;
            Progress = Mathf.Clamp01(phaseSeconds / cycle);
            RemainingSeconds = 0f;
        }

        /// <summary>
        /// 現在時刻を UTC 秒で取得する
        /// </summary>
        private static double EditorTime() {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d;
        }

        /// <summary>
        /// 見た目上の再生時間を返す
        /// </summary>
        private float GetExpectedDuration() {
            if (IsPatternPlayback) {
                return Mathf.Max(GetPatternDurationFromIndex(0), 0.01f);
            }

            if (IsPulsePlayback) {
                return Mathf.Max(PulseDurationSeconds, 0.01f);
            }

            switch (LastType) {
                case HapticType.Selection:
                    return 0.08f;
                case HapticType.Success:
                    return 0.16f;
                case HapticType.Warning:
                    return 0.26f;
                case HapticType.Error:
                    return 0.28f;
                case HapticType.ImpactLight:
                    return 0.05f;
                case HapticType.ImpactMedium:
                    return 0.07f;
                case HapticType.ImpactHeavy:
                    return 0.09f;
                default:
                    return 0.12f;
            }
        }

        /// <summary>
        /// 見た目上の強度を返す
        /// </summary>
        private float GetBaseStrength() {
            if (IsPulsePlayback) {
                return Mathf.Clamp01(PulseIntensity);
            }

            if (IsPatternPlayback) {
                return 1f;
            }

            switch (LastType) {
                case HapticType.Selection:
                    return 0.3f;
                case HapticType.Success:
                    return 0.55f;
                case HapticType.Warning:
                    return 0.72f;
                case HapticType.Error:
                    return 0.95f;
                case HapticType.ImpactLight:
                    return 0.38f;
                case HapticType.ImpactMedium:
                    return 0.68f;
                case HapticType.ImpactHeavy:
                    return 1f;
                default:
                    return 0.5f;
            }
        }

        /// <summary>
        /// OneShot 種別ごとの見た目用エンベロープを返す
        /// </summary>
        private float GetOneShotEnvelope(float progress) {
            if (IsPulsePlayback) {
                var pulse = Mathf.Sin(progress * Mathf.PI);
                return Mathf.Lerp(Mathf.Sqrt(Mathf.Clamp01(pulse)), Mathf.Clamp01(pulse), PulseSharpness);
            }

            switch (LastType) {
                case HapticType.Selection:
                    return EvaluateImpact(progress, 0.08f, 0.62f, 1f, 1.15f);
                case HapticType.Success:
                    return EvaluateImpact(progress, 0.06f, 0.58f, 1.08f, 1.35f);
                case HapticType.Warning:
                    return EvaluateMultiImpact(
                        progress,
                        (0.08f, 0.28f, 0.76f, 1.25f),
                        (0.54f, 0.76f, 0.68f, 1.2f)
                    );
                case HapticType.Error:
                    return EvaluateMultiImpact(
                        progress,
                        (0.06f, 0.28f, 0.82f, 1.35f),
                        (0.48f, 0.74f, 1f, 1.4f)
                    );
                case HapticType.ImpactLight:
                    return EvaluateImpact(progress, 0.14f, 0.54f, 0.95f, 0.78f);
                case HapticType.ImpactMedium:
                    return EvaluateImpact(progress, 0.1f, 0.58f, 1f, 1.02f);
                case HapticType.ImpactHeavy:
                    return EvaluateImpact(progress, 0.06f, 0.62f, 1.08f, 1.28f);
                default:
                    return Mathf.Sin(progress * Mathf.PI);
            }
        }

        /// <summary>
        /// 区間内だけ立ち上がる衝撃波形を返す
        /// </summary>
        private static float EvaluateImpact(float progress, float start, float end, float amplitude = 1f, float sharpness = 1f) {
            if (progress < start || progress > end) {
                return 0f;
            }

            var localProgress = Mathf.InverseLerp(start, end, progress);
            var pulse = Mathf.Sin(localProgress * Mathf.PI);
            return Mathf.Pow(Mathf.Clamp01(pulse), sharpness) * amplitude;
        }

        /// <summary>
        /// 複数の衝撃波形から最大値を返す
        /// </summary>
        private static float EvaluateMultiImpact(float progress, params (float Start, float End, float Amplitude, float Sharpness)[] impacts) {
            var maxValue = 0f;
            for (var i = 0; i < impacts.Length; i++) {
                var impact = impacts[i];
                maxValue = Mathf.Max(maxValue, EvaluateImpact(progress, impact.Start, impact.End, impact.Amplitude, impact.Sharpness));
            }

            return maxValue;
        }

        /// <summary>
        /// 表示色を返す
        /// </summary>
        private Color GetAccentColor() {
            if (IsPulsePlayback) {
                return new Color(0.92f, 0.36f, 0.78f);
            }

            if (IsPatternPlayback) {
                return new Color(0.45f, 0.88f, 0.88f);
            }

            switch (LastType) {
                case HapticType.Selection:
                    return new Color(0.37f, 0.73f, 0.96f);
                case HapticType.Success:
                    return new Color(0.32f, 0.83f, 0.55f);
                case HapticType.Warning:
                    return new Color(0.98f, 0.73f, 0.28f);
                case HapticType.Error:
                    return new Color(0.96f, 0.39f, 0.37f);
                case HapticType.ImpactLight:
                    return new Color(0.57f, 0.82f, 0.99f);
                case HapticType.ImpactMedium:
                    return new Color(0.38f, 0.67f, 0.97f);
                case HapticType.ImpactHeavy:
                    return new Color(0.21f, 0.52f, 0.94f);
                default:
                    return new Color(0.7f, 0.78f, 0.88f);
            }
        }

        /// <summary>
        /// Pattern OneShot の表示状態を更新する
        /// </summary>
        private void UpdatePatternOneShot(double elapsedSeconds) {
            var duration = Mathf.Max(GetPatternDurationFromIndex(0), 0.01f);
            var elapsed = Mathf.Max(0f, (float)elapsedSeconds);
            var progress = Mathf.Clamp01(elapsed / duration);

            IsActiveVisual = elapsed < duration;
            VisualIntensity = IsActiveVisual ? EvaluatePatternAtTime(elapsed) : 0f;
            Progress = progress;
            RemainingSeconds = IsActiveVisual ? Mathf.Max(0f, duration - elapsed) : 0f;
        }

        /// <summary>
        /// Pattern Loop の表示状態を更新する
        /// </summary>
        private void UpdatePatternLoop(double elapsedSeconds) {
            var initialDuration = Mathf.Max(GetPatternDurationFromIndex(0), 0.01f);
            var loopStartIndex = Mathf.Clamp(PatternRepeatIndex, 0, Math.Max(0, PatternTimingsSeconds.Length - 1));
            var loopDuration = Mathf.Max(GetPatternDurationFromIndex(loopStartIndex), 0.01f);
            var elapsed = Mathf.Max(0f, (float)elapsedSeconds);
            float patternTime;

            if (elapsed < initialDuration) {
                patternTime = elapsed;
                Progress = Mathf.Clamp01(elapsed / initialDuration);
            }
            else {
                var repeatedElapsed = (elapsed - initialDuration) % loopDuration;
                patternTime = GetPatternStartTime(loopStartIndex) + repeatedElapsed;
                Progress = Mathf.Clamp01(repeatedElapsed / loopDuration);
            }

            IsActiveVisual = true;
            VisualIntensity = EvaluatePatternAtTime(patternTime);
            RemainingSeconds = 0f;
        }

        /// <summary>
        /// 指定位置から末尾までのパターン時間を返す
        /// </summary>
        private float GetPatternDurationFromIndex(int startIndex) {
            if (PatternTimingsSeconds == null || PatternTimingsSeconds.Length == 0) {
                return 0f;
            }

            var clampedStartIndex = Mathf.Clamp(startIndex, 0, PatternTimingsSeconds.Length);
            var duration = 0f;
            for (var i = clampedStartIndex; i < PatternTimingsSeconds.Length; i++) {
                duration += Mathf.Max(0f, PatternTimingsSeconds[i]);
            }

            return duration;
        }

        /// <summary>
        /// 指定セグメントの開始時刻を返す
        /// </summary>
        private float GetPatternStartTime(int index) {
            if (PatternTimingsSeconds == null || PatternTimingsSeconds.Length == 0) {
                return 0f;
            }

            var clampedIndex = Mathf.Clamp(index, 0, PatternTimingsSeconds.Length);
            var time = 0f;
            for (var i = 0; i < clampedIndex; i++) {
                time += Mathf.Max(0f, PatternTimingsSeconds[i]);
            }

            return time;
        }

        /// <summary>
        /// 現在時刻に対応する Pattern 強度を返す
        /// </summary>
        private float EvaluatePatternAtTime(float elapsedSeconds) {
            if (PatternTimingsSeconds == null || PatternIntensities == null || PatternTimingsSeconds.Length == 0) {
                return 0f;
            }

            var cursor = 0f;
            for (var i = 0; i < PatternTimingsSeconds.Length; i++) {
                var duration = Mathf.Max(0f, PatternTimingsSeconds[i]);
                var nextCursor = cursor + duration;
                if (elapsedSeconds <= nextCursor || i == PatternTimingsSeconds.Length - 1) {
                    if (duration <= 0f || i >= PatternIntensities.Length) {
                        return 0f;
                    }

                    var intensity = Mathf.Clamp01(PatternIntensities[i]);
                    if (intensity <= 0f) {
                        return 0f;
                    }

                    var localProgress = Mathf.Clamp01((elapsedSeconds - cursor) / duration);
                    return Mathf.Sin(localProgress * Mathf.PI) * intensity;
                }

                cursor = nextCursor;
            }

            return 0f;
        }

        /// <summary>
        /// 表示状態を初期化する
        /// </summary>
        private void ResetVisualState() {
            IsActiveVisual = false;
            VisualIntensity = 0f;
            Progress = 0f;
            RemainingSeconds = 0f;
        }
    }
}
