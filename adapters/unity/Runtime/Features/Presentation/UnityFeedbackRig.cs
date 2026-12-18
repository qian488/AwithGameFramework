using UnityEngine;

namespace AwithGameFrame.Unity.Presentation
{
    /// <summary>
    /// Reusable combat and UI tactile feedback coordinator providing camera trauma/shake,
    /// brief visual hit-stop pausing, and damped FOV impact punches without altering deterministic rules.
    /// </summary>
    public sealed class UnityFeedbackRig
    {
        private float _shake;
        private float _fovPunch;
        private float _hitStopRemaining;
        private float _clock;

        /// <summary>Gets the current normalized camera shake trauma in [0, 1].</summary>
        public float Shake => _shake;

        /// <summary>Gets the current FOV punch reduction in degrees.</summary>
        public float FovPunch => _fovPunch;

        /// <summary>Gets a value indicating whether visual hit-stop is currently active.</summary>
        public bool IsHitStopped => _hitStopRemaining > 0f;

        /// <summary>Triggers or amplifies camera shake trauma in [0, 1].</summary>
        public void TriggerShake(float trauma)
        {
            if (trauma <= 0f) return;
            _shake = Mathf.Clamp01(Mathf.Max(_shake, trauma));
        }

        /// <summary>Triggers or extends a brief visual hit-stop duration in seconds.</summary>
        public void TriggerHitStop(float seconds)
        {
            if (seconds <= 0f) return;
            _hitStopRemaining = Mathf.Max(_hitStopRemaining, seconds);
        }

        /// <summary>Triggers a subtle FOV zoom punch in degrees (clamped to [0, 12]).</summary>
        public void TriggerFovPunch(float degrees)
        {
            if (degrees <= 0f) return;
            _fovPunch = Mathf.Clamp(Mathf.Max(_fovPunch, degrees), 0f, 12f);
        }

        /// <summary>Triggers a combined impact impulse (shake, hit-stop, and FOV punch).</summary>
        public void TriggerImpact(float shake, float hitStopSeconds, float fovPunchDegrees)
        {
            TriggerShake(shake);
            TriggerHitStop(hitStopSeconds);
            TriggerFovPunch(fovPunchDegrees);
        }

        /// <summary>
        /// Advances feedback decay by <paramref name="unscaledDelta"/> and returns true while hit-stop
        /// advises pausing the real-time simulation accumulator for this frame.
        /// </summary>
        public bool Step(float unscaledDelta, float shakeDecay = 2.0f, float fovDecay = 18f)
        {
            if (unscaledDelta <= 0f) return IsHitStopped;
            _clock += unscaledDelta;
            _shake = Mathf.MoveTowards(_shake, 0f, unscaledDelta * Mathf.Max(0.1f, shakeDecay));
            _fovPunch = Mathf.MoveTowards(_fovPunch, 0f, unscaledDelta * Mathf.Max(0.1f, fovDecay));

            if (_hitStopRemaining > 0f)
            {
                _hitStopRemaining = Mathf.Max(0f, _hitStopRemaining - unscaledDelta);
                return true;
            }
            return false;
        }

        /// <summary>Evaluates the world-space camera jitter offset along the camera's local right and up axes.</summary>
        public Vector3 EvaluateCameraOffset(Quaternion cameraRotation, float amplitude = 0.12f)
        {
            if (_shake <= 0.0001f || amplitude <= 0f) return Vector3.zero;
            float intensity = _shake * _shake * amplitude;
            float x = Mathf.Sin(_clock * 142f) * intensity;
            float y = Mathf.Cos(_clock * 119f) * intensity * 0.55f;
            return cameraRotation * new Vector3(x, y, 0f);
        }

        /// <summary>Evaluates the effective camera field-of-view with impact punch applied.</summary>
        public float EvaluateFov(float baseFov) => Mathf.Max(15f, baseFov - _fovPunch);

        /// <summary>Resets all active feedback effects immediately.</summary>
        public void Reset()
        {
            _shake = 0f;
            _fovPunch = 0f;
            _hitStopRemaining = 0f;
        }
    }
}
