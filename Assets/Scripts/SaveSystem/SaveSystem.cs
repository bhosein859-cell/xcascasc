using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using WarehouseTycoon.Audio;
using WarehouseTycoon.Core;
using WarehouseTycoon.Inventory;
using WarehouseTycoon.Logistics;

namespace WarehouseTycoon.SaveSystem
{
    [Serializable]
    public class LotData
    {
        public string lotId, itemId, locationId;
        public int qty, receivedDay, expiryDay;
        public double unitCost;
        public bool reserved;
    }

    [Serializable]
    public class PoData
    {
        public string poId, itemId;
        public int qty, orderDay, arriveDay;
    }

    [Serializable]
    public class OrderLineData
    {
        public string itemId;
        public int qty, picked;
    }

    [Serializable]
    public class OrderData
    {
        public int id, createdDay, dueDay;
        public string customerFa, state, strategy;
        public bool missionOrder;
        public List<OrderLineData> lines = new List<OrderLineData>();
    }

    [Serializable]
    public class SaveData
    {
        public int version = 2;
        public int day = 1;
        public float dayTime;
        public double money;
        public int missionIndex;
        public int missionStep;
        public double satisfaction;
        public double totalCost, totalRevenue;
        public long dueTotal, completeOnTime, pickedUnits, shippedUnits;
        public long accuracyChecked, accuracyWrong;
        public double totalTravel;
        public int moveCount;
        public List<LotData> lots = new List<LotData>();
        public List<PoData> pos = new List<PoData>();
        public List<OrderData> orders = new List<OrderData>();
        public int quality = 2;
        public int language = 1;
        public int sound = 1;
    }

    /// <summary>Local JSON save/load (no server required for v1).</summary>
    public class SaveSystem : MonoBehaviour
    {
        public static SaveSystem Instance { get; private set; }

        public static string SavePath =>
            Path.Combine(Application.persistentDataPath, "warehouse_tycoon_save.json");

        public void Initialize() => Instance = this;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public bool HasSave() => File.Exists(SavePath);

        public void SaveGame(bool auto = false)
        {
            try
            {
                var gm = GameManager.Instance;
                var inv = InventoryManager.Instance;
                var om = OrderManager.Instance;
                var eco = Economy.EconomyManager.Instance;
                var st = Warehouse.StorageManager.Instance;
                if (gm == null || inv == null) return;

                var data = new SaveData
                {
                    day = gm.Day,
                    dayTime = gm.DayTime,
                    money = eco?.Money ?? 0,
                    missionIndex = gm.FreePlay ? 5 : (gm.Missions != null ? gm.Missions.CurrentIndex : 0),
                    missionStep = gm.Missions != null ? gm.Missions.Step : 0,
                    satisfaction = eco?.Satisfaction ?? 100,
                    totalCost = eco?.TotalOperationalCost ?? 0,
                    totalRevenue = eco?.TotalRevenue ?? 0,
                    dueTotal = eco?.DueTotal ?? 0,
                    completeOnTime = eco?.CompleteOnTime ?? 0,
                    pickedUnits = eco?.PickedUnits ?? 0,
                    shippedUnits = eco?.ShippedUnits ?? 0,
                    accuracyChecked = inv.AccuracyChecked,
                    accuracyWrong = inv.AccuracyWrong,
                    totalTravel = st?.TotalTravelDistance ?? 0,
                    moveCount = st?.MoveCount ?? 0,
                    quality = PlayerPrefs.GetInt("wt_quality", 2),
                    language = PlayerPrefs.GetInt("wt_lang", 1),
                    sound = PlayerPrefs.GetInt("wt_sound", 1)
                };

                foreach (var l in inv.Lots)
                    data.lots.Add(new LotData
                    {
                        lotId = l.LotId, itemId = l.ItemId, locationId = l.LocationId,
                        qty = l.Qty, receivedDay = l.ReceivedDay, expiryDay = l.ExpiryDay,
                        unitCost = l.UnitCost, reserved = l.Reserved
                    });
                foreach (var p in inv.PendingPOs)
                    data.pos.Add(new PoData
                    {
                        poId = p.PoId, itemId = p.ItemId, qty = p.Qty, orderDay = p.OrderDay, arriveDay = p.ArriveDay
                    });
                if (om != null)
                    foreach (var o in om.Orders.Where(o => o.State != OrderState.Shipped))
                        data.orders.Add(new OrderData
                        {
                            id = o.Id, createdDay = o.CreatedDay, dueDay = o.DueDay,
                            customerFa = o.CustomerFa, state = o.State.ToString(),
                            strategy = o.Strategy, missionOrder = o.MissionOrder,
                            lines = o.Lines.Select(l => new OrderLineData { itemId = l.ItemId, qty = l.Qty, picked = l.Picked }).ToList()
                        });

                File.WriteAllText(SavePath, JsonUtility.ToJson(data, true));
                if (!auto) GameEvents.RaiseSaveCompleted();
                else GameEvents.RaiseToast("ذخیره خودکار انجام شد.");
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveSystem] save failed: {e}");
            }
        }

