using UnityEngine;
using WarehouseTycoon.Audio;
using WarehouseTycoon.Economy;
using WarehouseTycoon.Inventory;
using WarehouseTycoon.Logistics;
using WarehouseTycoon.Missions;
using WarehouseTycoon.SaveSystem;
using WarehouseTycoon.UI;
using WarehouseTycoon.Warehouse;

namespace WarehouseTycoon.Core
{
    /// <summary>
    /// Drives the game clock (days), pause / speed state and the daily simulation tick.
    /// Owns references to every major manager and coordinates save/load.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public EconomyManager Economy { get; private set; }
        public InventoryManager Inventory { get; private set; }
        public StorageManager Storage { get; private set; }
        public WarehouseManager Warehouse { get; private set; }
        public OrderManager Orders { get; private set; }
        public MissionManager Missions { get; private set; }
        public SaveSystem.SaveSystem Save { get; private set; }
        public AudioManager Audio { get; private set; }
        public UIManager UI { get; private set; }

        public int Day { get; private set; } = 1;
        public float DayTime { get; private set; }
        public float Speed { get; private set; } = 1f;
        public bool Paused { get; private set; }
        public bool FreePlay { get; private set; }

        float _autosaveTimer;

        public void Initialize(EconomyManager econ, InventoryManager inv, StorageManager storage,
            WarehouseManager wh, OrderManager orders, MissionManager missions,
            SaveSystem.SaveSystem save, AudioManager audio, UIManager ui)
        {
            Instance = this;
            Economy = econ; Inventory = inv; Storage = storage; Warehouse = wh;
            Orders = orders; Missions = missions; Save = save; Audio = audio; UI = ui;

            econ.Initialize();
            inv.Initialize();
            orders.Initialize();
            save.Initialize();

            Day = 1; DayTime = 0f; Speed = 1f; Paused = false;
            GameEvents.RaiseDay(Day);
            GameEvents.RaiseSpeed(1);
        }

        void Update()
        {
            if (Paused || GameManager.Instance == null) return;

            DayTime += Time.deltaTime * Speed;
            if (DayTime >= GameConfig.DayLengthSeconds)
            {
                DayTime -= GameConfig.DayLengthSeconds;
                AdvanceDay();
            }

            _autosaveTimer += Time.deltaTime * Speed;
            if (_autosaveTimer > 90f)
            {
                _autosaveTimer = 0f;
                Save.SaveGame(auto: true);
            }
        }

        void AdvanceDay()
        {
            Day++;
            GameEvents.RaiseDay(Day);

            Inventory.DailyTick(Day);
            Orders.DailyTick(Day);
            Economy.DailyTick(Day);
            Missions.DailyTick(Day);
            Storage.RefreshMetrics();

            if (Day % 5 == 0) Save.SaveGame(auto: true);
        }

        // ---- Commands used by UI ----
        public void TogglePause() => SetPaused(!Paused, playSound: true);

        public void SetPaused(bool paused, bool playSound = false)
        {
            Paused = paused;
            UI?.SetPauseLabel(Paused);
            if (playSound) Audio?.Play(Paused ? "pause" : "click");
        }

        public static float SimDeltaTime
        {
            get
            {
                var gm = Instance;
                if (gm == null) return Time.deltaTime;
                return gm.Paused ? 0f : Time.deltaTime * gm.Speed;
            }
        }

        public void SetFreePlay(bool value) => FreePlay = value;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetSpeed(int multiplier)
        {
            Speed = multiplier <= 0 ? 1f : Mathf.Min(multiplier, (int)GameConfig.MaxGameSpeed);
            GameEvents.RaiseSpeed((int)Speed);
            Audio.Play("click");
        }

        public void EnterFreePlay()
        {
            FreePlay = true;
            GameEvents.RaiseToast("حالت آزاد — مدیریت کامل انبار در دسترس شماست.");
        }

        public void RestartGame()
        {
            SaveSystem.SaveSystem.DeleteSave();
            UnityEngine.SceneManagement.SceneManager.LoadScene(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }

        public float DayProgress01 => Mathf.Clamp01(DayTime / GameConfig.DayLengthSeconds);

        public void RestoreTime(int day, float time)
        {
            Day = Mathf.Max(1, day);
            DayTime = Mathf.Clamp(time, 0f, GameConfig.DayLengthSeconds);
            GameEvents.RaiseDay(Day);
        }
    }
}
