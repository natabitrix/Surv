using UnityEngine;
using Assets.Scripts.Interactables;
using Assets.Scripts.Player;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Items;
using Assets.Scripts.Effects;
using Assets.Scripts.Audio;
using Assets.Scripts.Core;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Creatures;
using Assets.Scripts.Loot;

namespace Assets.Scripts.Corpses
{
    public class Corpse : MonoBehaviour, IInteractable, IImpactSoundProvider, IInventorySource
    {

        public bool IsDragging { get; private set; }
        public bool IsHarvested { get; private set; } = false;

        [Header("Inventory")]
        [SerializeField] private ChestInventory _inventory;
        // private bool _isOpen = false;

        public LootEntry[] inventoryLootTable;

        [System.Serializable]
        public struct ResourceDrop
        {
            public Item item;
            public int totalAmount;
        }

        [Header("Harvest Visuals & Audio")]

        public Shatterer shatterer;
        public HitDecaler hitDecaler;
        public Animator animator;

        public ImpactType GetImpactType()
        {
            // Если это труп существа — берем тип из его данных
            if (_creature != null && _creature.Data != null)
                return _creature.Data.impactType;

            // Fallback для игрока или неизвестных трупов
            return ImpactType.Flesh;
        }

        public ResourceDrop[] harvestDrops;
        public int maxHarvestHits = 5;

        private float _corpseDisappearTime = 300f;

        [Header("Persistence")]
        public string InstanceId { get; set; }
        public string OwnerPlayerId { get; set; } = "player_001";
        public string CorpseId { get; set; } = "Unknown";

        private Creature _creature;

        private Rigidbody _dragRigidbody;
        // private Transform _centerBone;
        private RagdollController _ragdollController;
        private Collider _interactionCollider;
        // private Transform _interactionAnchor;
        private ParticleSystem _breakEffect;

        [Header("Заполнять если компонент добавлен вручную")]
        public Rigidbody dragRigidbody;
        public Transform centerBone;
        public Collider interactionCollider;
        public Transform interactionAnchor;
        public ParticleSystem breakEffect;

        private string _corpseName = "";
        private int _harvestHits = 0;
        private int[] _remainingAmounts;
        private bool _isDepleted = false;
        private Coroutine _despawnCoroutine;


        public string GetDisplayName()
        {
            string corpseCreatureName = (_creature != null) ? _creature.GetDisplayName() : _corpseName;

            return $"Труп {corpseCreatureName}";
        }

        private void Awake()
        {
            _corpseDisappearTime = SessionMode.CorpseLifetime;

            if (_ragdollController == null)
                _ragdollController = GetComponent<RagdollController>();

            _creature = GetComponent<Creature>();


            // труп из сейва / уже мёртвое существо
            if (_creature != null)
                enabled = _creature.IsDead();

            if (_creature != null)
            {
                _dragRigidbody = _creature.CorpseDragRigidbody;
                _interactionCollider = _creature.InteractionCollider;
                _breakEffect = _creature.DamageEffect;
            }
            else
            {
                if (dragRigidbody != null) _dragRigidbody = dragRigidbody;
                if (interactionCollider != null) _interactionCollider = interactionCollider;
                if (breakEffect != null) _breakEffect = breakEffect;
            }

            if (shatterer == null) shatterer = GetComponent<Shatterer>();
            if (hitDecaler == null) hitDecaler = GetComponent<HitDecaler>();

            if (CorpseManager.Instance != null && !string.IsNullOrEmpty(InstanceId))
                CorpseManager.Instance.UnregisterCorpse(InstanceId);

        }

        private void Start()
        {
            if (_despawnCoroutine != null) StopCoroutine(_despawnCoroutine);
            _despawnCoroutine = StartCoroutine(DespawnAfterTime());
        }

        public void InitializeCorpse()
        {
            if (harvestDrops != null && harvestDrops.Length > 0)
            {
                _remainingAmounts = new int[harvestDrops.Length];
                for (int i = 0; i < harvestDrops.Length; i++)
                {
                    _remainingAmounts[i] = harvestDrops[i].totalAmount;
                }
            }
        }

        public InteractType GetInteractType() => InteractType.OpenTargetInventory;
        public InteractType GetInteractType2() => InteractType.Interact;

