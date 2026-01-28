using UnityEngine;
using UnityEngine.UI;
using TMPro;
using BreakInfinity;
using IdleGame.Core;
using IdleGame.Controllers;

namespace IdleGame.UI
{
    /// <summary>
    /// UI View for a single generator.
    /// Event-driven updates (no Update() loop).
    /// Displays: icon, name, quantity, production, cost, progress bar.
    /// Handles: purchase button interaction, visual feedback.
    /// </summary>
    public class GeneratorView : MonoBehaviour
    {
        [Header("UI References - Main")]
        [SerializeField] private Image iconImage;
        [SerializeField] private TextMeshProUGUI nameText;
        [SerializeField] private TextMeshProUGUI quantityText;
        [SerializeField] private TextMeshProUGUI productionText;
        [SerializeField] private TextMeshProUGUI costText;
        [SerializeField] private Button purchaseButton;
        [SerializeField] private Image purchaseButtonImage;

        [Header("UI References - Progress")]
        [SerializeField] private Slider productionProgressBar;
        [SerializeField] private Image progressBarFill;

        [Header("UI References - Milestone")]
        [SerializeField] private GameObject milestoneIndicator;
        [SerializeField] private TextMeshProUGUI milestoneText;

        [Header("UI References - Lock")]
        [SerializeField] private GameObject lockedOverlay;
        [SerializeField] private TextMeshProUGUI unlockCostText;
        [SerializeField] private Button unlockButton;

        [Header("Visual Settings")]
        [SerializeField] private Color affordableColor = Color.green;
        [SerializeField] private Color unaffordableColor = Color.red;
        [SerializeField] private Color lockedColor = Color.gray;
        [SerializeField] private float purchaseFlashDuration = 0.2f;

        // === STATE ===

        private GeneratorController _controller;
        private BulkPurchaseMode _bulkMode = BulkPurchaseMode.Single;
        private bool _isInitialized = false;

        // Progress bar update optimization
        private float _progressUpdateTimer = 0f;
        private const float PROGRESS_UPDATE_INTERVAL = 0.05f; // 20 FPS for progress bar

        // Cached values to prevent unnecessary updates
        private int _cachedQuantity = -1;
        private BigDouble _cachedCost = -1;
        private BigDouble _cachedProduction = -1;
        private bool _cachedAffordability = false;
        private bool _cachedUnlockState = false;

        // === INITIALIZATION ===

        public void Initialize(GeneratorController controller)
        {
            _controller = controller;

            // Setup UI with generator data
            SetupVisuals();

            // Subscribe to events
            SubscribeToEvents();

            // Initial update
            Refresh();

            _isInitialized = true;
        }

        private void SetupVisuals()
        {
            var data = _controller.Data;

            // Set icon
            if (iconImage != null && data.icon != null)
            {
                iconImage.sprite = data.icon;
            }

            // Set name
            if (nameText != null)
            {
                nameText.text = data.generatorName;
            }

            // Set colors
            if (progressBarFill != null)
            {
                progressBarFill.color = data.accentColor;
            }

            // Setup purchase button
            if (purchaseButton != null)
            {
                purchaseButton.onClick.AddListener(OnPurchaseButtonClicked);
            }

            // Setup unlock button
            if (unlockButton != null)
            {
                unlockButton.onClick.AddListener(OnUnlockButtonClicked);
            }
        }

        private void SubscribeToEvents()
        {
            GameEventSystem.Instance.OnCurrencyChanged += OnCurrencyChanged;
            GameEventSystem.Instance.OnGeneratorQuantityChanged += OnGeneratorQuantityChanged;
            GameEventSystem.Instance.OnGeneratorUnlocked += OnGeneratorUnlocked;
            GameEventSystem.Instance.OnGeneratorProduced += OnGeneratorProduced;
        }

