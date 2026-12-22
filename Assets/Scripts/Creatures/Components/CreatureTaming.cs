// Assets/Scripts/Creatures/Components/CreatureTaming.cs
using UnityEngine;
using Assets.Scripts.UI.Notifications;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.UI;
using Assets.Scripts.Core;
using Assets.Scripts.Player;
using Unity.Netcode;
using Assets.Scripts.Interactables;
using UnityEngine.AI;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Приручение существа: прогресс, torpor, еда, сохранение.
    /// </summary>
    public class CreatureTaming : MonoBehaviour
    {
        private Creature _creature;

        private float _tamingSaveTimer = 0f;
        private const float TamingSaveInterval = 10f;

        // Тик еды — раз в TICK_INTERVAL (сек). Не каждый кадр (меньше нагрузки,
        // меньше трафика NetworkVariable, кулдаун еды — не нужен).
        private float _nextTickTime = 0f;
        private const float TICK_INTERVAL = 1f;

        private void Awake() => Initialize(GetComponent<Creature>());

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureTaming] Нет Creature на {gameObject.name}!");
        }

        // ==========================================
        // === TICK ===
        // ==========================================

        /// <summary>Тик еды + периодическое сохранение. Вызывается из Creature.Update.</summary>
        public void Tick()
        {
            if (_creature == null) return;
            if (_creature.Data == null) return;
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer) return;

            // Тик — раз в TICK_INTERVAL (не каждый кадр).
            if (Time.time < _nextTickTime) return;
            _nextTickTime = Time.time + TICK_INTERVAL;

            // === Гейт загрузочного экрана ===
            // Работает ТОЛЬКО там, где есть локальный игрок с UI (сингл / хост).
            // На выделенном сервере LocalPlayer == null → мир симулируется всегда,
            // независимо от состояния LoadingScreenManager.
            if (PlayerController.LocalPlayer != null &&
                LoadingScreenManager.Instance != null &&
                LoadingScreenManager.Instance.IsLoading)
                return;

            // Food tick
            if (_creature.knockedOut || _creature.tamed)
            {
                float drain = _creature.knockedOut
                    ? _creature.Data.foodDrainRateKnockedOut
                    : _creature.Data.foodDrainRateTamed;

                if (_creature.tamed)
                {
                    float maxHp = _creature.GetMaxHealth();
                    if (maxHp > 0f && _creature.Health < maxHp)
                    {
                        drain = _creature.Data.foodDrainRateDamaged;
                    }

                }

                // За один тик — drain × TICK_INTERVAL (5 с).
                TickFood(drain * TICK_INTERVAL);

                if (ShouldEat()) TryEatFood();
            }

            // Периодическое сохранение
            if ((_creature.knockedOut || _creature.tamed) &&
                !string.IsNullOrEmpty(_creature.TamingInstanceId))
            {
                _tamingSaveTimer += Time.deltaTime;
                if (_tamingSaveTimer >= TamingSaveInterval)
                {
                    _tamingSaveTimer = 0f;
                    SaveState();
                }
            }
        }

        // ==========================================
        // === ПРИРУЧЕНИЕ ===
        // ==========================================

        public bool AddTamingProgress(float amount)
        {
            if (_creature.tamed) return true;

            _creature.tamingProgress = Mathf.Min(100f, _creature.tamingProgress + amount);
            _creature.NetState?.SetTamingProgress(_creature.tamingProgress);

            if (_creature.tamingProgress >= 100f)
            {
                FinishTaming();
                return true;
            }
            return false;
        }

        public void FinishTaming()
        {
            _creature.tamed = true;
            _creature.tamingProgress = 100f;


            // === Страховка: прирученное существо не может быть ничьим ===
            if (!_creature.HasOwner)
            {
                // Владелец должен был определиться при нокауте или при первом кормлении.
                // Если пусто — это баг определения атакующего, логируем громко.
                Debug.LogError($"[FinishTaming] {_creature.name}: приручение завершено БЕЗ владельца! " +
                               $"Проверь передачу attackerPlayer в TakeDamage.");
            }

            // Дефолтные команды
            var config = _creature.Config;


            _creature.SetFollowing(config.defaultFollowing);
            _creature.SetWandering(config.defaultWandering);
            _creature.SetMating(config.defaultMating);
            _creature.SetTamedBehavior(config.defaultTamedBehavior);
            _creature.SetFollowDistance(config.defaultTamedFollowDistance);
            _creature.RecoverFromKnockout();
            _creature.SetCreatureLayer();

            if (_creature.NetState != null && _creature.NetState.IsSpawned)
            {
                var netState = _creature.NetState;
                netState.SetTamed(true);
                netState.SetTamingProgress(100f);
                netState.SetFollowing(config.defaultFollowing);
                netState.SetWandering(config.defaultWandering);
                netState.SetMating(config.defaultMating);
                netState.SetTamedBehavior(config.defaultTamedBehavior);
                netState.SetFollowDistance(config.defaultTamedFollowDistance);
            }

            SaveState();

            if (_creature.TryGetComponent<Interactables.RadialMenu>(out var menu))
                menu.enabled = true;

            NotificationManager.Instance?.ShowTopNote(
                NotificationType.TameComplete,
                $"{_creature.GetDisplayName()} приручен!",
                playSound: true
            );

            Debug.Log($"[CreatureTaming.FinishTaming] {_creature.name} Приручение завершено!");

            _creature.OnTamed?.Invoke(_creature);
        }

        public void Unclaim()
        {
            if (!_creature.tamed) return;

            // Только сервер (или синглплеер) — иначе локальные изменения не реплицируются.
            if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
                return;

            var config = _creature.Config;

            _creature.tamed = false;
            _creature.ownerPlayerId = "";
            _creature.ownerTribeId = "";
            _creature.tamingProgress = 0f;

            _creature.SetFollowing(false);
            _creature.SetWandering(false);
            _creature.SetMating(false);
            _creature.SetTamedBehavior(config.defaultTamedBehavior);
            _creature.SetFollowDistance(config.defaultTamedFollowDistance);

            if (_creature.NetState != null && _creature.NetState.IsSpawned)
            {
                var netState = _creature.NetState;
                netState.SetTamed(false);
                netState.SetTamingProgress(0f);
                netState.SetFollowing(false);
                netState.SetWandering(false);
                netState.SetMating(false);
                netState.SetTamedBehavior(config.defaultTamedBehavior);
                netState.SetFollowDistance(config.defaultTamedFollowDistance);
            }

            if (!string.IsNullOrEmpty(_creature.TamingInstanceId) && TamingManager.Instance != null)
            {
                TamingManager.Instance.UnregisterCreature(_creature.TamingInstanceId);
                _creature.TamingInstanceId = "";
            }

            // ПРАВКА (Пункт 11b-4): окно закрываем всегда — существо стало диким,
            // доступ к инвентарю потерян. CloseForDestroyedSource работает без LocalPlayer.
            ChestUIManager.Instance?.CloseForDestroyedSource(_creature.Interactable);

            // После Unclaim существо снова дикое. Агент мог «залипнуть»:
            // isStopped, isOnNavMesh=false, enabled=false, пустой путь.
            // Принудительный сброс — как ручное переключение NavMeshAgent в инспекторе.
            if (_creature.Agent != null)
            {
                var agent = _creature.Agent;

                bool wasEnabled = agent.enabled;
                agent.enabled = false;

                // Вернуть на NavMesh, если сошёл (ragdoll / нокаут / приручение).
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                    agent.Warp(hit.position);

                agent.enabled = wasEnabled || true;   // включаем

                if (agent.isOnNavMesh)
                {
                    agent.isStopped = false;
                    agent.autoRepath = true;
                    agent.updateRotation = true;
                    agent.ResetPath();
                }
            }

            if (_creature.WildAI != null)
            {
                _creature.WildAI.SetState(CreatureWildAI.State.Wander);
                _creature.WildAI.ResetWanderState();
            }

            // Стал диким — инвентарь удаляется ВМЕСТЕ с содержимым.
            // Сумка не создаётся, вещи не выпадают (решение по 11b-4).
            var inv = _creature.Interactable.GetInventory();
            if (inv != null)
            {
                Destroy(inv);
                _creature.Interactable.SetInventory(null);
            }

            if (_creature.TryGetComponent<RadialMenu>(out var menu))
            {
                menu.enabled = false;
            }
            _creature.SetCreatureLayer();

            Debug.Log($"[CreatureTaming.Unclaim] [{_creature.gameObject.name}] Unclaimed — стал диким.");
        }

        // ==========================================
        // === TORPOR ===
        // ==========================================

        public void AddTorpor(float amount)
        {
            // Сеть: только сервер. В сингле NetworkManager.Singleton == null — работаем.
            if (Unity.Netcode.NetworkManager.Singleton != null && !Unity.Netcode.NetworkManager.Singleton.IsServer)
                return;

            _creature.torpor = Mathf.Min(_creature.maxTorpor, _creature.torpor + amount);

            // Синхронизация на клиентов
            _creature.NetState?.SetTorpor(_creature.torpor);

            if (!_creature.knockedOut && _creature.torpor >= _creature.maxTorpor)
            {
                _creature.KnockOut();
            }
        }

        // ==========================================
        // === FOOD ===
        // ==========================================

        private void TickFood(float drainRate)
        {

            // _creature.food = Mathf.Max(0f, _creature.food - drainRate * Time.deltaTime);
            _creature.food = Mathf.Max(0f, _creature.food - drainRate);
            _creature.NetState?.SetFood(_creature.food);

            // Debug.Log($"[TickFood] food: {_creature.food}; drainRate: {drainRate};");

            if (_creature.food <= 0f && _creature.Data.starvationDamagePerSecond > 0f)
            {
                _creature.Health = Mathf.Max(0f,
                    // _creature.Health - _creature.Data.starvationDamagePerSecond * Time.deltaTime);
                    _creature.Health - _creature.Data.starvationDamagePerSecond * TICK_INTERVAL);

                if (_creature.Health <= 0f) _creature.Die();
            }
        }

        private bool ShouldEat()
        {
            if (_creature.Data.baseStats.maxFood <= 0f) return false;
            // Кулдаун между порциями: после еды ждём EAT_COOLDOWN,
            // прежде чем есть снова (даже если food всё ещё ниже порога).
            // if (Time.time < _nextEatTime) return false;

            return _creature.food <= _creature.Data.baseStats.maxFood * _creature.Data.foodEatThresholdPercent;
        }

        public bool TryEatFood()
        {
            var inv = _creature.Interactable.GetInventory();

            if (inv == null) { Debug.Log("[TryEatFood]: inv = null"); return false; }
            if (inv?.Data == null) { Debug.Log("[TryEatFood]: inv.Data = null"); return false; }

            if (_creature.Data.tamingFoodPreferences == null ||
                _creature.Data.tamingFoodPreferences.Length == 0) return false;

            var inventoryData = inv.Data;

            foreach (var pref in _creature.Data.tamingFoodPreferences)
            {
                if (pref.food == null) continue;

                var slot = inventoryData.slots.Find(s => !s.IsEmpty && s.item == pref.food);
                if (slot != null)
                {
                    var eaten = slot.item;
                    inventoryData.RemoveItemFromSlot(inventoryData.slots.IndexOf(slot), 1);

                    float recovery = eaten.foodRecoveryAmount > 0f ? eaten.foodRecoveryAmount : 10f;
                    AddFood(recovery);

                    if (!_creature.tamed)
                    {
                        bool finished = AddTamingProgress(pref.progressAmount);

                        if (finished)
                            Debug.Log($"[CreatureTaming.TryEatFood]: {_creature.gameObject.name} cъел {eaten.itemName}, food: {_creature.food:F1}, progress: 100% (ПРИРУЧЕН)");
                        else
                            Debug.Log($"[CreatureTaming.TryEatFood]: {_creature.gameObject.name} cъел {eaten.itemName}, food: {_creature.food:F1}, progress: {_creature.tamingProgress:F1}%");
                    }
                    // else
                    // {
                    //     Debug.Log($"[CreatureTaming.TryEatFood]: {_creature.name} cъел {eaten.itemName}, food: {_creature.food:F1}%");
                    // }

                    SaveState();

                    // _nextEatTime = Time.time + EAT_COOLDOWN;   // кулдаун между порциями
                    return true;
                }
            }
            // Debug.Log($"[TryEatFood]: {_creature.food}");

            // Синхронизация на клиентов
            _creature.NetState?.SetTamingProgress(_creature.tamingProgress);
            _creature.NetState?.SetFood(_creature.food);

            return false;
        }


        public void AddFood(float amount)
        {
            _creature.food = Mathf.Min(_creature.maxFood, _creature.food + amount);
            _creature.NetState?.SetFood(_creature.food);
            _creature.Heal(amount);
        }

        public bool ConsumeFood(float amount)
        {
            _creature.food = Mathf.Max(0f, _creature.food - amount);
            return _creature.food <= 0f;
        }



        /// <summary>
        /// Вызывается, когда игрок КЛАДЁТ подходящую еду в инвентарь нокаутнутого существа.
        /// true = можно класть, false = отказать (PvE-защита чужого приручения).
        /// </summary>
        public bool OnFoodOffered(string playerId)
        {
            if (_creature.tamed || !_creature.knockedOut) return true;
            if (string.IsNullOrEmpty(playerId)) return false;

            // 1. Владельца нет (оглушено существом / средой) — занимаем
            if (!_creature.HasOwner)
            {
                SetOwner(playerId, resetProgress: false);
                return true;
            }

            // 2. Уже наш владелец
            if (_creature.ownerPlayerId == playerId) return true;

            // 3. Один трайб — помогаем, владелец не меняется
            if (SameGroup(_creature.ownerPlayerId, playerId)) return true;

            // 4. Чужой. Перехват разрешён?
            if (!AllowTameSteal) return false;

            SetOwner(playerId, resetProgress: true);   // как в ARK: прогресс обнуляется
            return true;
        }

        private void SetOwner(string playerId, bool resetProgress)
        {
            // Debug.Log($"[Taming.SetOwner] playerId={playerId}");
            _creature.ownerPlayerId = playerId;
            _creature.ownerTribeId = ResolveTribeId(playerId);   // пока всегда ""
            _creature.NetState?.SetOwner(_creature.ownerPlayerId, _creature.ownerTribeId);

            if (resetProgress)
            {
                _creature.tamingProgress = 0f;
                NotificationManager.Instance?.ShowTopNote(
                    NotificationType.TameComplete,
                    $"{_creature.GetDisplayName()}: приручение перехвачено",
                    playSound: false);
            }

            SaveState();
        }

        /// <summary>Один трайб? При отсутствии трайбов сравниваем самих игроков.</summary>
        private bool SameGroup(string ownerA, string playerB)
        {
            string tribeA = _creature.ownerTribeId;
            string tribeB = ResolveTribeId(playerB);

            if (!string.IsNullOrEmpty(tribeA) && !string.IsNullOrEmpty(tribeB))
                return tribeA == tribeB;

            return ownerA == playerB;   // трайбов нет → «группа» = сам игрок
        }

        private string ResolveTribeId(string playerId) => "";   // заглушка до системы трайбов

        private bool AllowTameSteal => true;   // потом из GameSettings (PvP/PvE)

        private void SaveState()
        {
            if (!string.IsNullOrEmpty(_creature.TamingInstanceId))
                TamingManager.Instance?.UpdateSave(_creature.TamingInstanceId);
        }


    }
}