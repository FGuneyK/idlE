using BreakInfinity;
using UnityEngine;

namespace IdleGame.Core
{
    /// <summary>
    /// Mathematical formulas for balancing idle game progression.
    /// Provides cost scaling, production curves, and unlock requirements.
    /// All formulas are tuned for deep exponential progression.
    /// </summary>
    public static class BalancingFormulas
    {
        // === COST SCALING CONSTANTS ===
        
        /// <summary>
        /// Base cost growth multiplier (1.15 = 15% increase per purchase)
        /// Standard range: 1.07 (slow) to 1.20 (fast)
        /// </summary>
        private const double COST_GROWTH_BASE = 1.15;
        
        /// <summary>
        /// Exponential growth modifier for higher tiers
        /// Prevents early generators from becoming free
        /// </summary>
        private const double TIER_COST_EXPONENT = 1.5;

        /// <summary>
        /// Soft cap threshold where cost scaling accelerates
        /// </summary>
        private const int SOFT_CAP_THRESHOLD = 25;

        // === PRODUCTION SCALING CONSTANTS ===
        
        /// <summary>
        /// Base production multiplier per tier
        /// Each tier produces ~10x the previous tier's cost
        /// </summary>
        private const double TIER_PRODUCTION_MULTIPLIER = 10.0;

        /// <summary>
        /// Milestone levels where production receives bonuses
        /// </summary>
        private static readonly int[] MILESTONE_LEVELS = { 10, 25, 50, 100, 200, 400, 800 };

        /// <summary>
        /// Production bonus multiplier at each milestone
        /// </summary>
        private const double MILESTONE_MULTIPLIER = 2.0;

        // === COST CALCULATION ===

        /// <summary>
        /// Calculate the cost for a specific generator at a given quantity.
        /// Uses compound exponential scaling with tier-based modifications.
        /// </summary>
        /// <param name="baseCost">Initial cost of the generator</param>
        /// <param name="currentQuantity">How many the player already owns</param>
        /// <param name="tier">Generator tier (0 = first generator, higher = later unlocks)</param>
        /// <returns>Cost for the next purchase</returns>
        public static BigDouble CalculateCost(BigDouble baseCost, int currentQuantity, int tier)
        {
            if (currentQuantity == 0)
                return baseCost;

            // Standard exponential scaling
            BigDouble standardCost = baseCost * BigDouble.Pow(COST_GROWTH_BASE, currentQuantity);

            // Tier-based scaling modifier
            // Higher tiers grow slightly faster to maintain balance
            double tierModifier = 1.0 + (tier * 0.02); // 2% increase per tier
            BigDouble tierAdjustedCost = standardCost * BigDouble.Pow(tierModifier, currentQuantity);

            // Soft cap: After threshold, costs accelerate
            if (currentQuantity >= SOFT_CAP_THRESHOLD)
            {
                int excessQuantity = currentQuantity - SOFT_CAP_THRESHOLD;
                double softCapMultiplier = System.Math.Pow(1.05, excessQuantity);
                tierAdjustedCost *= softCapMultiplier;
            }

            return tierAdjustedCost;
        }

        /// <summary>
        /// Calculate bulk purchase cost (buying multiple at once).
        /// Optimized formula to avoid iteration.
        /// </summary>
        public static BigDouble CalculateBulkCost(BigDouble baseCost, int currentQuantity, int tier, int amount)
        {
            if (amount <= 0)
                return 0;

            // For small amounts, just sum individual costs
            if (amount <= 10)
            {
                BigDouble totalCost = 0;
                for (int i = 0; i < amount; i++)
                {
                    totalCost += CalculateCost(baseCost, currentQuantity + i, tier);
                }
                return totalCost;
            }

            // For large amounts, use geometric series formula
            // Sum = a * (r^n - 1) / (r - 1)
            BigDouble firstCost = CalculateCost(baseCost, currentQuantity, tier);
            BigDouble ratio = COST_GROWTH_BASE;
            
            BigDouble geometricSum = firstCost * (BigDouble.Pow(ratio, amount) - 1) / (ratio - 1);
            
            // Apply tier modifier
            double tierModifier = 1.0 + (tier * 0.02);
            BigDouble tierAdjustment = BigDouble.Pow(tierModifier, amount / 2.0); // Average adjustment
            
            return geometricSum * tierAdjustment;
        }

