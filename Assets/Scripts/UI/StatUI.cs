// Assets/Scripts/UI/StatUI.cs
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Assets.Scripts.Core;
using Assets.Scripts.Utils;
using Assets.Scripts.Player;

namespace Assets.Scripts.UI
{
    /// <summary>
    /// Строка стата (HUD или инвентарь). Хранит ссылки на визуальные элементы,
    /// подписывается на события систем конкретного игрока и обновляет отображение.
    /// Не ищет LocalPlayer самостоятельно — системы передаются через Initialize.
    /// </summary>
    public class StatUI : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Текст с названием стата.")]
        public TMP_Text nameLabel;

        [Tooltip("Текст со значением стата (формат зависит от конфига).")]
        public TMP_Text valueLabel;

        [Tooltip("Кнопка '+' для распределения очков статов. Может быть null для HUD-строк.")]
        public Button plusButton;

        [Tooltip("Иконка стата (основная, для инвентаря/экрана прокачки).")]
        public Image iconImage;

        [Tooltip("Полоса заполнения значения (для инвентаря/экрана прокачки).")]
        public Image valueBarFill;

        [Tooltip("Иконка стата в HUD.")]
        public Image HUDIconImage;

        [Tooltip("Полоса заполнения иконки в HUD.")]
        public Image HUDIconImageFill;

        [Header("Icons")]
        public Sprite XPIcon;
        public Sprite healthIcon;
        public Sprite staminaIcon;
        public Sprite oxygenIcon;
        public Sprite foodIcon;
        public Sprite waterIcon;
        public Sprite weightIcon;
        public Sprite damageIcon;
        public Sprite speedIcon;
        public Sprite craftingIcon;
        public Sprite fortitudeIcon;
        public Sprite torporIcon;

        [Header("Config")]
        [Tooltip("Тип стата. Должен быть назначен ДО вызова Initialize.")]
        public StatType statType;

        private StatConfigData _config;
        private PlayerProgress _playerProgress;
        private PlayerSurvivalSystem _survivalSystem;

        /// <summary>
        /// Инициализация строки системами конкретного игрока.
        /// Читает конфиг по уже назначенному statType, подписывается на события
        /// и делает первый Refresh. Можно вызывать повторно при смене игрока —
        /// старые подписки снимутся, новые установятся.
        /// </summary>
        /// <param name="progress">Система прогресса игрока.</param>
        /// <param name="survival">Система выживания игрока.</param>
        public void Initialize(PlayerProgress progress, PlayerSurvivalSystem survival)
        {
            Unsubscribe();

            _playerProgress = progress;
            _survivalSystem = survival;

            // Конфиг читаем здесь, а не в Awake: statType назначается HUDView/InventoryManager
            // уже после Instantiate, то есть после Awake.
            _config = StatConfigManager.Get(statType);
            if (_config == null)
                Debug.LogError($"[StatUI] Нет конфига для {statType}");

            Subscribe();
            Refresh();
        }

