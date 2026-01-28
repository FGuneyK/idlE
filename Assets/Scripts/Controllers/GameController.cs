using UnityEngine;
using IdleGame.Data;
using IdleGame.Core;
using IdleGame.UI;
using System;

namespace IdleGame.Controllers
{
    /// <summary>
    /// Main game controller - entry point and coordinator for all systems.
    /// Handles initialization, shutdown, and high-level game flow.
    /// Attach this to a GameObject in your scene.
    /// </summary>
    public class GameController : MonoBehaviour
    {
        [Header("Game Configuration")]
        [SerializeField] private string gameVersion = "1.0.0";
        
        [Header("Generator Database")]
        [Tooltip("Array of all generator data. Order must match generator IDs.")]
        [SerializeField] private GeneratorData[] generatorDatabase;

        [Header("References")]
        [SerializeField] private UIManager uiManager;
        
        [Header("Debug Settings")]
        [SerializeField] private bool startFresh = false;
        [SerializeField] private bool showOfflinePopup = true;
        [SerializeField] private bool enableDebugCheats = false;

        // === STATE ===
        
        private bool _isInitialized = false;
        private float _persistenceUpdateTimer = 0f;

        // === UNITY LIFECYCLE ===

        private void Awake()
        {
            // Ensure systems are created
            InitializeSystems();
        }

        private void Start()
        {
            InitializeGame();
        }

        private void Update()
        {
            if (!_isInitialized)
                return;

            // Update persistence manager (for auto-save)
            _persistenceUpdateTimer += Time.deltaTime;
            if (_persistenceUpdateTimer >= 1f)
            {
                PersistenceManager.Instance.Update(1f);
                _persistenceUpdateTimer = 0f;
            }

            // Debug cheats
            if (enableDebugCheats)
            {
                HandleDebugInput();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (!_isInitialized)
                return;

            if (pauseStatus)
            {
                // Save when going to background
                SaveGame();
            }
            else
            {
                // Calculate offline progress when returning
                CalculateOfflineProgress();
            }
        }

        private void OnApplicationQuit()
        {
            if (!_isInitialized)
                return;

            // Final save before quitting
            SaveGame();
            ShutdownSystems();
        }

        // === INITIALIZATION ===

        private void InitializeSystems()
        {
            Debug.Log("=== INITIALIZING IDLE GAME SYSTEMS ===");

            // Validate configuration
            if (!ValidateConfiguration())
            {
                Debug.LogError("[GameController] Configuration validation failed!");
                enabled = false;
                return;
            }

            // Initialize persistence system
            PersistenceManager.Instance.Initialize(gameVersion);

            // Initialize tick manager (creates singleton)
            var tickManager = TickManager.Instance;

            Debug.Log("[GameController] Core systems initialized");
        }

        private void InitializeGame()
        {
            Debug.Log("=== INITIALIZING GAME ===");

            // Load or create game state
            GameState gameState;

            if (startFresh || !PersistenceManager.Instance.SaveExists())
            {
                Debug.Log("[GameController] Starting new game");
                gameState = GameState.CreateNew();
            }
            else
            {
                Debug.Log("[GameController] Loading saved game");
                gameState = PersistenceManager.Instance.LoadGame();

                if (gameState == null)
                {
                    Debug.LogWarning("[GameController] Load failed, starting new game");
                    gameState = GameState.CreateNew();
                }
            }

            // Initialize economy manager
            EconomyManager.Instance.Initialize(gameState, generatorDatabase);

            // Calculate offline progress
            if (!startFresh && PersistenceManager.Instance.SaveExists())
            {
                CalculateOfflineProgress();
            }

            // Initialize UI
            if (uiManager != null)
            {
                uiManager.Initialize(generatorDatabase);
            }
            else
            {
                Debug.LogWarning("[GameController] UIManager not assigned!");
            }

            _isInitialized = true;

            Debug.Log("=== GAME INITIALIZED ===");
            Debug.Log(EconomyManager.Instance.GetEconomyReport());
        }

        private bool ValidateConfiguration()
        {
            if (generatorDatabase == null || generatorDatabase.Length == 0)
            {
                Debug.LogError("[GameController] Generator database is empty!");
                return false;
            }

            // Validate each generator
            for (int i = 0; i < generatorDatabase.Length; i++)
            {
                var data = generatorDatabase[i];
                
                if (data == null)
                {
                    Debug.LogError($"[GameController] Generator at index {i} is null!");
                    return false;
                }

                if (data.generatorId != i)
                {
                    Debug.LogError($"[GameController] Generator ID mismatch at index {i}. " +
                                 $"Expected {i}, got {data.generatorId}");
                    return false;
                }

                if (!data.Validate(out string error))
                {
                    Debug.LogError($"[GameController] Generator {i} validation failed: {error}");
                    return false;
                }
            }

            Debug.Log($"[GameController] Validated {generatorDatabase.Length} generators");
            return true;
        }

        // === OFFLINE PROGRESS ===

        private void CalculateOfflineProgress()
        {
            var gameState = EconomyManager.Instance.GameState;
            
            var report = OfflineProgressCalculator.Instance.CalculateOfflineProgress(
                gameState,
                generatorDatabase
            );

            if (report.offlineTime > 5 && showOfflinePopup)
            {
                // Show offline progress popup
                if (uiManager != null)
                {
                    uiManager.ShowOfflineProgressPopup(report);
                }
                else
                {
                    Debug.Log($"[GameController] {report.GetSummary()}");
                }
            }

            // Update UI to reflect new currency
            GameEventSystem.Instance.RaiseCurrencyChanged(gameState.Currency);
        }

        // === SAVE/LOAD ===

        public void SaveGame()
        {
            if (!_isInitialized)
            {
                Debug.LogWarning("[GameController] Cannot save: game not initialized");
                return;
            }

            var gameState = EconomyManager.Instance.GameState;
            
            if (gameState != null)
            {
                bool success = PersistenceManager.Instance.SaveGame(gameState);
                
                if (success)
                {
                    Debug.Log("[GameController] Game saved successfully");
                }
                else
                {
                    Debug.LogError("[GameController] Failed to save game!");
                }
            }
        }

        public void LoadGame()
        {
            Debug.Log("[GameController] Loading game...");

            var gameState = PersistenceManager.Instance.LoadGame();

            if (gameState != null)
            {
                // Reinitialize economy with loaded state
                EconomyManager.Instance.Shutdown();
                EconomyManager.Instance.Initialize(gameState, generatorDatabase);

                // Refresh UI
                if (uiManager != null)
                {
                    uiManager.Refresh();
                }

                Debug.Log("[GameController] Game loaded successfully");
            }
            else
            {
                Debug.LogError("[GameController] Failed to load game!");
            }
        }

        // === GAME CONTROL ===

        public void ResetGame()
        {
            if (!_isInitialized)
                return;

            Debug.Log("[GameController] Resetting game...");

            // Clear save data
            PersistenceManager.Instance.DeleteSave();

            // Reset economy
            EconomyManager.Instance.ResetEconomy();

            // Reinitialize
            var newGameState = GameState.CreateNew();
            EconomyManager.Instance.Shutdown();
            EconomyManager.Instance.Initialize(newGameState, generatorDatabase);

            // Refresh UI
            if (uiManager != null)
            {
                uiManager.Refresh();
            }

            Debug.Log("[GameController] Game reset complete");
        }

        public void PauseGame()
        {
            TickManager.Instance.Pause();
        }

        public void ResumeGame()
        {
            TickManager.Instance.Resume();
        }

        // === SHUTDOWN ===

        private void ShutdownSystems()
        {
            Debug.Log("[GameController] Shutting down systems...");

            if (EconomyManager.Instance.IsInitialized)
            {
                EconomyManager.Instance.Shutdown();
            }

            GameEventSystem.Instance.ClearAllEvents();
            UIEventSystem.Instance.ClearAllEvents();
            EventBatcher.Instance.Clear();

            _isInitialized = false;

            Debug.Log("[GameController] Shutdown complete");
        }

        // === DEBUG HELPERS ===

        private void HandleDebugInput()
        {
            // Ctrl + C: Add currency
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.C))
            {
                EconomyManager.Instance.AddCurrency(1000000);
                Debug.Log("[Debug] Added 1M currency");
            }

