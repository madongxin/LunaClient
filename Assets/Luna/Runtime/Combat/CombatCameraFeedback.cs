using UnityEngine;

namespace Luna.Combat
{
    /// <summary>
    /// Action-RPG combat camera feedback rig:
    /// - High-frequency trauma shake + subtle camera roll punch
    /// - Directional camera recoil kick along the impact vector
    /// - Dynamic FOV punch on crits/kills/heavy skills
    /// - Cooldown-guarded micro Hit-Stop (顿帧) that pauses time briefly on heavy impacts
    /// Applies decaying additive offsets in LateUpdate after FreeOrbitCamera (800),
    /// then removes all offsets at Update so it never drifts or fights camera rigs.
    /// </summary>
    [DefaultExecutionOrder(950)]
    public sealed class CombatCameraFeedback : MonoBehaviour
    {
        static CombatCameraFeedback _instance;

        float _trauma;
        Vector3 _appliedPosOffset;
        Quaternion _appliedRotOffset = Quaternion.identity;
        bool _hasAppliedRot;

        Vector3 _kickVelocity;
        float _kickRemaining;
        float _kickDuration = 0.14f;

        float _fovKick;
        float _baseFov = 58f;
        bool _hasBaseFov;

        float _hitStopUntil = -1f;
        float _nextHitStopAllowedAt = -1f;
        bool _hitStopActive;

        Camera _lastCam;

        public static void AddTrauma(float amount)
        {
            AddImpactFeedback(Vector3.zero, amount, 0f, 0f);
        }

        public static void AddImpactFeedback(Vector3 hitWorldDir, float trauma, float fovKickDeg = 0f, float hitStopSec = 0f)
        {
            if (!Application.isPlaying)
                return;
            var cam = Camera.main;
            if (cam == null)
                return;
            EnsureOnCamera(cam);
            if (_instance == null)
                return;

            if (trauma > 0f)
                _instance._trauma = Mathf.Clamp01(_instance._trauma + Mathf.Clamp01(trauma));

            if (hitWorldDir.sqrMagnitude > 0.001f)
            {
                var dir = hitWorldDir.normalized;
                var mag = Mathf.Clamp(0.18f + trauma * 0.42f, 0.16f, 0.55f);
                _instance._kickVelocity = dir * mag;
                _instance._kickDuration = 0.13f;
                _instance._kickRemaining = _instance._kickDuration;
            }

            if (Mathf.Abs(fovKickDeg) > 0.01f)
            {
                _instance._fovKick = Mathf.Clamp(_instance._fovKick + fovKickDeg, -4.5f, 3.5f);
            }

            if (hitStopSec > 0.004f)
                _instance.StartHitStopInternal(hitStopSec, 0.08f);
        }

        public static void TriggerHitStop(float durationSec, float timeScale = 0.08f)
        {
            if (!Application.isPlaying || durationSec <= 0.004f)
                return;
            var cam = Camera.main;
            if (cam == null)
                return;
            EnsureOnCamera(cam);
            _instance?.StartHitStopInternal(durationSec, timeScale);
        }

        void StartHitStopInternal(float durationSec, float timeScale)
        {
            var now = Time.unscaledTime;
            // Guard against multi-target AoE freezing the game repeatedly back-to-back
            if (!_hitStopActive && now < _nextHitStopAllowedAt)
                return;

            var clampedDur = Mathf.Clamp(durationSec, 0.015f, 0.085f);
            var targetUntil = now + clampedDur;
            if (_hitStopActive)
            {
                // Allow a crit/kill to extend an active light hitstop slightly (capped to 0.085s total)
                _hitStopUntil = Mathf.Max(_hitStopUntil, targetUntil);
                return;
            }

            _hitStopActive = true;
            _hitStopUntil = targetUntil;
            _nextHitStopAllowedAt = targetUntil + 0.14f;
            Time.timeScale = Mathf.Clamp(timeScale, 0.04f, 0.25f);
        }

