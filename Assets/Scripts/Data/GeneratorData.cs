using UnityEngine;
using BreakInfinity;
using System;

namespace IdleGame.Data
{
    /// <summary>
    /// ScriptableObject definition for generator configuration.
    /// This is the single source of truth for all generator properties.
    /// Create instances via: Assets > Create > Idle Game > Generator Data
    /// </summary>
    [CreateAssetMenu(fileName = "Generator_", menuName = "Idle Game/Generator Data", order = 1)]
    public class GeneratorData : ScriptableObject
    {
        [Header("Identification")]
        [Tooltip("Unique identifier for this generator. Must match array index in GameDatabase.")]
        public int generatorId;

        [Tooltip("Display name shown in UI")]
        public string generatorName = "New Generator";

        [Tooltip("Short description of what this generator does")]
        [TextArea(2, 4)]
        public string description = "Produces resources automatically.";

        [Header("Tier Configuration")]
        [Tooltip("Tier level (0 = base currency, 1+ = higher tiers)")]
        [Range(0, 20)]
        public int tier = 0;

        [Tooltip("Which currency/resource does this generator produce? (-1 = base currency, 0+ = generator ID)")]
        public int producesResourceId = -1; // -1 means produces base currency

        [Header("Cost Configuration")]
        [Tooltip("Initial purchase cost (use scientific notation for large numbers)")]
        public string baseCostString = "10";

        [Tooltip("Does this generator require unlocking?")]
        public bool requiresUnlock = false;

        [Tooltip("Currency amount needed to unlock (if requiresUnlock is true)")]
        public string unlockCostString = "0";

        [Header("Production Configuration")]
        [Tooltip("Base production per second per unit owned")]
        public string baseProductionString = "1";

        [Tooltip("Production interval in seconds (lower = more frequent ticks)")]
        [Range(0.1f, 10f)]
        public float productionInterval = 1f;

        [Header("Visual Configuration")]
        [Tooltip("Icon sprite for this generator")]
        public Sprite icon;

        [Tooltip("Primary color for UI elements")]
        public Color primaryColor = Color.white;

        [Tooltip("Secondary/accent color")]
        public Color accentColor = Color.cyan;

        [Tooltip("Prefab for generator UI element (optional, will use default if null)")]
        public GameObject customUIPrefab;

        [Header("Animation Settings")]
        [Tooltip("Enable production animations")]
        public bool enableProductionAnimation = true;

        [Tooltip("Enable purchase animations")]
        public bool enablePurchaseAnimation = true;

        [Header("Advanced Settings")]
        [Tooltip("Custom cost scaling multiplier (overrides default if > 0)")]
        public double customCostScaling = 0;

        [Tooltip("Custom production multiplier applied to all production")]
        public double customProductionMultiplier = 1.0;

        [Tooltip("Does this generator produce continuously or in batches?")]
        public ProductionMode productionMode = ProductionMode.Continuous;

        [Tooltip("Is this generator automated from the start?")]
        public bool automatedByDefault = false;

        // === RUNTIME CACHED VALUES ===
        // These are parsed once and cached to avoid repeated string parsing
        
        [NonSerialized] private BigDouble _cachedBaseCost;
        [NonSerialized] private BigDouble _cachedUnlockCost;
        [NonSerialized] private BigDouble _cachedBaseProduction;
        [NonSerialized] private bool _hasCachedValues = false;

        /// <summary>
        /// Get base cost as BigDouble (cached after first access)
        /// </summary>
        public BigDouble BaseCost
        {
            get
            {
                if (!_hasCachedValues)
                    CacheValues();
                return _cachedBaseCost;
            }
        }

        /// <summary>
        /// Get unlock cost as BigDouble (cached after first access)
        /// </summary>
        public BigDouble UnlockCost
        {
            get
            {
                if (!_hasCachedValues)
                    CacheValues();
                return _cachedUnlockCost;
            }
        }

        /// <summary>
        /// Get base production as BigDouble (cached after first access)
        /// </summary>
        public BigDouble BaseProduction
        {
            get
            {
                if (!_hasCachedValues)
                    CacheValues();
                return _cachedBaseProduction;
            }
        }

