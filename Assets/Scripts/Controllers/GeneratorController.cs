using UnityEngine;
using BreakInfinity;
using IdleGame.Core;
using IdleGame.Data;

namespace IdleGame.Controllers
{
    /// <summary>
    /// Controller for individual generator logic.
    /// Handles purchase attempts, state queries, and cost calculations.
    /// Acts as intermediary between UI and EconomyManager.
    /// </summary>
    public class GeneratorController
    {
        private readonly int _generatorId;
        private readonly GeneratorData _data;
        private readonly EconomyManager _economyManager;

        // Cached references for performance
        private GeneratorState _state;
        private bool _isUnlocked;

        // === PROPERTIES ===

        public int GeneratorId => _generatorId;
        public GeneratorData Data => _data;
        public GeneratorState State => _state;
        public bool IsUnlocked => _isUnlocked;

        // === CONSTRUCTOR ===

        public GeneratorController(int generatorId, GeneratorData data)
        {
            _generatorId = generatorId;
            _data = data;
            _economyManager = EconomyManager.Instance;

            RefreshState();

            // Subscribe to events
            GameEventSystem.Instance.OnGeneratorQuantityChanged += OnGeneratorQuantityChanged;
            GameEventSystem.Instance.OnGeneratorUnlocked += OnGeneratorUnlocked;
        }

        ~GeneratorController()
        {
            // Unsubscribe from events
            if (GameEventSystem.Instance != null)
            {
                GameEventSystem.Instance.OnGeneratorQuantityChanged -= OnGeneratorQuantityChanged;
                GameEventSystem.Instance.OnGeneratorUnlocked -= OnGeneratorUnlocked;
            }
        }

        // === PUBLIC API ===

        /// <summary>
        /// Attempt to purchase this generator
        /// </summary>
        public bool TryPurchase(int amount = 1)
        {
            return _economyManager.TryPurchaseGenerator(_generatorId, amount);
        }

        /// <summary>
        /// Attempt to purchase the maximum affordable amount
        /// </summary>
        public bool TryPurchaseMax()
        {
            int maxAffordable = GetMaxAffordableAmount();
            
            if (maxAffordable <= 0)
                return false;

            return _economyManager.TryPurchaseGenerator(_generatorId, maxAffordable);
        }

        /// <summary>
        /// Attempt to unlock this generator
        /// </summary>
        public bool TryUnlock()
        {
            return _economyManager.TryUnlockGenerator(_generatorId);
        }

        /// <summary>
        /// Check if player can afford to purchase (any amount)
        /// </summary>
        public bool CanAfford()
        {
            return _economyManager.CanAfford(GetNextCost());
        }

        /// <summary>
        /// Check if player can afford specific amount
        /// </summary>
        public bool CanAfford(int amount)
        {
            return _economyManager.CanAfford(GetCost(amount));
        }

        /// <summary>
        /// Check if player can afford to unlock
        /// </summary>
        public bool CanAffordUnlock()
        {
            if (_isUnlocked)
                return true;

            if (!_data.requiresUnlock)
                return true;

            return _economyManager.CanAfford(_data.UnlockCost);
        }

        /// <summary>
        /// Toggle generator active state
        /// </summary>
        public void ToggleActive()
        {
            RefreshState();
            _state.isActive = !_state.isActive;
            Debug.Log($"[GeneratorController] Generator {_generatorId} {(_state.isActive ? "activated" : "deactivated")}");
        }

        // === COST QUERIES ===

        /// <summary>
        /// Get cost for next purchase
        /// </summary>
        public BigDouble GetNextCost()
        {
            return _economyManager.GetGeneratorCost(_generatorId, 1);
        }

        /// <summary>
        /// Get cost for purchasing specific amount
        /// </summary>
        public BigDouble GetCost(int amount)
        {
            return _economyManager.GetGeneratorCost(_generatorId, amount);
        }

        /// <summary>
        /// Get unlock cost
        /// </summary>
        public BigDouble GetUnlockCost()
        {
            return _data.UnlockCost;
        }

        /// <summary>
        /// Get maximum affordable amount with current currency
        /// </summary>
        public int GetMaxAffordableAmount()
        {
            return _economyManager.GetMaxAffordableAmount(_generatorId);
        }

        // === PRODUCTION QUERIES ===

        /// <summary>
        /// Get current production rate per second
        /// </summary>
        public BigDouble GetProductionRate()
        {
            return _economyManager.GetGeneratorProductionRate(_generatorId);
        }

        /// <summary>
        /// Get production rate after purchasing additional amount
        /// </summary>
        public BigDouble GetProductionRateAfterPurchase(int additionalAmount)
        {
            RefreshState();
            
            int futureQuantity = _state.quantity + additionalAmount;
            
            return BalancingFormulas.CalculateProduction(
                _data.BaseProduction,
                futureQuantity,
                _data.tier
            );
        }