        static void EnsureOnCamera(Camera cam)
        {
            if (_instance != null && _instance._lastCam == cam)
                return;
            var existing = cam.GetComponent<CombatCameraFeedback>();
            _instance = existing != null ? existing : cam.gameObject.AddComponent<CombatCameraFeedback>();
            _instance._lastCam = cam;
            _instance._baseFov = cam.fieldOfView;
            _instance._hasBaseFov = true;
        }

        void OnDisable()
        {
            RestoreOffsets();
            EndHitStopIfNeeded(force: true);
            if (_instance == this)
                _instance = null;
        }

        void OnApplicationQuit()
        {
            EndHitStopIfNeeded(force: true);
        }

        void Update()
        {
            // Remove previous frame's offsets before camera controllers compute the new frame pose
            RestoreOffsets();
            EndHitStopIfNeeded(force: false);
        }

        void EndHitStopIfNeeded(bool force)
        {
            if (!_hitStopActive)
                return;
            if (force || Time.unscaledTime >= _hitStopUntil)
            {
                _hitStopActive = false;
                Time.timeScale = 1f;
            }
        }

        void LateUpdate()
        {
            var udt = Time.unscaledDeltaTime;
            var hasEffect = _trauma > 0.001f || _kickRemaining > 0.001f || Mathf.Abs(_fovKick) > 0.01f;
            if (!hasEffect)
            {
                _trauma = 0f;
                _kickRemaining = 0f;
                _fovKick = 0f;
                return;
            }

            var posOffset = Vector3.zero;
            var rollDeg = 0f;

            if (_trauma > 0.001f)
            {
                var shake = _trauma * _trauma;
                var t = Time.unscaledTime * 42f;
                var ox = (Mathf.PerlinNoise(t, 1.3f) * 2f - 1f) * 0.30f * shake;
                var oy = (Mathf.PerlinNoise(2.7f, t) * 2f - 1f) * 0.24f * shake;
                var oz = (Mathf.PerlinNoise(t, 5.1f) * 2f - 1f) * 0.12f * shake;
                posOffset += transform.right * ox + transform.up * oy + transform.forward * oz;
                rollDeg = (Mathf.PerlinNoise(t * 0.9f, 8.7f) * 2f - 1f) * 1.45f * shake;
                _trauma = Mathf.Max(0f, _trauma - udt * 2.8f);
            }

            if (_kickRemaining > 0.001f)
            {
                var kt = Mathf.Clamp01(_kickRemaining / Mathf.Max(0.02f, _kickDuration));
                // Fast snap-out followed by smooth elastic return
                var curve = Mathf.Sin(kt * Mathf.PI);
                posOffset += _kickVelocity * curve;
                _kickRemaining = Mathf.Max(0f, _kickRemaining - udt);
            }

            if (posOffset.sqrMagnitude > 0f)
            {
                _appliedPosOffset = posOffset;
                transform.position += _appliedPosOffset;
            }

            if (Mathf.Abs(rollDeg) > 0.01f)
            {
                _appliedRotOffset = Quaternion.Euler(0f, 0f, rollDeg);
                transform.rotation = transform.rotation * _appliedRotOffset;
                _hasAppliedRot = true;
            }

            if (_lastCam != null && _hasBaseFov && Mathf.Abs(_fovKick) > 0.01f)
            {
                _lastCam.fieldOfView = Mathf.Clamp(_baseFov + _fovKick, 45f, 75f);
                _fovKick = Mathf.MoveTowards(_fovKick, 0f, udt * 26f);
            }
        }

        void RestoreOffsets()
        {
            if (_hasAppliedRot)
            {
                transform.rotation = transform.rotation * Quaternion.Inverse(_appliedRotOffset);
                _appliedRotOffset = Quaternion.identity;
                _hasAppliedRot = false;
            }
            if (_appliedPosOffset.sqrMagnitude > 0f)
            {
                transform.position -= _appliedPosOffset;
                _appliedPosOffset = Vector3.zero;
            }
            if (_lastCam != null && _hasBaseFov)
            {
                _lastCam.fieldOfView = _baseFov;
            }
        }
    }
}
