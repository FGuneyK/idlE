using UnityEngine;
using BreakInfinity;
using System.Collections.Generic;
using IdleGame.Data;

namespace IdleGame.Core
{
    /// <summary>
    /// Economy Manager - Single Source of Truth for all currency and generator state.
    /// Handles all game economy operations: purchases, production, unlocks.
    /// This is the ONLY class that modifies GameState directly.
    /// Thread-safe for offline progress calculations.
    /// </summary>
    public class EconomyManager : ITickable
    {
        private static EconomyManager _instance;
        public static EconomyManager Instance
        {
            get
            {
                if (_instance == null)
                    _instance = new EconomyManager();
                return _instance;
            }
        }

        // === STATE ===
        
        private GameState _gameState;
        private Dictionary<int, GeneratorData> _generatorDataMap;
        private bool _isInitialized = false;

        // === PRODUCTION TRACKING ===
        
        private readonly Dictionary<int, float> _productionTimers = new Dictionary<int, float>();

        // === PROPERTIES ===

        public GameState GameState => _gameState;
        public BigDouble Currency => _gameState?.Currency ?? 0;
        public bool IsInitialized => _isInitialized;

        // === INITIALIZATION ===

        public void Initialize(GameState gameState, GeneratorData[] generatorDataArray)
        {
            if (_isInitialized)
            {
                Debug.LogWarning("[EconomyManager] Already initialized");
                return;
            }

            _gameState = gameState;
            
            // Build generator data lookup map
            _generatorDataMap = new Dictionary<int, GeneratorData>();
            foreach (var data in generatorDataArray)
            {
                if (data != null)
                {
                    _generatorDataMap[data.generatorId] = data;
                    
                    // Ensure generator state exists
                    _gameState.GetOrCreateGeneratorState(data.generatorId);
                    
                    // Initialize production timers
                    _productionTimers[data.generatorId] = 0f;
                }
            }

            // Register for ticking
            TickManager.Instance.RegisterTickable(this);

            _isInitialized = true;
            Debug.Log($"[EconomyManager] Initialized with {_generatorDataMap.Count} generators");
        }

        public void Shutdown()
        {
            if (!_isInitialized)
                return;

            TickManager.Instance.UnregisterTickable(this);
            _productionTimers.Clear();
            _isInitialized = false;
        }

        // === TICK UPDATE ===

        public void OnTick(float deltaTime)
        {
            if (!_isInitialized)
                return;

            // Update production for all owned generators
            foreach (var kvp in _generatorDataMap)
            {
                int generatorId = kvp.Key;
                GeneratorData data = kvp.Value;
                GeneratorState state = _gameState.GetOrCreateGeneratorState(generatorId);

                if (state.quantity > 0 && state.isActive)
                {
                    UpdateProduction(generatorId, data, state, deltaTime);
                }
            }
        }

        // === PRODUCTION LOGIC ===

        private void UpdateProduction(int generatorId, GeneratorData data, GeneratorState state, float deltaTime)
        {
            // Accumulate time
            _productionTimers[generatorId] += deltaTime;

            // Check if production interval reached
            if (_productionTimers[generatorId] >= data.productionInterval)
            {
                // Calculate production amount
                BigDouble productionAmount = CalculateProductionAmount(data, state, _productionTimers[generatorId]);

                // Apply production
                ApplyProduction(generatorId, data.producesResourceId, productionAmount);

                // Reset timer (keep overflow for accuracy)
                _productionTimers[generatorId] -= data.productionInterval;

                // Update state
                state.lastProductionTime = Time.time;
                state.TotalProduction += productionAmount;

                // Visual feedback (batched)
                EventBatcher.Instance.BatchProduction(generatorId, productionAmount);
            }

            // Update progress (for UI progress bars)
            state.productionProgress = Mathf.Clamp01(_productionTimers[generatorId] / data.productionInterval);
        }

        private BigDouble CalculateProductionAmount(GeneratorData data, GeneratorState state, float elapsedTime)
        {
            // Base production per second
            BigDouble baseProduction = data.BaseProduction;

            // Multiply by quantity owned
            BigDouble totalProduction = BalancingFormulas.CalculateProduction(baseProduction, state.quantity, data.tier);

            // Apply custom multiplier
            if (data.customProductionMultiplier != 1.0)
                totalProduction *= data.customProductionMultiplier;

            // Scale by elapsed time
            totalProduction *= (elapsedTime / data.productionInterval);

            return totalProduction;
        }