        // === IInventorySource ===
        public ChestInventory GetInventory() => _inventory;
        public bool HasInventory() => _inventory != null;
        public bool ShouldDetachAfterInteract() => _isDepleted;

        /// <summary>
        /// передать трупу уже существующий инвентарь
        /// (например, инвентарь нокаутнутого/прирученного существа при смерти).
        /// </summary>
        public void SetInventory(ChestInventory inventory) => _inventory = inventory;

        public void OnInventoryOpened() { }
        public void OnInventoryClosed() { }

        public void Interact(InteractContext context)
        {
            if (!enabled || (_isDepleted && context.IsAttack)) return;

            if (IsDragging) StopDragging();

            if (context.IsAttack)
            {
                // Клиент: только визуал + RPC на сервер, без локального DistributeResources
                bool isServer = Unity.Netcode.NetworkManager.Singleton == null
                                || Unity.Netcode.NetworkManager.Singleton.IsServer;

                if (!isServer)
                {
                    Vector3 hitPos = context.PlayerInteraction.GetTargetHitPosition();
                    Vector3 hitNorm = context.PlayerInteraction.GetTargetHitNormal();
                    PlayBreakEffect(hitPos, hitNorm, true);

                    var netState = GetComponent<Assets.Scripts.Creatures.Components.CreatureNetworkState>();
                    if (netState != null && netState.IsSpawned)
                    {
                        netState.RequestHarvestServerRpc(context.Tool, hitPos, hitNorm);
                    }
                    return;
                }

                HandleHarvest(context);
            }
            else
            {
                if (context.isTargetInventory)
                {
                    OpenInventory();
                }
                else
                {
                    StartDragging();
                }
            }
        }

        // ==========================================
        // === RAGDOLL ===
        // ==========================================

        public void ActivateRagdoll()
        {
            _ragdollController?.ActivateRagdoll();
        }

        public IEnumerator ActivateRagdollCoroutine(float delay = 1f)
        {
            yield return new WaitForSecondsRealtime(delay);
            _ragdollController?.ActivateRagdoll();
            StartCoroutine(StopMovingRagdoll());
        }

        public void DeactivateRagdoll()
        {
            _ragdollController?.DeactivateRagdoll();
        }

        public IEnumerator StopMovingRagdoll()
        {
            if (_ragdollController != null)
                yield return _ragdollController.StopMovingRagdoll();
        }

        public IEnumerator StopMovingCorpse(bool isPlayerCorpse = false)
        {
            yield return new WaitForSecondsRealtime(2.5f);

            Animator anim = GetComponent<Animator>();
            if (anim != null) Destroy(anim);

            DeactivateRagdoll();
        }

        public void StabilizeRagdoll(bool stabilize)
        {
            _ragdollController?.StabilizeRagdoll(stabilize);
        }

        // ==========================================
        // === ИНВЕНТАРЬ ===
        // ==========================================

        /// <summary>
        /// Создаёт или переиспользует инвентарь трупа.
        /// 1) get-or-add вместо безусловного AddComponent — на префабе существа ChestInventory
        ///    может уже быть (оставлен от нокаута), иначе получали два компонента.
        /// 2) Если инвентарь уже есть — НЕ пересоздаём Data и НЕ меняем размер:
        ///    вещи игрока (еда, будущие сёдла) остаются, подписки ChestUI живы.
        ///    Меняется только saveKey — чтобы IsCorpseInventory распознал префикс трупа.
        /// 3) Размер — из GameSettings (параметр invCapacity убран).
        /// </summary>
        public void CreateCorpseInventory(string corpseName)
        {
            // было: var chestInv = gameObject.AddComponent<ChestInventory>();
            var chestInv = _inventory != null ? _inventory : GetComponent<ChestInventory>();

            string corpseKey = $"{corpseName}_{System.Guid.NewGuid().ToString()}";

            if (chestInv == null)
            {
                // Инвентаря нет (труп игрока / ручной Corpse) — создаём с нуля
                chestInv = gameObject.AddComponent<ChestInventory>();
                //удалить: chestInv.Initialize(invCapacity, corpseKey);
                chestInv.Initialize(SessionMode.CorpseInventorySize, corpseKey);
            }
            else
            {
                // Инвентарь перешёл от живого существа (или уже был на префабе).
                // Data и размер сохраняем, но нужно уведомить InventoryNetworkState,
                // чтобы он подписался и синхронизировал Slots.
                chestInv.saveKey = corpseKey;
                if (chestInv.TryGetComponent<InventoryNetworkState>(out var netState))
                    netState.OnInventoryReady();
            }

            _inventory = chestInv;
            _corpseName = corpseName;
        }

