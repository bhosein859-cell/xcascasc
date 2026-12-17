using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WarehouseTycoon.Inventory;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// One pallet-equivalent storage position (floor slot, rack bay level, cold bay,
    /// pick bin, pack-out or shipping staging spot). Owns its 3D visual stack.
    /// </summary>
    public class StorageLocation : MonoBehaviour
    {
        public string Id;
        public Zone Zone;
        public int LaneId = -1;
        public Vector3 Access;          // open-floor point where a forklift stops
        public float LevelY;            // height of the pallet base / bin
        public int Level;               // 0..n within its rack row
        public int Capacity = 12;       // box units (informational)

        Transform _visualRoot;
        GameObject _highlight;

        public bool Occupied
        {
            get
            {
                var inv = InventoryManager.Instance;
                return inv != null && inv.LotsAt(Id).Count > 0;
            }
        }

        public List<StockLot> Lots => InventoryManager.Instance?.LotsAt(Id) ?? new List<StockLot>();

        public string PrimaryItem
        {
            get
            {
                var lots = Lots;
                return lots.Count > 0 ? lots[0].ItemId : null;
            }
        }

        public int TotalQty => Lots.Sum(l => l.Qty);

        // ------------------------------------------------------------------
        // Visuals
        // ------------------------------------------------------------------
        public void RefreshVisual()
        {
            if (_visualRoot != null) Destroy(_visualRoot);
            var lots = Lots;
            if (lots.Count == 0) return;

            _visualRoot = new GameObject("stack").transform;
            _visualRoot.SetParent(transform, false);

            var def = ItemCatalog.Get(lots[0].ItemId);
            var rnd = new System.Random(Id.GetHashCode());
            int qty = lots.Sum(l => l.Qty);

            // pallet base (bottom of pallet sits exactly on the location origin)
            var palletMat = WorldMaterials.Get(new Color(0.45f, 0.32f, 0.18f), 0.2f);
            Prim.Box(_visualRoot, "pallet-top", new Vector3(0, 0.21f, 0), new Vector3(1.7f, 0.1f, 1.7f), palletMat);
            Prim.Box(_visualRoot, "pallet-mid", new Vector3(0, 0.09f, 0), new Vector3(1.7f, 0.1f, 1.7f), palletMat);
            for (int i = -1; i <= 1; i++)
                Prim.Box(_visualRoot, "pallet-runner", new Vector3(i * 0.65f, 0.05f, 0), new Vector3(0.16f, 0.1f, 1.6f), palletMat);

            // boxes: 2x2 footprint, layers up to 4
            Color baseColor = def != null ? def.Color : new Color(0.72f, 0.58f, 0.38f);
            var boxMat = WorldMaterials.Get(baseColor, 0.15f);
            var boxMatAlt = WorldMaterials.Get(Color.Lerp(baseColor, Color.white, 0.12f), 0.15f);
            var tapeMat = WorldMaterials.Get(new Color(0.85f, 0.80f, 0.62f), 0.3f);

            int layers = Mathf.Min(4, Mathf.CeilToInt(qty / 4f));
            float boxH = 0.55f;
            int placed = 0;
            for (int L = 0; L < layers && placed < qty; L++)
            {
                for (int gx = 0; gx < 2 && placed < qty; gx++)
                    for (int gz = 0; gz < 2 && placed < qty; gz++)
                    {
                        var mat = ((gx + gz + L) % 2 == 0) ? boxMat : boxMatAlt;
                        float jx = ((float)rnd.NextDouble() - 0.5f) * 0.03f;
                        float jz = ((float)rnd.NextDouble() - 0.5f) * 0.03f;
                        var b = Prim.Box(_visualRoot, "box",
                            new Vector3(-0.4f + gx * 0.8f + jx, 0.26f + boxH * 0.5f + L * boxH, -0.4f + gz * 0.8f + jz),
                            new Vector3(0.76f, boxH, 0.76f), mat);
                        if (L == layers - 1)
                            Prim.Box(b.transform, "tape", new Vector3(0, boxH * 0.5f + 0.005f, 0), new Vector3(0.14f, 0.01f, 0.76f), tapeMat);
                        placed++;
                    }
            }

            // slight expiry warning tint on top box
            if (lots.Any(l => l.DaysLeft(GameManagerDay()) <= 2 && l.ExpiryDay != int.MaxValue))
            {
                Prim.Box(_visualRoot, "expiry-tag", new Vector3(0, 0.26f + boxH * layers + 0.15f, 0),
                    new Vector3(0.4f, 0.12f, 0.12f), WorldMaterials.Get(new Color(0.95f, 0.35f, 0.15f), 0.5f));
            }
        }

        static int GameManagerDay() => Core.GameManager.Instance != null ? Core.GameManager.Instance.Day : 1;

        // ------------------------------------------------------------------
        // Selection highlight
        // ------------------------------------------------------------------
        public void SetHighlight(bool on)
        {
            if (on)
            {
                if (_highlight != null) return;
                _highlight = new GameObject("hl");
                _highlight.transform.SetParent(transform, false);
                _highlight.transform.localPosition = new Vector3(0, 1.0f, 0);
                var m = WorldMaterials.Transparent(new Color(0.1f, 0.85f, 0.75f, 0.22f), 0.9f);
                //12 edge beams of a wire cube
                Vector3 s = new Vector3(2.1f, 2.2f, 2.1f);
                float t = 0.06f;
                Vector3[] offs =
                {
                    new Vector3(0, s.y/2, 0), new Vector3(0, -s.y/2, 0)
                };
                for (int i = 0; i < 2; i++)
                {
                    Prim.Box(_highlight.transform, "e", offs[i], new Vector3(s.x, t, t), m);
                    Prim.Box(_highlight.transform, "e", offs[i], new Vector3(t, t, s.z), m);
                    Prim.Box(_highlight.transform, "e", offs[i], new Vector3(t, s.y, t), m);
                    Prim.Box(_highlight.transform, "e", new Vector3(s.x/2, offs[i].y, 0), new Vector3(t, t, s.z), m);
                    Prim.Box(_highlight.transform, "e", new Vector3(-s.x/2, offs[i].y, 0), new Vector3(t, t, s.z), m);
                    Prim.Box(_highlight.transform, "e", new Vector3(0, offs[i].y, s.z/2), new Vector3(s.x, t, t), m);
                    Prim.Box(_highlight.transform, "e", new Vector3(0, offs[i].y, -s.z/2), new Vector3(s.x, t, t), m);
                    Prim.Box(_highlight.transform, "e", new Vector3(s.x/2, 0, s.z/2), new Vector3(t, s.y, t), m);
                    Prim.Box(_highlight.transform, "e", new Vector3(-s.x/2, 0, s.z/2), new Vector3(t, s.y, t), m);
                    Prim.Box(_highlight.transform, "e", new Vector3(s.x/2, 0, -s.z/2), new Vector3(t, s.y, t), m);
                    Prim.Box(_highlight.transform, "e", new Vector3(-s.x/2, 0, -s.z/2), new Vector3(t, s.y, t), m);
                }
            }
            else if (_highlight != null)
            {
                Destroy(_highlight);
                _highlight = null;
            }
        }
    }
}
