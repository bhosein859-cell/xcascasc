using System.Collections.Generic;
using UnityEngine;
using WarehouseTycoon.Audio;
using WarehouseTycoon.Economy;
using WarehouseTycoon.Inputs;
using WarehouseTycoon.Inventory;
using WarehouseTycoon.Logistics;
using WarehouseTycoon.Missions;
using WarehouseTycoon.SaveSystem;
using WarehouseTycoon.UI;
using WarehouseTycoon.Warehouse;

namespace WarehouseTycoon.Core
{
    /// <summary>
    /// Creates the entire game from an otherwise empty scene.
    /// Everything (world, camera, UI, systems) is constructed procedurally so the project
    /// has zero fragile hand-authored scene/prefab references.
    /// </summary>
    public static class Bootstrap
    {
        static bool _registered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            // RuntimeInitializeOnLoadMethod fires only once per application run.
            // Register a scene-loaded hook so RestartGame (scene reload) can rebuild everything.
            if (!_registered)
            {
                _registered = true;
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            }
            Boot();
        }

        static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene,
            UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            // Fresh (or reloaded) scene without a GameManager → rebuild the whole game.
            if (Object.FindFirstObjectByType<GameManager>() == null) Boot();
        }

        static void Boot()
        {
            if (Object.FindFirstObjectByType<GameManager>() != null) return;

            // ---------- Simulation systems ----------
            var econ = NewSystem<EconomyManager>("EconomyManager");
            var inv = NewSystem<InventoryManager>("InventoryManager");
            var storage = NewSystem<StorageManager>("StorageManager");
            var wh = NewSystem<WarehouseManager>("WarehouseManager");
            var orders = NewSystem<OrderManager>("OrderManager");
            var missions = NewSystem<MissionManager>("MissionManager");
            var save = NewSystem<SaveSystem.SaveSystem>("SaveSystem");
            var audio = NewSystem<AudioManager>("AudioManager");
            var input = PlatformInputManager.Instance != null
                ? PlatformInputManager.Instance
                : NewSystem<PlatformInputManager>("PlatformInputManager");
            PlatformInputManager.ResetUIHover();
            var worldFx = NewSystem<WorldInteractionSystem>("WorldInteractionSystem");

            // ---------- 3D world ----------
            var worldRoot = new GameObject("WarehouseWorld");
            WarehouseBuilder.Build(worldRoot.transform, wh);

            // ---------- Camera ----------
            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            var camCtl = cam.gameObject.GetComponent<CameraController>();
            if (camCtl == null) camCtl = cam.gameObject.AddComponent<CameraController>();
            camCtl.Initialize(wh);

            // ---------- Event system for UGUI ----------
            if (Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<UnityEngine.EventSystems.EventSystem>();
                es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            }

            // ---------- UI ----------
            var uiGo = new GameObject("UI");
            var ui = uiGo.AddComponent<UIManager>();
            ui.Initialize();

            // ---------- Game manager last (drives the clock) ----------
            var gmGo = new GameObject("GameManager");
            var gm = gmGo.AddComponent<GameManager>();
            gm.Initialize(econ, inv, storage, wh, orders, missions, save, audio, ui);

            // ---------- Initial state ----------
            Education.EducationService.Glossary.Clear();
            inv.SeedStarterStock();
            wh.RefreshAllVisuals();
            storage.RefreshMetrics();
            econ.RefreshAndPublish();
            missions.BeginAt(0);
            gm.SetPaused(true, playSound: false);
            ui.ShowIntro();
            audio.Play("startup");
        }

        static T NewSystem<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            return go.AddComponent<T>();
        }
    }
}
