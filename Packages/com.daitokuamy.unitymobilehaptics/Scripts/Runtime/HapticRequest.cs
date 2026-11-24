using System;
using System.Collections.Generic;

namespace UnityMobileHaptics {
    /// <summary>Native Plugin が Android に渡す振動指定</summary>
    public readonly struct HapticRequest {
        private readonly IReadOnlyList<HapticSegment> _segments;

        /// <summary>振動指定の方式</summary>
        public HapticRequestKind Kind { get; }
        /// <summary>Android の効果定数名</summary>
        public string EffectName { get; }
        /// <summary>振動と停止の区間</summary>
        public IReadOnlyList<HapticSegment> Segments => _segments ?? Array.Empty<HapticSegment>();
        /// <summary>単発振動の指定振幅</summary>
        public int? Amplitude { get; }

        internal HapticRequest(HapticRequestKind kind, string effectName) {
            Kind = kind;
            EffectName = effectName;
            _segments = null;
            Amplitude = null;
        }

        internal HapticRequest(HapticRequestKind kind, HapticSegment[] segments, int? amplitude = null) {
            Kind = kind;
            EffectName = null;
            _segments = Array.AsReadOnly(segments);
            Amplitude = amplitude;
        }

        /// <inheritdoc />
        public override string ToString() {
            if (EffectName != null) {
                return $"{Kind}({EffectName})";
            }

            if (Segments.Count == 0) {
                return Kind.ToString();
            }

            var segments = string.Join(", ", Segments);
            return Amplitude is int amplitude
                ? $"{Kind}({segments}, amplitude {amplitude})"
                : $"{Kind}({segments})";
        }
    }
}
