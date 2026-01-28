using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;
using IdleGame.Core;
using IdleGame.Data;
using IdleGame.Controllers;

namespace IdleGame.UI
{
    /// <summary>
    /// Central UI Manager - coordinates all UI elements and screens.
    /// Handles UI initialization, updates, and screen transitions.
    /// </summary>
    public class UIManager : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private CurrencyDisplay currencyDisplay;
        [SerializeField] private Transform generatorContainer;
        [SerializeField] private GameObject generatorViewPrefab;

        [Header("Popups")]
        [SerializeField] private GameObject offlineProgressPopup;
        [SerializeField] private TextMeshProUGUI offlineProgressText;
        [SerializeField] private Button offlineProgressCloseButton;

        [Header("Settings")]
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button settingsCloseButton;

        [Header("Bulk Purchase")]
        [SerializeField] private Button bulkPurchase1xButton;
        [SerializeField] private Button bulkPurchase10xButton;
        [SerializeField] private Button bulkPurchase100xButton;
        [SerializeField] private Button bulkPurchaseMaxButton;

        // === STATE ===

        private readonly List<GeneratorView> _generatorViews = new List<GeneratorView>();
        private BulkPurchaseMode _currentBulkMode = BulkPurchaseMode.Single;

        // === INITIALIZATION ===

        public void Initialize(GeneratorData[] generatorData)
        {
            Debug.Log("[UIManager] Initializing UI...");

            // Setup currency display
            if (currencyDisplay != null)
            {
                currencyDisplay.Initialize();
            }

            // Create generator views
            CreateGeneratorViews(generatorData);

            // Setup bulk purchase buttons
            SetupBulkPurchaseButtons();

            // Setup popups
            SetupPopups();

            // Setup settings
            SetupSettings();

            Debug.Log($"[UIManager] Initialized with {_generatorViews.Count} generator views");
        }

        private void CreateGeneratorViews(GeneratorData[] generatorData)
        {
            if (generatorContainer == null || generatorViewPrefab == null)
            {
                Debug.LogError("[UIManager] Generator container or prefab not assigned!");
                return;
            }

            foreach (var data in generatorData)
            {
                if (data == null)
                    continue;

                // Instantiate generator view
                GameObject viewObject = Instantiate(generatorViewPrefab, generatorContainer);
                GeneratorView view = viewObject.GetComponent<GeneratorView>();

                if (view != null)
                {
                    // Create controller
                    GeneratorController controller = new GeneratorController(data.generatorId, data);

                    // Initialize view
                    view.Initialize(controller);

                    _generatorViews.Add(view);
                }
                else
                {
                    Debug.LogError($"[UIManager] Generator prefab missing GeneratorView component!");
                    Destroy(viewObject);
                }
            }
        }

        private void SetupBulkPurchaseButtons()
        {
            if (bulkPurchase1xButton != null)
            {
                bulkPurchase1xButton.onClick.AddListener(() => SetBulkPurchaseMode(BulkPurchaseMode.Single));
                UpdateBulkPurchaseButtonVisuals();
            }

            if (bulkPurchase10xButton != null)
            {
                bulkPurchase10xButton.onClick.AddListener(() => SetBulkPurchaseMode(BulkPurchaseMode.Ten));
            }

            if (bulkPurchase100xButton != null)
            {
                bulkPurchase100xButton.onClick.AddListener(() => SetBulkPurchaseMode(BulkPurchaseMode.Hundred));
            }

            if (bulkPurchaseMaxButton != null)
            {
                bulkPurchaseMaxButton.onClick.AddListener(() => SetBulkPurchaseMode(BulkPurchaseMode.Max));
            }
        }

        private void SetupPopups()
        {
            if (offlineProgressPopup != null)
            {
                offlineProgressPopup.SetActive(false);
            }

            if (offlineProgressCloseButton != null)
            {
                offlineProgressCloseButton.onClick.AddListener(() => HideOfflineProgressPopup());
            }
        }

        private void SetupSettings()
        {
            if (settingsPanel != null)
            {
                settingsPanel.SetActive(false);
            }

            if (settingsButton != null)
            {
                settingsButton.onClick.AddListener(ShowSettings);
            }

            if (settingsCloseButton != null)
            {
                settingsCloseButton.onClick.AddListener(HideSettings);
            }
        }

        // === UPDATE ===

