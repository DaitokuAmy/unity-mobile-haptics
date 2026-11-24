package com.daitokuamy.unitymobilehaptics;

import android.content.Context;
import android.os.Build;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.view.HapticFeedbackConstants;
import android.view.View;
import android.view.Window;

import com.unity3d.player.UnityPlayer;

import java.util.ArrayList;

/**
 * Unity から呼び出す Android 振動ブリッジ
 */
public final class UnityMobileHapticsAndroidBridge {
    private static final long MIN_PULSE_DURATION_MILLIS = 10L;
    private static final int HAPTIC_SELECTION = 0;
    private static final int HAPTIC_SUCCESS = 1;
    private static final int HAPTIC_WARNING = 2;
    private static final int HAPTIC_ERROR = 3;
    private static final int HAPTIC_IMPACT_LIGHT = 4;
    private static final int HAPTIC_IMPACT_MEDIUM = 5;
    private static final int HAPTIC_IMPACT_HEAVY = 6;

    private UnityMobileHapticsAndroidBridge() {
    }

    /**
     * ネイティブ定義済みの振動を再生する
     *
     * @param hapticType C# 側の HapticType に対応する値
     */
    public static void play(int hapticType) {
        Vibrator vibrator = getVibrator();
        if (vibrator == null || !vibrator.hasVibrator()) {
            return;
        }

        vibrator.cancel();

        if (tryPerformViewHapticFeedback(getFeedbackConstant(hapticType))) {
            return;
        }

        int effectId = getPredefinedEffectId(hapticType);
        if (effectId != -1) {
            vibrator.vibrate(VibrationEffect.createPredefined(effectId));
            return;
        }

        long duration = getFallbackDurationMillis(hapticType);
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            vibrator.vibrate(createFallbackOneShotEffect(hapticType, duration));
            return;
        }

