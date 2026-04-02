#import "UnityMobileHapticsiOSBridge.h"

#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import <dispatch/dispatch.h>

#if __has_include(<CoreHaptics/CoreHaptics.h>)
#import <CoreHaptics/CoreHaptics.h>
#define UNITY_MOBILE_HAPTICS_HAS_CORE_HAPTICS 1
#else
#define UNITY_MOBILE_HAPTICS_HAS_CORE_HAPTICS 0
#endif

static const uint64_t kPulseStepMillis = 40;
static const NSTimeInterval kMinimumPatternDurationSeconds = 0.01;
static const float kDefaultPatternSharpness = 0.5f;

// 可変制御振動の近似再生に使うタイマーを保持する
static dispatch_source_t s_pulseTimer;
static float s_pulseIntensity = 0.5f;
static NSInteger s_pulseStepsPerCycle = 0;
static NSInteger s_remainingPulseSteps = 0;
static NSInteger s_remainingPauseSteps = 0;
static BOOL s_isLoopingPulse = NO;
static float s_pulseSharpness = 0.5f;

// Core Haptics のパターン再生に使う状態を保持する
static dispatch_source_t s_patternRepeatTimer;

#if UNITY_MOBILE_HAPTICS_HAS_CORE_HAPTICS
static CHHapticEngine *s_hapticEngine;
static id<CHHapticPatternPlayer> s_activePatternPlayer;
static CHHapticPattern *s_repeatingPattern;
#endif

static void StopPulseTimer(void);
static void StopPatternRepeatTimer(void);
static void StopCoreHapticsPlayback(void);
static void StopAllPlayback(void);
static void PlayHapticType(int hapticType);
static void PlayPulseImpact(float intensity);
static void StartPulsePlaybackFallback(float intensity, float durationSeconds, bool isLoop);
static void TickPulsePlayback(void);
static void EnsureLifecycleObserversRegistered(void);
static NSInteger StepsFromDurationSeconds(float durationSeconds);
static NSTimeInterval TotalDurationForSegments(const float *timingsSeconds, int startIndex, int length);
static void StartPatternRepeatTimer(NSTimeInterval delaySeconds, NSTimeInterval intervalSeconds);

#if UNITY_MOBILE_HAPTICS_HAS_CORE_HAPTICS
static BOOL SupportsCoreHapticsPlayback(void);
static BOOL EnsureHapticEngineStarted(void);
static CHHapticPattern *CreateContinuousPattern(float intensity, float sharpness, NSTimeInterval durationSeconds);
static CHHapticPattern *CreatePatternFromSegments(const float *timingsSeconds, const float *intensities, int startIndex, int length, float sharpness);
static BOOL PlayPatternWithCoreHaptics(CHHapticPattern *pattern);
#endif

// C# 側から呼ばれるネイティブ定義済み振動の再生入口
void UnityMobileHapticsPlay(int hapticType) {
    dispatch_async(dispatch_get_main_queue(), ^{
        EnsureLifecycleObserversRegistered();
        StopAllPlayback();
        PlayHapticType(hapticType);
    });
}

// C# 側から呼ばれる可変制御振動の再生入口
void UnityMobileHapticsPlayPulse(float intensity, float durationSeconds, float sharpness, bool isLoop) {
    dispatch_async(dispatch_get_main_queue(), ^{
        EnsureLifecycleObserversRegistered();
        StopAllPlayback();

#if UNITY_MOBILE_HAPTICS_HAS_CORE_HAPTICS
        if (@available(iOS 13.0, *)) {
            NSTimeInterval clampedDuration = MAX(kMinimumPatternDurationSeconds, durationSeconds);
            float clampedIntensity = fmaxf(0.0f, fminf(1.0f, intensity));
            float clampedSharpness = fmaxf(0.0f, fminf(1.0f, sharpness));
            CHHapticPattern *pattern = CreateContinuousPattern(clampedIntensity, clampedSharpness, clampedDuration);
            if (pattern != nil && PlayPatternWithCoreHaptics(pattern)) {
                if (isLoop) {
                    s_repeatingPattern = pattern;
                    StartPatternRepeatTimer(clampedDuration, clampedDuration);
                }
                return;
            }
        }
#endif

        s_pulseSharpness = sharpness;
        StartPulsePlaybackFallback(intensity, durationSeconds, isLoop);
    });
}

