using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

namespace WarehouseTycoon.Inputs
{
    /// <summary>
    /// Unified cross-platform input layer built on the Unity Input System.
    /// Polls Mouse / Keyboard / Touchscreen devices and raises abstract pointer,
    /// scroll, pinch, pan and hotkey events — so gameplay code never touches a device.
    /// Adding a future platform = extending this class only.
    /// </summary>
    public class PlatformInputManager : MonoBehaviour
    {
        public static PlatformInputManager Instance { get; private set; }

        /// <summary>Set by UI hover blockers; world interactions must respect it.</summary>
        public static bool OverUI;

        static readonly List<RaycastResult> _uiHits = new List<RaycastResult>();

        /// <summary>Exact test: any raycastable UI under this screen point?</summary>
        public static bool IsOverUI(Vector2 screenPos)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            _uiHits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = screenPos }, _uiHits);
            return _uiHits.Count > 0;
        }

        // ---- Pointer ----
        public event Action<Vector2> PointerPressed;
        public event Action<Vector2> PointerReleased;
        public event Action<Vector2> PointerMoved;
        public event Action<Vector2, Vector2> PointerDragged;     // position, delta
        // ---- Camera ----
        public event Action<Vector2> ScrollDelta;
        public event Action<Vector2> PanDelta;                    // screen-space delta
        public event Action<float> PinchDelta;                    // finger distance delta (px)
        // ---- Keys ----
        public event Action<string> KeyPressed;                   // "f5","f","i","escape","q","e","1".."4","space"

        public float DragThreshold { get; } = GameConfigHolder.DragThreshold;

        bool _wasDown;
        Vector2 _lastPos;
        Vector2 _pressPos;
        bool _draggingEmitted;
        float _prevPinchDist = -1f;
        readonly System.Collections.Generic.Dictionary<int, Vector2> _prevTouch =
            new System.Collections.Generic.Dictionary<int, Vector2>();

        void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            var ts = Touchscreen.current;
            var mouse = Mouse.current;
            var kb = Keyboard.current;

            // ---------------- Touch (primary pointer + multi-touch camera) ----------------
            if (ts != null)
            {
                int activeCount = 0;
                Vector2 sumDelta = Vector2.zero;
                Vector2 p0 = Vector2.zero, p1 = Vector2.zero;
                bool have0 = false, have1 = false;

                foreach (var t in ts.touches)
                {
                    var phase = t.phase.ReadValue();
                    if (phase == UnityEngine.InputSystem.TouchPhase.None) continue;
                    int id = (int)t.touchId.ReadValue();
                    Vector2 pos = t.position.ReadValue();

                    bool active = phase == UnityEngine.InputSystem.TouchPhase.Began ||
                                 phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                                 phase == UnityEngine.InputSystem.TouchPhase.Stationary;
                    if (!active) { _prevTouch.Remove(id); continue; }

                    if (_prevTouch.TryGetValue(id, out var prev))
                    {
                        sumDelta += pos - prev;
                        _prevTouch[id] = pos;
                    }
                    else _prevTouch[id] = pos;

                    if (!have0) { p0 = pos; have0 = true; activeCount++; }
                    else if (!have1) { p1 = pos; have1 = true; activeCount++; }

                    // primary touch drives click / drag
                    if (t.press.isPressed)
                    {
                        HandleDown(pos);
                        if (_draggingEmitted) PointerDragged?.Invoke(pos, pos - _lastPos);
                        _lastPos = pos;
                        PointerMoved?.Invoke(pos);
                    }
                    else if (_wasDown && id == PrimaryTouchId)
                    {
                        HandleUp(pos, fromTouch: true);
                    }

                    if (phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                        phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                    {
                        if (_wasDown) HandleUp(pos, fromTouch: true);
                        _prevTouch.Remove(id);
                    }
                }

                if (activeCount >= 2)
                {
                    float d = Vector2.Distance(p0, p1);
                    if (_prevPinchDist > 0f)
                    {
                        float delta = d - _prevPinchDist;
                        if (Mathf.Abs(delta) > 0.5f) PinchDelta?.Invoke(delta);
                        PanDelta?.Invoke(sumDelta / activeCount);
                    }
                    _prevPinchDist = d;
                }
                else _prevPinchDist = -1f;
            }

            // ---------------- Mouse ----------------
            if (mouse != null && (ts == null || !ts.primaryTouch.press.isPressed))
            {
                Vector2 pos = mouse.position.ReadValue();
                if (mouse.leftButton.isPressed) HandleDown(pos);
                else if (_wasDown) HandleUp(pos, fromTouch: false);

                if (_wasDown && _draggingEmitted) PointerDragged?.Invoke(pos, pos - _lastPos);
                if (mouse.leftButton.isPressed || _wasDown) PointerMoved?.Invoke(pos);
                _lastPos = pos;

                if (mouse.rightButton.isPressed)
                    PanDelta?.Invoke(mouse.delta.ReadValue());

                var scroll = mouse.scroll.ReadValue();
                if (scroll != Vector2.zero) ScrollDelta?.Invoke(scroll);
            }

            // ---------------- Keyboard ----------------
            if (kb != null)
            {
                if (kb.f5.wasPressedThisFrame) KeyPressed?.Invoke("f5");
                if (kb.f.wasPressedThisFrame) KeyPressed?.Invoke("f");
                if (kb.i.wasPressedThisFrame) KeyPressed?.Invoke("i");
                if (kb.escape.wasPressedThisFrame) KeyPressed?.Invoke("escape");
                if (kb.q.wasPressedThisFrame) KeyPressed?.Invoke("q");
                if (kb.e.wasPressedThisFrame) KeyPressed?.Invoke("e");
                if (kb.space.wasPressedThisFrame) KeyPressed?.Invoke("space");
                if (kb.digit1Key.wasPressedThisFrame) KeyPressed?.Invoke("1");
                if (kb.digit2Key.wasPressedThisFrame) KeyPressed?.Invoke("2");
                if (kb.digit3Key.wasPressedThisFrame) KeyPressed?.Invoke("3");
                if (kb.digit4Key.wasPressedThisFrame) KeyPressed?.Invoke("4");
            }
        }

        int PrimaryTouchId
        {
            get
            {
                var ts = Touchscreen.current;
                return ts != null ? (int)ts.primaryTouch.touchId.ReadValue() : -1;
            }
        }

        void HandleDown(Vector2 pos)
        {
            if (!_wasDown)
            {
                _wasDown = true;
                _pressPos = pos;
                _lastPos = pos;
                _draggingEmitted = false;
                PointerPressed?.Invoke(pos);
            }
            else if (!_draggingEmitted && (pos - _pressPos).magnitude > GameConfigHolder.DragThreshold)
            {
                _draggingEmitted = true;
            }
        }

        void HandleUp(Vector2 pos, bool fromTouch)
        {
            if (!_wasDown) return;
            _wasDown = false;
            _draggingEmitted = false;
            PointerReleased?.Invoke(pos);
            // Touch has no hover — clear the flag so the next tap can reach the world.
            // Mouse keeps hover semantics (UIBlocker re-sets it on pointer-enter).
            if (fromTouch) OverUI = false;
        }

        /// <summary>True while the pointer is currently dragging past the threshold.</summary>
        public bool IsDragging => _wasDown && _draggingEmitted;
    }

    /// <small>Tiny indirection so this file can read config without a circular using.</small>
    static class GameConfigHolder
    {
        public const float DragThreshold = Core.GameConfig.DragThresholdPixels;
    }
}
