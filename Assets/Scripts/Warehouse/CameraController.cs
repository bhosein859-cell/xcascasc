using UnityEngine;
using WarehouseTycoon.Core;
using WarehouseTycoon.Inputs;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// Isometric camera rig: zoom (scroll / pinch), pan (right-drag / two-finger),
    /// yaw keys, hard world bounds and optional forklift follow.
    /// </summary>
    public class CameraController : MonoBehaviour
    {
        public static CameraController Instance { get; private set; }

        public float Yaw = 20f;
        public float Pitch = 50f;
        public float Distance = 54f;

        Vector3 _pivot = Vector3.zero;
        bool _follow;
        WarehouseManager _wh;

        public void Initialize(WarehouseManager wh)
        {
            Instance = this;
            _wh = wh;
            _pivot = new Vector3(0f, 0f, 2f);

            var input = PlatformInputManager.Instance;
            if (input != null)
            {
                input.ScrollDelta += OnScroll;
                input.PanDelta += OnPan;
                input.PinchDelta += OnPinch;
                input.KeyPressed += OnKey;
            }
            ApplyTransform();
        }

        void OnDestroy()
        {
            var input = PlatformInputManager.Instance;
            if (input != null)
            {
                input.ScrollDelta -= OnScroll;
                input.PanDelta -= OnPan;
                input.PinchDelta -= OnPinch;
                input.KeyPressed -= OnKey;
            }
            if (Instance == this) Instance = null;
        }

        void OnScroll(Vector2 s)
        {
            if (PlatformInputManager.OverUI) return;
            Distance = Mathf.Clamp(Distance - s.y * 0.004f * GameConfig.CameraZoomSpeed,
                GameConfig.CameraMinDistance, GameConfig.CameraMaxDistance);
        }

        void OnPinch(float delta)
        {
            Distance = Mathf.Clamp(Distance - delta * 0.05f,
                GameConfig.CameraMinDistance, GameConfig.CameraMaxDistance);
        }

        void OnPan(Vector2 screenDelta)
        {
            if (PlatformInputManager.OverUI) return;
            var right = transform.right; right.y = 0f; right.Normalize();
            var fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
            float k = Distance * 0.0016f;
            _pivot -= (right * screenDelta.x + fwd * screenDelta.y) * k;
            ClampPivot();
        }

        void OnKey(string key)
        {
            switch (key)
            {
                case "q": RotateBy(-15f); break;
                case "e": RotateBy(15f); break;
                case "f": ToggleFollow(); break;
            }
        }

        public void RotateBy(float degrees) => Yaw += degrees;

        public void ToggleFollow()
        {
            _follow = !_follow;
            GameEvents.RaiseToast(_follow ? "دوربین لیفتراک را دنبال می‌کند (F)" : "حالت آزاد دوربین");
        }

        public void FocusOn(Vector3 world)
        {
            _follow = false;
            _pivot = new Vector3(world.x, 0f, world.z);
            ClampPivot();
        }

        void ClampPivot()
        {
            _pivot.x = Mathf.Clamp(_pivot.x, GameConfig.WorldMinX, GameConfig.WorldMaxX);
            _pivot.z = Mathf.Clamp(_pivot.z, GameConfig.WorldMinZ, GameConfig.WorldMaxZ);
        }

        void LateUpdate()
        {
            if (_follow && ForkliftController.Instance != null)
            {
                var p = ForkliftController.Instance.transform.position;
                _pivot = Vector3.Lerp(_pivot, new Vector3(p.x, 0f, p.z), 1f - Mathf.Pow(0.001f, Time.deltaTime));
                ClampPivot();
            }
            ApplyTransform();
        }

        void ApplyTransform()
        {
            transform.rotation = Quaternion.Euler(Pitch, Yaw, 0f);
            Vector3 pivotWithHeight = _pivot + Vector3.up * 1.6f;
            transform.position = pivotWithHeight - transform.forward * Distance;
        }
    }
}