// C# 側から呼ばれるパターン振動の再生入口
void UnityMobileHapticsPlayPattern(const float *timingsSeconds, const float *intensities, int length, int repeatIndex) {
    dispatch_async(dispatch_get_main_queue(), ^{
        EnsureLifecycleObserversRegistered();
        StopAllPlayback();

        if (timingsSeconds == NULL || intensities == NULL || length <= 0) {
            return;
        }

#if UNITY_MOBILE_HAPTICS_HAS_CORE_HAPTICS
        if (@available(iOS 13.0, *)) {
            CHHapticPattern *initialPattern = CreatePatternFromSegments(
                timingsSeconds,
                intensities,
                0,
                length,
                kDefaultPatternSharpness
            );
            if (initialPattern != nil && PlayPatternWithCoreHaptics(initialPattern)) {
                if (repeatIndex >= 0 && repeatIndex < length) {
                    NSTimeInterval initialDuration = TotalDurationForSegments(timingsSeconds, 0, length);
                    NSTimeInterval repeatingDuration = TotalDurationForSegments(timingsSeconds, repeatIndex, length);
                    CHHapticPattern *repeatPattern = CreatePatternFromSegments(
                        timingsSeconds,
                        intensities,
                        repeatIndex,
                        length,
                        kDefaultPatternSharpness
                    );
                    if (repeatPattern != nil && repeatingDuration >= kMinimumPatternDurationSeconds) {
                        s_repeatingPattern = repeatPattern;
                        StartPatternRepeatTimer(initialDuration, repeatingDuration);
                    }
                }

                return;
            }
        }
#endif
    });
}

// C# 側から呼ばれる振動停止入口
void UnityMobileHapticsStop(void) {
    dispatch_async(dispatch_get_main_queue(), ^{
        StopAllPlayback();
    });
}

// 可変制御振動用タイマーを停止して破棄する
static void StopPulseTimer(void) {
    if (s_pulseTimer != nil) {
        dispatch_source_cancel(s_pulseTimer);
        s_pulseTimer = nil;
    }

    s_pulseStepsPerCycle = 0;
    s_remainingPulseSteps = 0;
    s_remainingPauseSteps = 0;
    s_isLoopingPulse = NO;
}

// Pattern の繰り返し再生タイマーを停止する
static void StopPatternRepeatTimer(void) {
    if (s_patternRepeatTimer != nil) {
        dispatch_source_cancel(s_patternRepeatTimer);
        s_patternRepeatTimer = nil;
    }
}

// Core Haptics の現在再生中パターンを停止する
static void StopCoreHapticsPlayback(void) {
#if UNITY_MOBILE_HAPTICS_HAS_CORE_HAPTICS
    if (@available(iOS 13.0, *)) {
        if (s_activePatternPlayer != nil) {
            NSError *stopError = nil;
            [s_activePatternPlayer stopAtTime:CHHapticTimeImmediate error:&stopError];
            (void)stopError;
            s_activePatternPlayer = nil;
        }

        s_repeatingPattern = nil;
    }
#endif
}

// すべての再生状態を停止する
static void StopAllPlayback(void) {
    StopPulseTimer();
    StopPatternRepeatTimer();
    StopCoreHapticsPlayback();
}

// 可変制御振動の再生状態を初期化する
static void StartPulsePlaybackFallback(float intensity, float durationSeconds, bool isLoop) {
    s_pulseIntensity = fmaxf(0.0f, fminf(1.0f, intensity));
    s_pulseSharpness = fmaxf(0.0f, fminf(1.0f, s_pulseSharpness));
    s_pulseStepsPerCycle = StepsFromDurationSeconds(durationSeconds);
    s_remainingPulseSteps = s_pulseStepsPerCycle;
    s_remainingPauseSteps = 0;
    s_isLoopingPulse = isLoop ? YES : NO;

    TickPulsePlayback();
    if (s_remainingPulseSteps <= 0 && !s_isLoopingPulse) {
        return;
    }

    s_pulseTimer = dispatch_source_create(DISPATCH_SOURCE_TYPE_TIMER, 0, 0, dispatch_get_main_queue());
    dispatch_source_set_timer(
        s_pulseTimer,
        dispatch_time(DISPATCH_TIME_NOW, (int64_t)(kPulseStepMillis * NSEC_PER_MSEC)),
        kPulseStepMillis * NSEC_PER_MSEC,
        5 * NSEC_PER_MSEC
    );
    dispatch_source_set_event_handler(s_pulseTimer, ^{
        TickPulsePlayback();
    });
    dispatch_resume(s_pulseTimer);
}

