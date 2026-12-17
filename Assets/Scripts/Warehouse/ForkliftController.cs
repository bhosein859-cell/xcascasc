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

        public float MoveSpeed = 6.5f;
        public float TurnSpeed = 300f;

        Transform _body;          // yaw pivot
        Transform _forkRise;      // vertical mast carriage
        GameObject _carry;        // visual pallet being carried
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
            Instance = this;
            _forkTargetY = 0.35f;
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

        /// <summary>Move a whole pallet stack from src to dst (mission drag&drop / picking).</summary>
        public void Transfer(StorageLocation src, StorageLocation dst, Action<bool> done)
        {
            if (src == null || dst == null) { done?.Invoke(false); return; }
            StartCoroutine(TransferRoutine(src, dst, done));
        }

        IEnumerator TransferRoutine(StorageLocation src, StorageLocation dst, Action<bool> done)
        {
            _busy = true;
            var wh = WarehouseManager.Instance;

            // 1) drive to source
            var toSrc = wh.RouteFrom(transform.position, src);
            yield return MoveAlong(toSrc);

            // 2) raise forks to source level
            yield return RaiseForks(src.LevelY + 0.15f);

            // 3) validate + pick up (data move happens at placement; we validate here)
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
            src.RefreshVisual();  // empty now (visual moves with the forklift)

            // 4) drive to destination
            var toDst = wh.RouteLocations(src, dst);
            yield return MoveAlong(toDst);

            // 5) lower forks to destination level
            yield return RaiseForks(dst.LevelY + 0.15f);

            // 6) place: commit data + visuals
            bool ok = inv != null && inv.MoveLocation(src.Id, dst.Id);
            DespawnCarry();
            dst.RefreshVisual();

            // 7) record layout efficiency
            if (ok)
            {
                float dist = 0f;
                var p = wh.RouteFrom(transform.position, dst);
                // approximate travelled distance of the whole transfer
                dist = Vector3.Distance(src.Access, dst.Access);
                StorageManager.Instance?.RecordMove(dist);
            }

            _busy = false;
            done?.Invoke(ok);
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
                    Vector3 to = target - transform.position;
                    to.y = 0f;
                    float d = to.magnitude;
                    if (d < 0.12f) break;

                    Vector3 step = to.normalized * (MoveSpeed * Time.deltaTime);
                    if (step.magnitude > d) step = to;
                    transform.position += step;

                    if (to.sqrMagnitude > 0.001f)
                    {
                        var look = Quaternion.LookRotation(to.normalized, Vector3.up);
                        if (_body != null)
                            _body.rotation = Quaternion.RotateTowards(_body.rotation, look, TurnSpeed * Time.deltaTime);
                        else
                            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, TurnSpeed * Time.deltaTime);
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
                t += Time.deltaTime * 2.2f;
                float yy = Mathf.Lerp(start, y, Mathf.SmoothStep(0f, 1f, t));
                _forkRise.localPosition = new Vector3(0f, yy, 0f);
                yield return null;
            }
            _forkRise.localPosition = new Vector3(0f, y, 0f);
        }

        void SpawnCarry(Color c)
        {
            DespawnCarry();
            _carry = new GameObject("carry");
            _carry.transform.SetParent(_forkRise != null ? _forkRise : transform, false);
            _carry.transform.localPosition = new Vector3(0f, 0.45f, 0.9f);
            var mat = WorldMaterials.Get(c, 0.15f);
            Prim.Box(_carry.transform, "box", Vector3.zero, new Vector3(1.4f, 0.9f, 1.4f), mat);
            Prim.Box(_carry.transform, "base", new Vector3(0, -0.5f, 0), new Vector3(1.6f, 0.12f, 1.6f),
                WorldMaterials.Get(new Color(0.45f, 0.32f, 0.18f), 0.2f));
        }

        void DespawnCarry()
        {
            if (_carry != null) { Destroy(_carry); _carry = null; }
        }

        void Awake() => Instance = this;

        void Update()
        {
            // idle bob of the mast looks alive
            if (_forkRise != null && _path == null && !_busy)
            {
                float y = _forkRise.localPosition.y;
                if (Mathf.Abs(y - _forkTargetY) > 0.01f)
                    _forkRise.localPosition = new Vector3(0f, Mathf.MoveTowards(y, _forkTargetY, Time.deltaTime * 2f), 0f);
            }
        }
    }
}