        vibrator.vibrate(duration);
    }

    /**
     * 現在の端末向けの再生指定を振動させずに取得する
     */
    public static String[] getPlaybackPlan(int hapticType) {
        String feedbackName = getFeedbackName(getFeedbackConstant(hapticType));
        String effectName = getPredefinedEffectName(getPredefinedEffectId(hapticType));
        ArrayList<String> plan = new ArrayList<>();
        plan.add(Build.MODEL);
        plan.add(Integer.toString(Build.VERSION.SDK_INT));
        plan.add(feedbackName);
        plan.add(effectName);
        if (!effectName.isEmpty()) {
            return plan.toArray(new String[0]);
        }

        long[] waveform = Build.VERSION.SDK_INT >= Build.VERSION_CODES.O ? getFallbackWaveform(hapticType) : null;
        if (waveform != null) {
            // Skip the initial zero-length off interval.
            for (int i = 1; i < waveform.length; i++) {
                plan.add(Long.toString(waveform[i]));
            }
        } else {
            plan.add(Long.toString(getFallbackDurationMillis(hapticType)));
            plan.add(Build.VERSION.SDK_INT >= Build.VERSION_CODES.O ? Integer.toString(getAmplitude(hapticType)) : "");
        }
        return plan.toArray(new String[0]);
    }

    /**
     * 強度と時間を指定する可変制御振動を再生する
     *
     * @param intensity 0.0 から 1.0 の振動強度
     * @param durationSeconds 1 パルスの再生時間
     * @param isLoop true の場合は継続再生
     */
    public static void playPulse(float intensity, float durationSeconds, float sharpness, boolean isLoop) {
        Vibrator vibrator = getVibrator();
        if (vibrator == null || !vibrator.hasVibrator()) {
            return;
        }

        vibrator.cancel();

        float clampedIntensity = clamp01(intensity);
        long durationMillis = Math.max(MIN_PULSE_DURATION_MILLIS, Math.round(durationSeconds * 1000f));
        int amplitude = getAmplitudeFromIntensity(clampedIntensity);
        int repeatIndex = isLoop ? 0 : -1;

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            VibrationEffect effect = isLoop
                ? createWaveformEffect(new long[] { durationMillis }, new int[] { amplitude }, repeatIndex)
                : VibrationEffect.createOneShot(durationMillis, amplitude);
            vibrator.vibrate(effect);
            return;
        }

        if (isLoop) {
            vibrator.vibrate(new long[] { 0L, durationMillis }, 0);
            return;
        }

        vibrator.vibrate(durationMillis);
    }

    /**
     * 時間と強度の配列による振動パターンを再生する
     *
     * @param timingsSeconds 各セグメントの継続時間
     * @param intensities 各セグメントの振動強度
     * @param repeatIndex ループ開始位置
     */
    public static void playPattern(float[] timingsSeconds, float[] intensities, int repeatIndex) {
        Vibrator vibrator = getVibrator();
        if (vibrator == null || !vibrator.hasVibrator()) {
            return;
        }

        if (timingsSeconds == null || intensities == null || timingsSeconds.length == 0 || timingsSeconds.length != intensities.length) {
            return;
        }

        if (repeatIndex < -1 || repeatIndex >= timingsSeconds.length) {
            return;
        }

        long[] timingsMillis = new long[timingsSeconds.length];
        int[] amplitudes = new int[intensities.length];
        boolean hasPositiveDuration = false;

        for (int i = 0; i < timingsSeconds.length; i++) {
            timingsMillis[i] = Math.max(0L, Math.round(timingsSeconds[i] * 1000f));
            amplitudes[i] = getWaveformAmplitude(intensities[i]);
            hasPositiveDuration |= timingsMillis[i] > 0L;
        }

        if (!hasPositiveDuration) {
            return;
        }

        vibrator.cancel();
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            vibrator.vibrate(createWaveformEffect(timingsMillis, amplitudes, repeatIndex));
            return;
        }

        long[] legacyTimings = createLegacyWaveformTimings(timingsMillis, amplitudes);
        if (legacyTimings.length == 0) {
            return;
        }

        vibrator.vibrate(legacyTimings, repeatIndex >= 0 ? 0 : -1);
    }

    /**
     * 再生中の振動を停止する
     */
    public static void stop() {
        Vibrator vibrator = getVibrator();
        if (vibrator == null) {
            return;
        }

        vibrator.cancel();
    }

    /**
     * Unity の currentActivity から Vibrator を取得する
     */
    private static Vibrator getVibrator() {
        Context context = UnityPlayer.currentActivity;
        if (context == null) {
            return null;
        }

        return (Vibrator)context.getSystemService(Context.VIBRATOR_SERVICE);
    }

    /**
     * View ベースのシステムハプティクスを優先して再生する
     */
    private static boolean tryPerformViewHapticFeedback(int feedbackConstant) {
        View view = getDecorView();
        if (view == null) {
            return false;
        }

        if (feedbackConstant == Integer.MIN_VALUE) {
            return false;
        }

        return view.performHapticFeedback(feedbackConstant);
    }

    /**
     * 振動種別に対応する定義済みエフェクトを返す
     */
    private static int getPredefinedEffectId(int hapticType) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) {
            return -1;
        }

        switch (hapticType) {
            case HAPTIC_SELECTION:
            case HAPTIC_IMPACT_LIGHT:
                return VibrationEffect.EFFECT_TICK;
            case HAPTIC_IMPACT_MEDIUM:
                return VibrationEffect.EFFECT_CLICK;
            case HAPTIC_IMPACT_HEAVY:
                return VibrationEffect.EFFECT_HEAVY_CLICK;
            default:
                return -1;
        }
    }

    private static String getPredefinedEffectName(int effectId) {
        switch (effectId) {
            case VibrationEffect.EFFECT_TICK:
                return "EFFECT_TICK";
            case VibrationEffect.EFFECT_CLICK:
                return "EFFECT_CLICK";
            case VibrationEffect.EFFECT_HEAVY_CLICK:
                return "EFFECT_HEAVY_CLICK";
            default:
                return "";
        }
    }

    private static String getFeedbackName(int feedbackConstant) {
        switch (feedbackConstant) {
            case HapticFeedbackConstants.SEGMENT_TICK:
                return "SEGMENT_TICK";
            case HapticFeedbackConstants.CLOCK_TICK:
                return "CLOCK_TICK";
            case HapticFeedbackConstants.CONFIRM:
                return "CONFIRM";
            case HapticFeedbackConstants.REJECT:
                return "REJECT";
            default:
                return "";
        }
    }

    /**
     * 振動種別に対応する View ハプティクス定数を返す
     */
    private static int getFeedbackConstant(int hapticType) {
        switch (hapticType) {
            case HAPTIC_SELECTION:
                if (Build.VERSION.SDK_INT >= 34) {
                    return HapticFeedbackConstants.SEGMENT_TICK;
                }

                return HapticFeedbackConstants.CLOCK_TICK;
            case HAPTIC_SUCCESS:
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                    return HapticFeedbackConstants.CONFIRM;
                }

                return Integer.MIN_VALUE;
            case HAPTIC_ERROR:
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                    return HapticFeedbackConstants.REJECT;
                }

                return Integer.MIN_VALUE;
            default:
                return Integer.MIN_VALUE;
        }
    }

    /**
     * Fallback 用 OneShot エフェクトを生成する
     */
    private static VibrationEffect createFallbackOneShotEffect(int hapticType, long duration) {
        long[] waveform = getFallbackWaveform(hapticType);
        return waveform != null
            ? VibrationEffect.createWaveform(waveform, -1)
            : VibrationEffect.createOneShot(duration, getAmplitude(hapticType));
    }

    private static long[] getFallbackWaveform(int hapticType) {
        if (hapticType == HAPTIC_SUCCESS) {
            return new long[] { 0L, 24L, 36L, 32L };
        }

        if (hapticType == HAPTIC_WARNING) {
            return new long[] { 0L, 20L, 30L, 20L };
        }

        if (hapticType == HAPTIC_ERROR) {
            return new long[] { 0L, 28L, 40L, 28L, 36L, 36L };
        }

        return null;
    }

    /**
     * currentActivity から描画中 View を取得する
     */
    private static View getDecorView() {
        if (UnityPlayer.currentActivity == null) {
            return null;
        }

        Window window = UnityPlayer.currentActivity.getWindow();
        if (window == null) {
            return null;
        }

        return window.getDecorView();
    }

    /**
     * 振動種別ごとの再生時間を返す
     */
    private static long getFallbackDurationMillis(int hapticType) {
        switch (hapticType) {
            case HAPTIC_SELECTION:
                return 20L;
            case HAPTIC_SUCCESS:
            case HAPTIC_WARNING:
            case HAPTIC_ERROR:
                return 40L;
            case HAPTIC_IMPACT_LIGHT:
                return 12L;
            case HAPTIC_IMPACT_MEDIUM:
                return 16L;
            case HAPTIC_IMPACT_HEAVY:
                return 20L;
            default:
                return 24L;
        }
    }

    /**
     * 振動種別ごとの振幅を返す
     */
    private static int getAmplitude(int hapticType) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) {
            return VibrationEffect.DEFAULT_AMPLITUDE;
        }

        switch (hapticType) {
            case HAPTIC_IMPACT_LIGHT:
                return 96;
            case HAPTIC_IMPACT_MEDIUM:
                return 180;
            case HAPTIC_IMPACT_HEAVY:
                return 255;
            default:
                return 180;
        }
    }

    /**
     * 0.0 から 1.0 の値に丸め込む
     */
    private static float clamp01(float value) {
        return Math.max(0f, Math.min(1f, value));
    }

    /**
     * 強度から Android の振幅へ変換する
     */
    private static int getAmplitudeFromIntensity(float intensity) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) {
            return VibrationEffect.DEFAULT_AMPLITUDE;
        }

        return Math.max(1, Math.round(255f * clamp01(intensity)));
    }

    /**
     * パターン強度を Android の振幅へ変換する
     */
    private static int getWaveformAmplitude(float intensity) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) {
            return VibrationEffect.DEFAULT_AMPLITUDE;
        }

        float clampedIntensity = clamp01(intensity);
        if (clampedIntensity <= 0f) {
            return 0;
        }

        return Math.max(1, Math.round(255f * clampedIntensity));
    }

    /**
     * API 26+ 向けの waveform effect を生成する
     */
    private static VibrationEffect createWaveformEffect(long[] timings, int[] amplitudes, int repeatIndex) {
        return VibrationEffect.createWaveform(timings, amplitudes, repeatIndex);
    }

    /**
     * 旧 API 向けに on/off のみで表現した波形へ変換する
     */
    private static long[] createLegacyWaveformTimings(long[] timings, int[] amplitudes) {
        ArrayList<Long> collapsedSegments = new ArrayList<>();
        boolean hasCurrentSegment = false;
        boolean currentSegmentIsOn = false;
        long currentDuration = 0L;

        for (int i = 0; i < timings.length; i++) {
            long duration = timings[i];
            if (duration <= 0L) {
                continue;
            }

            boolean isOn = i < amplitudes.length && amplitudes[i] > 0;
            if (!hasCurrentSegment) {
                hasCurrentSegment = true;
                currentSegmentIsOn = isOn;
                currentDuration = duration;
                continue;
            }

            if (currentSegmentIsOn == isOn) {
                currentDuration += duration;
                continue;
            }

            appendLegacySegment(collapsedSegments, currentSegmentIsOn, currentDuration);
            currentSegmentIsOn = isOn;
            currentDuration = duration;
        }

        if (!hasCurrentSegment) {
            return new long[0];
        }

        appendLegacySegment(collapsedSegments, currentSegmentIsOn, currentDuration);

        long[] legacyTimings = new long[collapsedSegments.size()];
        for (int i = 0; i < collapsedSegments.size(); i++) {
            legacyTimings[i] = collapsedSegments.get(i);
        }

        return legacyTimings;
    }

    /**
     * 旧 API 向け配列へ 1 セグメント追加する
     */
    private static void appendLegacySegment(ArrayList<Long> legacySegments, boolean isOn, long duration) {
        if (duration <= 0L) {
            return;
        }

        if (legacySegments.isEmpty() && isOn) {
            legacySegments.add(0L);
        }

        legacySegments.add(duration);
    }
}
