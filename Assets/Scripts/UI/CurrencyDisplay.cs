using UnityEngine;
using TMPro;
using BreakInfinity;
using IdleGame.Core;

namespace IdleGame.UI
{
    /// <summary>
    /// Displays player's current currency with formatted numbers.
    /// Updates only when currency changes (event-driven, no Update() loop).
    /// </summary>
    public class CurrencyDisplay : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TextMeshProUGUI currencyText;
        [SerializeField] private TextMeshProUGUI productionRateText;

        [Header("Settings")]
        [SerializeField] private NotationType notationType = NotationType.ShortScale;
        [SerializeField] private int decimalPlaces = 2;
        [SerializeField] private bool showProductionRate = true;
        [SerializeField] private float productionRateUpdateInterval = 0.5f;

        // === STATE ===

        private BigDouble _currentCurrency;
        private BigDouble _currentProductionRate;
        private float _productionRateTimer;

        // === INITIALIZATION ===

        public void Initialize()
        {
            // Subscribe to currency change events
            GameEventSystem.Instance.OnCurrencyChanged += OnCurrencyChanged;

            // Initial update
            Refresh();
        }

        private void OnDestroy()
        {
            // Unsubscribe from events
            if (GameEventSystem.Instance != null)
            {
                GameEventSystem.Instance.OnCurrencyChanged -= OnCurrencyChanged;
            }
        }

        // === UPDATE ===

        private void Update()
        {
            // Only update production rate periodically (not every frame)
            if (showProductionRate && productionRateText != null)
            {
                _productionRateTimer += Time.deltaTime;
                
                if (_productionRateTimer >= productionRateUpdateInterval)
                {
                    UpdateProductionRate();
                    _productionRateTimer = 0f;
                }
            }
        }

        // === DISPLAY UPDATE ===

        private void OnCurrencyChanged(BigDouble newAmount)
        {
            _currentCurrency = newAmount;
            UpdateCurrencyDisplay();
        }

        private void UpdateCurrencyDisplay()
        {
            if (currencyText == null)
                return;

            string formatted = BigNumberFormatter.Format(_currentCurrency, decimalPlaces, notationType);
            currencyText.text = formatted;
        }

        private void UpdateProductionRate()
        {
            if (productionRateText == null || !showProductionRate)
                return;

            BigDouble rate = EconomyManager.Instance.GetTotalProductionRate();
            
            if (rate != _currentProductionRate)
            {
                _currentProductionRate = rate;
                string formatted = BigNumberFormatter.FormatRate(rate, decimalPlaces, notationType);
                productionRateText.text = formatted;
            }
        }

        // === PUBLIC API ===

        public void Refresh()
        {
            _currentCurrency = EconomyManager.Instance.Currency;
            UpdateCurrencyDisplay();
            UpdateProductionRate();
        }

        public void SetNotationType(NotationType type)
        {
            notationType = type;
            UpdateCurrencyDisplay();
            UpdateProductionRate();
        }

        public void SetDecimalPlaces(int places)
        {
            decimalPlaces = Mathf.Clamp(places, 0, 4);
            UpdateCurrencyDisplay();
            UpdateProductionRate();
        }
    }
}
