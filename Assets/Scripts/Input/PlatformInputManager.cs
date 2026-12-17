using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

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

        static int _uiHoverCount;

        /// <summary>True while the pointer is hovering over at least one active UIBlocker.</summary>
        public static bool OverUI => _uiHoverCount > 0;

        public static void PushUIHover() => _uiHoverCount++;
        public static void PopUIHover() => _uiHoverCount = Mathf.Max(0, _uiHoverCount - 1);
        public static void ResetUIHover() => _uiHoverCount = 0;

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
        public event Action PointerCanceled;
        // ---- Camera ----
        public event Action<Vector2> ScrollDelta;
        public event Action<Vector2> PanDelta;                    // screen-space delta
        public event Action<float> PinchDelta;                    // finger distance delta (px)
        // ---- Keys ----
        public event Action<string> KeyPressed;                   // "f5","f","i","escape","q","e","1".."4","space"

        public float DragThreshold { get; } = GameConfigHolder.DragThreshold;

        bool _wasDown;
        bool _downFromTouch;
        int _primaryTouchId = -1;
        Vector2 _lastPos;
        Vector2 _lastMousePos;
        Vector2 _pressPos;
        bool _draggingEmitted;
        float _prevPinchDist = -1f;
        readonly Dictionary<int, Vector2> _prevTouch = new Dictionary<int, Vector2>();

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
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

            bool anyTouchActive = false;

            // ---------------- Touch (primary pointer + multi-touch camera) ----------------
            if (ts != null)
            {
                int activeCount = 0;
                Vector2 sumDelta = Vector2.zero;
                Vector2 p0 = Vector2.zero, p1 = Vector2.zero;
                bool have0 = false, have1 = false;
                bool primarySeen = false;
                Vector2 primaryPos = _lastPos;
                bool primaryEnded = false;
                Vector2 primaryEndPos = _lastPos;
                bool primaryBegan = false;

                var touches = ts.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    var t = touches[i];
                    var phase = t.phase.ReadValue();
                    if (phase == UnityEngine.InputSystem.TouchPhase.None) continue;

                    int id = t.touchId.ReadValue();
                    Vector2 pos = t.position.ReadValue();

                    if (phase == UnityEngine.InputSystem.TouchPhase.Ended ||
                        phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                    {
                        _prevTouch.Remove(id);
                        if (_downFromTouch && id == _primaryTouchId)
                        {
                            primaryEnded = true;
                            primaryEndPos = pos;
                        }
                        continue;
                    }

                    bool active = phase == UnityEngine.InputSystem.TouchPhase.Began ||
                                  phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                                  phase == UnityEngine.InputSystem.TouchPhase.Stationary;
                    if (!active)
                    {
                        _prevTouch.Remove(id);
                        continue;
                    }

                    anyTouchActive = true;
                    if (_prevTouch.TryGetValue(id, out var prev))
                    {
                        sumDelta += pos - prev;
                        _prevTouch[id] = pos;
                    }
                    else
                    {
                        _prevTouch[id] = pos;
                    }

                    if (!have0) { p0 = pos; have0 = true; }
                    else if (!have1) { p1 = pos; have1 = true; }
                    activeCount++;

                    if (_primaryTouchId == -1 && phase == UnityEngine.InputSystem.TouchPhase.Began)
                    {
                        _primaryTouchId = id;
                        primaryBegan = true;
                    }

                    if (id == _primaryTouchId)
                    {
                        primarySeen = true;
                        primaryPos = pos;
                    }
                }

                if (activeCount >= 2)
                {
                    // Multi-touch is reserved for camera pinch/pan; cancel any active single-finger drag.
                    if (_wasDown && _downFromTouch) CancelPointer();
                    _primaryTouchId = -1;

                    float d = Vector2.Distance(p0, p1);
                    if (_prevPinchDist > 0f)
                    {
                        float delta = d - _prevPinchDist;
                        if (Mathf.Abs(delta) > 0.5f) PinchDelta?.Invoke(delta);
                        PanDelta?.Invoke(sumDelta / activeCount);
                    }
                    _prevPinchDist = d;
                }
                else
                {
                    _prevPinchDist = -1f;
                    if (primaryEnded)
                    {
                        _primaryTouchId = -1;
                        HandleUp(primaryEndPos, fromTouch: true);
                    }
                    else if (primarySeen)
                    {
                        if (primaryBegan || !_wasDown)
                            HandleDown(primaryPos, fromTouch: true);
                        else
                            UpdateDown(primaryPos);

                        if (_draggingEmitted) PointerDragged?.Invoke(primaryPos, primaryPos - _lastPos);
                        _lastPos = primaryPos;
                        PointerMoved?.Invoke(primaryPos);
                    }
                    else if (_wasDown && _downFromTouch)
                    {
                        // Defensive release if the OS dropped the touch without an Ended frame.
                        _primaryTouchId = -1;
                        HandleUp(_lastPos, fromTouch: true);
                    }
                }
            }

            // ---------------- Mouse ----------------
            if (mouse != null && !anyTouchActive && !_downFromTouch)
            {
                Vector2 pos = mouse.position.ReadValue();
                if (mouse.leftButton.isPressed)
                {
                    if (!_wasDown) HandleDown(pos, fromTouch: false);
                    else UpdateDown(pos);
                }
                else if (_wasDown)
                {
                    HandleUp(pos, fromTouch: false);
                }

                if (_wasDown && _draggingEmitted)
                    PointerDragged?.Invoke(pos, pos - _lastPos);

                if ((pos - _lastMousePos).sqrMagnitude > 0.25f)
                {
                    _lastMousePos = pos;
                    PointerMoved?.Invoke(pos);
                }
                _lastPos = pos;

                if (mouse.rightButton.isPressed || mouse.middleButton.isPressed)
                    PanDelta?.Invoke(mouse.delta.ReadValue());

                var scroll = mouse.scroll.ReadValue();
                if (scroll.sqrMagnitude > 0.0001f) ScrollDelta?.Invoke(scroll);
            }

            // ---------------- Keyboard ----------------
            if (kb != null)
            {
                if (kb.f5Key.wasPressedThisFrame) KeyPressed?.Invoke("f5");
                if (kb.fKey.wasPressedThisFrame) KeyPressed?.Invoke("f");
                if (kb.iKey.wasPressedThisFrame) KeyPressed?.Invoke("i");
                if (kb.escapeKey.wasPressedThisFrame) KeyPressed?.Invoke("escape");
                if (kb.qKey.wasPressedThisFrame) KeyPressed?.Invoke("q");
                if (kb.eKey.wasPressedThisFrame) KeyPressed?.Invoke("e");
                if (kb.spaceKey.wasPressedThisFrame) KeyPressed?.Invoke("space");
                if (kb.digit1Key.wasPressedThisFrame) KeyPressed?.Invoke("1");
                if (kb.digit2Key.wasPressedThisFrame) KeyPressed?.Invoke("2");
                if (kb.digit3Key.wasPressedThisFrame) KeyPressed?.Invoke("3");
                if (kb.digit4Key.wasPressedThisFrame) KeyPressed?.Invoke("4");
            }
        }

        void HandleDown(Vector2 pos, bool fromTouch)
        {
            if (_wasDown) return;
            _wasDown = true;
            _downFromTouch = fromTouch;
            _pressPos = pos;
            _lastPos = pos;
            _draggingEmitted = false;
            PointerPressed?.Invoke(pos);
        }

        void UpdateDown(Vector2 pos)
        {
            if (!_draggingEmitted && (pos - _pressPos).magnitude > GameConfigHolder.DragThreshold)
                _draggingEmitted = true;
        }

        void HandleUp(Vector2 pos, bool fromTouch)
        {
            if (!_wasDown) return;
            _wasDown = false;
            _downFromTouch = false;
            _draggingEmitted = false;
            PointerReleased?.Invoke(pos);
            if (fromTouch) ResetUIHover();
        }

        void CancelPointer()
        {
            _wasDown = false;
            _downFromTouch = false;
            _draggingEmitted = false;
            PointerCanceled?.Invoke();
        }

        /// <summary>True while the pointer is currently dragging past the threshold.</summary>
        public bool IsDragging => _wasDown && _draggingEmitted;
    }

    static class GameConfigHolder
    {
        public const float DragThreshold = Core.GameConfig.DragThresholdPixels;
    }
}
