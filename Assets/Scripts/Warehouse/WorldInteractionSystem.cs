using UnityEngine;
using WarehouseTycoon.Audio;
using WarehouseTycoon.Core;
using WarehouseTycoon.Inputs;
using WarehouseTycoon.Inventory;
using WarehouseTycoon.Missions;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// Bridges pointer input to the 3D world: click-to-select / click-to-place and
    /// true drag & drop of pallets between storage locations (mouse + touch).
    /// World clicks are consumed by the active mission first (mission-specific targets),
    /// then fall back to generic stack moving.
    /// </summary>
    public class WorldInteractionSystem : MonoBehaviour
    {
        Camera _cam;
        StorageLocation _selected;
        StorageLocation _dragSource;
        GameObject _ghost;
        bool _pressValid;
        Vector2 _pressPos;
        bool _hasPendingPress;
        Vector2 _pendingPress;

        public void Start()
        {
            var input = PlatformInputManager.Instance;
            if (input != null)
            {
                input.PointerPressed += OnPressed;
                input.PointerReleased += OnReleased;
                input.PointerDragged += OnDragged;
            }
        }

        void OnDestroy()
        {
            var input = PlatformInputManager.Instance;
            if (input != null)
            {
                input.PointerPressed -= OnPressed;
                input.PointerReleased -= OnReleased;
                input.PointerDragged -= OnDragged;
            }
        }

        // ------------------------------------------------------------------
        void OnPressed(Vector2 screenPos)
        {
            // Defer one frame so UGUI (InputSystemUIInputModule) has processed the touch
            // and hover blockers have updated OverUI — prevents click-through on mobile.
            _pendingPress = screenPos;
            _hasPendingPress = true;
        }

        void Update()
        {
            if (!_hasPendingPress) return;
            _hasPendingPress = false;
            if (PlatformInputManager.OverUI || PlatformInputManager.IsOverUI(_pendingPress))
            { _pressValid = false; return; }

            _pressPos = _pendingPress;
            _pressValid = true;
            _dragSource = RaycastLocation(_pendingPress);

            // Mission-specific clicks are handled immediately (press semantics).
            if (MissionManager.Instance != null && MissionManager.Instance.ExpectsWorldClick)
            {
                var hit = Raycast(_pendingPress);
                if (hit.collider != null && MissionManager.Instance.TryHandleWorldClick(hit))
                {
                    _pressValid = false;
                    _dragSource = null;
                    return;
                }
            }
        }

        void OnDragged(Vector2 pos, Vector2 delta)
        {
            if (!_pressValid || PlatformInputManager.OverUI) return;
            if ((pos - _pressPos).magnitude < GameConfig.DragThresholdPixels) return;

            if (_dragSource == null)
            {
                // camera pan is handled by CameraController; nothing to drag
                return;
            }

            EnsureGhost();
            var point = RaycastPlane(pos, 1.2f);
            _ghost.transform.position = point;
        }

        void OnReleased(Vector2 pos)
        {
            if (!_pressValid) { _pressValid = false; DestroyGhost(); return; }
            _pressValid = false;
            if (PlatformInputManager.IsOverUI(pos))   // released over UI → never click the world
            { DestroyGhost(); _dragSource = null; return; }

            bool wasDragging = (pos - _pressPos).magnitude >= GameConfig.DragThresholdPixels;
            var target = RaycastLocation(pos);

            if (wasDragging && _dragSource != null)
            {
                if (target != null && target != _dragSource) TryMove(_dragSource, target);
                DestroyGhost();
                _dragSource = null;
                return;
            }

            // ---- click semantics ----
            DestroyGhost();
            if (target == null) { Deselect(); return; }

            if (_selected == null)
            {
                if (target.Occupied) Select(target);
                else GameEvents.RaiseToast("این اسلات خالی است.");
                return;
            }

            if (ReferenceEquals(_selected, target)) { Deselect(); return; }

            if (!target.Occupied) { var src = _selected; Deselect(); TryMove(src, target); return; }

            // occupied target: switch selection (or move if same SKU)
            var srcLot = _selected.PrimaryItem;
            var dstLot = target.PrimaryItem;
            if (srcLot != null && srcLot == dstLot)
            {
                var s = _selected; Deselect(); TryMove(s, target);
            }
            else
            {
                Deselect();
                Select(target);
                GameEvents.RaiseToast("هر اسلات فقط یک نوع کالا می‌پذیرد.");
            }
        }

        // ------------------------------------------------------------------
        void Select(StorageLocation loc)
        {
            _selected?.SetHighlight(false);
            _selected = loc;
            _selected.SetHighlight(true);
            AudioManager.I?.Play("select");
        }

        void Deselect()
        {
            if (_selected != null) { _selected.SetHighlight(false); _selected = null; }
        }

        void TryMove(StorageLocation src, StorageLocation dst)
        {
            if (MissionManager.Instance != null && MissionManager.Instance.BlockGenericMove)
            {
                GameEvents.RaiseToast("در جریان مأموریت، جابه‌جایی آزاد غیرفعال است.");
                return;
            }
            var fl = ForkliftController.Instance;
            if (fl == null || fl.Busy) { GameEvents.RaiseToast("لیفتراک در حال کار است…"); return; }
            if (!src.Occupied) return;

            var inv = InventoryManager.Instance;
            var dstLots = inv?.LotsAt(dst.Id);
            if (dstLots != null && dstLots.Count > 0 && dstLots[0].ItemId != src.PrimaryItem)
            {
                GameEvents.RaiseToast("ترکیب SKU در یک اسلات مجاز نیست.");
                return;
            }

            Deselect();
            AudioManager.I?.Play("click");
            fl.Transfer(src, dst, ok =>
            {
                if (!ok) { GameEvents.RaiseToast("جابه‌جایی انجام نشد."); return; }
                AudioManager.I?.Play("place");
                MissionManager.Instance?.NotifyLocationMove(src, dst);
            });
        }

        // ------------------------------------------------------------------
        RaycastHit Raycast(Vector2 screenPos)
        {
            _cam = Camera.main;
            if (_cam == null) return default;
            Physics.Raycast(_cam.ScreenPointToRay(screenPos), out var hit, 500f);
            return hit;
        }

        StorageLocation RaycastLocation(Vector2 screenPos)
        {
            var hit = Raycast(screenPos);
            if (hit.collider == null) return null;
            return hit.collider.GetComponentInParent<StorageLocation>();
        }

        Vector3 RaycastPlane(Vector2 screenPos, float height)
        {
            _cam = Camera.main;
            if (_cam == null) return Vector3.zero;
            var ray = _cam.ScreenPointToRay(screenPos);
            var plane = new Plane(Vector3.up, new Vector3(0f, height, 0f));
            return plane.Raycast(ray, out float enter) ? ray.GetPoint(enter) : Vector3.zero;
        }

        void EnsureGhost()
        {
            if (_ghost != null) return;
            _ghost = new GameObject("drag-ghost");
            var m = WorldMaterials.Transparent(new Color(0.1f, 0.9f, 0.8f, 0.35f), 0.9f);
            Prim.Box(_ghost.transform, "g", Vector3.zero, new Vector3(1.8f, 1.6f, 1.8f), m);
            var rb = _ghost.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        void DestroyGhost()
        {
            if (_ghost != null) { Destroy(_ghost); _ghost = null; }
        }
    }
}
