using System;
using System.Collections.Generic;
using BreakInfinity;
using UnityEngine;

namespace IdleGame.Core
{
    /// <summary>
    /// Centralized event system for decoupled communication.
    /// Uses observer pattern to minimize Update() loops and GC allocations.
    /// All game events flow through this system.
    /// </summary>
    public class GameEventSystem
    {
        private static GameEventSystem _instance;
        public static GameEventSystem Instance
        {
            get
            {
                if (_instance == null)
                    _instance = new GameEventSystem();
                return _instance;
            }
        }

        // Event delegate definitions
        public event Action<BigDouble> OnCurrencyChanged;
        public event Action<int, int> OnGeneratorQuantityChanged; // generatorId, newQuantity
        public event Action<int> OnGeneratorUnlocked; // generatorId
        public event Action<int> OnGeneratorPurchased; // generatorId
        public event Action<int, BigDouble> OnGeneratorProduced; // generatorId, amount
        public event Action<double> OnGameTick; // deltaTime
        public event Action OnGameSaved;
        public event Action OnGameLoaded;
        public event Action<double> OnOfflineProgressCalculated; // offlineSeconds

        // Cached event invocation to reduce GC (reusable event args)
        private readonly CurrencyEventArgs _currencyEventArgs = new CurrencyEventArgs();
        private readonly GeneratorEventArgs _generatorEventArgs = new GeneratorEventArgs();
        private readonly ProductionEventArgs _productionEventArgs = new ProductionEventArgs();

        // Event throttling to prevent spam
        private readonly Dictionary<string, float> _eventThrottleTimers = new Dictionary<string, float>();
        private const float THROTTLE_INTERVAL = 0.1f; // 100ms minimum between same events

        // === CURRENCY EVENTS ===

        public void RaiseCurrencyChanged(BigDouble newAmount)
        {
            if (ShouldThrottle("currency"))
                return;

            OnCurrencyChanged?.Invoke(newAmount);
        }

        // === GENERATOR EVENTS ===

        public void RaiseGeneratorQuantityChanged(int generatorId, int newQuantity)
        {
            OnGeneratorQuantityChanged?.Invoke(generatorId, newQuantity);
        }

        public void RaiseGeneratorUnlocked(int generatorId)
        {
            OnGeneratorUnlocked?.Invoke(generatorId);
        }

        public void RaiseGeneratorPurchased(int generatorId)
        {
            OnGeneratorPurchased?.Invoke(generatorId);
        }

        public void RaiseGeneratorProduced(int generatorId, BigDouble amount)
        {
            if (ShouldThrottle($"production_{generatorId}"))
                return;

            OnGeneratorProduced?.Invoke(generatorId, amount);
        }

        // === SYSTEM EVENTS ===

        public void RaiseGameTick(double deltaTime)
        {
            OnGameTick?.Invoke(deltaTime);
        }

        public void RaiseGameSaved()
        {
            OnGameSaved?.Invoke();
        }

        public void RaiseGameLoaded()
        {
            OnGameLoaded?.Invoke();
        }

        public void RaiseOfflineProgressCalculated(double offlineSeconds)
        {
            OnOfflineProgressCalculated?.Invoke(offlineSeconds);
        }

        // === THROTTLING SYSTEM ===

        private bool ShouldThrottle(string eventKey)
        {
            float currentTime = Time.time;

            if (_eventThrottleTimers.TryGetValue(eventKey, out float lastTime))
            {
                if (currentTime - lastTime < THROTTLE_INTERVAL)
                    return true; // Throttled
            }

            _eventThrottleTimers[eventKey] = currentTime;
            return false;
        }

        // === CLEANUP ===

        public void ClearAllEvents()
        {
            OnCurrencyChanged = null;
            OnGeneratorQuantityChanged = null;
            OnGeneratorUnlocked = null;
            OnGeneratorPurchased = null;
            OnGeneratorProduced = null;
            OnGameTick = null;
            OnGameSaved = null;
            OnGameLoaded = null;
            OnOfflineProgressCalculated = null;

            _eventThrottleTimers.Clear();
        }

        // Event args classes (for potential future use with more complex events)
        public class CurrencyEventArgs
        {
            public BigDouble Amount;
            public BigDouble Delta;
        }

        public class GeneratorEventArgs
        {
            public int GeneratorId;
            public int Quantity;
            public BigDouble Cost;
        }

        public class ProductionEventArgs
        {
            public int GeneratorId;
            public BigDouble Amount;
            public double DeltaTime;
        }
    }

    /// <summary>
    /// Simple event bus for UI-specific events (button clicks, animations, etc.)
    /// Separated from core game events to maintain clean architecture.
    /// </summary>
    public class UIEventSystem
    {
        private static UIEventSystem _instance;
        public static UIEventSystem Instance
        {
            get
            {
                if (_instance == null)
                    _instance = new UIEventSystem();
                return _instance;
            }
        }

