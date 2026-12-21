using System.Collections.Generic;
using Luna.UI;
using Unity.FPS.Game;
using UnityEngine;

namespace Luna.Player
{
    /// <summary>
    /// Full 360-degree MMO / Action-RPG Free-Orbit Third-Person Camera (自由视角).
    /// - Hold Right-Click (or Middle-Click) + move mouse to orbit 360° around the hero.
    /// - Press [V] to toggle Continuous Free-Look (mouse moves camera without holding RMB; Esc/V unlocks).
    /// - Scroll mouse wheel to smoothly zoom between 3.5m (close) and 24m (wide battlefield view).
    /// - Runs at execution order 800 (after character movement, before CombatCameraFeedback shake at 950).
    /// </summary>
    [DefaultExecutionOrder(800)]
    public sealed class FreeOrbitCamera : MonoBehaviour
    {
        public Transform Target;
        public Vector3 TargetOffset = new Vector3(0f, 2.65f, 0f);

        public float Distance = 10.0f;
        public float MinDistance = 4.2f;
        public float MaxDistance = 28.0f;
        public float ZoomSpeed = 6.5f;

        public float Yaw;
        public float Pitch = 18.0f;
        public float MinPitch = -18.0f;
        public float MaxPitch = 74.0f;

        public float SensitivityX = 4.2f;
        public float SensitivityY = 3.4f;
        public float PositionSmooth = 18.0f;
        public float ZoomSmooth = 12.0f;

        float _targetDistance;
        Vector3 _smoothedPivot;
        bool _hasPivot;
        bool _continuousFreeLook;

        public bool ContinuousFreeLook => _continuousFreeLook;

        public void Initialize(Transform target, float initialYaw, float initialPitch = 24f, float initialDistance = 9.5f)
        {
            Target = target;
            Yaw = initialYaw;
            Pitch = Mathf.Clamp(initialPitch, MinPitch, MaxPitch);
            Distance = Mathf.Clamp(initialDistance, MinDistance, MaxDistance);
            _targetDistance = Distance;
            if (Target != null)
            {
                _smoothedPivot = Target.position + TargetOffset;
                _hasPivot = true;
                ApplyTransformImmediate();
            }
        }

        void Awake()
        {
            _targetDistance = Mathf.Clamp(Distance, MinDistance, MaxDistance);
            Distance = _targetDistance;
        }

        void Update()
        {
            if (CursorCapture.BlocksGameInput)
            {
                if (_continuousFreeLook)
                    _continuousFreeLook = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                _continuousFreeLook = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            if (!LunaUiRoot.IsTypingInInput() && Input.GetKeyDown(KeyCode.V))
            {
                _continuousFreeLook = !_continuousFreeLook;
            }

            var scroll = Input.GetAxis("Mouse ScrollWheel");
            if (!LunaUiRoot.IsPointerOverUi() && Mathf.Abs(scroll) > 0.0001f)
            {
                _targetDistance = Mathf.Clamp(_targetDistance - scroll * ZoomSpeed, MinDistance, MaxDistance);
            }

            var orbiting = _continuousFreeLook || Input.GetMouseButton(1) || Input.GetMouseButton(2);
            if (orbiting)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;

                var dx = Input.GetAxis("Mouse X");
                var dy = Input.GetAxis("Mouse Y");
                Yaw += dx * SensitivityX;
                Pitch = Mathf.Clamp(Pitch - dy * SensitivityY, MinPitch, MaxPitch);
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        void LateUpdate()
        {
            if (Target == null)
                return;

            var desiredPivot = Target.position + TargetOffset;
            if (!_hasPivot || (desiredPivot - _smoothedPivot).sqrMagnitude > 64f)
            {
                _smoothedPivot = desiredPivot;
                _hasPivot = true;
            }
            else
            {
                var k = 1f - Mathf.Exp(-PositionSmooth * Time.deltaTime);
                _smoothedPivot = Vector3.Lerp(_smoothedPivot, desiredPivot, k);
            }

            var zk = 1f - Mathf.Exp(-ZoomSmooth * Time.deltaTime);
            Distance = Mathf.Lerp(Distance, _targetDistance, zk);

            ApplyTransformImmediate();
        }

        void ApplyTransformImmediate()
        {
            var rot = Quaternion.Euler(Pitch, Yaw, 0f);
            var desiredPos = _smoothedPivot - (rot * Vector3.forward) * Distance;

            // Keep camera cleanly above the EXACT terrain tile containing desiredPos (multi-tile safe!)
            var groundY = SampleActiveTerrainsHeight(desiredPos, _smoothedPivot.y - TargetOffset.y) + 0.65f;
            if (groundY < _smoothedPivot.y + 8f && desiredPos.y < groundY)
                desiredPos.y = groundY;

            transform.position = desiredPos;
            transform.LookAt(_smoothedPivot);
        }

        // 仅在主线程同步采样时借用列表。每次重新获取地形，避免切图沿用旧地块。
        static readonly List<Terrain> terrainBuffer = new List<Terrain>(16);

        static List<Terrain> ActiveTiles()
        {
            Terrain.GetActiveTerrains(terrainBuffer);
            return terrainBuffer;
        }

        static float SampleActiveTerrainsHeight(Vector3 pos, float fallbackY)
        {
            var terrains = ActiveTiles();
            if (terrains != null && terrains.Count > 0)
            {
                var found = false;
                var best = float.NegativeInfinity;
                for (var i = 0; i < terrains.Count; i++)
                {
                    var t = terrains[i];
                    if (t == null || t.terrainData == null)
                        continue;
                    var origin = t.GetPosition();
                    var size = t.terrainData.size;
                    if (pos.x < origin.x || pos.z < origin.z ||
                        pos.x > origin.x + size.x || pos.z > origin.z + size.z)
                    {
                        continue;
                    }
                    var y = t.SampleHeight(pos) + origin.y;
                    if (!found || y > best)
                    {
                        best = y;
                        found = true;
                    }
                }
                if (found)
                    return best;
            }
            return fallbackY;
        }
    }
}