// 1 ティック分の可変制御振動を進行させる
static void TickPulsePlayback(void) {
    if (s_remainingPulseSteps > 0) {
        PlayPulseImpact(s_pulseIntensity);
        s_remainingPulseSteps--;

        if (s_remainingPulseSteps == 0) {
            if (s_isLoopingPulse) {
                s_remainingPauseSteps = 0;
            }
            else {
                StopPulseTimer();
            }
        }

        return;
    }

    if (s_remainingPauseSteps > 0) {
        s_remainingPauseSteps--;
        if (s_remainingPauseSteps == 0) {
            s_remainingPulseSteps = s_pulseStepsPerCycle;
        }

        return;
    }

    if (s_isLoopingPulse) {
        s_remainingPulseSteps = s_pulseStepsPerCycle;
        return;
    }

    StopPulseTimer();
}

// アプリ非アクティブ化時に可変制御振動を停止する通知監視を登録する
static void EnsureLifecycleObserversRegistered(void) {
    static dispatch_once_t onceToken;
    dispatch_once(&onceToken, ^{
        NSNotificationCenter *notificationCenter = [NSNotificationCenter defaultCenter];
        [notificationCenter addObserverForName:UIApplicationWillResignActiveNotification
                                        object:nil
                                         queue:[NSOperationQueue mainQueue]
                                    usingBlock:^(__unused NSNotification *notification) {
                                        StopAllPlayback();
                                    }];
        [notificationCenter addObserverForName:UIApplicationDidEnterBackgroundNotification
                                        object:nil
                                         queue:[NSOperationQueue mainQueue]
                                    usingBlock:^(__unused NSNotification *notification) {
                                        StopAllPlayback();
                                    }];
    });
}

// 振動時間をタイマー進行用ステップ数へ変換する
static NSInteger StepsFromDurationSeconds(float durationSeconds) {
    float clampedDuration = fmaxf(0.01f, durationSeconds);
    return MAX(1, (NSInteger)ceilf(clampedDuration * 1000.0f / (float)kPulseStepMillis));
}

// セグメント配列の合計時間を返す
static NSTimeInterval TotalDurationForSegments(const float *timingsSeconds, int startIndex, int length) {
    if (timingsSeconds == NULL || length <= 0) {
        return 0.0;
    }

    NSTimeInterval duration = 0.0;
    for (int i = MAX(0, startIndex); i < length; i++) {
        duration += MAX(0.0f, timingsSeconds[i]);
    }

    return duration;
}

// Pattern 繰り返し再生タイマーを開始する
static void StartPatternRepeatTimer(NSTimeInterval delaySeconds, NSTimeInterval intervalSeconds) {
#if UNITY_MOBILE_HAPTICS_HAS_CORE_HAPTICS
    if (@available(iOS 13.0, *)) {
    }
    else {
        return;
    }

    if (s_repeatingPattern == nil || intervalSeconds < kMinimumPatternDurationSeconds) {
        return;
    }

    StopPatternRepeatTimer();
    s_patternRepeatTimer = dispatch_source_create(DISPATCH_SOURCE_TYPE_TIMER, 0, 0, dispatch_get_main_queue());
    dispatch_source_set_timer(
        s_patternRepeatTimer,
        dispatch_time(DISPATCH_TIME_NOW, (int64_t)(MAX(0.0, delaySeconds) * NSEC_PER_SEC)),
        (uint64_t)(intervalSeconds * NSEC_PER_SEC),
        5 * NSEC_PER_MSEC
    );
    dispatch_source_set_event_handler(s_patternRepeatTimer, ^{
        PlayPatternWithCoreHaptics(s_repeatingPattern);
    });
    dispatch_resume(s_patternRepeatTimer);
#else
    (void)delaySeconds;
    (void)intervalSeconds;
#endif
}

