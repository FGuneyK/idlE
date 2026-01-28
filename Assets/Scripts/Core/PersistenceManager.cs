using UnityEngine;
using System;
using System.IO;
using IdleGame.Data;

namespace IdleGame.Core
{
    /// <summary>
    /// Handles all save/load operations with automatic backups and cloud sync support.
    /// Uses JSON serialization for human-readable saves and easy debugging.
    /// iOS-optimized with proper file path handling.
    /// </summary>
    public class PersistenceManager
    {
        private static PersistenceManager _instance;
        public static PersistenceManager Instance
        {
            get
            {
                if (_instance == null)
                    _instance = new PersistenceManager();
                return _instance;
            }
        }

        // === CONFIGURATION ===

        private const string SAVE_FOLDER = "Saves";
        private const string SAVE_FILE_NAME = "savegame.json";
        private const string BACKUP_FILE_NAME = "savegame_backup.json";
        private const string AUTO_SAVE_FILE_NAME = "autosave.json";
        private const string TEMP_FILE_NAME = "savegame_temp.json";

        private const int MAX_BACKUPS = 3;
        private const float AUTO_SAVE_INTERVAL = 60f; // Auto-save every 60 seconds

        // === PATHS ===

        private string SaveDirectory => Path.Combine(Application.persistentDataPath, SAVE_FOLDER);
        private string SaveFilePath => Path.Combine(SaveDirectory, SAVE_FILE_NAME);
        private string BackupFilePath => Path.Combine(SaveDirectory, BACKUP_FILE_NAME);
        private string AutoSaveFilePath => Path.Combine(SaveDirectory, AUTO_SAVE_FILE_NAME);
        private string TempFilePath => Path.Combine(SaveDirectory, TEMP_FILE_NAME);

        // === STATE ===

        private float _autoSaveTimer = 0f;
        private bool _autoSaveEnabled = true;
        private string _gameVersion = "1.0.0";

        // === INITIALIZATION ===

        public void Initialize(string gameVersion)
        {
            _gameVersion = gameVersion;

            // Ensure save directory exists
            if (!Directory.Exists(SaveDirectory))
            {
                Directory.CreateDirectory(SaveDirectory);
                Debug.Log($"[PersistenceManager] Created save directory: {SaveDirectory}");
            }

            Debug.Log($"[PersistenceManager] Initialized. Save directory: {SaveDirectory}");
        }

        // === AUTO-SAVE ===

        public void Update(float deltaTime)
        {
            if (!_autoSaveEnabled)
                return;

            _autoSaveTimer += deltaTime;

            if (_autoSaveTimer >= AUTO_SAVE_INTERVAL)
            {
                AutoSave();
                _autoSaveTimer = 0f;
            }
        }

        public void EnableAutoSave(bool enable)
        {
            _autoSaveEnabled = enable;
            Debug.Log($"[PersistenceManager] Auto-save {(enable ? "enabled" : "disabled")}");
        }

        // === SAVE OPERATIONS ===

        /// <summary>
        /// Save game state to disk
        /// </summary>
        public bool SaveGame(GameState gameState, bool createBackup = true)
        {
            try
            {
                // Create backup of existing save before overwriting
                if (createBackup && File.Exists(SaveFilePath))
                {
                    CreateBackup();
                }

                // Create save data
                SaveData saveData = SaveData.CreateFromGameState(gameState, _gameVersion);

                // Serialize to JSON
                string json = JsonUtility.ToJson(saveData, true);

                // Write to temporary file first (atomic save pattern)
                File.WriteAllText(TempFilePath, json);

                // If write succeeded, replace the actual save file
                if (File.Exists(SaveFilePath))
                    File.Delete(SaveFilePath);
                
                File.Move(TempFilePath, SaveFilePath);

                Debug.Log($"[PersistenceManager] Game saved successfully to {SaveFilePath}");
                GameEventSystem.Instance.RaiseGameSaved();
                
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Failed to save game: {e.Message}");
                Debug.LogException(e);
                return false;
            }
        }

        /// <summary>
        /// Auto-save (uses separate file to avoid corrupting main save)
        /// </summary>
        public bool AutoSave()
        {
            if (!_autoSaveEnabled)
                return false;

            try
            {
                var gameState = EconomyManager.Instance.GameState;
                if (gameState == null)
                {
                    Debug.LogWarning("[PersistenceManager] Cannot auto-save: game state is null");
                    return false;
                }

                SaveData saveData = SaveData.CreateFromGameState(gameState, _gameVersion);
                string json = JsonUtility.ToJson(saveData, false); // Don't prettify for auto-save

                File.WriteAllText(AutoSaveFilePath, json);

                Debug.Log("[PersistenceManager] Auto-saved");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Auto-save failed: {e.Message}");
                return false;
            }
        }