        public void PopulateInventoryFromLootTable()
        {
            if (_inventory?.Data == null)
            {
                Debug.LogWarning("[Corpse] _inventory или _inventory.Data равны null!");
                return;
            }

            if (inventoryLootTable == null || inventoryLootTable.Length == 0)
            {
                Debug.Log($"[Corpse] inventoryLootTable пуст — инвентарь останется пустым.");
                return;
            }

            foreach (var entry in inventoryLootTable)
            {
                if (entry.item == null) continue;

                float roll = Random.value;

                if (roll <= entry.dropChance)
                {
                    int amount = Random.Range(entry.minAmount, entry.maxAmount + 1);
                    _inventory.Data.AddItemAnywhere(entry.item, amount);
                }
            }
        }

        public void CopyPlayerItemsToCorpse(InventoryData mainInventory, InventoryData hotbarInventory)
        {
            if (_inventory?.Data == null) return;

            if (mainInventory?.slots != null)
            {
                foreach (var slot in mainInventory.slots)
                {
                    if (!slot.IsEmpty && slot.item != null)
                    {
                        _inventory.Data.AddItemAnywhere(slot.item, slot.count, slot.currentDurability);
                    }
                }
            }

            if (hotbarInventory?.slots != null)
            {
                foreach (var slot in hotbarInventory.slots)
                {
                    if (!slot.IsEmpty && slot.item != null)
                    {
                        _inventory.Data.AddItemAnywhere(slot.item, slot.count, slot.currentDurability);
                    }
                }
            }
        }

        public void LoadFromCorpseData(SerializableInventory inventoryData, ItemDatabase itemDatabase)
        {
            if (_inventory?.Data == null) return;

            if (inventoryData != null && itemDatabase != null)
            {
                _inventory.Data.FromSerializable(inventoryData, itemDatabase.ItemLookup);
            }
        }

        public void OpenInventory()
        {
            if (ChestUIManager.Instance == null)
            {
                Debug.LogError("[Corpse] ChestUIManager не найден!");
                return;
            }

            ChestUIManager.Instance.Toggle(this);
        }

        public void CloseInventory()
        {
            // ПРАВКА (Пункт 11b-7): без проверки _isOpen — см. ChestController.Close
            //удалить: if (_isOpen && ChestUIManager.Instance != null)
            ChestUIManager.Instance?.Close();
        }

        // ==========================================
        // === HARVEST ===
        // ==========================================

        private void HandleHarvest(InteractContext context)
        {
            AttackAnimationType tool = context.Tool;
            var config = GameAssets.Instance.CreatureGlobalConfig;
            bool toolAllowed = tool switch
            {
                AttackAnimationType.Fists => config.allowFists,
                AttackAnimationType.Axe => config.allowAxe,
                AttackAnimationType.Pickaxe => config.allowPickaxe,
                AttackAnimationType.Sword => config.allowSword,
                AttackAnimationType.Sickle => config.allowSickle,
                _ => false
            };

            Vector3 hitPos = context.PlayerInteraction.GetTargetHitPosition();
            Vector3 hitNorm = context.PlayerInteraction.GetTargetHitNormal();

            PlayBreakEffect(hitPos, hitNorm, toolAllowed);

            if (!toolAllowed)
            {
                Debug.LogWarning($"[Corpse] Добыча запрещена для инструмента {tool}!");
                return;
            }

            if (_harvestHits >= maxHarvestHits) return;
            _harvestHits++;

            DistributeResources(tool, hitPos);
        }