        private void Update()
        {
            // Generator views update themselves via events
            // This is just for any global UI updates if needed
        }

        // === BULK PURCHASE MODE ===

        private void SetBulkPurchaseMode(BulkPurchaseMode mode)
        {
            _currentBulkMode = mode;
            
            // Notify all generator views
            foreach (var view in _generatorViews)
            {
                view.SetBulkPurchaseMode(mode);
            }

            UpdateBulkPurchaseButtonVisuals();

            UIEventSystem.Instance.RaiseBulkPurchaseModeChanged();

            Debug.Log($"[UIManager] Bulk purchase mode set to {mode}");
        }

        private void UpdateBulkPurchaseButtonVisuals()
        {
            // Update button highlights/colors to show selected mode
            // This is a simplified version - enhance with ColorBlock or custom visuals

            if (bulkPurchase1xButton != null)
            {
                var colors = bulkPurchase1xButton.colors;
                colors.normalColor = _currentBulkMode == BulkPurchaseMode.Single ? Color.green : Color.white;
                bulkPurchase1xButton.colors = colors;
            }

            if (bulkPurchase10xButton != null)
            {
                var colors = bulkPurchase10xButton.colors;
                colors.normalColor = _currentBulkMode == BulkPurchaseMode.Ten ? Color.green : Color.white;
                bulkPurchase10xButton.colors = colors;
            }

            if (bulkPurchase100xButton != null)
            {
                var colors = bulkPurchase100xButton.colors;
                colors.normalColor = _currentBulkMode == BulkPurchaseMode.Hundred ? Color.green : Color.white;
                bulkPurchase100xButton.colors = colors;
            }

            if (bulkPurchaseMaxButton != null)
            {
                var colors = bulkPurchaseMaxButton.colors;
                colors.normalColor = _currentBulkMode == BulkPurchaseMode.Max ? Color.green : Color.white;
                bulkPurchaseMaxButton.colors = colors;
            }
        }

        public BulkPurchaseMode GetCurrentBulkMode()
        {
            return _currentBulkMode;
        }

        // === OFFLINE PROGRESS POPUP ===

        public void ShowOfflineProgressPopup(OfflineProgressReport report)
        {
            if (offlineProgressPopup == null || offlineProgressText == null)
                return;

            offlineProgressText.text = report.GetSummary();
            offlineProgressPopup.SetActive(true);
        }

        private void HideOfflineProgressPopup()
        {
            if (offlineProgressPopup != null)
            {
                offlineProgressPopup.SetActive(false);
            }
        }

        // === SETTINGS ===

        private void ShowSettings()
        {
            if (settingsPanel != null)
            {
                settingsPanel.SetActive(true);
                UIEventSystem.Instance.RaiseSettingsOpened();
            }
        }

        private void HideSettings()
        {
            if (settingsPanel != null)
            {
                settingsPanel.SetActive(false);
                UIEventSystem.Instance.RaiseSettingsClosed();
            }
        }

        // === REFRESH ===

        public void Refresh()
        {
            // Refresh all UI elements
            if (currencyDisplay != null)
            {
                currencyDisplay.Refresh();
            }

            foreach (var view in _generatorViews)
            {
                view.Refresh();
            }
        }

        // === CLEANUP ===

        private void OnDestroy()
        {
            // Clean up button listeners
            if (bulkPurchase1xButton != null)
                bulkPurchase1xButton.onClick.RemoveAllListeners();
            
            if (bulkPurchase10xButton != null)
                bulkPurchase10xButton.onClick.RemoveAllListeners();
            
            if (bulkPurchase100xButton != null)
                bulkPurchase100xButton.onClick.RemoveAllListeners();
            
            if (bulkPurchaseMaxButton != null)
                bulkPurchaseMaxButton.onClick.RemoveAllListeners();

            if (settingsButton != null)
                settingsButton.onClick.RemoveAllListeners();
            
            if (settingsCloseButton != null)
                settingsCloseButton.onClick.RemoveAllListeners();
            
            if (offlineProgressCloseButton != null)
                offlineProgressCloseButton.onClick.RemoveAllListeners();
        }
    }

    /// <summary>
    /// Bulk purchase modes
    /// </summary>
    public enum BulkPurchaseMode
    {
        Single = 1,
        Ten = 10,
        Hundred = 100,
        Max = -1
    }
}