        /// <summary>
        /// Parse and cache all BigDouble values from strings.
        /// Called automatically on first access.
        /// </summary>
        private void CacheValues()
        {
            try
            {
                _cachedBaseCost = ParseBigDouble(baseCostString, 10);
                _cachedUnlockCost = ParseBigDouble(unlockCostString, 0);
                _cachedBaseProduction = ParseBigDouble(baseProductionString, 1);
                _hasCachedValues = true;
            }
            catch (Exception e)
            {
                Debug.LogError($"Error parsing values for {generatorName}: {e.Message}", this);
                // Set safe defaults
                _cachedBaseCost = 10;
                _cachedUnlockCost = 0;
                _cachedBaseProduction = 1;
                _hasCachedValues = true;
            }
        }

        /// <summary>
        /// Parse a string to BigDouble, supporting scientific notation.
        /// </summary>
        private BigDouble ParseBigDouble(string value, double defaultValue)
        {
            if (string.IsNullOrWhiteSpace(value))
                return defaultValue;

            value = value.Trim();

            try
            {
                // Try parsing as BigDouble
                return BigDouble.Parse(value);
            }
            catch
            {
                // If parsing fails, try as regular double
                if (double.TryParse(value, out double doubleResult))
                    return doubleResult;
            }

            Debug.LogWarning($"Could not parse '{value}' as BigDouble, using default: {defaultValue}");
            return defaultValue;
        }

        /// <summary>
        /// Force recache of values (useful when editing in inspector)
        /// </summary>
        public void RecacheValues()
        {
            _hasCachedValues = false;
            CacheValues();
        }

        /// <summary>
        /// Validate this generator data for common configuration errors.
        /// Called in editor and on game start.
        /// </summary>
        public bool Validate(out string errorMessage)
        {
            errorMessage = "";

            // Check for valid ID
            if (generatorId < 0)
            {
                errorMessage = "Generator ID must be >= 0";
                return false;
            }

            // Check for valid tier
            if (tier < 0)
            {
                errorMessage = "Tier must be >= 0";
                return false;
            }

            // Check for valid production target
            if (tier > 0 && producesResourceId == -1)
            {
                errorMessage = "Higher tier generators must specify what they produce (producesResourceId)";
                return false;
            }

            // Check for circular production
            if (producesResourceId == generatorId)
            {
                errorMessage = "Generator cannot produce itself";
                return false;
            }

            // Validate cost values
            try
            {
                if (BaseCost <= 0)
                {
                    errorMessage = "Base cost must be > 0";
                    return false;
                }

                if (requiresUnlock && UnlockCost <= 0)
                {
                    errorMessage = "Unlock cost must be > 0 when unlock is required";
                    return false;
                }

                if (BaseProduction <= 0)
                {
                    errorMessage = "Base production must be > 0";
                    return false;
                }
            }
            catch (Exception e)
            {
                errorMessage = $"Error validating values: {e.Message}";
                return false;
            }

            // Check for valid production interval
            if (productionInterval <= 0)
            {
                errorMessage = "Production interval must be > 0";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Get a summary string for debugging
        /// </summary>
        public string GetDebugInfo()
        {
            return $"[{generatorId}] {generatorName} (Tier {tier})\n" +
                   $"Cost: {Core.BigNumberFormatter.Format(BaseCost)}\n" +
                   $"Production: {Core.BigNumberFormatter.FormatRate(BaseProduction)}\n" +
                   $"Produces: {(producesResourceId == -1 ? "Base Currency" : $"Generator {producesResourceId}")}";
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor validation - called when values change in inspector
        /// </summary>
        private void OnValidate()
        {
            // Force recache when values change
            _hasCachedValues = false;

            // Auto-set unlock cost based on tier if not manually set
            if (requiresUnlock && unlockCostString == "0" && tier > 0)
            {
                unlockCostString = Mathf.Pow(10, tier + 1).ToString("F0");
            }

            // Auto-set production target for higher tiers
            if (tier > 0 && producesResourceId == -1)
            {
                producesResourceId = tier - 1;
            }

            // Validate and log errors
            if (!Validate(out string error))
            {
                Debug.LogWarning($"Validation error in {name}: {error}", this);
            }
        }
#endif
    }

    /// <summary>
    /// Production modes for generators
    /// </summary>
    public enum ProductionMode
    {
        /// <summary>
        /// Produces every tick based on production interval
        /// </summary>
        Continuous,

        /// <summary>
        /// Produces in larger batches at longer intervals
        /// (Useful for visual variety)
        /// </summary>
        Batch
    }
}