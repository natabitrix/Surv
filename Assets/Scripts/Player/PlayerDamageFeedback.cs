// Assets/Scripts/Player/PlayerDamageFeedback.cs
using Assets.Scripts.Core;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Фидбек при получении урона игроком:
    /// тряска камеры, звук (рандом из массива), красная вспышка на экране.
    /// </summary>
    public class PlayerDamageFeedback : MonoBehaviour
    {
        private CinemachineImpulseSource _impulseSource;
        private PlayerSurvivalSystem _survivalSystem;

        [Tooltip("Сила тряски на единицу урона.")]
        [SerializeField] private float _impulsePerDamage = 0.05f;
        [Tooltip("Максимальная сила тряски (ограничение сверху).")]
        [SerializeField] private float _maxImpulse = 1.5f;

        [Header("Audio")]
        [Tooltip("Клипы боли. Выбирается случайный при каждом ударе.")]
        [SerializeField] private AudioClip[] _hurtClips;
        [Range(0, 1)][SerializeField] private float _hurtVolume = 0.7f;

        [Header("Screen Flash (Vignette)")]
        [SerializeField] private Image _damageVignette;
        [Tooltip("Пиковая alpha вспышки.")]
        [Range(0, 1)][SerializeField] private float _flashPeak = 0.5f;
        [Tooltip("Скорость затухания (alpha/сек).")]
        [SerializeField] private float _flashFadeSpeed = 2f;

        private float _currentVignetteAlpha;
        private bool _subscribed = false;
        private int _lastHurtClipIndex = -1;

        private bool _isBound;
        private bool _isActive;

        /// <summary>True после Bind() — система выживания привязана.</summary>
        public bool IsBound => _isBound;

        /// <summary>True после Activate() — фидбек обслуживает локального игрока.</summary>
        public bool IsActive => _isActive;

        private void Awake()
        {
            _impulseSource = GetComponent<CinemachineImpulseSource>();
            if (_impulseSource == null)
                Debug.LogError($"CinemachineImpulseSource is missing on {gameObject.name}!", this);

            if (_damageVignette != null)
                SetVignetteAlpha(0f);

            // Получаем компонент с этого же объекта
            _survivalSystem = GetComponent<PlayerSurvivalSystem>();
            if (_survivalSystem == null)
            {
                Debug.LogWarning("[PlayerDamageFeedback] PlayerSurvivalSystem not found on this player!", this);
            }
        }

        /// <summary>
        /// Шаг 3 оркестратора: привязка системы выживания своего игрока.
        /// Для чужих болванчиков НЕ вызывается.
        /// </summary>
        public void Bind(PlayerSurvivalSystem survival)
        {
            _survivalSystem = survival != null ? survival : _survivalSystem;
            _isBound = true;
        }

        /// <summary>
        /// Шаг 5 оркестратора: включает фидбек локального игрока и подписывается на урон.
        /// Идемпотентно.
        /// </summary>
        public void Activate()
        {
            if (_isActive) return;

            if (!_isBound || _survivalSystem == null)
            {
                Debug.LogError("[PlayerDamageFeedback] Activate вызван до Bind()!", this);
                return;
            }

            TrySubscribe();
            _isActive = true;
        }

        /// <summary>
        /// Выключает фидбек: снимает подписку и гасит вспышку.
        /// Вызывается для болванчика, при смерти и при деспавне.
        /// </summary>
        public void Deactivate()
        {
            _isActive = false;
            Unsubscribe();
            _currentVignetteAlpha = 0f;
            SetVignetteAlpha(0f);
        }

        /// <summary>
        /// Снимает подписку на урон. Безопасно вызывать повторно.
        /// </summary>
        private void Unsubscribe()
        {
            if (_subscribed && _survivalSystem != null)
                _survivalSystem.OnPlayerDamaged -= HandlePlayerDamaged;
            _subscribed = false;
        }

        /// <summary>
        /// Снятие подписки и гашение вспышки при выключении компонента (смерть/деспавн).
        /// </summary>
        private void OnDisable()
        {
            Unsubscribe();
            _currentVignetteAlpha = 0f;
            SetVignetteAlpha(0f);
        }

        private void TrySubscribe()
        {
            if (_subscribed) return;
            if (_survivalSystem == null) return;

            _survivalSystem.OnPlayerDamaged += HandlePlayerDamaged;
            _subscribed = true;
        }

        private void Update()
        {
            if (!_isActive) return;

            if (_currentVignetteAlpha > 0f)
            {
                _currentVignetteAlpha = Mathf.Max(0f, _currentVignetteAlpha - _flashFadeSpeed * Time.deltaTime);
                SetVignetteAlpha(_currentVignetteAlpha);
            }
        }

        private void HandlePlayerDamaged(float damage)
        {
            // Фидбек только у активного локального игрока.
            // Болванчик не активирован оркестратором — сюда не попадёт.
            if (!_isActive) return;
            
            // 1. Тряска камеры
            if (_impulseSource != null)
            {
                float force = Mathf.Min(damage * _impulsePerDamage, _maxImpulse);
                _impulseSource.GenerateImpulse(force);
            }

            // 2. Звук
            if (_hurtClips != null && _hurtClips.Length > 0)
            {
                int index;

                if (_hurtClips.Length == 1)
                {
                    index = 0;
                }
                else
                {
                    do { index = Random.Range(0, _hurtClips.Length); }
                    while (index == _lastHurtClipIndex);
                }

                _lastHurtClipIndex = index;
                AudioClip clip = _hurtClips[index];

                if (clip != null)
                {
                    float globalVolume = AudioManager.Instance != null
                        ? AudioManager.Instance.masterVolume
                        : 1f;

                    AudioSource.PlayClipAtPoint(
                        clip,
                        transform.position,
                        globalVolume * _hurtVolume);
                }
            }

            // 3. Вспышка — просто сброс на пик
            _currentVignetteAlpha = _flashPeak;
            SetVignetteAlpha(_currentVignetteAlpha);
        }

        private void SetVignetteAlpha(float alpha)
        {
            if (_damageVignette == null) return;

            Color c = _damageVignette.color;
            c.a = alpha;
            _damageVignette.color = c;
        }
    }
}