// HapticType の整数値を iOS のフィードバック API へマッピングする
static void PlayHapticType(int hapticType) {
    if (@available(iOS 10.0, *)) {
        switch (hapticType) {
            case 0: {
                UISelectionFeedbackGenerator *generator = [[UISelectionFeedbackGenerator alloc] init];
                [generator prepare];
                [generator selectionChanged];
                break;
            }
            case 1: {
                UINotificationFeedbackGenerator *generator = [[UINotificationFeedbackGenerator alloc] init];
                [generator prepare];
                [generator notificationOccurred:UINotificationFeedbackTypeSuccess];
                break;
            }
            case 2: {
                UINotificationFeedbackGenerator *generator = [[UINotificationFeedbackGenerator alloc] init];
                [generator prepare];
                [generator notificationOccurred:UINotificationFeedbackTypeWarning];
                break;
            }
            case 3: {
                UINotificationFeedbackGenerator *generator = [[UINotificationFeedbackGenerator alloc] init];
                [generator prepare];
                [generator notificationOccurred:UINotificationFeedbackTypeError];
                break;
            }
            case 4: {
                UIImpactFeedbackGenerator *generator = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleLight];
                [generator prepare];
                [generator impactOccurred];
                break;
            }
            case 5: {
                UIImpactFeedbackGenerator *generator = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleMedium];
                [generator prepare];
                [generator impactOccurred];
                break;
            }
            case 6: {
                UIImpactFeedbackGenerator *generator = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleHeavy];
                [generator prepare];
                [generator impactOccurred];
                break;
            }
            default: {
                UISelectionFeedbackGenerator *generator = [[UISelectionFeedbackGenerator alloc] init];
                [generator prepare];
                [generator selectionChanged];
                break;
            }
        }
    }
}

// 指定強度の可変制御振動を 1 ティック分だけ近似再生する
static void PlayPulseImpact(float intensity) {
    float clampedIntensity = fmaxf(0.0f, fminf(1.0f, intensity));

    if (@available(iOS 13.0, *)) {
        UIImpactFeedbackStyle style;
        if (s_pulseSharpness < 0.34f) {
            style = UIImpactFeedbackStyleSoft;
        }
        else if (s_pulseSharpness < 0.67f) {
            style = UIImpactFeedbackStyleRigid;
        }
        else {
            style = UIImpactFeedbackStyleHeavy;
        }

        UIImpactFeedbackGenerator *generator = [[UIImpactFeedbackGenerator alloc] initWithStyle:style];
        [generator prepare];
        [generator impactOccurredWithIntensity:fmaxf(0.01f, clampedIntensity)];
        return;
    }

    if (@available(iOS 10.0, *)) {
        UIImpactFeedbackStyle style;
        if (clampedIntensity < 0.34f) {
            style = UIImpactFeedbackStyleLight;
        }
        else if (clampedIntensity < 0.67f) {
            style = UIImpactFeedbackStyleMedium;
        }
        else {
            style = UIImpactFeedbackStyleHeavy;
        }

        UIImpactFeedbackGenerator *generator = [[UIImpactFeedbackGenerator alloc] initWithStyle:style];
        [generator prepare];
        [generator impactOccurred];
    }
}

#if UNITY_MOBILE_HAPTICS_HAS_CORE_HAPTICS
// Core Haptics を利用できる場合は true
static BOOL SupportsCoreHapticsPlayback(void) {
    if (@available(iOS 13.0, *)) {
    }
    else {
        return NO;
    }

    CHHapticEngineCapabilities *capabilities = [CHHapticEngine capabilitiesForHardware];
    return capabilities != nil && capabilities.supportsHaptics;
}

