using System;
using System.Collections;
using UnityEngine;
using WarehouseTycoon.Core;
using WarehouseTycoon.Inventory;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// Player-controlled forklift: corridor path following, mast/fork animation and
    /// full pallet transfers between storage locations (data + visuals stay in sync).
    /// </summary>
    public class ForkliftController : MonoBehaviour
    {
        public static ForkliftController Instance { get; private set; }

        public float MoveSpeed = 7.5f;
        public float TurnSpeed = 320f;

        Transform _body;             // yaw pivot
        Transform _forkRise;         // vertical mast carriage
        Vector3 _forkBaseLocalPos;   // preserves mast X/Z offset (z = +1.0)
        GameObject _carry;           // visual pallet being carried
        Vector3[] _path;
        int _wp;
        Action _onPathDone;
        float _forkTargetY;
        bool _busy;

        public bool Busy => _busy || _path != null;

        public void Bind(Transform body, Transform forkRise)
        {
            _body = body;
            _forkRise = forkRise;
            _forkBaseLocalPos = forkRise != null ? forkRise.localPosition : new Vector3(0f, 0.35f, 1.0f);
            Instance = this;
            _forkTargetY = 0.35f;
        }

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------
        // Public commands
        // ------------------------------------------------------------------
        public void Follow(Vector3[] path, Action done)
        {
            _path = path;
            _wp = 0;
            _onPathDone = done;
        }

        /// <summary>Move a whole pallet stack from src to dst (mission drag & drop / free play).</summary>
        public void Transfer(StorageLocation src, StorageLocation dst, Action<bool> done)
        {
            if (src == null || dst == null || _busy) { done?.Invoke(false); return; }
            StartCoroutine(TransferRoutine(src, dst, done));
        }

        /// <summary>
        /// Visually carry a picked partial crate from src to dst without moving remaining lots at src.
        /// Used by Mission 04/05 after InventoryManager.Pick has already deducted the picked units.
        /// </summary>
        public void DeliverVisual(StorageLocation src, StorageLocation dst, Color color, Action done)
        {
            if (src == null || dst == null || _busy) { done?.Invoke(); return; }
            StartCoroutine(DeliverVisualRoutine(src, dst, color, done));
        }

        IEnumerator TransferRoutine(StorageLocation src, StorageLocation dst, Action<bool> done)
        {
            _busy = true;
            var wh = WarehouseManager.Instance;

            // 1) drive to source
            yield return MoveAlong(wh.RouteFrom(transform.position, src));

            // 2) raise forks to source level
            yield return RaiseForks(src.LevelY + 0.15f);

            // 3) validate + visually lift
            var inv = InventoryManager.Instance;
            var dstLots = inv != null ? inv.LotsAt(dst.Id) : null;
            var srcLots = inv != null ? inv.LotsAt(src.Id) : null;
            if (srcLots == null || srcLots.Count == 0 ||
                (dstLots != null && dstLots.Count > 0 && dstLots[0].ItemId != srcLots[0].ItemId))
            {
                _busy = false;
                done?.Invoke(false);
                yield break;
            }

            var def = ItemCatalog.Get(srcLots[0].ItemId);
            SpawnCarry(def != null ? def.Color : new Color(0.7f, 0.55f, 0.35f));
            src.SetVisualVisible(false);

            // 4) drive to destination
            yield return MoveAlong(wh.RouteLocations(src, dst));

            // 5) lower/raise forks to destination level
            yield return RaiseForks(dst.LevelY + 0.15f);

            // 6) commit data + refresh BOTH source and destination visuals
            bool ok = inv != null && inv.MoveLocation(src.Id, dst.Id);
            DespawnCarry();
            src.RefreshVisual();
            dst.RefreshVisual();

            // 7) record layout efficiency
            if (ok)
            {
                float dist = Vector3.Distance(src.Access, dst.Access);
                StorageManager.Instance?.RecordMove(dist);
            }

            yield return RaiseForks(0.35f);
            _busy = false;
            done?.Invoke(ok);
        }

        IEnumerator DeliverVisualRoutine(StorageLocation src, StorageLocation dst, Color color, Action done)
        {
            _busy = true;
            var wh = WarehouseManager.Instance;

            yield return MoveAlong(wh.RouteFrom(transform.position, src));
            yield return RaiseForks(src.LevelY + 0.15f);
            SpawnCarry(color);

            yield return MoveAlong(wh.RouteLocations(src, dst));
            yield return RaiseForks(dst.LevelY + 0.15f);
            DespawnCarry();

            StorageManager.Instance?.RecordMove(Vector3.Distance(src.Access, dst.Access));
            yield return RaiseForks(0.35f);
            _busy = false;
            done?.Invoke();
        }

        // ------------------------------------------------------------------
        // Internals
        // ------------------------------------------------------------------
        IEnumerator MoveAlong(Vector3[] path)
        {
            if (path == null) yield break;
            for (_wp = 0; _wp < path.Length; _wp++)
            {
                var target = path[_wp];
                target.y = transform.position.y;
                while (true)
                {
                    float dt = GameManager.SimDeltaTime;
                    if (dt <= 0f) { yield return null; continue; }

                    Vector3 to = target - transform.position;
                    to.y = 0f;
                    float d = to.magnitude;
                    if (d < 0.12f) break;

                    Vector3 step = to.normalized * (MoveSpeed * dt);
                    if (step.magnitude > d) step = to;
                    transform.position += step;

                    if (to.sqrMagnitude > 0.001f)
                    {
                        var look = Quaternion.LookRotation(to.normalized, Vector3.up);
                        if (_body != null)
                            _body.rotation = Quaternion.RotateTowards(_body.rotation, look, TurnSpeed * dt);
                        else
                            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, TurnSpeed * dt);
                    }
                    yield return null;
                }
            }
            _path = null;
            var cb = _onPathDone;
            _onPathDone = null;
            cb?.Invoke();
        }

        IEnumerator RaiseForks(float y)
        {
            _forkTargetY = y;
            if (_forkRise == null) yield break;
            float t = 0f;
            float start = _forkRise.localPosition.y;
            while (t < 1f)
            {
                float dt = GameManager.SimDeltaTime;
                if (dt <= 0f) { yield return null; continue; }
                t += dt * 2.5f;
                float yy = Mathf.Lerp(start, y, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));
                _forkRise.localPosition = new Vector3(_forkBaseLocalPos.x, yy, _forkBaseLocalPos.z);
                yield return null;
            }
            _forkRise.localPosition = new Vector3(_forkBaseLocalPos.x, y, _forkBaseLocalPos.z);
        }

        void SpawnCarry(Color c)
        {
            DespawnCarry();
            _carry = new GameObject("carry");
            _carry.transform.SetParent(_forkRise != null ? _forkRise : transform, false);
            _carry.transform.localPosition = new Vector3(0f, 0.55f, 0.75f);
            var mat = WorldMaterials.Get(c, 0.15f);
            Prim.Box(_carry.transform, "box", Vector3.zero, new Vector3(1.35f, 0.85f, 1.35f), mat);
            Prim.Box(_carry.transform, "base", new Vector3(0, -0.48f, 0), new Vector3(1.55f, 0.12f, 1.55f),
                WorldMaterials.Get(new Color(0.45f, 0.32f, 0.18f), 0.2f));
        }

        void DespawnCarry()
        {
            if (_carry != null) { Destroy(_carry); _carry = null; }
        }

        void Update()
        {
            if (_forkRise != null && _path == null && !_busy)
            {
                float dt = GameManager.SimDeltaTime;
                if (dt <= 0f) return;
                float y = _forkRise.localPosition.y;
                if (Mathf.Abs(y - _forkTargetY) > 0.01f)
                    _forkRise.localPosition = new Vector3(
                        _forkBaseLocalPos.x,
                        Mathf.MoveTowards(y, _forkTargetY, dt * 2f),
                        _forkBaseLocalPos.z);
            }
        }
    }
}
