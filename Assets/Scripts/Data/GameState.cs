using System;
using System.Collections.Generic;
using BreakInfinity;
using UnityEngine;

namespace IdleGame.Data
{
    /// <summary>
    /// Runtime game state - the single source of truth for all game data.
    /// This is what gets saved/loaded and what the entire game reads from.
    /// </summary>
    [Serializable]
    public class GameState
    {
        // === CURRENCY ===
        
        /// <summary>
        /// Primary currency amount (serialized as string for precision)
        /// </summary>
        public string currencyString = "0";

        /// <summary>
        /// Total currency earned all-time (for statistics/analytics)
        /// </summary>
        public string totalCurrencyEarnedString = "0";

        // === GENERATORS ===
        
        /// <summary>
        /// Per-generator state data
        /// </summary>
        public List<GeneratorState> generators = new List<GeneratorState>();

        // === PROGRESSION ===

        /// <summary>
        /// Highest generator tier unlocked
        /// </summary>
        public int highestUnlockedTier = 0;

        /// <summary>
        /// IDs of generators that have been unlocked
        /// </summary>
        public List<int> unlockedGeneratorIds = new List<int>();

        // === TIME TRACKING ===

        /// <summary>
        /// Last time the game was saved (UTC ticks)
        /// </summary>
        public long lastSaveTime;

        /// <summary>
        /// Total playtime in seconds
        /// </summary>
        public double totalPlaytime = 0;

        /// <summary>
        /// Total offline time accumulated (for analytics)
        /// </summary>
        public double totalOfflineTime = 0;

        // === SETTINGS ===

        /// <summary>
        /// Bulk purchase mode (1, 10, 100, or -1 for max)
        /// </summary>
        public int bulkPurchaseAmount = 1;

        /// <summary>
        /// Number notation preference
        /// </summary>
        public int notationType = 0; // 0 = ShortScale, 1 = Letter, 2 = Scientific

        /// <summary>
        /// Audio settings
        /// </summary>
        public float masterVolume = 1f;
        public float musicVolume = 0.7f;
        public float sfxVolume = 0.8f;
        public bool soundEnabled = true;

        // === STATISTICS ===

        /// <summary>
        /// Total number of generators purchased
        /// </summary>
        public int totalPurchases = 0;

        /// <summary>
        /// Number of game sessions
        /// </summary>
        public int sessionCount = 0;

        // === RUNTIME CACHED VALUES (not serialized) ===

        [NonSerialized] private BigDouble _currency;
        [NonSerialized] private BigDouble _totalCurrencyEarned;
        [NonSerialized] private bool _hasCachedValues = false;

        /// <summary>
        /// Get/Set currency as BigDouble
        /// </summary>
        public BigDouble Currency
        {
            get
            {
                if (!_hasCachedValues)
                    CacheValues();
                return _currency;
            }
            set
            {
                _currency = value;
                currencyString = value.ToString();
            }
        }

        /// <summary>
        /// Get/Set total earned as BigDouble
        /// </summary>
        public BigDouble TotalCurrencyEarned
        {
            get
            {
                if (!_hasCachedValues)
                    CacheValues();
                return _totalCurrencyEarned;
            }
            set
            {
                _totalCurrencyEarned = value;
                totalCurrencyEarnedString = value.ToString();
            }
        }

        /// <summary>
        /// Cache BigDouble values from strings
        /// </summary>
        private void CacheValues()
        {
            _currency = ParseBigDouble(currencyString, 0);
            _totalCurrencyEarned = ParseBigDouble(totalCurrencyEarnedString, 0);
            _hasCachedValues = true;
        }

        /// <summary>
        /// Initialize a new game state with default values
        /// </summary>
        public static GameState CreateNew()
        {
            var state = new GameState
            {
                currencyString = "0",
                totalCurrencyEarnedString = "0",
                lastSaveTime = DateTime.UtcNow.Ticks,
                sessionCount = 1,
                generators = new List<GeneratorState>(),
                unlockedGeneratorIds = new List<int> { 0 }, // First generator unlocked
                highestUnlockedTier = 0
            };

            return state;
        }

        /// <summary>
        /// Get generator state by ID, create if doesn't exist
        /// </summary>
        public GeneratorState GetOrCreateGeneratorState(int generatorId)
        {
            var existing = generators.Find(g => g.generatorId == generatorId);
            if (existing != null)
                return existing;

            var newState = new GeneratorState { generatorId = generatorId };
            generators.Add(newState);
            return newState;
        }

        /// <summary>
        /// Check if a generator is unlocked
        /// </summary>
        public bool IsGeneratorUnlocked(int generatorId)
        {
            return unlockedGeneratorIds.Contains(generatorId);
        }

        /// <summary>
        /// Unlock a generator
        /// </summary>
        public void UnlockGenerator(int generatorId, int tier)
        {
            if (!unlockedGeneratorIds.Contains(generatorId))
            {
                unlockedGeneratorIds.Add(generatorId);
                
                if (tier > highestUnlockedTier)
                    highestUnlockedTier = tier;
            }
        }

