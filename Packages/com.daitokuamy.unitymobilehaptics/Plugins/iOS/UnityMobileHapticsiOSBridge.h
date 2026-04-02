#pragma once

#ifdef __cplusplus
extern "C" {
#endif

// C# 側から呼び出す iOS 振動再生入口
void UnityMobileHapticsPlay(int hapticType);

// C# 側から呼び出す iOS 可変制御振動再生入口
void UnityMobileHapticsPlayPulse(float intensity, float durationSeconds, float sharpness, bool isLoop);

// C# 側から呼び出す iOS パターン振動再生入口
void UnityMobileHapticsPlayPattern(const float *timingsSeconds, const float *intensities, int length, int repeatIndex);

// C# 側から呼び出す iOS 振動停止入口
void UnityMobileHapticsStop(void);

#ifdef __cplusplus
}
#endif