        private void OnEnable()
        {
            Subscribe();
            Refresh();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        /// <summary>
        /// Подписывается на события систем игрока. Идемпотентно:
        /// повторный вызов не создаёт двойных подписок.
        /// </summary>
        private void Subscribe()
        {
            if (_playerProgress != null)
            {
                _playerProgress.OnProgressChanged -= Refresh;
                _playerProgress.OnProgressChanged += Refresh;
            }

            if (_survivalSystem != null)
            {
                _survivalSystem.OnSurvivalStatsChanged -= Refresh;
                _survivalSystem.OnSurvivalStatsChanged += Refresh;
            }
        }

        /// <summary>
        /// Снимает подписки с событий систем игрока.
        /// </summary>
        private void Unsubscribe()
        {
            if (_playerProgress != null)
                _playerProgress.OnProgressChanged -= Refresh;

            if (_survivalSystem != null)
                _survivalSystem.OnSurvivalStatsChanged -= Refresh;
        }

        /// <summary>
        /// Обновляет отображение строки по текущим данным систем игрока.
        /// Вызывается по событиям, а также вручную из Initialize/OnEnable.
        /// </summary>
        public void Refresh()
        {
            if (_config == null) return;

            if (nameLabel != null)
                nameLabel.text = _config.displayName;

            float currentValue = 0f;
            float maxValue = 0f;

            if (statType == StatType.Oxygen)
            {
                if (_survivalSystem != null && HUDIconImage != null)
                    HUDIconImage.gameObject.SetActive(_survivalSystem.IsUnderwater);
            }

            if (statType == StatType.XP)
            {
                if (_playerProgress != null)
                {
                    currentValue = _playerProgress.Experience;
                    maxValue = _playerProgress.GetTotalXPForLevel(_playerProgress.Level + 1);
                }
            }
            else
            {
                if (_playerProgress != null)
                    maxValue = _playerProgress.GetMaxValue(statType, _config.baseValue, _config.affectsMaxValue);
                else
                    maxValue = _config.baseValue;

                if (_config.isDynamic)
                    currentValue = GetCurrentFromSurvival(statType, maxValue);
                else
                    currentValue = maxValue;
            }

            if (valueLabel != null)
            {
                string formattedCurrentValue = NumberFormatter.WithOneDecimal(currentValue);
                string formattedMaxValue = NumberFormatter.WithOneDecimal(maxValue);
                string text = _config.displayFormat switch
                {
                    StatConfigData.DisplayFormat.ValueSlashMax => $"{formattedCurrentValue} / {formattedMaxValue}",
                    StatConfigData.DisplayFormat.Percentage => $"{formattedCurrentValue}%",
                    StatConfigData.DisplayFormat.DecimalOnly => formattedCurrentValue,
                    _ => "ERR"
                };
                valueLabel.text = text;
            }

            float fillAmount = maxValue > 0 ? Mathf.Clamp01(currentValue / maxValue) : 0f;

            if (valueBarFill != null)
                valueBarFill.fillAmount = fillAmount;

            if (HUDIconImageFill != null)
                HUDIconImageFill.fillAmount = fillAmount;

            if (plusButton != null)
            {
                plusButton.gameObject.SetActive(_config.showPlusButton);
                plusButton.interactable = _playerProgress != null && _playerProgress.StatPointsAvailable > 0;
            }

            UpdateIcon();
        }

        /// <summary>
        /// Обработчик нажатия на кнопку '+'. Распределяет очко стата
        /// и обновляет отображение. Назначается в инспекторе на OnClick кнопки.
        /// </summary>
        public void OnPlusClicked()
        {
            if (_playerProgress != null)
                _playerProgress.AllocateStatPoint(statType);
            Refresh();
        }

        /// <summary>
        /// Включает/выключает кнопку '+'. Защищено от null plusButton.
        /// </summary>
        /// <param name="interactable">true — кнопка доступна, false — заблокирована.</param>
        public void SetPlusButtonInteractable(bool interactable)
        {
            if (plusButton == null) return;
            plusButton.interactable = interactable;
        }

        /// <summary>
        /// Возвращает текущее значение динамической статы из PlayerSurvivalSystem.
        /// Для стат без "текущего" состояния (MeleeDamage, Speed и т.п.) возвращает defaultMax.
        /// Если система ещё не привязана — тоже возвращает defaultMax.
        /// </summary>
        private float GetCurrentFromSurvival(StatType type, float defaultMax)
        {
            if (_survivalSystem == null)
                return defaultMax;

            return type switch
            {
                StatType.Health => _survivalSystem.Health,
                StatType.Stamina => _survivalSystem.Stamina,
                StatType.Oxygen => _survivalSystem.Oxygen,
                StatType.Food => _survivalSystem.Food,
                StatType.Water => _survivalSystem.Water,
                StatType.Weight => _survivalSystem.Weight,
                StatType.Torpor => _survivalSystem.Torpor,
                _ => defaultMax
            };
        }

        private Sprite GetIconForStat(StatType type) => type switch
        {
            StatType.XP => XPIcon,
            StatType.Health => healthIcon,
            StatType.Stamina => staminaIcon,
            StatType.Oxygen => oxygenIcon,
            StatType.Food => foodIcon,
            StatType.Water => waterIcon,
            StatType.Weight => weightIcon,
            StatType.MeleeDamage => damageIcon,
            StatType.MovementSpeed => speedIcon,
            StatType.CraftingSpeed => craftingIcon,
            StatType.Fortitude => fortitudeIcon,
            StatType.Torpor => torporIcon,
            _ => null
        };

        /// <summary>
        /// Обновляет иконки стата во всех назначенных Image.
        /// </summary>
        private void UpdateIcon()
        {
            Sprite sprite = GetIconForStat(statType);

            void SetSprite(Image img)
            {
                if (img == null) return;

                if (sprite != null)
                {
                    img.sprite = sprite;
                    img.enabled = true;
                }
                else
                {
                    img.enabled = false;
                }
            }

            SetSprite(iconImage);
            SetSprite(HUDIconImage);
            SetSprite(HUDIconImageFill);
        }
    }
}