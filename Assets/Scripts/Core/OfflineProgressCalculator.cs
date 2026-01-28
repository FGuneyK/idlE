using UnityEngine;
using BreakInfinity;
using System;
using System.Collections.Generic;
using IdleGame.Data;

namespace IdleGame.Core
{
    /// <summary>
    /// Calculates offline progress when player returns after being away.
    /// Uses intelligent simulation to handle offline time efficiently.
    /// Caps offline earnings to prevent exploits while remaining player-friendly.
    /// </summary>
    public class OfflineProgressCalculator
    {
        private static OfflineProgressCalculator _instance;
        public static OfflineProgressCalculator Instance
        {
            get
            {
                if (_instance == null)
                    _instance = new OfflineProgressCalculator();
                return _instance;
            }
        }

        // === CONFIGURATION ===

        /// <summary>
        /// Maximum offline time to grant full earnings (4 hours)
        /// </summary>
        private const double MAX_OFFLINE_EARNINGS_TIME = 4 * 3600;

        /// <summary>
        /// Maximum total offline time to calculate (24 hours)
        /// Beyond this, player gets capped earnings
        /// </summary>
        private const double MAX_OFFLINE_TIME = 24 * 3600;

        /// <summary>
        /// Offline earnings multiplier (typically 0.5 to 1.0)
        /// 0.5 = player gets 50% of what they would have earned while active
        /// </summary>
        private const double OFFLINE_EARNINGS_MULTIPLIER = 0.75;

        /// <summary>
        /// Simulation tick interval in seconds
        /// Larger = faster calculation, but less accurate
        /// </summary>
        private const double SIMULATION_TICK_INTERVAL = 60.0; // 1 minute

        // === OFFLINE PROGRESS CALCULATION ===

        /// <summary>
        /// Calculate and apply offline progress.
        /// Returns OfflineProgressReport for display to player.
        /// </summary>
        public OfflineProgressReport CalculateOfflineProgress(GameState gameState, GeneratorData[] generatorData)
        {
            var report = new OfflineProgressReport();

            // Calculate offline duration
            DateTime lastSaveTime = new DateTime(gameState.lastSaveTime);
            DateTime currentTime = DateTime.UtcNow;
            TimeSpan offlineDuration = currentTime - lastSaveTime;

            double offlineSeconds = offlineDuration.TotalSeconds;

            // Validate offline time (prevent clock exploits)
            if (offlineSeconds < 0)
            {
                Debug.LogWarning("[OfflineProgress] Negative offline time detected (clock changed). Ignoring.");
                report.offlineTime = 0;
                return report;
            }

            if (offlineSeconds < 5) // Less than 5 seconds, no offline progress
            {
                report.offlineTime = 0;
                return report;
            }

            // Cap offline time
            double cappedOfflineTime = Math.Min(offlineSeconds, MAX_OFFLINE_TIME);
            bool wasCapped = offlineSeconds > MAX_OFFLINE_TIME;

            report.offlineTime = cappedOfflineTime;
            report.realOfflineTime = offlineSeconds;
            report.wasCapped = wasCapped;

            Debug.Log($"[OfflineProgress] Offline for {FormatDuration(offlineSeconds)}. " +
                     $"Calculating earnings for {FormatDuration(cappedOfflineTime)}");

            // Calculate earnings
            CalculateOfflineEarnings(gameState, generatorData, cappedOfflineTime, report);

            // Update game state
            gameState.totalOfflineTime += cappedOfflineTime;

            // Raise event
            GameEventSystem.Instance.RaiseOfflineProgressCalculated(cappedOfflineTime);

            // Analytics
            AnalyticsEventSystem.Instance.TrackSessionStart(cappedOfflineTime);

            return report;
        }

        // === EARNINGS CALCULATION ===

