# 07. Чеклист «переделать до сети»

> Только открытые задачи. Закрытое — в git log и `03-current-state.md`.

## Приоритет 1 — блокеры коопа

### Инвентарь
- [ ] `PlayerProgress.AddItemToPlayerInventory` → ServerRpc-совместимый

### Урон и смерть
- [ ] `Creature.TakeDamage` → internal, вход через ServerRpc RequestAttack
- [ ] `Creature.ReduceHealth` → internal; Health setter серверный
- [ ] `Creature.RequestDeath/Die` → ServerRpc + internal; флаг `_isDying`
- [ ] `CreatureCombat.TakeDamage` → разделить: серверный расчёт + клиентские эффекты
- [ ] `DamageNumberPool.ShowDamage` → из клиентского обработчика события
- [ ] `Creature.GetDamageMultiplier` → сервер ищет зону по hitPoint
- [ ] `Creature.AddTorpor` → internal; torpor → NetworkVariable
- [ ] `CreatureKnockout.KnockOut` → internal, ServerRpc
- [ ] `CreatureCombat.NotifyAttackedBy/LastAttacker/_lastAttackTime` → серверные
- [ ] `PlayerSurvivalSystem.TakeDamage` → internal; Health → NetworkVariable
- [ ] `CreatureCombat.FindWildTarget/FindNearestEnemy/FindEnemyNearPlayer` → только сервер
- [ ] `CreatureCombat.PerformAttack/AttackFromRider` → серверный триггер
- [ ] `Creature.UpdateAnimation` → NetworkAnimator
- [ ] `CreatureWildAI/TamedAI.Tick` → only server
- [ ] `CreatureCombat.ChaseAndAttack/UpdateCurrentEnemy/ClearTargets` → only server

### Игроки и сессия
- [ ] `GameTime.Now` → серверное время; синхронизация часов
- [ ] `GameTimeUpdater` → only server
- [ ] `SessionMode.IsMultiplayer` → серверный флаг
- [ ] `PlayerController.transform` → client-side prediction + NetworkTransform
- [ ] `PlayerController.Attack` → ServerRpc RequestAttack
- [ ] `PlayerSurvivalSystem.TakeDamage` → internal; Health → NetworkVariable
- [ ] `PlayerSurvivalSystem.Update` → проверка смерти only server
- [ ] `PlayerProgress.AllocateStatPoint/TrySpendEngramPoints` → серверные

### Позиция и движение
- [ ] `PlayerController.Move/Swim/OnLadder` → серверная валидация
- [ ] `PlayerController._verticalVelocity` → сервер проверяет «полёт»
- [ ] `PlayerController.SetMounted` → IsMounted реплицируется
- [ ] `RidingController.Mount` → ServerRpc RequestMount (проверка: приручено, владелец, дистанция)
- [ ] `RidingController.Dismount` → ServerRpc RequestDismount
- [ ] `RidingController.OnApplicationQuit/OnDestroy` → ServerRpc ForceDismount
- [ ] `CreatureRiding.TickRidden` → only server; клиент шлёт SendRideInput
- [ ] `PlayerController.transform.position` → серверная валидация телепорта
- [ ] `RidingController._currentMount` → серверное состояние

### Мир и строительство
- [ ] `WorldManager.RegisterStructure` → internal, only server; SaveDirtyChunks по таймеру
- [ ] `WorldManager.UnregisterStructure` → internal, only server
- [ ] `WorldManager.Update/OnApplicationQuit` → only server
- [ ] `WorldManager.LoadWorldAsync/ClearExistingStructures` → only server; ClientRpc SpawnStructure
- [ ] `WorldManager.RegisterStructure` → ownerId серверный; instanceId генерирует сервер
- [ ] `PlayerBuildMode.PlaceStructure` → ServerRpc RequestPlaceStructure
- [ ] `PlayerBuildMode.IsPositionValid` → серверный авторитетный
- [ ] `Structure.TakeDamage` → internal; ServerRpc RequestAttackStructure
- [ ] `Structure.Die` → internal, only server; ClientRpc OnStructureDestroyed
- [ ] `ChestController.Open` → ServerRpc RequestOpenChest
- [ ] `StructureAttachment` → серверное состояние

### Существа и AI
- [ ] `Creature.Update` → `if (!IsServer) return;`
- [ ] `Creature.torpor/food/Health/tamed/knockedOut/tamingProgress` → NetworkVariable
- [ ] `Creature.SetHealth/SetFood/SetStamina/ReduceHealth/SetDead` → internal
- [ ] `Creature.tamedBehavior/tamedFollowDistance/isFollowing/isWandering/isMating` → NetworkVariable; изменение через ServerRpc
- [ ] `Creature.AddTorpor/AddFood/AddTamingProgress/ConsumeFood/Unclaim` → internal
- [ ] `Creature.KnockOut/KnockOutFromLoad/RecoverFromKnockout` → internal
- [ ] `Creature.Die/RequestDeath` → internal
- [ ] `Creature.PlayerTransform` → серверный
- [ ] `Creature.SetCreatureLayer` → only server
- [ ] `Agent.SetDestination/isStopped/speed` → only server
- [ ] `CreatureDeath.Die/CreateCorpse/SetBodyRagdoll` → internal, only server
- [ ] `CreatureKnockout.*` → internal, only server
- [ ] `TamingManager.RegisterCreature/UpdateSave/UnregisterCreature/SaveAll/LoadAll` → internal, only server
- [ ] `CorpseManager.RegisterCorpse/UnregisterCorpse/LoadAll/SpawnCorpseFromData/RemoveAliveComponents` → internal, only server
- [ ] `CreatureCommands.ExecuteRadialAction/SetRadialRadioValue` → ServerRpc ExecuteCommand
- [ ] `CreatureRiding.TickRidden/Mount/ForceDismount` → only server
- [ ] Спавн существ → серверный SpawnCreature + ClientRpc

## Приоритет 2 — после первого коопа

- [ ] Синхронизация LootBag / Corpse / ChestInventory / RadialMenu
- [ ] DamageNumberPool → ClientRpc
- [ ] Погода / время суток → серверные

## Приоритет 3 — позже

- [ ] Steam-лобби, Dedicated server, PvP, Античит
- [ ] Синхронизация TamingManager / WorldManager чанков / CreatureRiding / PlayerBuildMode превью