            // Ctrl + S: Save game
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.S))
            {
                SaveGame();
            }

            // Ctrl + L: Load game
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.L))
            {
                LoadGame();
            }

            // Ctrl + R: Reset game
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.R))
            {
                ResetGame();
            }

            // Ctrl + U: Unlock all generators
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.U))
            {
#if UNITY_EDITOR
                EconomyManager.Instance.DebugUnlockAll();
#endif
            }

            // Ctrl + P: Print reports
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.P))
            {
                Debug.Log(EconomyManager.Instance.GetEconomyReport());
                Debug.Log(TickManager.Instance.GetPerformanceReport());
                Debug.Log(PersistenceManager.Instance.GetSaveInfo());
            }
        }

        // === PUBLIC API ===

        public GameState GetGameState() => EconomyManager.Instance.GameState;
        public bool IsGameInitialized() => _isInitialized;

#if UNITY_EDITOR
        // Editor helper methods
        [ContextMenu("Save Game")]
        private void EditorSaveGame() => SaveGame();

        [ContextMenu("Load Game")]
        private void EditorLoadGame() => LoadGame();

        [ContextMenu("Reset Game")]
        private void EditorResetGame() => ResetGame();

        [ContextMenu("Add 1M Currency")]
        private void EditorAddCurrency()
        {
            if (_isInitialized)
                EconomyManager.Instance.AddCurrency(1000000);
        }

        [ContextMenu("Print Economy Report")]
        private void EditorPrintReport()
        {
            if (_isInitialized)
                Debug.Log(EconomyManager.Instance.GetEconomyReport());
        }

        [ContextMenu("Simulate 1 Hour Offline")]
        private void EditorSimulateOffline()
        {
            if (_isInitialized)
            {
                var gameState = EconomyManager.Instance.GameState;
                gameState.lastSaveTime = DateTime.UtcNow.AddHours(-1).Ticks;
                CalculateOfflineProgress();
            }
        }
#endif
    }
}
