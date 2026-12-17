using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WarehouseTycoon.Core;
using WarehouseTycoon.Economy;
using WarehouseTycoon.Education;
using WarehouseTycoon.Inventory;
using WarehouseTycoon.Warehouse;

namespace WarehouseTycoon.Logistics
{
    public enum OrderState { Pending, Picking, Packed, Shipped, Late }

    [Serializable]
    public class OrderLine
    {
        public string ItemId;
        public int Qty;
        public int Picked;
    }

    [Serializable]
    public class CustomerOrder
    {
        public int Id;
        public string CustomerFa;
        public List<OrderLine> Lines = new List<OrderLine>();
        public int CreatedDay;
        public int DueDay;
        public OrderState State = OrderState.Pending;
        public string Strategy = "FIFO";     // FEFO | FIFO
        public bool MissionOrder;
        public bool PickedUp;
        public int Units => Lines.Sum(l => l.Qty);
        public int PickedUnits => Lines.Sum(l => l.Picked);
        public bool Complete => Lines.All(l => l.Picked >= l.Qty);
    }

    /// <summary>
    /// Customer orders: generation, due dates, picking strategies (FIFO/FEFO),
    /// shipment fulfilment and the mission-driven order scripts.
    /// </summary>
    public class OrderManager : MonoBehaviour
    {
        public static OrderManager Instance { get; private set; }

        public List<CustomerOrder> Orders = new List<CustomerOrder>();
        int _seq = 1;

        static readonly string[] Customers =
        {
            "فروشگاه زنجیره‌ای رفاه", "سوپرمارکت افق", "هایپرمارکت شهروند",
            "زنجیره‌ای اتکا", "عمده‌فروشان مرکزی", "رستوران‌های برادران"
        };

        public void Initialize()
        {
            Instance = this;
            // one live order from day 1 so the right panel is never empty
            if (Orders.Count == 0) CreateOrder(1, 4);
        }

        public IEnumerable<CustomerOrder> Active =>
            Orders.Where(o => o.State == OrderState.Pending || o.State == OrderState.Picking ||
                              o.State == OrderState.Late).OrderBy(o => o.DueDay);

        public CustomerOrder CreateOrder(int day, int lineCount = -1)
        {
            var rnd = new System.Random(_seq * 7919 + day);
            var pool = ItemCatalog.Items.Where(i => i.Category != "C" || rnd.NextDouble() < 0.3).ToList();
            var order = new CustomerOrder
            {
                Id = _seq++,
                CustomerFa = Customers[rnd.Next(Customers.Length)],
                CreatedDay = day,
                DueDay = day + 3,
                Strategy = rnd.NextDouble() < 0.5 ? "FIFO" : "FEFO"
            };
            int lines = lineCount > 0 ? lineCount : rnd.Next(2, 4);
            for (int i = 0; i < lines; i++)
            {
                var item = pool[rnd.Next(pool.Count)];
                if (order.Lines.Any(l => l.ItemId == item.Id)) continue;
                order.Lines.Add(new OrderLine { ItemId = item.Id, Qty = rnd.Next(4, 11) });
            }
            if (order.Lines.Count == 0)
                order.Lines.Add(new OrderLine { ItemId = "rice", Qty = 6 });
            Orders.Add(order);
            GameEvents.RaiseOrders();
            GameEvents.RaiseToast($"سفارش جدید #{order.Id} ثبت شد — موعد: روز {order.DueDay}");
            return order;
        }

        /// <summary>Mission 04 script: one FEFO line (milk) + one FIFO line (rice) with seeded batches.</summary>
        public CustomerOrder CreateMissionPickingOrder(int day)
        {
            var wh = Warehouse.WarehouseManager.Instance;
            var inv = InventoryManager.Instance;
            if (inv == null || wh == null) return null;

            EnsureBatches(day, inv, wh);

            var order = new CustomerOrder
            {
                Id = _seq++,
                CustomerFa = "سفارش ویژه مأموریت ۴",
                CreatedDay = day,
                DueDay = day + 2,
                Strategy = "FEFO",
                MissionOrder = true
            };
            order.Lines.Add(new OrderLine { ItemId = "milk", Qty = 5 });
            order.Lines.Add(new OrderLine { ItemId = "rice", Qty = 6 });
            Orders.Add(order);
            GameEvents.RaiseOrders();
            GameEvents.RaiseToast($"سفارش مأموریتی #{order.Id} دریافت شد (FEFO + FIFO)");
            return order;
        }

        void EnsureBatches(int day, InventoryManager inv, Warehouse.WarehouseManager wh)
        {
            // two milk batches with different expiry in different cold slots
            var milkLocs = wh.Locations.Where(l => l.Zone == Zone.ColdStorage && l.PrimaryItem == "milk").ToList();
            if (milkLocs.Count == 0)
            {
                var free = StorageManager.Instance?.FindFreeSlot(ItemCatalog.Get("milk"));
                if (free != null) { inv.AddLot("milk", free.Id, 12, day); milkLocs.Add(free); }
            }
            if (milkLocs.Count >= 1)
            {
                var lots = inv.Lots.Where(l => l.ItemId == "milk").OrderBy(l => l.ExpiryDay).ToList();
                if (lots.Count >= 1) lots[0].ExpiryDay = day + 3;   // earliest expiry
                if (lots.Count >= 1) lots[0].Qty = Mathf.Max(lots[0].Qty, 8);
                if (lots.Count >= 2) { lots[1].ExpiryDay = day + 6; lots[1].Qty = Mathf.Max(lots[1].Qty, 8); }
                else
                {
                    var free = StorageManager.Instance?.FindFreeSlot(ItemCatalog.Get("milk"));
                    if (free != null)
                    {
                        var l = inv.AddLot("milk", free.Id, 8, day);
                        l.ExpiryDay = day + 6;
                    }
                }
            }

            // two rice batches with different receipt dates
            var riceLots = inv.Lots.Where(l => l.ItemId == "rice").OrderBy(l => l.ReceivedDay).ToList();
            if (riceLots.Count >= 1)
            {
                riceLots[0].ReceivedDay = day - 4;   // oldest receipt → FIFO correct answer
                riceLots[0].Qty = Mathf.Max(riceLots[0].Qty, 10);
            }
            if (riceLots.Count >= 2)
            {
                riceLots[1].ReceivedDay = day - 1;
                riceLots[1].Qty = Mathf.Max(riceLots[1].Qty, 10);
            }
            else
            {
                var free = StorageManager.Instance?.FindFreeSlot(ItemCatalog.Get("rice"));
                if (free != null)
                {
                    var l = inv.AddLot("rice", free.Id, 10, day);
                    l.ReceivedDay = day - 1;
                }
            }
            wh.RefreshAllVisuals();
            GameEvents.RaiseStock();
        }

