// Assets/Scripts/UI/HUDManager.cs
using System.Collections;
using UnityEngine;
using Assets.Scripts.Player;

namespace Assets.Scripts.UI
{
    /// <summary>
    /// Глобальный менеджер HUD. Живёт на сцене (или в глобальном сервисе).
    /// Ждёт появления локального игрока, создаёт HUDView и инициализирует его.
    /// Один HUD на клиент: у каждого клиента свой LocalPlayer.
    /// Поддерживает перепривязку при смене/респавне локального игрока.
    /// </summary>
    public class HUDManager : MonoBehaviour
    {
        [Header("Префаб HUD")]
        [Tooltip("Ассет префаба HUD из Project. Менеджер создаёт его экземпляр и инициализирует.")]
        [SerializeField] private HUDView hudPrefab;

        private HUDView _hud;
        private PlayerController _boundPlayer;

        /// <summary>
        /// Ждёт появления локального игрока и создаёт/привязывает HUD.
        /// Если у вас есть событие смены локального игрока — подпишитесь на него,
        /// чтобы HUD перепривязывался без перезагрузки сцены.
        /// </summary>
        private IEnumerator Start()
        {
            while (PlayerController.LocalPlayer == null)
                yield return null;

            BindToLocalPlayer(PlayerController.LocalPlayer);

            // Если у вас есть событие смены локального игрока — подпишитесь:
            // PlayerController.OnLocalPlayerChanged += BindToLocalPlayer;
        }

        /// <summary>
        /// Привязывает HUD к указанному игроку. При повторном вызове с тем же игроком
        /// ничего не делает. При смене игрока переинициализирует существующий HUD
        /// новыми системами (старые подписки StatUI снимутся, новые установятся).
        /// </summary>
        /// <param name="player">Локальный игрок, чьи статы должен показывать HUD.</param>
        private void BindToLocalPlayer(PlayerController player)
        {
            if (player == null || _boundPlayer == player) return;

            _boundPlayer = player;

            if (_hud == null)
                _hud = Instantiate(hudPrefab);

            var progress = player.GetComponent<PlayerProgress>();
            var survival = player.GetComponent<PlayerSurvivalSystem>();

            if (progress == null || survival == null)
            {
                Debug.LogError($"[HUDManager] Player {player.name} missing PlayerProgress or PlayerSurvivalSystem!");
                return;
            }

            _hud.Initialize(progress, survival);
            _hud.SetVisible(true);
        }

        /// <summary>
        /// Показывает или скрывает HUD. Если экземпляр ещё не создан —
        /// создаёт его (при наличии локального игрока) и показывает.
        /// Вызывается из UIManager при смерти/респавне/паузе.
        /// </summary>
        /// <param name="visible">true — показать, false — скрыть.</param>
        public void SetVisible(bool visible)
        {
            if (_hud == null)
            {
                // Если HUD ещё не создан, но игрок есть — создаём и показываем
                if (PlayerController.LocalPlayer != null)
                    BindToLocalPlayer(PlayerController.LocalPlayer);
            }

            _hud?.SetVisible(visible);
        }

        /// <summary>Показать HUD.</summary>
        public void Show() => SetVisible(true);

        /// <summary>Скрыть HUD.</summary>
        public void Hide() => SetVisible(false);

        private void OnDestroy()
        {
            // PlayerController.OnLocalPlayerChanged -= BindToLocalPlayer;
            _hud = null;
            _boundPlayer = null;
        }
    }
}