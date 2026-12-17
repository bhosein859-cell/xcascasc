using UnityEngine;
using WarehouseTycoon.Audio;
using WarehouseTycoon.Core;
using WarehouseTycoon.Inputs;
using WarehouseTycoon.Inventory;
using WarehouseTycoon.Missions;
using WarehouseTycoon.UI;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// Bridges pointer input to the 3D world: hover inspection, click-to-select /
    /// click-to-place and true drag & drop of pallets between storage locations (mouse + touch).
    /// World clicks are consumed by the active mission first, then fall back to generic moves.
    /// </summary>
    public class WorldInteractionSystem : MonoBehaviour
    {
        Camera _cam;
        StorageLocation _selected;
        StorageLocation _hovered;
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
                input.PointerMoved += OnMoved;
                input.PointerCanceled += OnCanceled;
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
                input.PointerMoved -= OnMoved;
                input.PointerCanceled -= OnCanceled;
            }
        }

        // ------------------------------------------------------------------
        void OnPressed(Vector2 screenPos)
        {
            // Defer to Update so UGUI (InputSystemUIInputModule) processes the pointer first.
            _pendingPress = screenPos;
            _hasPendingPress = true;
        }

        void OnCanceled()
        {
            _hasPendingPress = false;
            _pressValid = false;
            _dragSource = null;
            DestroyGhost();
        }

        void OnMoved(Vector2 screenPos)
        {
            if (UIManager.Instance != null && UIManager.Instance.HasOpenModal) return;
            if (PlatformInputManager.OverUI || PlatformInputManager.IsOverUI(screenPos))
            {
                if (_hovered != null)
                {
                    _hovered = null;
                    UIManager.Instance?.ShowLocationInfo(_selected);
                }
                return;
            }

            var loc = RaycastLocation(screenPos);
            if (!ReferenceEquals(loc, _hovered))
            {
                _hovered = loc;
                UIManager.Instance?.ShowLocationInfo(_hovered ?? _selected);
            }
        }

        void Update()
        {
            if (!_hasPendingPress) return;
            ConsumePendingPress();
        }

        void ConsumePendingPress()
        {
            _hasPendingPress = false;
            if (UIManager.Instance != null && UIManager.Instance.HasOpenModal)
            { _pressValid = false; return; }
            if (PlatformInputManager.OverUI || PlatformInputManager.IsOverUI(_pendingPress))
            { _pressValid = false; return; }

            _pressPos = _pendingPress;
            _pressValid = true;
            _dragSource = RaycastLocation(_pendingPress);
            if (_dragSource != null) UIManager.Instance?.ShowLocationInfo(_dragSource);

            // Mission-specific clicks are handled immediately (press semantics).
            if (MissionManager.Instance != null && MissionManager.Instance.ExpectsWorldClick)
            {
                var hit = Raycast(_pendingPress);
                if (hit.collider != null && MissionManager.Instance.TryHandleWorldClick(hit))
                {
                    _pressValid = false;
                    _dragSource = null;
                }
            }
        }

        void OnDragged(Vector2 pos, Vector2 delta)
        {
            if (_hasPendingPress) ConsumePendingPress();
            if (!_pressValid || PlatformInputManager.OverUI) return;
            if (MissionManager.Instance != null && MissionManager.Instance.BlockGenericMove) return;
            if ((pos - _pressPos).magnitude < GameConfig.DragThresholdPixels) return;
            if (_dragSource == null || !_dragSource.Occupied) return;

            EnsureGhost();
            _ghost.transform.position = RaycastPlane(pos, 1.2f);
        }

        void OnReleased(Vector2 pos)
        {
            if (_hasPendingPress) ConsumePendingPress();
            if (!_pressValid) { DestroyGhost(); return; }
            _pressValid = false;
            if (UIManager.Instance != null && UIManager.Instance.HasOpenModal)
            { DestroyGhost(); _dragSource = null; return; }
            if (PlatformInputManager.IsOverUI(pos))
            { DestroyGhost(); _dragSource = null; return; }

            bool wasDragging = (pos - _pressPos).magnitude >= GameConfig.DragThresholdPixels;
            var target = RaycastLocation(pos);

            if (wasDragging && _dragSource != null && _dragSource.Occupied)
            {
                if (target != null && !ReferenceEquals(target, _dragSource)) TryMove(_dragSource, target);
                DestroyGhost();
                _dragSource = null;
                return;
            }

            DestroyGhost();
            _dragSource = null;
            if (target == null) { Deselect(); return; }

            UIManager.Instance?.ShowLocationInfo(target);

            if (_selected == null)
            {
                if (target.Occupied) Select(target);
                else GameEvents.RaiseToast("این اسلات خالی است.");
                return;
            }

            if (ReferenceEquals(_selected, target)) { Deselect(); return; }

            if (!target.Occupied) { var src = _selected; Deselect(); TryMove(src, target); return; }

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
            UIManager.Instance?.ShowLocationInfo(_selected);
            AudioManager.I?.Play("select");
        }

        void Deselect()
        {
            if (_selected != null) { _selected.SetHighlight(false); _selected = null; }
            UIManager.Instance?.ShowLocationInfo(_hovered);
        }

        void TryMove(StorageLocation src, StorageLocation dst)
        {
            if (MissionManager.Instance != null && MissionManager.Instance.BlockGenericMove)
            {
                GameEvents.RaiseToast("در این مرحله، جابه‌جایی آزاد غیرفعال است.");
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
            var box = Prim.Box(_ghost.transform, "g", Vector3.zero, new Vector3(1.8f, 1.6f, 1.8f), m);
            var r = box.GetComponent<MeshRenderer>();
            if (r != null) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void DestroyGhost()
        {
            if (_ghost != null) { Destroy(_ghost); _ghost = null; }
        }
    }
}