        /// <summary>Location id holding the batch that FEFO/FIFO requires for this item.</summary>
        public string CorrectBatchLocation(string itemId, string strategy)
        {
            var inv = InventoryManager.Instance;
            if (inv == null) return null;
            var lots = inv.Lots.Where(l => l.ItemId == itemId && l.Qty > 0).ToList();
            if (lots.Count == 0) return null;
            var best = strategy == "FEFO"
                ? lots.OrderBy(l => l.ExpiryDay).ThenBy(l => l.ReceivedDay).First()
                : lots.OrderBy(l => l.ReceivedDay).ThenBy(l => l.ExpiryDay).First();
            return best.LocationId;
        }

        /// <summary>Called by missions when the player picks a batch — validates + updates the order line.</summary>
        public bool TryPickLine(CustomerOrder order, string itemId, string clickedLocationId, int day)
        {
            if (order == null) return false;
            var line = order.Lines.FirstOrDefault(l => l.ItemId == itemId && l.Picked < l.Qty);
            if (line == null) return false;

            string correct = CorrectBatchLocation(itemId, order.Strategy == "FEFO" || itemId == "milk" ? "FEFO" : "FIFO");
            string strategy = itemId == "milk" ? "FEFO" : "FIFO";
            correct = CorrectBatchLocation(itemId, strategy);

            if (clickedLocationId != correct)
            {
                EconomyManager.Instance?.WrongPick();
                EducationService.Show(Feedback.Bad(
                    strategy, strategy == "FEFO" ? "برداشت اول-انقضا" : "برداشت اول-ورود",
                    strategy == "FEFO"
                        ? "FEFO یعنی First-Expired-First-Out: کالایی که زودتر منقضی می‌شود باید اول برداشته شود تا ضایعات به حداقل برسد."
                        : "FIFO یعنی First-In-First-Out: کالایی که زودتر وارد انبار شده باید اول مصرف شود تا موجودی کهنه نماند.",
                    "قبل از برداشت، تاریخ انقضا/ورود لوت‌ها را مقایسه کنید."));
                return false;
            }

            // commit the pick (remove from source location)
            var inv = InventoryManager.Instance;
            int remaining = line.Qty - line.Picked;
            var picked = inv.Pick(itemId, remaining, strategy, day, out int got, out _);
            if (got <= 0) return false;
            line.Picked += got;
            EconomyManager.Instance?.RegisterPick(got);
            if (order.State == OrderState.Pending) order.State = OrderState.Picking;

            EducationService.Show(Feedback.Good(
                strategy, strategy == "FEFO" ? "برداشت اول-انقضا" : "برداشت اول-ورود",
                $"برداشت {got} واحد از بچ {picked.FirstOrDefault()?.LotId ?? "—"} با رعایت {strategy} انجام شد.",
                "رعایت استراتژی برداشت، ضایعات و خطاهای موجودی را کاهش می‌دهد."));
            GameEvents.RaiseOrders();
            return true;
        }

        // ------------------------------------------------------------------
        public void DailyTick(int day)
        {
            // organic order flow
            if (Active.Count() < 4 && day > 1 && new System.Random(day + _seq).NextDouble() < 0.55)
                CreateOrder(day);

            foreach (var o in Orders)
            {
                if ((o.State == OrderState.Pending || o.State == OrderState.Picking || o.State == OrderState.Late)
                    && day > o.DueDay)
                {
                    if (o.State != OrderState.Late)
                    {
                        o.State = OrderState.Late;
                        EconomyManager.Instance?.LateOrder(o);
                        EducationService.Show(Feedback.Bad(
                            "Order Fulfillment Rate", "نرخ تأمین سفارش",
                            $"سفارش #{o.Id} از موعد گذشت. نرخ تأمین سفارش کاهش می‌یابد و رضایت مشتری افت می‌کند.",
                            "زمان‌بندی واقع‌بینانه Due Date و ظرفیت برداشت کافی، تأخیر را حذف می‌کند."));
                    }
                }
            }
            GameEvents.RaiseOrders();
        }

        /// <summary>Shipment: order must be complete. Returns revenue.</summary>
        public bool Ship(CustomerOrder order, int day)
        {
            if (order == null || !order.Complete) return false;
            order.State = OrderState.Shipped;
            double revenue = GameConfig.OrderBaseRevenue + order.Units * GameConfig.OrderLineRevenuePerUnit;
            EconomyManager.Instance?.AddShipment(order, revenue, day);
            GameEvents.RaiseOrders();
            return true;
        }
    }
}