        private void DistributeResources(AttackAnimationType tool, Vector3 hitPos)
        {
            if (harvestDrops == null || harvestDrops.Length == 0) return;

            for (int i = 0; i < harvestDrops.Length; i++)
            {
                if (harvestDrops[i].item == null || _remainingAmounts[i] <= 0) continue;

                int remaining = _remainingAmounts[i];
                int actionsLeft = maxHarvestHits - _harvestHits + 1;

                int avg = Mathf.Max(1, Mathf.CeilToInt((float)remaining / actionsLeft));
                int maxPossibleNow = Mathf.Min(remaining, (int)(avg * 1.5f));
                int minPossibleNow = Mathf.Min(1, remaining);

                int give = Random.Range(minPossibleNow, maxPossibleNow + 1);
                if (give > remaining) give = remaining;

                if (give > 0)
                {
                    _remainingAmounts[i] -= give;
                    GiveResource(harvestDrops[i].item, give);
                }
            }

            bool allDepleted = true;
            foreach (int amount in _remainingAmounts)
            {
                if (amount > 0) { allDepleted = false; break; }
            }

            if (allDepleted || _harvestHits >= maxHarvestHits)
            {
                OnHarvestComplete();
            }
        }

        private void GiveResource(Item item, int amount)
        {
            if (amount <= 0 || item == null) return;

            // Приоритет — LocalPlayer (не болванчик)
            var localPlayer = PlayerController.LocalPlayer;
            if (localPlayer != null)
            {
                var handler = localPlayer.GetComponent<PlayerItemHandler>();
                if (handler != null)
                {
                    handler.PickupItem(item, amount);
                    return;
                }
                var progress = localPlayer.GetComponent<PlayerProgress>();
                if (progress != null)
                {
                    progress.AddItemToPlayerInventory(item, amount);
                    return;
                }
            }

            // Fallback — по тегу (только если LocalPlayer == null)
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return;
            var fallbackHandler = player.GetComponent<PlayerItemHandler>();
            if (fallbackHandler != null)
                fallbackHandler.PickupItem(item, amount);
        }

        /// <summary>
        /// Серверная часть harvest: вызывается из CreatureNetworkState.RequestHarvestServerRpc.
        /// Увеличивает _harvestHits, распределяет ресурсы в инвентарь sender,
        /// при исчерпании — OnHarvestComplete (сумка, деспавн).
        /// </summary>
        public void HandleHarvestServer(AttackAnimationType tool, PlayerController sender, Vector3 hitPos, Vector3 hitNorm)
        {
            if (_isDepleted) return;

            bool isServer = Unity.Netcode.NetworkManager.Singleton == null
                            || Unity.Netcode.NetworkManager.Singleton.IsServer;
            if (!isServer) return;

            PlayBreakEffect(hitPos, hitNorm, true);

            if (_harvestHits >= maxHarvestHits) return;
            _harvestHits++;

            Debug.Log($"[Corpse.HandleHarvestServer] tool={tool}, _harvestHits={_harvestHits}/{maxHarvestHits}, harvestDrops={(harvestDrops?.Length ?? 0)}, remaining={(_remainingAmounts?.Length ?? 0)}");

            DistributeResourcesServer(tool, sender, hitPos);
        }

        private void DistributeResourcesServer(AttackAnimationType tool, PlayerController sender, Vector3 hitPos)
        {
            if (harvestDrops == null || harvestDrops.Length == 0)
            {
                Debug.LogWarning("[Corpse.DistributeResourcesServer] harvestDrops == null или пуст");
                return;
            }

            if (_remainingAmounts == null || _remainingAmounts.Length != harvestDrops.Length)
            {
                InitializeCorpse();
                if (_remainingAmounts == null || _remainingAmounts.Length != harvestDrops.Length)
                {
                    Debug.LogError("[Corpse.DistributeResourcesServer] _remainingAmounts не инициализирован");
                    return;
                }
            }

            for (int i = 0; i < harvestDrops.Length; i++)
            {
                if (harvestDrops[i].item == null || _remainingAmounts[i] <= 0) continue;

                int remaining = _remainingAmounts[i];
                int actionsLeft = maxHarvestHits - _harvestHits + 1;

                int avg = Mathf.Max(1, Mathf.CeilToInt((float)remaining / actionsLeft));
                int maxPossibleNow = Mathf.Min(remaining, (int)(avg * 1.5f));
                int minPossibleNow = Mathf.Min(1, remaining);

                int give = Random.Range(minPossibleNow, maxPossibleNow + 1);
                if (give > remaining) give = remaining;

                if (give > 0)
                {
                    _remainingAmounts[i] -= give;
                    GiveResourceServer(harvestDrops[i].item, give, sender);
                }
            }

            bool allDepleted = true;
            foreach (int amount in _remainingAmounts)
            {
                if (amount > 0) { allDepleted = false; break; }
            }

            if (allDepleted || _harvestHits >= maxHarvestHits)
            {
                OnHarvestComplete();
            }
        }