        // UI Events
        public event Action<int> OnGeneratorButtonClicked; // generatorId
        public event Action<int> OnGeneratorInfoRequested; // generatorId
        public event Action OnBulkPurchaseModeChanged; // Toggled 1x, 10x, 100x, Max
        public event Action OnSettingsOpened;
        public event Action OnSettingsClosed;

        // Animation events
        public event Action<int> OnPurchaseAnimationRequested; // generatorId
        public event Action<int> OnProductionAnimationRequested; // generatorId

        // === EVENT INVOCATION ===

        public void RaiseGeneratorButtonClicked(int generatorId)
        {
            OnGeneratorButtonClicked?.Invoke(generatorId);
        }

        public void RaiseGeneratorInfoRequested(int generatorId)
        {
            OnGeneratorInfoRequested?.Invoke(generatorId);
        }

        public void RaiseBulkPurchaseModeChanged()
        {
            OnBulkPurchaseModeChanged?.Invoke();
        }

        public void RaiseSettingsOpened()
        {
            OnSettingsOpened?.Invoke();
        }

        public void RaiseSettingsClosed()
        {
            OnSettingsClosed?.Invoke();
        }

        public void RaisePurchaseAnimationRequested(int generatorId)
        {
            OnPurchaseAnimationRequested?.Invoke(generatorId);
        }

        public void RaiseProductionAnimationRequested(int generatorId)
        {
            OnProductionAnimationRequested?.Invoke(generatorId);
        }

        public void ClearAllEvents()
        {
            OnGeneratorButtonClicked = null;
            OnGeneratorInfoRequested = null;
            OnBulkPurchaseModeChanged = null;
            OnSettingsOpened = null;
            OnSettingsClosed = null;
            OnPurchaseAnimationRequested = null;
            OnProductionAnimationRequested = null;
        }
    }

    /// <summary>
    /// Event batching system for high-frequency events.
    /// Collects events during a frame and dispatches them once.
    /// Reduces GC pressure from frequent event invocations.
    /// </summary>
    public class EventBatcher
    {
        private static EventBatcher _instance;
        public static EventBatcher Instance
        {
            get
            {
                if (_instance == null)
                    _instance = new EventBatcher();
                return _instance;
            }
        }

        // Batched production events
        private readonly Dictionary<int, BigDouble> _batchedProduction = new Dictionary<int, BigDouble>();
        private bool _hasBatchedEvents = false;

        /// <summary>
        /// Add production to batch instead of raising immediately.
        /// </summary>
        public void BatchProduction(int generatorId, BigDouble amount)
        {
            if (_batchedProduction.ContainsKey(generatorId))
                _batchedProduction[generatorId] += amount;
            else
                _batchedProduction[generatorId] = amount;

            _hasBatchedEvents = true;
        }

        /// <summary>
        /// Flush all batched events at end of frame.
        /// Called by TickManager.
        /// </summary>
        public void FlushBatch()
        {
            if (!_hasBatchedEvents)
                return;

            // Dispatch batched production events
            foreach (var kvp in _batchedProduction)
            {
                GameEventSystem.Instance.RaiseGeneratorProduced(kvp.Key, kvp.Value);
            }

            _batchedProduction.Clear();
            _hasBatchedEvents = false;
        }

        public void Clear()
        {
            _batchedProduction.Clear();
            _hasBatchedEvents = false;
        }
    }

    /// <summary>
    /// Analytics event system (for tracking player behavior).
    /// Integrate with Unity Analytics, Firebase, or your analytics provider.
    /// </summary>
    public class AnalyticsEventSystem
    {
        private static AnalyticsEventSystem _instance;
        public static AnalyticsEventSystem Instance
        {
            get
            {
                if (_instance == null)
                    _instance = new AnalyticsEventSystem();
                return _instance;
            }
        }

        // Track key player actions
        public void TrackGeneratorPurchase(int generatorId, int quantity, BigDouble cost)
        {
            // Send to analytics provider
            Debug.Log($"[Analytics] Generator {generatorId} purchased: {quantity} units for {BigNumberFormatter.Format(cost)}");
            
            // Example Unity Analytics integration:
            // Analytics.CustomEvent("generator_purchase", new Dictionary<string, object>
            // {
            //     { "generator_id", generatorId },
            //     { "quantity", quantity },
            //     { "cost", cost.ToString() }
            // });
        }

        public void TrackSessionStart(double offlineTime)
        {
            Debug.Log($"[Analytics] Session started. Offline time: {offlineTime}s");
        }

        public void TrackMilestoneReached(int generatorId, int milestone)
        {
            Debug.Log($"[Analytics] Milestone reached: Generator {generatorId} at {milestone} units");
        }

        public void TrackCurrencyEarned(BigDouble totalEarned)
        {
            Debug.Log($"[Analytics] Total currency earned: {BigNumberFormatter.Format(totalEarned)}");
        }
    }
}