        private void ApplyProduction(int producerGeneratorId, int targetResourceId, BigDouble amount)
        {
            if (targetResourceId == -1)
            {
                // Produces base currency
                AddCurrency(amount);
            }
            else
            {
                // Produces another generator's resource (tiered production)
                // In a tiered system, this would add to the target generator's "output buffer"
                // For now, convert to currency via the target generator's value
                var targetData = GetGeneratorData(targetResourceId);
                if (targetData != null)
                {
                    // Each unit produced is worth the cost of the target generator
                    BigDouble currencyValue = amount * targetData.BaseCost;
                    AddCurrency(currencyValue);
                }
            }
        }

        // === CURRENCY OPERATIONS ===

        public void AddCurrency(BigDouble amount)
        {
            if (amount <= 0)
                return;

            _gameState.Currency += amount;
            _gameState.TotalCurrencyEarned += amount;

            GameEventSystem.Instance.RaiseCurrencyChanged(_gameState.Currency);
        }

        public bool SpendCurrency(BigDouble amount)
        {
            if (amount <= 0)
                return false;

            if (_gameState.Currency < amount)
                return false;

            _gameState.Currency -= amount;
            GameEventSystem.Instance.RaiseCurrencyChanged(_gameState.Currency);
            return true;
        }

        public bool CanAfford(BigDouble cost)
        {
            return _gameState.Currency >= cost;
        }

        // === GENERATOR PURCHASE ===

        public bool TryPurchaseGenerator(int generatorId, int amount = 1)
        {
            if (!_isInitialized)
            {
                Debug.LogError("[EconomyManager] Not initialized");
                return false;
            }

            var data = GetGeneratorData(generatorId);
            if (data == null)
            {
                Debug.LogError($"[EconomyManager] Generator {generatorId} not found");
                return false;
            }

            var state = _gameState.GetOrCreateGeneratorState(generatorId);

            // Check if unlocked
            if (!_gameState.IsGeneratorUnlocked(generatorId))
            {
                Debug.LogWarning($"[EconomyManager] Generator {generatorId} is locked");
                return false;
            }

            // Calculate cost
            BigDouble cost = BalancingFormulas.CalculateBulkCost(data.BaseCost, state.quantity, data.tier, amount);

            // Check affordability
            if (!CanAfford(cost))
            {
                Debug.Log($"[EconomyManager] Cannot afford generator {generatorId}. Need {BigNumberFormatter.Format(cost)}, have {BigNumberFormatter.Format(_gameState.Currency)}");
                return false;
            }

            // Execute purchase
            SpendCurrency(cost);
            state.quantity += amount;
            state.purchaseCount++;
            _gameState.totalPurchases++;

            // Events
            GameEventSystem.Instance.RaiseGeneratorQuantityChanged(generatorId, state.quantity);
            GameEventSystem.Instance.RaiseGeneratorPurchased(generatorId);
            UIEventSystem.Instance.RaisePurchaseAnimationRequested(generatorId);

            // Analytics
            AnalyticsEventSystem.Instance.TrackGeneratorPurchase(generatorId, amount, cost);

            Debug.Log($"[EconomyManager] Purchased {amount}x Generator {generatorId} for {BigNumberFormatter.Format(cost)}. New total: {state.quantity}");
            return true;
        }

        public int GetMaxAffordableAmount(int generatorId)
        {
            var data = GetGeneratorData(generatorId);
            if (data == null)
                return 0;

            var state = _gameState.GetOrCreateGeneratorState(generatorId);

            return BalancingFormulas.CalculateAffordableAmount(
                data.BaseCost,
                state.quantity,
                data.tier,
                _gameState.Currency
            );
        }

        // === GENERATOR UNLOCK ===

        public bool TryUnlockGenerator(int generatorId)
        {
            if (_gameState.IsGeneratorUnlocked(generatorId))
                return true; // Already unlocked

            var data = GetGeneratorData(generatorId);
            if (data == null)
                return false;

            if (!data.requiresUnlock)
            {
                // No unlock cost, just unlock it
                _gameState.UnlockGenerator(generatorId, data.tier);
                GameEventSystem.Instance.RaiseGeneratorUnlocked(generatorId);
                return true;
            }

            // Check unlock cost
            if (!CanAfford(data.UnlockCost))
                return false;

            // Execute unlock
            SpendCurrency(data.UnlockCost);
            _gameState.UnlockGenerator(generatorId, data.tier);
            GameEventSystem.Instance.RaiseGeneratorUnlocked(generatorId);

            Debug.Log($"[EconomyManager] Unlocked generator {generatorId} for {BigNumberFormatter.Format(data.UnlockCost)}");
            return true;
        }

        // === GENERATOR QUERIES ===

        public GeneratorData GetGeneratorData(int generatorId)
        {
            _generatorDataMap.TryGetValue(generatorId, out var data);
            return data;
        }