        private void GiveResourceServer(Item item, int amount, PlayerController sender)
        {
            if (amount <= 0 || item == null)
            {
                Debug.LogWarning("[Corpse.GiveResourceServer] item == null или amount <= 0");
                return;
            }

            if (sender == null)
            {
                Debug.LogWarning("[Corpse.GiveResourceServer] sender == null");
                return;
            }

            var progress = sender.GetComponent<PlayerProgress>();
            if (progress == null)
            {
                Debug.LogWarning("[Corpse.GiveResourceServer] PlayerProgress не найден на sender");
                return;
            }

            Debug.Log($"[Corpse.GiveResourceServer] item={item.itemName}, amount={amount}, sender={sender.PlayerId}");

            progress.AddItemToPlayerInventory(item, amount);

            // Уведомление на клиенте-владельце (через его PlayerInventoryNetworkState)
            var invNetState = sender.GetComponent<PlayerInventoryNetworkState>();
            if (invNetState != null && invNetState.IsSpawned)
            {
                invNetState.ShowPickupNotificationClientRpc(
                    new Unity.Collections.FixedString64Bytes(item.Id), amount);
            }
        }

        private void PlayBreakEffect(Vector3 hitPos, Vector3 hitNorm, bool isBreakable)
        {
            if (animator != null) animator.SetTrigger("Hit");

            if (_breakEffect != null)
            {
                var effectInstance = Instantiate(_breakEffect, hitPos, transform.rotation);
                effectInstance.Play();
                Destroy(effectInstance.gameObject, effectInstance.main.duration + 1.5f);
            }

            if (isBreakable)
            {
                shatterer?.Shatter();
                hitDecaler?.SpawnHitDecal(hitPos, hitNorm);
            }
        }

        [ContextMenu("TEST: Завершить разбор трупа (создать сумку)")]
        public void OnHarvestComplete()
        {
            if (_isDepleted) return;

            bool isServer = Unity.Netcode.NetworkManager.Singleton == null
                            || Unity.Netcode.NetworkManager.Singleton.IsServer;

            Debug.Log($"[Corpse.OnHarvestComplete] isServer={isServer}, hasLoot={HasLootInInventory()}, _harvestHits={_harvestHits}, max={maxHarvestHits}");

            // 1. Визуал — на всех машинах (клиент и сервер)
            _isDepleted = true;
            IsHarvested = true;

            ChestUIManager.Instance?.CloseForDestroyedSource(this);
            if (animator != null) animator.SetTrigger("BreakLast");
            shatterer?.LastBreak();

            // 2. Серверная часть — только на сервере
            if (isServer)
            {
                bool hasLoot = HasLootInInventory();
                if (hasLoot)
                {
                    CreateLootBag();
                }

                if (_despawnCoroutine != null)
                {
                    StopCoroutine(_despawnCoroutine);
                    _despawnCoroutine = null;
                }

                if (CorpseManager.Instance != null && !string.IsNullOrEmpty(InstanceId))
                {
                    CorpseManager.Instance.UnregisterCorpse(InstanceId);
                }

                // Уничтожение сетевого объекта — через Despawn (NGO сам удалит у клиентов)
                var netObj = GetComponent<Unity.Netcode.NetworkObject>();
                if (netObj != null && netObj.IsSpawned)
                {
                    netObj.Despawn(destroy: true);
                }
                else
                {
                    Destroy(gameObject, 0.5f);
                }
            }
            // На клиенте: ничего не Destroy. Сервер сделает Despawn — NGO удалит объект
            // у всех клиентов. Визуал (BreakLast) уже проигран.
        }