        // === LOAD OPERATIONS ===

        /// <summary>
        /// Load game state from disk
        /// </summary>
        public GameState LoadGame()
        {
            try
            {
                // Try loading main save
                if (File.Exists(SaveFilePath))
                {
                    string json = File.ReadAllText(SaveFilePath);
                    SaveData saveData = JsonUtility.FromJson<SaveData>(json);

                    if (ValidateSaveData(saveData))
                    {
                        Debug.Log($"[PersistenceManager] Game loaded successfully from {SaveFilePath}");
                        GameEventSystem.Instance.RaiseGameLoaded();
                        return saveData.gameState;
                    }
                    else
                    {
                        Debug.LogWarning("[PersistenceManager] Save data validation failed, trying backup");
                    }
                }

                // Try loading backup if main save failed
                if (File.Exists(BackupFilePath))
                {
                    Debug.LogWarning("[PersistenceManager] Loading from backup");
                    string json = File.ReadAllText(BackupFilePath);
                    SaveData saveData = JsonUtility.FromJson<SaveData>(json);

                    if (ValidateSaveData(saveData))
                    {
                        Debug.Log("[PersistenceManager] Backup loaded successfully");
                        return saveData.gameState;
                    }
                }

                // Try loading auto-save as last resort
                if (File.Exists(AutoSaveFilePath))
                {
                    Debug.LogWarning("[PersistenceManager] Loading from auto-save");
                    string json = File.ReadAllText(AutoSaveFilePath);
                    SaveData saveData = JsonUtility.FromJson<SaveData>(json);

                    if (ValidateSaveData(saveData))
                    {
                        Debug.Log("[PersistenceManager] Auto-save loaded successfully");
                        return saveData.gameState;
                    }
                }

                Debug.LogWarning("[PersistenceManager] No valid save found, creating new game");
                return null;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Failed to load game: {e.Message}");
                Debug.LogException(e);
                return null;
            }
        }

        /// <summary>
        /// Check if a save file exists
        /// </summary>
        public bool SaveExists()
        {
            return File.Exists(SaveFilePath) || File.Exists(BackupFilePath) || File.Exists(AutoSaveFilePath);
        }

        // === BACKUP MANAGEMENT ===

        private void CreateBackup()
        {
            try
            {
                if (!File.Exists(SaveFilePath))
                    return;

                // If backup exists, rotate it
                if (File.Exists(BackupFilePath))
                {
                    // Create timestamped backup
                    string timestampedBackup = Path.Combine(SaveDirectory, 
                        $"backup_{DateTime.Now:yyyyMMdd_HHmmss}.json");
                    File.Copy(BackupFilePath, timestampedBackup, true);

                    // Clean up old backups
                    CleanupOldBackups();
                }

                // Copy current save to backup
                File.Copy(SaveFilePath, BackupFilePath, true);

                Debug.Log("[PersistenceManager] Backup created");
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Failed to create backup: {e.Message}");
            }
        }

        private void CleanupOldBackups()
        {
            try
            {
                var backupFiles = Directory.GetFiles(SaveDirectory, "backup_*.json");
                
                if (backupFiles.Length <= MAX_BACKUPS)
                    return;

                // Sort by creation time
                Array.Sort(backupFiles, (a, b) => File.GetCreationTime(a).CompareTo(File.GetCreationTime(b)));

                // Delete oldest backups
                int toDelete = backupFiles.Length - MAX_BACKUPS;
                for (int i = 0; i < toDelete; i++)
                {
                    File.Delete(backupFiles[i]);
                }

                Debug.Log($"[PersistenceManager] Cleaned up {toDelete} old backups");
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Failed to cleanup old backups: {e.Message}");
            }
        }

        // === VALIDATION ===

        private bool ValidateSaveData(SaveData saveData)
        {
            if (saveData == null)
            {
                Debug.LogError("[PersistenceManager] Save data is null");
                return false;
            }

            if (!saveData.Validate(out string errorMessage))
            {
                Debug.LogError($"[PersistenceManager] Save validation failed: {errorMessage}");
                return false;
            }

            // Perform migration if needed
            saveData.MigrateIfNeeded();

            return true;
        }