        private void CalculateOfflineEarnings(GameState gameState, GeneratorData[] generatorData, 
            double offlineSeconds, OfflineProgressReport report)
        {
            // Apply earnings multiplier
            double effectiveTime = offlineSeconds * OFFLINE_EARNINGS_MULTIPLIER;

            // Cap earnings time
            if (effectiveTime > MAX_OFFLINE_EARNINGS_TIME)
            {
                effectiveTime = MAX_OFFLINE_EARNINGS_TIME;
                report.earningsWereCapped = true;
            }

            // Build generator lookup
            var dataLookup = new Dictionary<int, GeneratorData>();
            foreach (var data in generatorData)
            {
                if (data != null)
                    dataLookup[data.generatorId] = data;
            }

            // Simulate production for each generator
            foreach (var generatorState in gameState.generators)
            {
                if (generatorState.quantity == 0 || !generatorState.isActive)
                    continue;

                if (!dataLookup.TryGetValue(generatorState.generatorId, out var data))
                    continue;

                // Calculate production
                BigDouble productionPerSecond = BalancingFormulas.CalculateProduction(
                    data.BaseProduction,
                    generatorState.quantity,
                    data.tier
                );

                // Apply custom multipliers
                if (data.customProductionMultiplier != 1.0)
                    productionPerSecond *= data.customProductionMultiplier;

                // Total production for offline period
                BigDouble totalProduction = productionPerSecond * effectiveTime;

                // Apply production to game state
                if (data.producesResourceId == -1)
                {
                    // Produces base currency
                    gameState.Currency += totalProduction;
                    gameState.TotalCurrencyEarned += totalProduction;
                    report.currencyEarned += totalProduction;
                }
                else
                {
                    // Produces another generator's resource
                    // For simplicity, convert to currency value
                    if (dataLookup.TryGetValue(data.producesResourceId, out var targetData))
                    {
                        BigDouble currencyValue = totalProduction * targetData.BaseCost;
                        gameState.Currency += currencyValue;
                        gameState.TotalCurrencyEarned += currencyValue;
                        report.currencyEarned += currencyValue;
                    }
                }

                // Track per-generator earnings
                report.generatorEarnings[generatorState.generatorId] = totalProduction;
            }

            // Calculate potential earnings at full multiplier (for UI display)
            if (OFFLINE_EARNINGS_MULTIPLIER < 1.0)
            {
                report.potentialFullEarnings = report.currencyEarned / OFFLINE_EARNINGS_MULTIPLIER;
            }
        }

        // === ADVANCED SIMULATION (for very long offline periods) ===

        /// <summary>
        /// Simulate offline progress with purchase logic.
        /// Used for very long offline periods to account for automatic purchases.
        /// More computationally expensive but more accurate.
        /// </summary>
        public OfflineProgressReport SimulateOfflineProgressWithPurchases(
            GameState gameState, 
            GeneratorData[] generatorData, 
            double offlineSeconds)
        {
            var report = new OfflineProgressReport
            {
                offlineTime = offlineSeconds,
                realOfflineTime = offlineSeconds
            };

            // Determine number of simulation ticks
            int tickCount = (int)(offlineSeconds / SIMULATION_TICK_INTERVAL);
            tickCount = Math.Min(tickCount, 1440); // Cap at 1 day worth of minute-ticks

            Debug.Log($"[OfflineProgress] Simulating {tickCount} ticks for offline period");

            // Build generator lookup
            var dataLookup = new Dictionary<int, GeneratorData>();
            foreach (var data in generatorData)
            {
                if (data != null)
                    dataLookup[data.generatorId] = data;
            }

            // Simulate each tick
            for (int tick = 0; tick < tickCount; tick++)
            {
                // Calculate production this tick
                foreach (var generatorState in gameState.generators)
                {
                    if (generatorState.quantity == 0 || !generatorState.isActive)
                        continue;

                    if (!dataLookup.TryGetValue(generatorState.generatorId, out var data))
                        continue;

                    BigDouble production = BalancingFormulas.CalculateProduction(
                        data.BaseProduction,
                        generatorState.quantity,
                        data.tier
                    ) * SIMULATION_TICK_INTERVAL * OFFLINE_EARNINGS_MULTIPLIER;

                    if (data.producesResourceId == -1)
                    {
                        gameState.Currency += production;
                        report.currencyEarned += production;
                    }
                }

                // Attempt to purchase generators (simplified auto-purchase logic)
                if (tick % 10 == 0) // Try purchases every 10 ticks
                {
                    TryOfflinePurchases(gameState, dataLookup, report);
                }
            }

            return report;
        }

