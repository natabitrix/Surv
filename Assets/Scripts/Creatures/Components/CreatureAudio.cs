// Assets/Scripts/Creatures/Components/CreatureAudio.cs
using UnityEngine;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Звуки существа: шаги, атака, урон, смерть.
    /// Методы SoundOn* вызываются через Animation Events.
    /// </summary>
    public class CreatureAudio : MonoBehaviour
    {
        private Creature _creature;

        // === Кэш из CreatureData ===
        private AudioClip _footstepClip;
        private float _footstepVolume = 0.5f;
        private AudioClip _attackClip;
        private float _attackVolume = 0.5f;
        private AudioClip _takeDamageClip;
        private float _takeDamageVolume = 0.5f;
        private AudioClip _deathClip;
        private float _deathVolume = 0.5f;

        public AudioClip DeathClip => _deathClip;
        public float DeathVolume => _deathVolume;


        private void Awake() => Initialize(GetComponent<Creature>());

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureAudio] Нет Creature на {gameObject.name}!");
        }

        /// <summary>Инициализация клипов из CreatureData. Вызывается из Creature.Awake.</summary>
        public void Initialize(CreatureData data)
        {
            if (data == null) return;

            _footstepClip = data.footstepClip;
            _footstepVolume = data.footstepVolume;
            _attackClip = data.attackClip;
            _attackVolume = data.attackVolume;
            _takeDamageClip = data.takeDamageClip;
            _takeDamageVolume = data.takeDamageVolume;
            _deathClip = data.deathClip;
            _deathVolume = data.deathVolume;
        }

        // ==========================================
        // === ANIMATION EVENTS ===
        // ==========================================

        public void SoundOnFootstep(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                PlaySound(_footstepClip, _footstepVolume);
            }
        }

        public void SoundOnAttack(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                PlaySound(_attackClip, _attackVolume);
            }
        }

        public void SoundOnTakeDamage(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.2f)
            {
                PlaySound(_takeDamageClip, _takeDamageVolume);
            }
        }

        public void SoundOnDeath(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.2f)
            {
                PlaySound(_deathClip, _deathVolume);
            }
        }

        // ==========================================
        // === PUBLIC API ===
        // ==========================================

        /// <summary>Воспроизвести звук смерти (из Creature.Die).</summary>
        public void PlayDeathSound()
        {
            PlaySound(_deathClip, _deathVolume);
        }

        public void PlaySound(AudioClip audioClip, float audioClipVolume)
        {
            if (audioClip == null) return;

            float globalVolume = 1f;
            if (AudioManager.Instance != null)
            {
                globalVolume = AudioManager.Instance.masterVolume;
            }

            float finalVolume = globalVolume * audioClipVolume;

            GameObject soundObj = new GameObject($"{audioClip.name}");
            soundObj.transform.position = transform.position;

            AudioSource source = soundObj.AddComponent<AudioSource>();
            source.clip = audioClip;
            source.volume = finalVolume;
            source.spatialBlend = 1f;
            source.Play();

            Destroy(soundObj, audioClip.length + 0.1f);
        }
    }
}