        /// <summary>
        /// Get production increase from purchasing amount
        /// </summary>
        public BigDouble GetProductionIncrease(int amount)
        {
            BigDouble currentProduction = GetProductionRate();
            BigDouble futureProduction = GetProductionRateAfterPurchase(amount);
            
            return futureProduction - currentProduction;
        }

        // === STATE QUERIES ===

        /// <summary>
        /// Get current quantity owned
        /// </summary>
        public int GetQuantity()
        {
            RefreshState();
            return _state.quantity;
        }

        /// <summary>
        /// Get production progress (0 to 1)
        /// </summary>
        public float GetProductionProgress()
        {
            RefreshState();
            return _state.productionProgress;
        }

        /// <summary>
        /// Get total production all-time
        /// </summary>
        public BigDouble GetTotalProduction()
        {
            RefreshState();
            return _state.TotalProduction;
        }

        /// <summary>
        /// Is this generator currently producing?
        /// </summary>
        public bool IsProducing()
        {
            RefreshState();
            return _state.quantity > 0 && _state.isActive;
        }

        /// <summary>
        /// Check if player should see this generator (even if locked)
        /// </summary>
        public bool ShouldBeVisible()
        {
            if (_isUnlocked)
                return true;

            // Show if player has reached visibility threshold
            return BalancingFormulas.ShouldShowLockedGenerator(
                _data.tier,
                _economyManager.Currency
            );
        }

        // === MILESTONE QUERIES ===

        /// <summary>
        /// Get next milestone quantity
        /// </summary>
        public int GetNextMilestone()
        {
            return _economyManager.GetNextMilestone(_generatorId);
        }

        /// <summary>
        /// Get current milestone multiplier
        /// </summary>
        public double GetCurrentMilestoneMultiplier()
        {
            RefreshState();
            return BalancingFormulas.CalculateMilestoneMultiplier(_state.quantity);
        }

        /// <summary>
        /// Get progress to next milestone (0 to 1)
        /// </summary>
        public float GetMilestoneProgress()
        {
            RefreshState();
            int nextMilestone = GetNextMilestone();
            
            if (nextMilestone == -1)
                return 1f; // All milestones reached

            // Find previous milestone
            int previousMilestone = 0;
            int[] milestones = { 10, 25, 50, 100, 200, 400, 800 };
            
            foreach (int milestone in milestones)
            {
                if (milestone >= nextMilestone)
                    break;
                
                if (_state.quantity >= milestone)
                    previousMilestone = milestone;
            }

            if (previousMilestone == 0 && nextMilestone > 0)
            {
                // First milestone
                return (float)_state.quantity / nextMilestone;
            }

            int range = nextMilestone - previousMilestone;
            int progress = _state.quantity - previousMilestone;
            
            return Mathf.Clamp01((float)progress / range);
        }

        // === EFFICIENCY METRICS ===

        /// <summary>
        /// Get currency per second per unit cost (efficiency metric)
        /// </summary>
        public BigDouble GetEfficiency()
        {
            BigDouble productionRate = GetProductionRate();
            BigDouble cost = GetNextCost();

            if (cost <= 0)
                return 0;

            return productionRate / cost;
        }

        /// <summary>
        /// Get time to afford next purchase (in seconds)
        /// </summary>
        public double GetTimeToAfford()
        {
            BigDouble currentCurrency = _economyManager.Currency;
            BigDouble cost = GetNextCost();
            BigDouble productionRate = _economyManager.GetTotalProductionRate();

            return BalancingFormulas.CalculateTimeToAfford(currentCurrency, cost, productionRate);
        }

        // === STATE MANAGEMENT ===

        /// <summary>
        /// Refresh cached state from economy manager
        /// </summary>
        public void RefreshState()
        {
            _state = _economyManager.GetGeneratorState(_generatorId);
            _isUnlocked = _economyManager.GameState.IsGeneratorUnlocked(_generatorId);
        }

        // === EVENT HANDLERS ===

        private void OnGeneratorQuantityChanged(int generatorId, int newQuantity)
        {
            if (generatorId == _generatorId)
            {
                RefreshState();
            }
        }

        private void OnGeneratorUnlocked(int generatorId)
        {
            if (generatorId == _generatorId)
            {
                _isUnlocked = true;
            }
        }

        // === UTILITY ===

        /// <summary>
        /// Get a formatted info string for debugging
        /// </summary>
        public string GetDebugInfo()
        {
            RefreshState();

            return $"Generator {_generatorId}: {_data.generatorName}\n" +
                   $"Owned: {_state.quantity}\n" +
                   $"Production: {BigNumberFormatter.FormatRate(GetProductionRate())}\n" +
                   $"Next Cost: {BigNumberFormatter.Format(GetNextCost())}\n" +
                   $"Efficiency: {BigNumberFormatter.Format(GetEfficiency())}\n" +
                   $"Next Milestone: {GetNextMilestone()}\n" +
                   $"Unlocked: {_isUnlocked}";
        }
    }
}