        private void TryOfflinePurchases(GameState gameState, Dictionary<int, GeneratorData> dataLookup, 
            OfflineProgressReport report)
        {
            // Sort generators by tier (buy lower tiers first)
            var sortedGenerators = new List<GeneratorData>(dataLookup.Values);
            sortedGenerators.Sort((a, b) => a.tier.CompareTo(b.tier));

            foreach (var data in sortedGenerators)
            {
                var state = gameState.GetOrCreateGeneratorState(data.generatorId);

                // Calculate affordable amount
                int affordable = BalancingFormulas.CalculateAffordableAmount(
                    data.BaseCost,
                    state.quantity,
                    data.tier,
                    gameState.Currency
                );

                if (affordable > 0)
                {
                    // Calculate cost
                    BigDouble cost = BalancingFormulas.CalculateBulkCost(
                        data.BaseCost,
                        state.quantity,
                        data.tier,
                        affordable
                    );

                    // Make purchase
                    if (gameState.Currency >= cost)
                    {
                        gameState.Currency -= cost;
                        state.quantity += affordable;
                        report.generatorsPurchased += affordable;
                    }
                }
            }
        }

        // === UTILITY ===

        private string FormatDuration(double seconds)
        {
            if (seconds < 60)
                return $"{seconds:F0} seconds";
            
            if (seconds < 3600)
                return $"{seconds / 60:F1} minutes";
            
            if (seconds < 86400)
                return $"{seconds / 3600:F1} hours";
            
            return $"{seconds / 86400:F1} days";
        }
    }

    /// <summary>
    /// Report of offline progress calculation
    /// </summary>
    public class OfflineProgressReport
    {
        /// <summary>
        /// Time used for earnings calculation
        /// </summary>
        public double offlineTime;

        /// <summary>
        /// Actual real-world time offline
        /// </summary>
        public double realOfflineTime;

        /// <summary>
        /// Currency earned during offline period
        /// </summary>
        public BigDouble currencyEarned;

        /// <summary>
        /// Currency that would have been earned at full multiplier
        /// </summary>
        public BigDouble potentialFullEarnings;

        /// <summary>
        /// Was offline time capped?
        /// </summary>
        public bool wasCapped;

        /// <summary>
        /// Were earnings capped separately?
        /// </summary>
        public bool earningsWereCapped;

        /// <summary>
        /// Number of generators purchased during simulation
        /// </summary>
        public int generatorsPurchased;

        /// <summary>
        /// Per-generator earnings breakdown
        /// </summary>
        public Dictionary<int, BigDouble> generatorEarnings = new Dictionary<int, BigDouble>();

        /// <summary>
        /// Get a formatted summary for UI display
        /// </summary>
        public string GetSummary()
        {
            string summary = $"Welcome back!\n\n";
            summary += $"You were offline for: {FormatTime(realOfflineTime)}\n";
            
            if (wasCapped)
                summary += $"(Earnings calculated for: {FormatTime(offlineTime)})\n";
            
            summary += $"\nEarned while away: {BigNumberFormatter.Format(currencyEarned)}\n";

            if (earningsWereCapped)
                summary += "(Offline earnings capped)\n";

            if (generatorsPurchased > 0)
                summary += $"\nAuto-purchased {generatorsPurchased} generators";

            return summary;
        }

        private string FormatTime(double seconds)
        {
            return BigNumberFormatter.FormatTime(seconds);
        }
    }
}