        public bool LoadGame()
        {
            try
            {
                if (!File.Exists(SavePath)) return false;
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
                if (data == null) return false;

                var inv = InventoryManager.Instance;
                var om = OrderManager.Instance;
                var eco = Economy.EconomyManager.Instance;
                var st = Warehouse.StorageManager.Instance;
                var gm = GameManager.Instance;

                if (inv != null)
                {
                    inv.Lots.Clear();
                    foreach (var l in data.lots)
                        inv.Lots.Add(new StockLot
                        {
                            LotId = l.lotId, ItemId = l.itemId, LocationId = l.locationId,
                            Qty = l.qty, ReceivedDay = l.receivedDay, ExpiryDay = l.expiryDay,
                            UnitCost = l.unitCost, Reserved = l.reserved
                        });
                    inv.PendingPOs.Clear();
                    foreach (var p in data.pos)
                        inv.PendingPOs.Add(new PurchaseOrder
                        {
                            PoId = p.poId, ItemId = p.itemId, Qty = p.qty, OrderDay = p.orderDay, ArriveDay = p.arriveDay
                        });
                    inv.AccuracyChecked = data.accuracyChecked;
                    inv.AccuracyWrong = data.accuracyWrong;
                    inv.SyncSequencesFromLoaded();
                }

                if (om != null)
                {
                    om.Orders.Clear();
                    foreach (var o in data.orders)
                    {
                        var co = new CustomerOrder
                        {
                            Id = o.id, CreatedDay = o.createdDay, DueDay = o.dueDay,
                            CustomerFa = o.customerFa, Strategy = o.strategy, MissionOrder = o.missionOrder
                        };
                        if (!Enum.TryParse(o.state, out OrderState stt)) stt = OrderState.Pending;
                        co.State = stt;
                        foreach (var l in o.lines)
                            co.Lines.Add(new OrderLine { ItemId = l.itemId, Qty = l.qty, Picked = l.picked });
                        om.Orders.Add(co);
                    }
                    om.SyncSequenceFromLoaded();
                }

                // time + economy + travel
                gm?.RestoreTime(data.day, data.dayTime);
                gm?.SetFreePlay(data.missionIndex >= 5);
                eco?.Restore(data.money, data.satisfaction, data.totalCost, data.totalRevenue,
                    data.dueTotal, data.completeOnTime, data.pickedUnits, data.shippedUnits);
                st?.SetTravel(data.totalTravel, data.moveCount);

                // apply persisted settings immediately
                PlayerPrefs.SetInt("wt_quality", data.quality);
                PlayerPrefs.SetInt("wt_lang", data.language);
                PlayerPrefs.SetInt("wt_sound", data.sound);
                PlayerPrefs.Save();

                if (AudioManager.I != null) AudioManager.I.Muted = data.sound == 0;
                UI.Loc.Persian = data.language == 1;
                UI.UIManager.Instance?.ApplyQuality(data.quality, silent: true);
                UI.UIManager.Instance?.RefreshLocalizedLabels();

                Warehouse.WarehouseManager.Instance?.RefreshAllVisuals();
                st?.RefreshMetrics();
                GameEvents.RaiseStock();
                GameEvents.RaiseOrders();
                GameEvents.RaiseLoadCompleted();
                GameEvents.RaiseToast("بازی بارگذاری شد.");

                // resume the mission at the saved index (objectives rebuilt from live state);
                // index 5 = free play mode
                gm?.SetPaused(false, playSound: false);
                if (gm != null && gm.Missions != null)
                    gm.Missions.BeginAt(Mathf.Clamp(data.missionIndex, 0, 5));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveSystem] load failed: {e}");
                return false;
            }
        }

        public static void DeleteSave()
        {
            try { if (File.Exists(SavePath)) File.Delete(SavePath); } catch { /* ignore */ }
        }
    }
}