// Core Haptics Engine を起動状態にする
static BOOL EnsureHapticEngineStarted(void) {
    if (!SupportsCoreHapticsPlayback()) {
        return NO;
    }

    if (s_hapticEngine == nil) {
        NSError *createError = nil;
        s_hapticEngine = [[CHHapticEngine alloc] initAndReturnError:&createError];
        if (createError != nil || s_hapticEngine == nil) {
            s_hapticEngine = nil;
            return NO;
        }

        s_hapticEngine.autoShutdownEnabled = YES;
        s_hapticEngine.stoppedHandler = ^(__unused CHHapticEngineStoppedReason reason) {
            s_activePatternPlayer = nil;
        };
        s_hapticEngine.resetHandler = ^{
            NSError *restartError = nil;
            [s_hapticEngine startAndReturnError:&restartError];
        };
    }

    NSError *startError = nil;
    [s_hapticEngine startAndReturnError:&startError];
    return startError == nil;
}

// 単一 Continuous Event のパターンを生成する
static CHHapticPattern *CreateContinuousPattern(float intensity, float sharpness, NSTimeInterval durationSeconds) {
    if (@available(iOS 13.0, *)) {
    }
    else {
        return nil;
    }

    CHHapticEventParameter *intensityParameter = [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticIntensity value:fmaxf(0.0f, fminf(1.0f, intensity))];
    CHHapticEventParameter *sharpnessParameter = [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticSharpness value:fmaxf(0.0f, fminf(1.0f, sharpness))];
    CHHapticEvent *event = [[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticContinuous parameters:@[ intensityParameter, sharpnessParameter ] relativeTime:0.0 duration:MAX(kMinimumPatternDurationSeconds, durationSeconds)];
    NSError *patternError = nil;
    return [[CHHapticPattern alloc] initWithEvents:@[ event ] parameters:@[] error:&patternError];
}

// 時間配列と強度配列から Core Haptics Pattern を生成する
static CHHapticPattern *CreatePatternFromSegments(const float *timingsSeconds, const float *intensities, int startIndex, int length, float sharpness) {
    if (@available(iOS 13.0, *)) {
    }
    else {
        return nil;
    }

    if (timingsSeconds == NULL || intensities == NULL || length <= 0) {
        return nil;
    }

    NSMutableArray<CHHapticEvent *> *events = [NSMutableArray array];
    NSTimeInterval cursor = 0.0;

    for (int i = MAX(0, startIndex); i < length; i++) {
        float duration = MAX(0.0f, timingsSeconds[i]);
        float intensity = fmaxf(0.0f, fminf(1.0f, intensities[i]));
        if (duration > 0.0f && intensity > 0.0f) {
            CHHapticEventParameter *intensityParameter = [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticIntensity value:intensity];
            CHHapticEventParameter *sharpnessParameter = [[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticSharpness value:fmaxf(0.0f, fminf(1.0f, sharpness))];
            CHHapticEvent *event = [[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticContinuous parameters:@[ intensityParameter, sharpnessParameter ] relativeTime:cursor duration:MAX(kMinimumPatternDurationSeconds, duration)];
            [events addObject:event];
        }

        cursor += duration;
    }

    if (events.count == 0) {
        return nil;
    }

    NSError *patternError = nil;
    return [[CHHapticPattern alloc] initWithEvents:events parameters:@[] error:&patternError];
}

// Core Haptics で指定パターンを再生する
static BOOL PlayPatternWithCoreHaptics(CHHapticPattern *pattern) {
    if (@available(iOS 13.0, *)) {
    }
    else {
        return NO;
    }

    if (pattern == nil || !EnsureHapticEngineStarted()) {
        return NO;
    }

    if (s_activePatternPlayer != nil) {
        NSError *stopError = nil;
        [s_activePatternPlayer stopAtTime:CHHapticTimeImmediate error:&stopError];
        (void)stopError;
        s_activePatternPlayer = nil;
    }

    NSError *playerError = nil;
    id<CHHapticPatternPlayer> player = [s_hapticEngine createPlayerWithPattern:pattern error:&playerError];
    if (playerError != nil || player == nil) {
        return NO;
    }

    NSError *startError = nil;
    [player startAtTime:CHHapticTimeImmediate error:&startError];
    if (startError != nil) {
        return NO;
    }

    s_activePatternPlayer = player;
    return YES;
}
#endif