        private bool HasLootInInventory()
        {
            if (_inventory?.Data?.slots == null) return false;

            foreach (var slot in _inventory.Data.slots)
            {
                if (!slot.IsEmpty && slot.item != null)
                    return true;
            }

            return false;
        }

        private void CreateLootBag()
        {
            // Собираем список предметов с учетом прочности
            var items = new List<(Item item, int count, float durability)>();

            if (_inventory?.Data?.slots != null)
            {
                Debug.Log($"[Corpse.CreateLootBag] Проверяю {_inventory.Data.slots.Count} слотов.");
                foreach (var slot in _inventory.Data.slots)
                {
                    if (!slot.IsEmpty && slot.item != null)
                    {
                        // Debug.Log($"[Corpse.CreateLootBag] Нашел предмет: {slot.item.itemName}, кол-во: {slot.count}, прочность: {slot.currentDurability}");
                        items.Add((slot.item, slot.count, slot.currentDurability));
                    }
                }
            }

            if (items.Count == 0)
            {
                return;
            }

            string instanceId = LootBagManager.Instance?.CreateLootBagFromItems(
                items,
                transform.position,
                OwnerPlayerId
            );

            if (string.IsNullOrEmpty(instanceId))
            {
                Debug.LogWarning("[Corpse] LootBagManager вернул null при создании сумки.");
                return;
            }

            Debug.Log($"[Corpse] Успешно создана сумка {instanceId}.");
        }

        private IEnumerator DespawnAfterTime()
        {
            yield return new WaitForSeconds(_corpseDisappearTime);

            if (!IsHarvested)
            {
                Destroy(gameObject);
            }
        }

        // ==========================================
        // === DRAG ===
        // ==========================================

        private Transform _dragGrabPoint;
        private float _dragBodyVelocity = 100f;

        private void FixedUpdate()
        {
            if (!IsDragging || _dragRigidbody == null || _dragGrabPoint == null) return;

            _dragRigidbody.linearVelocity = (_dragGrabPoint.position - _dragRigidbody.position) * _dragBodyVelocity;
        }

        public void StartDragging()
        {
            Debug.Log($"[Corpse.StartDragging] _dragRigidbody={(_dragRigidbody != null)}, IsDragging={IsDragging}, enabled={enabled}");

            if (IsDragging || _dragRigidbody == null) return;

            var player = PlayerController.LocalPlayer;
            if (player == null) return;

            var playerInteraction = player.GetComponent<PlayerInteraction>();
            if (playerInteraction == null) return;

            var playerEquipment = player.GetComponent<PlayerEquipment>();

            _ragdollController?.ResetVelocities();

            _dragRigidbody.isKinematic = false;
            _dragRigidbody.WakeUp();

            IsDragging = true;
            playerInteraction.RegisterDraggingCorpse(this);
            ActivateRagdoll();

            _ragdollController?.ResetVelocities();


            Transform grabPoint = playerEquipment ? playerEquipment.corpseDragAnchor : player.transform;
            if (grabPoint == null) grabPoint = player.transform;

            _dragGrabPoint = grabPoint;

            if (_interactionCollider != null) _interactionCollider.enabled = false;
        }

        public void StopDragging()
        {
            if (!IsDragging) return;
            IsDragging = false;

            var player = PlayerController.LocalPlayer;
            if (player == null) return;

            var playerInteraction = player.GetComponent<PlayerInteraction>();
            if (playerInteraction == null) return;

            playerInteraction.UnregisterDraggingCorpse(this);

            _ragdollController?.ResetVelocities();
            _ragdollController?.WakeAllRigidbodies();

            if (_interactionCollider != null) _interactionCollider.enabled = true;

            StartCoroutine(StopMovingRagdoll());
        }


        public void InterruptByAttack() => StopDragging();

        // ==========================================
        // === ДАННЫЕ / ПЕРСИСТЕНТНОСТЬ ===
        // ==========================================

        public int GetHarvestHits() => _harvestHits;
        public int GetInventoryCapacity() => _inventory?.Data?.size ?? SessionMode.CorpseInventorySize;

        public void StartDespawnTimer(float lifetime)
        {
            if (_despawnCoroutine != null) StopCoroutine(_despawnCoroutine);
            _despawnCoroutine = StartCoroutine(DespawnAfterTime(lifetime));
        }