        public GeneratorState GetGeneratorState(int generatorId)
        {
            return _gameState?.GetOrCreateGeneratorState(generatorId);
        }

        public int GetGeneratorQuantity(int generatorId)
        {
            var state = GetGeneratorState(generatorId);
            return state?.quantity ?? 0;
        }

        public BigDouble GetGeneratorCost(int generatorId, int amount = 1)
        {
            var data = GetGeneratorData(generatorId);
            if (data == null)
                return BigDouble.PositiveInfinity;

            var state = GetGeneratorState(generatorId);
            
            if (amount == 1)
                return BalancingFormulas.CalculateCost(data.BaseCost, state.quantity, data.tier);
            else
                return BalancingFormulas.CalculateBulkCost(data.BaseCost, state.quantity, data.tier, amount);
        }

        public BigDouble GetGeneratorProductionRate(int generatorId)
        {
            var data = GetGeneratorData(generatorId);
            if (data == null)
                return 0;

            var state = GetGeneratorState(generatorId);
            if (state.quantity == 0)
                return 0;

            return BalancingFormulas.CalculateProduction(data.BaseProduction, state.quantity, data.tier);
        }

        public BigDouble GetTotalProductionRate()
        {
            BigDouble total = 0;

            foreach (var kvp in _generatorDataMap)
            {
                // Only count generators that produce base currency
                if (kvp.Value.producesResourceId == -1)
                {
                    total += GetGeneratorProductionRate(kvp.Key);
                }
            }

            return total;
        }

        public int GetNextMilestone(int generatorId)
        {
            var state = GetGeneratorState(generatorId);
            return BalancingFormulas.GetNextMilestone(state.quantity);
        }

        // === OFFLINE PROGRESS ===

        /// <summary>
        /// Calculate and apply production for offline time.
        /// Called by OfflineProgressCalculator.
        /// </summary>
        public void ApplyOfflineProduction(int generatorId, BigDouble amount)
        {
            var data = GetGeneratorData(generatorId);
            if (data == null)
                return;

            var state = GetGeneratorState(generatorId);
            state.TotalProduction += amount;

            ApplyProduction(generatorId, data.producesResourceId, amount);
        }

        // === RESET ===

        public void ResetEconomy()
        {
            _productionTimers.Clear();
            _gameState = GameState.CreateNew();
            
            // Re-initialize production timers
            foreach (var kvp in _generatorDataMap)
            {
                _productionTimers[kvp.Key] = 0f;
            }

            GameEventSystem.Instance.RaiseCurrencyChanged(_gameState.Currency);
            Debug.Log("[EconomyManager] Economy reset");
        }

        // === DIAGNOSTICS ===

        public string GetEconomyReport()
        {
            var report = "=== ECONOMY REPORT ===\n";
            report += $"Currency: {BigNumberFormatter.Format(_gameState.Currency)}\n";
            report += $"Total Earned: {BigNumberFormatter.Format(_gameState.TotalCurrencyEarned)}\n";
            report += $"Production Rate: {BigNumberFormatter.FormatRate(GetTotalProductionRate())}\n";
            report += $"Total Purchases: {_gameState.totalPurchases}\n";
            report += $"Unlocked Generators: {_gameState.unlockedGeneratorIds.Count}\n\n";

            report += "=== GENERATORS ===\n";
            foreach (var kvp in _generatorDataMap)
            {
                var data = kvp.Value;
                var state = GetGeneratorState(kvp.Key);
                
                if (state.quantity > 0)
                {
                    report += $"[{data.generatorId}] {data.generatorName}: {state.quantity} owned\n";
                    report += $"  Production: {BigNumberFormatter.FormatRate(GetGeneratorProductionRate(kvp.Key))}\n";
                    report += $"  Next Cost: {BigNumberFormatter.Format(GetGeneratorCost(kvp.Key))}\n";
                }
            }

            return report;
        }

#if UNITY_EDITOR
        public void DebugAddCurrency(string amount)
        {
            try
            {
                BigDouble value = BigDouble.Parse(amount);
                AddCurrency(value);
                Debug.Log($"[Debug] Added {amount} currency");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[Debug] Failed to parse currency amount '{amount}': {e.Message}");
            }
        }

        public void DebugUnlockAll()
        {
            foreach (var kvp in _generatorDataMap)
            {
                if (!_gameState.IsGeneratorUnlocked(kvp.Key))
                {
                    _gameState.UnlockGenerator(kvp.Key, kvp.Value.tier);
                }
            }
            Debug.Log("[Debug] Unlocked all generators");
        }
#endif
    }
}