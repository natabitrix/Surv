// Assets/Scripts/Player/AnimationEvents.cs
using Assets.Scripts.Player.Data;
using UnityEngine;

namespace Assets.Scripts.Player
{
    /// <summary>
    /// Проксирует Animation Events из Animator в системы игрока.
    /// Висит на дочернем объекте модели (рядом с Animator).
    /// Для болванчиков все методы — no-op через null-check'и:
    /// NetworkAnimator проигрывает анимации на всех клиентах,
    /// но _settings/_controller/_playerInteraction будут null.
    /// </summary>
    public class AnimationEvents : MonoBehaviour
    {
        private PlayerMovementSettings _settings;
        private CharacterController _controller;
        private PlayerInteraction _playerInteraction;
        private PlayerRangedCombat _playerRangedCombat;

        private void Start()
        {
            // Берём СВОЙ PlayerController, а не LocalPlayer.
            var pc = GetComponentInParent<PlayerController>();
            if (pc == null) return;

            _controller = pc.CharacterController;
            _settings = pc.settings;

            if (pc.TryGetComponent<PlayerInteraction>(out var interact))
                _playerInteraction = interact;

            if (pc.TryGetComponent<PlayerRangedCombat>(out var ranged))
                _playerRangedCombat = ranged;

            // Болванчик: ссылки могут быть null (компоненты деактивированы оркестратором).
            // Не отключаем enabled — NetworkAnimator всё равно вызовет события.
            // Вместо этого каждый метод проверяет свои зависимости.
        }

        // ==========================================
        // === AUDIO EVENTS ===
        // ==========================================

        /// <summary>
        /// Звук шага. Вызывается из анимации ходьбы/бега.
        /// </summary>
        public void OnFootstep(AnimationEvent animationEvent)
        {
            if (_settings == null || _controller == null) return;
            if (_settings.FootstepAudioClips == null || _settings.FootstepAudioClips.Length == 0) return;
            if (animationEvent.animatorClipInfo.weight <= 0.5f) return;

            var index = Random.Range(0, _settings.FootstepAudioClips.Length);
            AudioClip clip = _settings.FootstepAudioClips[index];

            float globalVolume = AudioManager.Instance != null
                ? AudioManager.Instance.masterVolume
                : 1f;

            float finalVolume = globalVolume * _settings.FootstepAudioVolume;
            PlaySoundAtPosition(clip, transform.TransformPoint(_controller.center), finalVolume);
        }

        /// <summary>
        /// Звук приземления. Вызывается из анимации прыжка/падения.
        /// </summary>
        public void OnLand(AnimationEvent animationEvent)
        {
            if (_settings == null || _controller == null) return;
            if (_settings.LandingAudioClip == null) return;
            if (animationEvent.animatorClipInfo.weight <= 0.4f) return;

            float globalVolume = AudioManager.Instance != null
                ? AudioManager.Instance.masterVolume
                : 1f;

            float finalVolume = globalVolume * _settings.FootstepAudioVolume;
            PlaySoundAtPosition(_settings.LandingAudioClip, transform.TransformPoint(_controller.center), finalVolume);
        }

        private void PlaySoundAtPosition(AudioClip clip, Vector3 position, float volume)
        {
            if (clip == null) return;

            GameObject soundObj = new GameObject("TempSound");
            soundObj.transform.position = position;

            AudioSource source = soundObj.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = volume;
            source.spatialBlend = 1f;
            source.Play();

            Destroy(soundObj, clip.length + 0.1f);
        }

        // ==========================================
        // === INTERACTION EVENTS ===
        // ==========================================

        /// <summary>
        /// Завершение взаимодействия (подбор, открытие двери).
        /// Проксирует в PlayerInteraction.OnInteractFinishedAnimationEvent().
        /// </summary>
        public void OnInteractFinished()
        {
            if (_playerInteraction != null)
                _playerInteraction.OnInteractFinishedAnimationEvent();
        }

        /// <summary>Overload для Animation Event с int-параметром.</summary>
        public void OnInteractFinished(int value)
        {
            if (_playerInteraction != null)
                _playerInteraction.OnInteractFinishedAnimationEvent();
        }

        /// <summary>Alias для совместимости с разными именами в анимациях.</summary>
        public void OnInteractFinishedAnimationEvent()
        {
            if (_playerInteraction != null)
                _playerInteraction.OnInteractFinishedAnimationEvent();
        }

        // ==========================================
        // === OPEN INVENTORY EVENTS ===
        // ==========================================

        /// <summary>
        /// Завершение анимации открытия инвентаря (сундук/труп по F).
        /// Проксирует в PlayerInteraction.OnOpenInventoryFinisheddAnimationEvent().
        /// Внимание: метод в PlayerInteraction исторически имеет опечатку (две 'd').
        /// </summary>
        public void OnOpenInventoryFinished()
        {
            if (_playerInteraction != null)
                _playerInteraction.OnOpenInventoryFinisheddAnimationEvent();
        }

        /// <summary>Overload для Animation Event с int-параметром.</summary>
        public void OnOpenInventoryFinished(int value)
        {
            if (_playerInteraction != null)
                _playerInteraction.OnOpenInventoryFinisheddAnimationEvent();
        }

        /// <summary>Alias с опечаткой для совместимости со старыми анимациями.</summary>
        public void OnOpenInventoryFinishedd()
        {
            if (_playerInteraction != null)
                _playerInteraction.OnOpenInventoryFinisheddAnimationEvent();
        }

        /// <summary>Полный alias с опечаткой.</summary>
        public void OnOpenInventoryFinisheddAnimationEvent()
        {
            if (_playerInteraction != null)
                _playerInteraction.OnOpenInventoryFinisheddAnimationEvent();
        }

        // ==========================================
        // === COMBAT EVENTS ===
        // ==========================================

        /// <summary>
        /// Завершение анимации атаки. Проксирует в PlayerInteraction.OnAttackInteractFinished().
        /// </summary>
        public void OnAttackInteractFinished()
        {
            if (_playerInteraction != null)
                _playerInteraction.OnAttackInteractFinished();
        }

        /// <summary>Overload для Animation Event с int-параметром.</summary>
        public void OnAttackInteractFinished(int value)
        {
            if (_playerInteraction != null)
                _playerInteraction.OnAttackInteractFinished();
        }

        /// <summary>
        /// Релиз стрелы из лука. Проксирует в PlayerRangedCombat.SpawnArrow().
        /// </summary>
        public void OnArrowReleased()
        {
            if (_playerRangedCombat != null)
                _playerRangedCombat.SpawnArrow();
        }
    }
}