        // === DELETE OPERATIONS ===

        public bool DeleteSave()
        {
            try
            {
                if (File.Exists(SaveFilePath))
                    File.Delete(SaveFilePath);
                
                if (File.Exists(BackupFilePath))
                    File.Delete(BackupFilePath);
                
                if (File.Exists(AutoSaveFilePath))
                    File.Delete(AutoSaveFilePath);

                Debug.Log("[PersistenceManager] Save files deleted");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Failed to delete saves: {e.Message}");
                return false;
            }
        }

        public bool DeleteAllSaves()
        {
            try
            {
                if (Directory.Exists(SaveDirectory))
                {
                    Directory.Delete(SaveDirectory, true);
                    Directory.CreateDirectory(SaveDirectory);
                }

                Debug.Log("[PersistenceManager] All saves deleted");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Failed to delete all saves: {e.Message}");
                return false;
            }
        }

        // === EXPORT/IMPORT ===

        /// <summary>
        /// Export save to clipboard (for cloud save or sharing)
        /// </summary>
        public string ExportSaveToString()
        {
            try
            {
                if (!File.Exists(SaveFilePath))
                    return null;

                string json = File.ReadAllText(SaveFilePath);
                
                // Optionally compress/encode here
                string encoded = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
                
                Debug.Log("[PersistenceManager] Save exported to string");
                return encoded;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Export failed: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// Import save from string (for cloud save or sharing)
        /// </summary>
        public bool ImportSaveFromString(string encodedSave)
        {
            try
            {
                // Decode
                byte[] bytes = Convert.FromBase64String(encodedSave);
                string json = System.Text.Encoding.UTF8.GetString(bytes);

                // Validate
                SaveData saveData = JsonUtility.FromJson<SaveData>(json);
                if (!ValidateSaveData(saveData))
                {
                    Debug.LogError("[PersistenceManager] Imported save data is invalid");
                    return false;
                }

                // Create backup before importing
                if (File.Exists(SaveFilePath))
                    CreateBackup();

                // Write imported save
                File.WriteAllText(SaveFilePath, json);

                Debug.Log("[PersistenceManager] Save imported successfully");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Import failed: {e.Message}");
                return false;
            }
        }

        // === METADATA ===

        public SaveMetadata GetSaveMetadata()
        {
            try
            {
                if (!File.Exists(SaveFilePath))
                    return null;

                string json = File.ReadAllText(SaveFilePath);
                SaveData saveData = JsonUtility.FromJson<SaveData>(json);

                return SaveMetadata.CreateFromSaveData(saveData, 0);
            }
            catch (Exception e)
            {
                Debug.LogError($"[PersistenceManager] Failed to get metadata: {e.Message}");
                return null;
            }
        }

        // === DIAGNOSTICS ===

        public string GetSaveInfo()
        {
            string info = "=== SAVE INFO ===\n";
            info += $"Save Directory: {SaveDirectory}\n";
            info += $"Main Save Exists: {File.Exists(SaveFilePath)}\n";
            info += $"Backup Exists: {File.Exists(BackupFilePath)}\n";
            info += $"Auto-Save Exists: {File.Exists(AutoSaveFilePath)}\n";
            info += $"Auto-Save Enabled: {_autoSaveEnabled}\n";
            info += $"Next Auto-Save: {(AUTO_SAVE_INTERVAL - _autoSaveTimer):F1}s\n";

            if (File.Exists(SaveFilePath))
            {
                var fileInfo = new FileInfo(SaveFilePath);
                info += $"Save Size: {fileInfo.Length / 1024.0:F2} KB\n";
                info += $"Last Modified: {fileInfo.LastWriteTime}\n";
            }

            return info;
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/Idle Game/Open Save Folder")]
        private static void OpenSaveFolder()
        {
            string path = Path.Combine(Application.persistentDataPath, SAVE_FOLDER);
            if (!Directory.Exists(path))
                Directory.CreateDirectory(path);
            
            UnityEditor.EditorUtility.RevealInFinder(path);
        }

        [UnityEditor.MenuItem("Tools/Idle Game/Delete All Saves")]
        private static void DeleteAllSavesMenu()
        {
            if (UnityEditor.EditorUtility.DisplayDialog("Delete All Saves", 
                "Are you sure you want to delete all save files? This cannot be undone.", 
                "Delete", "Cancel"))
            {
                Instance.DeleteAllSaves();
            }
        }
#endif
    }
}