        private void OnDestroy()
        {
            // Unsubscribe from events
            if (GameEventSystem.Instance != null)
            {
                GameEventSystem.Instance.OnCurrencyChanged -= OnCurrencyChanged;
                GameEventSystem.Instance.OnGeneratorQuantityChanged -= OnGeneratorQuantityChanged;
                GameEventSystem.Instance.OnGeneratorUnlocked -= OnGeneratorUnlocked;
                GameEventSystem.Instance.OnGeneratorProduced -= OnGeneratorProduced;
            }

            // Clean up button listeners
            if (purchaseButton != null)
                purchaseButton.onClick.RemoveAllListeners();
            
            if (unlockButton != null)
                unlockButton.onClick.RemoveAllListeners();
        }

        // === UPDATE (MINIMAL) ===

        private void Update()
        {
            if (!_isInitialized)
                return;

            // Only update progress bar (visual feedback)
            if (_controller.IsProducing() && productionProgressBar != null)
            {
                _progressUpdateTimer += Time.deltaTime;
                
                if (_progressUpdateTimer >= PROGRESS_UPDATE_INTERVAL)
                {
                    UpdateProgressBar();
                    _progressUpdateTimer = 0f;
                }
            }
        }

        // === EVENT HANDLERS ===

        private void OnCurrencyChanged(BigDouble newAmount)
        {
            // Currency changed - might affect affordability
            UpdateAffordabilityVisuals();
        }

        private void OnGeneratorQuantityChanged(int generatorId, int newQuantity)
        {
            if (generatorId == _controller.GeneratorId)
            {
                UpdateQuantityDisplay();
                UpdateProductionDisplay();
                UpdateCostDisplay();
                UpdateMilestoneDisplay();
                UpdateAffordabilityVisuals();
            }
        }

        private void OnGeneratorUnlocked(int generatorId)
        {
            if (generatorId == _controller.GeneratorId)
            {
                UpdateLockState();
            }
        }

        private void OnGeneratorProduced(int generatorId, BigDouble amount)
        {
            if (generatorId == _controller.GeneratorId)
            {
                // Optional: Play production animation
                PlayProductionEffect();
            }
        }

        // === DISPLAY UPDATES ===

        public void Refresh()
        {
            _controller.RefreshState();

            UpdateVisibility();
            UpdateLockState();
            UpdateQuantityDisplay();
            UpdateProductionDisplay();
            UpdateCostDisplay();
            UpdateMilestoneDisplay();
            UpdateAffordabilityVisuals();
            UpdateProgressBar();
        }

        private void UpdateVisibility()
        {
            // Show/hide based on whether player should see this generator
            bool shouldBeVisible = _controller.ShouldBeVisible();
            gameObject.SetActive(shouldBeVisible);
        }

        private void UpdateLockState()
        {
            bool isUnlocked = _controller.IsUnlocked;

            if (isUnlocked == _cachedUnlockState)
                return; // No change

            _cachedUnlockState = isUnlocked;

            if (lockedOverlay != null)
            {
                lockedOverlay.SetActive(!isUnlocked);
            }

            if (unlockCostText != null && !isUnlocked)
            {
                BigDouble unlockCost = _controller.GetUnlockCost();
                unlockCostText.text = $"Unlock: {BigNumberFormatter.Format(unlockCost)}";
            }

            // Update unlock button interactability
            if (unlockButton != null && !isUnlocked)
            {
                unlockButton.interactable = _controller.CanAffordUnlock();
            }
        }

        private void UpdateQuantityDisplay()
        {
            int quantity = _controller.GetQuantity();

            if (quantity == _cachedQuantity)
                return; // No change

            _cachedQuantity = quantity;

            if (quantityText != null)
            {
                quantityText.text = quantity > 0 ? quantity.ToString() : "0";
            }
        }

        private void UpdateProductionDisplay()
        {
            BigDouble production = _controller.GetProductionRate();

            if (production == _cachedProduction)
                return; // No change

            _cachedProduction = production;

            if (productionText != null)
            {
                if (production > 0)
                {
                    productionText.text = BigNumberFormatter.FormatRate(production, 2);
                }
                else
                {
                    productionText.text = "Not producing";
                }
            }
        }