        /// <summary>
        /// Prepare state for serialization (sync all cached values to strings)
        /// </summary>
        public void PrepareForSerialization()
        {
            currencyString = _currency.ToString();
            totalCurrencyEarnedString = _totalCurrencyEarned.ToString();
            lastSaveTime = DateTime.UtcNow.Ticks;

            foreach (var gen in generators)
            {
                gen.PrepareForSerialization();
            }
        }

        /// <summary>
        /// Parse BigDouble from string with fallback
        /// </summary>
        private BigDouble ParseBigDouble(string value, double defaultValue)
        {
            if (string.IsNullOrEmpty(value))
                return defaultValue;

            try
            {
                return BigDouble.Parse(value);
            }
            catch
            {
                return defaultValue;
            }
        }
    }

    /// <summary>
    /// State data for a single generator
    /// </summary>
    [Serializable]
    public class GeneratorState
    {
        public int generatorId;
        
        /// <summary>
        /// How many of this generator the player owns
        /// </summary>
        public int quantity = 0;

        /// <summary>
        /// Is this generator currently producing? (for automation toggles)
        /// </summary>
        public bool isActive = true;

        /// <summary>
        /// Progress toward next production tick (0 to 1)
        /// </summary>
        public float productionProgress = 0f;

        /// <summary>
        /// Total production from this generator (for statistics)
        /// </summary>
        public string totalProductionString = "0";

        /// <summary>
        /// Number of times this generator has been purchased
        /// </summary>
        public int purchaseCount = 0;

        /// <summary>
        /// Last production time (for animation timing)
        /// </summary>
        public float lastProductionTime = 0f;

        // Runtime cached value
        [NonSerialized] private BigDouble _totalProduction;
        [NonSerialized] private bool _hasCached = false;

        public BigDouble TotalProduction
        {
            get
            {
                if (!_hasCached)
                {
                    try
                    {
                        _totalProduction = BigDouble.Parse(totalProductionString);
                        _hasCached = true;
                    }
                    catch
                    {
                        _totalProduction = 0;
                        _hasCached = true;
                    }
                }
                return _totalProduction;
            }
            set
            {
                _totalProduction = value;
                totalProductionString = value.ToString();
                _hasCached = true;
            }
        }

        public void PrepareForSerialization()
        {
            if (_hasCached)
                totalProductionString = _totalProduction.ToString();
        }
    }

    /// <summary>
    /// Save data wrapper for JSON serialization.
    /// Includes metadata and versioning.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        /// <summary>
        /// Save format version (for migration between versions)
        /// </summary>
        public int saveVersion = 1;

        /// <summary>
        /// When this save was created
        /// </summary>
        public string saveDate;

        /// <summary>
        /// Game version that created this save
        /// </summary>
        public string gameVersion;

        /// <summary>
        /// The actual game state
        /// </summary>
        public GameState gameState;

        /// <summary>
        /// Checksum for save validation (future: prevent cheating)
        /// </summary>
        public string checksum;

        /// <summary>
        /// Create a new save data from current game state
        /// </summary>
        public static SaveData CreateFromGameState(GameState state, string gameVersion)
        {
            state.PrepareForSerialization();

            var saveData = new SaveData
            {
                saveVersion = 1,
                saveDate = DateTime.UtcNow.ToString("o"), // ISO 8601 format
                gameVersion = gameVersion,
                gameState = state,
                checksum = "" // TODO: Implement checksum
            };

            return saveData;
        }

        /// <summary>
        /// Validate this save data
        /// </summary>
        public bool Validate(out string errorMessage)
        {
            errorMessage = "";

            if (gameState == null)
            {
                errorMessage = "Game state is null";
                return false;
            }

            // Version compatibility check
            if (saveVersion > 1)
            {
                errorMessage = $"Save version {saveVersion} is newer than supported version 1";
                return false;
            }

            // Basic integrity checks
            try
            {
                var currency = gameState.Currency;
                if (currency < 0)
                {
                    errorMessage = "Invalid currency value (negative)";
                    return false;
                }
            }
            catch (Exception e)
            {
                errorMessage = $"Error validating save data: {e.Message}";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Migrate old save format to current version
        /// </summary>
        public void MigrateIfNeeded()
        {
            // Future: Handle migration between save versions
            // Example: if (saveVersion == 0) { /* migrate to v1 */ }
        }
    }

    /// <summary>
    /// Metadata about a save file (for save slot UI)
    /// </summary>
    [Serializable]
    public class SaveMetadata
    {
        public int slotIndex;
        public string saveDate;
        public string gameVersion;
        public double totalPlaytime;
        public string currencyAmount;
        public int highestTier;
        
        public static SaveMetadata CreateFromSaveData(SaveData saveData, int slotIndex)
        {
            return new SaveMetadata
            {
                slotIndex = slotIndex,
                saveDate = saveData.saveDate,
                gameVersion = saveData.gameVersion,
                totalPlaytime = saveData.gameState.totalPlaytime,
                currencyAmount = saveData.gameState.currencyString,
                highestTier = saveData.gameState.highestUnlockedTier
            };
        }
    }
}