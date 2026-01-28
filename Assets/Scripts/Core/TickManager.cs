using UnityEngine;
using System.Collections.Generic;
using System;

namespace IdleGame.Core
{
    /// <summary>
    /// Centralized tick system that drives the entire game economy.
    /// Replaces individual Update() loops with a single, optimized game loop.
    /// Handles fixed timestep updates for consistent simulation across frame rates.
    /// </summary>
    public class TickManager : MonoBehaviour
    {
        private static TickManager _instance;
        public static TickManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("TickManager");
                    _instance = go.AddComponent<TickManager>();
                    DontDestroyOnLoad(go);
                }
                return _instance;
            }
        }

        // === TICK CONFIGURATION ===

        [Header("Tick Settings")]
        [Tooltip("Game tick rate (updates per second)")]
        [SerializeField] private float tickRate = 10f; // 10 ticks per second = 0.1s intervals

        [Tooltip("Maximum delta time per tick (prevents spiral of death)")]
        [SerializeField] private float maxDeltaTime = 0.5f;

        [Tooltip("Enable adaptive tick rate based on performance")]
        [SerializeField] private bool adaptiveTicking = true;

        // === TICK SUBSCRIBERS ===

        private readonly List<ITickable> _tickables = new List<ITickable>();
        private readonly List<ITickable> _tickablesToAdd = new List<ITickable>();
        private readonly List<ITickable> _tickablesToRemove = new List<ITickable>();

        // === TIMING ===

        private float _tickInterval;
        private float _accumulator;
        private double _totalGameTime;
        private int _tickCount;

        // === PERFORMANCE MONITORING ===

        private float _lastTickDuration;
        private float _averageTickDuration;
        private const int PERFORMANCE_SAMPLE_SIZE = 60;
        private readonly Queue<float> _tickDurationSamples = new Queue<float>(PERFORMANCE_SAMPLE_SIZE);

        // === STATE ===

        private bool _isPaused = false;
        private bool _isInitialized = false;

        // === PROPERTIES ===

        public float TickInterval => _tickInterval;
        public double TotalGameTime => _totalGameTime;
        public int TickCount => _tickCount;
        public float AverageTickDuration => _averageTickDuration;
        public bool IsPaused => _isPaused;
        public int TickableCount => _tickables.Count;

        // === INITIALIZATION ===

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            Initialize();
        }

        private void Initialize()
        {
            _tickInterval = 1f / tickRate;
            _accumulator = 0f;
            _totalGameTime = 0;
            _tickCount = 0;
            _isInitialized = true;

            Debug.Log($"[TickManager] Initialized. Tick rate: {tickRate}Hz, Interval: {_tickInterval:F3}s");
        }

        // === UNITY LIFECYCLE ===

        private void Update()
        {
            if (!_isInitialized || _isPaused)
                return;

            // Process pending adds/removes
            ProcessPendingChanges();

            // Accumulate frame time
            float deltaTime = Mathf.Min(Time.deltaTime, maxDeltaTime);
            _accumulator += deltaTime;

            // Fixed timestep tick loop
            while (_accumulator >= _tickInterval)
            {
                float tickStart = Time.realtimeSinceStartup;

                // Execute tick
                ExecuteTick(_tickInterval);

                // Performance tracking
                float tickDuration = Time.realtimeSinceStartup - tickStart;
                TrackPerformance(tickDuration);

                // Adaptive tick rate adjustment
                if (adaptiveTicking)
                    AdjustTickRateIfNeeded();

                _accumulator -= _tickInterval;
                _totalGameTime += _tickInterval;
                _tickCount++;
            }

            // Flush batched events at end of frame
            EventBatcher.Instance.FlushBatch();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            // Pause ticking when app goes to background
            _isPaused = pauseStatus;

            if (pauseStatus)
            {
                Debug.Log("[TickManager] Application paused - ticking stopped");
            }
            else
            {
                Debug.Log("[TickManager] Application resumed - ticking resumed");
            }
        }

        // === TICK EXECUTION ===

        private void ExecuteTick(float deltaTime)
        {
            // Raise tick event
            GameEventSystem.Instance.RaiseGameTick(deltaTime);

            // Update all tickables
            for (int i = _tickables.Count - 1; i >= 0; i--)
            {
                if (i >= _tickables.Count) // Safety check for collection modifications
                    continue;

                try
                {
                    _tickables[i]?.OnTick(deltaTime);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[TickManager] Error in tickable {_tickables[i]?.GetType().Name}: {e}");
                    // Continue ticking other systems despite error
                }
            }
        }

        // === SUBSCRIBER MANAGEMENT ===

        /// <summary>
        /// Register a system to receive tick updates
        /// </summary>
        public void RegisterTickable(ITickable tickable)
        {
            if (tickable == null)
            {
                Debug.LogWarning("[TickManager] Attempted to register null tickable");
                return;
            }

            if (_tickables.Contains(tickable) || _tickablesToAdd.Contains(tickable))
            {
                Debug.LogWarning($"[TickManager] Tickable {tickable.GetType().Name} already registered");
                return;
            }

            _tickablesToAdd.Add(tickable);
            Debug.Log($"[TickManager] Registered tickable: {tickable.GetType().Name}");
        }

        /// <summary>
        /// Unregister a system from tick updates
        /// </summary>
        public void UnregisterTickable(ITickable tickable)
        {
            if (tickable == null)
                return;

            if (!_tickables.Contains(tickable))
            {
                Debug.LogWarning($"[TickManager] Attempted to unregister non-registered tickable: {tickable.GetType().Name}");
                return;
            }

            _tickablesToRemove.Add(tickable);
            Debug.Log($"[TickManager] Unregistered tickable: {tickable.GetType().Name}");
        }

        /// <summary>
        /// Process pending add/remove operations (done outside tick loop for safety)
        /// </summary>
        private void ProcessPendingChanges()
        {
            // Add new tickables
            if (_tickablesToAdd.Count > 0)
            {
                _tickables.AddRange(_tickablesToAdd);
                _tickablesToAdd.Clear();
            }

            // Remove tickables
            if (_tickablesToRemove.Count > 0)
            {
                foreach (var tickable in _tickablesToRemove)
                {
                    _tickables.Remove(tickable);
                }
                _tickablesToRemove.Clear();
            }
        }

        // === PERFORMANCE MONITORING ===

        private void TrackPerformance(float tickDuration)
        {
            _lastTickDuration = tickDuration;

            _tickDurationSamples.Enqueue(tickDuration);
            if (_tickDurationSamples.Count > PERFORMANCE_SAMPLE_SIZE)
                _tickDurationSamples.Dequeue();

            // Calculate rolling average
            float sum = 0f;
            foreach (float sample in _tickDurationSamples)
                sum += sample;
            _averageTickDuration = sum / _tickDurationSamples.Count;
        }

        private void AdjustTickRateIfNeeded()
        {
            // If ticks are taking too long, reduce tick rate to maintain frame rate
            float tickBudget = _tickInterval * 0.5f; // Use max 50% of frame time for ticking

            if (_averageTickDuration > tickBudget && tickRate > 5f)
            {
                tickRate -= 1f;
                _tickInterval = 1f / tickRate;
                Debug.LogWarning($"[TickManager] Reduced tick rate to {tickRate}Hz due to performance");
            }
            // If performance is good, try to increase tick rate back to target
            else if (_averageTickDuration < tickBudget * 0.5f && tickRate < 10f)
            {
                tickRate += 1f;
                _tickInterval = 1f / tickRate;
                Debug.Log($"[TickManager] Increased tick rate to {tickRate}Hz");
            }
        }

        // === PAUSE/RESUME ===

        public void Pause()
        {
            _isPaused = true;
            Debug.Log("[TickManager] Game paused");
        }

        public void Resume()
        {
            _isPaused = false;
            Debug.Log("[TickManager] Game resumed");
        }

        public void TogglePause()
        {
            if (_isPaused)
                Resume();
            else
                Pause();
        }

        // === TIME MANIPULATION (for debugging/testing) ===

        /// <summary>
        /// Set custom tick rate (for testing different speeds)
        /// </summary>
        public void SetTickRate(float newTickRate)
        {
            tickRate = Mathf.Clamp(newTickRate, 1f, 60f);
            _tickInterval = 1f / tickRate;
            Debug.Log($"[TickManager] Tick rate set to {tickRate}Hz");
        }

        /// <summary>
        /// Execute a single tick manually (for step-by-step debugging)
        /// </summary>
        public void StepTick()
        {
            if (!_isPaused)
            {
                Debug.LogWarning("[TickManager] Step tick should be used while paused");
                return;
            }

            ExecuteTick(_tickInterval);
            _totalGameTime += _tickInterval;
            _tickCount++;
            EventBatcher.Instance.FlushBatch();
        }

        /// <summary>
        /// Simulate multiple ticks instantly (for fast-forward or offline calculation)
        /// </summary>
        public void SimulateTicks(int tickCount)
        {
            for (int i = 0; i < tickCount; i++)
            {
                ExecuteTick(_tickInterval);
                _totalGameTime += _tickInterval;
                _tickCount++;
            }
            EventBatcher.Instance.FlushBatch();
            
            Debug.Log($"[TickManager] Simulated {tickCount} ticks");
        }

        // === DIAGNOSTICS ===

        public string GetPerformanceReport()
        {
            return $"Tick Manager Performance:\n" +
                   $"Tick Rate: {tickRate}Hz ({_tickInterval:F3}s)\n" +
                   $"Total Ticks: {_tickCount}\n" +
                   $"Total Game Time: {_totalGameTime:F2}s\n" +
                   $"Last Tick Duration: {_lastTickDuration * 1000:F2}ms\n" +
                   $"Average Tick Duration: {_averageTickDuration * 1000:F2}ms\n" +
                   $"Active Tickables: {_tickables.Count}\n" +
                   $"Paused: {_isPaused}";
        }

        // === CLEANUP ===

        private void OnDestroy()
        {
            _tickables.Clear();
            _tickablesToAdd.Clear();
            _tickablesToRemove.Clear();
        }

#if UNITY_EDITOR
        // Editor debugging helpers
        [ContextMenu("Print Performance Report")]
        private void PrintPerformanceReport()
        {
            Debug.Log(GetPerformanceReport());
        }

        [ContextMenu("Simulate 100 Ticks")]
        private void Simulate100Ticks()
        {
            SimulateTicks(100);
        }
#endif
    }

    /// <summary>
    /// Interface for objects that need to receive tick updates
    /// </summary>
    public interface ITickable
    {
        /// <summary>
        /// Called every game tick
        /// </summary>
        /// <param name="deltaTime">Time since last tick</param>
        void OnTick(float deltaTime);
    }
}