        private void UpdateCostDisplay()
        {
            BigDouble cost;
            int amount;

            if (_bulkMode == BulkPurchaseMode.Max)
            {
                amount = _controller.GetMaxAffordableAmount();
                cost = amount > 0 ? _controller.GetCost(amount) : _controller.GetNextCost();
            }
            else
            {
                amount = (int)_bulkMode;
                cost = _controller.GetCost(amount);
            }

            if (cost == _cachedCost)
                return; // No change

            _cachedCost = cost;

            if (costText != null)
            {
                string amountText = _bulkMode == BulkPurchaseMode.Max ? $"Max ({amount})" : $"x{amount}";
                costText.text = $"{amountText}\n{BigNumberFormatter.Format(cost)}";
            }
        }

        private void UpdateMilestoneDisplay()
        {
            int nextMilestone = _controller.GetNextMilestone();

            if (milestoneIndicator != null)
            {
                milestoneIndicator.SetActive(nextMilestone != -1);
            }

            if (milestoneText != null && nextMilestone != -1)
            {
                float progress = _controller.GetMilestoneProgress();
                milestoneText.text = $"Next: {nextMilestone} ({progress * 100:F0}%)";
            }
        }

        private void UpdateAffordabilityVisuals()
        {
            bool canAfford;

            if (!_controller.IsUnlocked)
            {
                canAfford = _controller.CanAffordUnlock();
            }
            else
            {
                int amount = _bulkMode == BulkPurchaseMode.Max ? 
                    _controller.GetMaxAffordableAmount() : (int)_bulkMode;
                
                canAfford = amount > 0 && _controller.CanAfford(amount);
            }

            if (canAfford == _cachedAffordability)
                return; // No change

            _cachedAffordability = canAfford;

            // Update purchase button
            if (purchaseButton != null)
            {
                purchaseButton.interactable = canAfford && _controller.IsUnlocked;
            }

            // Update button color
            if (purchaseButtonImage != null)
            {
                if (!_controller.IsUnlocked)
                {
                    purchaseButtonImage.color = lockedColor;
                }
                else
                {
                    purchaseButtonImage.color = canAfford ? affordableColor : unaffordableColor;
                }
            }
        }

        private void UpdateProgressBar()
        {
            if (productionProgressBar == null)
                return;

            float progress = _controller.GetProductionProgress();
            productionProgressBar.value = progress;
        }

        // === BUTTON HANDLERS ===

        private void OnPurchaseButtonClicked()
        {
            if (!_controller.IsUnlocked)
                return;

            bool success;

            if (_bulkMode == BulkPurchaseMode.Max)
            {
                success = _controller.TryPurchaseMax();
            }
            else
            {
                success = _controller.TryPurchase((int)_bulkMode);
            }

            if (success)
            {
                PlayPurchaseEffect();
                UIEventSystem.Instance.RaisePurchaseAnimationRequested(_controller.GeneratorId);
            }
        }

        private void OnUnlockButtonClicked()
        {
            bool success = _controller.TryUnlock();

            if (success)
            {
                UpdateLockState();
            }
        }

        // === VISUAL EFFECTS ===

        private void PlayPurchaseEffect()
        {
            // Simple flash effect
            if (purchaseButtonImage != null)
            {
                StartCoroutine(FlashPurchaseButton());
            }
        }

        private void PlayProductionEffect()
        {
            // Optional: particle effect, animation, etc.
        }

        private System.Collections.IEnumerator FlashPurchaseButton()
        {
            Color original = purchaseButtonImage.color;
            purchaseButtonImage.color = Color.white;
            
            yield return new WaitForSeconds(purchaseFlashDuration);
            
            purchaseButtonImage.color = original;
        }

        // === BULK PURCHASE MODE ===

        public void SetBulkPurchaseMode(BulkPurchaseMode mode)
        {
            _bulkMode = mode;
            UpdateCostDisplay();
            UpdateAffordabilityVisuals();
        }
    }
}