        /// <summary>
        /// Calculate how many generators can be purchased with a given budget.
        /// Binary search for optimal bulk purchase amount.
        /// </summary>
        public static int CalculateAffordableAmount(BigDouble baseCost, int currentQuantity, int tier, BigDouble budget)
        {
            if (budget < CalculateCost(baseCost, currentQuantity, tier))
                return 0;

            // Binary search for maximum affordable amount
            int low = 1;
            int high = 1000; // Reasonable upper bound for single purchase

            // Extend upper bound if player is extremely wealthy
            while (CalculateBulkCost(baseCost, currentQuantity, tier, high) < budget)
            {
                low = high;
                high *= 2;
                
                // Safety cap
                if (high > 100000)
                {
                    high = 100000;
                    break;
                }
            }

            int result = 0;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                BigDouble cost = CalculateBulkCost(baseCost, currentQuantity, tier, mid);

                if (cost <= budget)
                {
                    result = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return result;
        }

        // === PRODUCTION CALCULATION ===

        /// <summary>
        /// Calculate production per second for a generator.
        /// Includes milestone bonuses.
        /// </summary>
        public static BigDouble CalculateProduction(BigDouble baseProduction, int quantity, int tier)
        {
            if (quantity == 0)
                return 0;

            BigDouble totalProduction = baseProduction * quantity;

            // Apply milestone multipliers
            double milestoneMultiplier = CalculateMilestoneMultiplier(quantity);
            totalProduction *= milestoneMultiplier;

            return totalProduction;
        }

        /// <summary>
        /// Calculate milestone bonus multiplier based on quantity owned.
        /// </summary>
        public static double CalculateMilestoneMultiplier(int quantity)
        {
            double multiplier = 1.0;

            foreach (int milestone in MILESTONE_LEVELS)
            {
                if (quantity >= milestone)
                {
                    multiplier *= MILESTONE_MULTIPLIER;
                }
                else
                {
                    break; // Milestones are sorted, no need to check further
                }
            }

            return multiplier;
        }

        /// <summary>
        /// Get the next milestone for a given quantity.
        /// Returns -1 if all milestones achieved.
        /// </summary>
        public static int GetNextMilestone(int quantity)
        {
            foreach (int milestone in MILESTONE_LEVELS)
            {
                if (quantity < milestone)
                    return milestone;
            }
            return -1; // All milestones reached
        }

        // === UNLOCK REQUIREMENTS ===

        /// <summary>
        /// Calculate currency required to unlock a generator tier.
        /// </summary>
        public static BigDouble CalculateUnlockCost(int tier)
        {
            if (tier == 0)
                return 0; // First generator is always unlocked

            // Exponential unlock costs
            // Tier 1: 10, Tier 2: 100, Tier 3: 1000, etc.
            return BigDouble.Pow(10, tier + 1);
        }

        /// <summary>
        /// Determine if a tier should be visible but locked (teaser).
        /// </summary>
        public static bool ShouldShowLockedGenerator(int tier, BigDouble currentCurrency)
        {
            if (tier == 0)
                return true; // Always show first generator

            BigDouble unlockCost = CalculateUnlockCost(tier);
            
            // Show locked generator when player has 10% of unlock cost
            return currentCurrency >= unlockCost * 0.1;
        }

        // === TIER RELATIONSHIPS ===

        /// <summary>
        /// Calculate how much currency a higher tier generator produces of the lower tier.
        /// For tiered production (Tier 2 produces Tier 1 currency, etc.)
        /// </summary>
        public static BigDouble CalculateTierProduction(int producerTier, BigDouble baseProduction)
        {
            // Each tier produces enough to meaningfully impact the tier below
            double tierMultiplier = System.Math.Pow(TIER_PRODUCTION_MULTIPLIER, producerTier);
            return baseProduction * tierMultiplier;
        }

        // === PROGRESSION TIMING ===

        /// <summary>
        /// Calculate estimated time to afford next purchase (in seconds).
        /// </summary>
        public static double CalculateTimeToAfford(
    BigDouble currentCurrency,
    BigDouble targetCost,
    BigDouble productionRate
)
{
    if (currentCurrency >= targetCost)
        return 0;

    if (productionRate <= 0)
        return double.PositiveInfinity;

    BigDouble deficit = targetCost - currentCurrency;
    BigDouble timeRequired = deficit / productionRate;

    return System.Math.Min(timeRequired.ToDouble(), 1e308);
}

        // === PRESTIGE FORMULAS (Future Expansion) ===

        /// <summary>
        /// Calculate prestige currency earned based on total progress.
        /// Placeholder for future prestige system.
        /// </summary>
        public static BigDouble CalculatePrestigeReward(BigDouble totalCurrencyEarned)
        {
            // Common formula: cubic root of total currency
            // This ensures prestige is always beneficial but not overpowered
            return BigDouble.Pow(totalCurrencyEarned / 1e15, 1.0 / 3.0);
        }

        // === UPGRADE COST FORMULAS ===

        /// <summary>
        /// Calculate cost for non-generator upgrades (multipliers, automation, etc.)
        /// </summary>
        public static BigDouble CalculateUpgradeCost(BigDouble baseCost, int purchaseCount)
        {
            // Upgrades scale faster than generators (typically 10x per purchase)
            return baseCost * BigDouble.Pow(10, purchaseCount);
        }

        // === BALANCING HELPERS ===

        /// <summary>
        /// Validate that formulas produce reasonable values.
        /// Used for debugging and balance testing.
        /// </summary>
        public static bool ValidateBalancing(BigDouble baseCost, int tier, int maxQuantity = 100)
        {
            try
            {
                for (int i = 0; i < maxQuantity; i++)
                {
                    BigDouble cost = CalculateCost(baseCost, i, tier);
                    
                    // Check for overflow or invalid values
                    if (BigDouble.IsInfinity(cost) || BigDouble.IsNaN(cost))
                    {
                        Debug.LogError($"Invalid cost at quantity {i}: {cost}");
                        return false;
                    }

                    // Costs should always increase
                    if (i > 0)
                    {
                        BigDouble previousCost = CalculateCost(baseCost, i - 1, tier);
                        if (cost <= previousCost)
                        {
                            Debug.LogError($"Cost not increasing at quantity {i}");
                            return false;
                        }
                    }
                }

                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"Balancing validation failed: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// Get recommended base costs for each tier to maintain smooth progression.
        /// </summary>
        public static BigDouble GetRecommendedBaseCost(int tier)
        {
            // Tier 0: 10
            // Tier 1: 100
            // Tier 2: 1,000
            // Tier 3: 10,000
            // etc.
            return BigDouble.Pow(10, tier + 1);
        }

        /// <summary>
        /// Get recommended base production for each tier.
        /// </summary>
        public static BigDouble GetRecommendedBaseProduction(int tier)
        {
            if (tier == 0)
                return 1; // First generator produces base currency

            // Each tier produces the previous tier's currency
            // Production should allow ~10 purchases of previous tier per unit
            return GetRecommendedBaseCost(tier - 1) * 0.1;
        }
    }
}