        /// <summary>
        /// Удаляет труп НАВСЕГДА: с диска и из сцены.
        /// Вызывать только при harvest/despawn.
        /// </summary>
        public void DestroyCorpsePermanently()
        {
            if (CorpseManager.Instance != null && !string.IsNullOrEmpty(InstanceId))
            {
                CorpseManager.Instance.UnregisterCorpse(InstanceId);
            }
            Destroy(gameObject);
        }

        public void SaveHarvestData(CorpseSaveData data)
        {
            data.harvestDrops.Clear();
            data.remainingAmounts.Clear();

            if (harvestDrops != null)
            {
                foreach (var drop in harvestDrops)
                {
                    data.harvestDrops.Add(new ResourceDropData
                    {
                        itemId = drop.item?.Id ?? "",
                        totalAmount = drop.totalAmount
                    });
                }
            }

            if (_remainingAmounts != null)
            {
                data.remainingAmounts.AddRange(_remainingAmounts);
            }

            data.harvestHits = _harvestHits;
            data.isDepleted = _isDepleted;
        }

        public void LoadHarvestData(CorpseSaveData data)
        {
            if (data.harvestDrops != null && data.harvestDrops.Count > 0)
            {
                // === Берем базу напрямую из GameAssets ===
                var itemDb = GameAssets.Instance?.ItemDatabase?.ItemLookup;
                if (itemDb != null)
                {
                    var newDrops = new List<ResourceDrop>();
                    foreach (var dropData in data.harvestDrops)
                    {
                        if (itemDb.TryGetValue(dropData.itemId, out var item))
                        {
                            newDrops.Add(new ResourceDrop
                            {
                                item = item,
                                totalAmount = dropData.totalAmount
                            });
                        }
                    }
                    harvestDrops = newDrops.ToArray();
                }
                else
                {
                    Debug.LogError("[Corpse] GameAssets.Instance или ItemDatabase не найдены!");
                }
            }


            if (data.remainingAmounts != null && data.remainingAmounts.Count > 0)
            {
                _remainingAmounts = data.remainingAmounts.ToArray();
            }
            else if (harvestDrops != null)
            {
                _remainingAmounts = new int[harvestDrops.Length];
                for (int i = 0; i < harvestDrops.Length; i++)
                    _remainingAmounts[i] = harvestDrops[i].totalAmount;
            }

            _harvestHits = data.harvestHits;
            _isDepleted = data.isDepleted;
        }

        private IEnumerator DespawnAfterTime(float lifetime)
        {
            yield return new WaitForSeconds(lifetime);

            if (!IsHarvested)
            {
                if (CorpseManager.Instance != null && !string.IsNullOrEmpty(InstanceId))
                {
                    CorpseManager.Instance.UnregisterCorpse(InstanceId);
                }

                Destroy(gameObject);
            }
        }

        // ==========================================
        // === RADIAL MENU ACTIONS ===
        // ==========================================

        /// <summary>Выполнить действие из радиального меню.</summary>
        public void ExecuteRadialAction(string actionId)
        {
            var player = PlayerController.LocalPlayer;
            if (player == null) return;

            switch (actionId)
            {
                case "drag_corpse":
                    StartDragging();
                    break;

                case "open_inventory":
                    OpenInventory();
                    break;

                default:
                    Debug.LogWarning($"[{gameObject.name}] Неизвестное действие: {actionId}");
                    break;
            }

        }

        private void OnDestroy()
        {
            // Если этот труп был открыт — закрываем UI
            ChestUIManager.Instance?.CloseForDestroyedSource(this);

            // Только чистим in-memory регистрацию, файл НЕ удаляем.
            // Файл удаляется явно через UnregisterCorpse при harvest/despawn.
            if (CorpseManager.Instance != null && !string.IsNullOrEmpty(InstanceId))
            {
                CorpseManager.Instance.ForgetCorpse(InstanceId);
            }
        }
    }

    [System.Serializable]
    public class RagdollSettings
    {
        public Transform[] ragdollParts;
        [Header("Физика после смерти")]
        public float linearDamp = 0.5f;
        public float angularDamp = 2f;
        [Range(0, 1)] public float velocityInherit = 0.1f;
    }
}