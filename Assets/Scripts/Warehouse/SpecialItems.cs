using UnityEngine;
using WarehouseTycoon.Core;
using WarehouseTycoon.Inventory;

namespace WarehouseTycoon.Warehouse
{
    /// <summary>
    /// A pallet waiting at the receiving dock apron (Mission 01 unloading target).
    /// Not yet registered in inventory — clicking it sends it to the next free receiving slot.
    /// </summary>
    public class IncomingCargo : MonoBehaviour
    {
        public string ItemId;
        public int Qty;
        public string TargetSlotId;
        public bool Unloaded { get; private set; }

        public void Setup(string itemId, int qty)
        {
            ItemId = itemId;
            Qty = qty;
            var def = ItemCatalog.Get(itemId);
            var mat = WorldMaterials.Get(def != null ? def.Color : new Color(0.7f, 0.55f, 0.35f), 0.15f);

            // pallet + 2 layers of boxes
            var pal = WorldMaterials.Get(new Color(0.45f, 0.32f, 0.18f), 0.2f);
            Prim.Box(transform, "pallet", new Vector3(0, 0.1f, 0), new Vector3(1.7f, 0.2f, 1.7f), pal);
            for (int i = 0; i < 4; i++)
            {
                float gx = (i % 2) * 0.8f - 0.4f;
                float gz = (i / 2) * 0.8f - 0.4f;
                Prim.Box(transform, "box", new Vector3(gx, 0.6f, gz), new Vector3(0.76f, 0.6f, 0.76f), mat);
                Prim.Box(transform, "box2", new Vector3(gx, 1.2f, gz), new Vector3(0.76f, 0.6f, 0.76f), mat);
            }
            Prim.AddCollider(gameObject, new Vector3(0, 0.9f, 0), new Vector3(2.0f, 2.0f, 2.0f));
        }

        public void MarkUnloaded() => Unloaded = true;
    }

    /// <summary>Item under inspection on a QC table (Mission 01 quality control).</summary>
    public class InspectionItem : MonoBehaviour
    {
        public string ItemId;
        public bool Defective;
        public bool Inspected { get; private set; }
        public int TableIndex;

        public void Setup(string itemId, bool defective, int tableIndex)
        {
            ItemId = itemId;
            Defective = defective;
            TableIndex = tableIndex;

            var def = ItemCatalog.Get(itemId);
            var mat = WorldMaterials.Get(def != null ? def.Color : new Color(0.8f, 0.7f, 0.5f), 0.15f);
            Prim.Box(transform, "carton", new Vector3(0, 0.4f, 0), new Vector3(1.1f, 0.8f, 0.9f), mat);
            // small defect marker (hidden until inspected): dent stripe
            var stripe = Prim.Box(transform, "defect-stripe", new Vector3(0.35f, 0.4f, 0), new Vector3(0.06f, 0.82f, 0.92f),
                WorldMaterials.Get(new Color(0.9f, 0.2f, 0.15f), 0.4f));
            stripe.SetActive(false);
            _stripe = stripe;
            Prim.AddCollider(gameObject, new Vector3(0, 0.4f, 0), new Vector3(1.3f, 1.0f, 1.1f));
        }

        GameObject _stripe;

        public void MarkInspected(bool correct)
        {
            Inspected = true;
            if (Defective && _stripe != null) _stripe.SetActive(true);
            var color = correct
                ? new Color(0.2f, 0.9f, 0.45f)
                : new Color(0.95f, 0.3f, 0.2f);
            var mat = WorldMaterials.Emissive(color, color, 0.6f);
            var r = GetComponentInChildren<MeshRenderer>();
            // ring marker under the carton
            var ring = new GameObject("result-ring").transform;
            ring.SetParent(transform, false);
            ring.localPosition = new Vector3(0, 0.03f, 0);
            Prim.Cylinder(ring, "r", Vector3.zero, new Vector3(1.5f, 0.02f, 1.5f), mat);
        }
    }
}
