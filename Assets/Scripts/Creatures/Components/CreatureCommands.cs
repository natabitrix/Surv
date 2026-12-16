// Assets/Scripts/Creatures/Components/CreatureCommands.cs
using UnityEngine;
using Assets.Scripts.Creatures.Taming;
using Assets.Scripts.Player;

namespace Assets.Scripts.Creatures.Components
{
    /// <summary>
    /// Команды прирученного + обработка радиального меню.
    /// Все изменения состояния проходят через CreatureNetworkState для сетевой синхронизации.
    /// </summary>
    public class CreatureCommands : MonoBehaviour
    {
        private Creature _creature;
        private CreatureNetworkState _netState => _netState;
        private bool IsNetReady => IsNetReady;

        private void Awake() => Initialize(GetComponent<Creature>());

        /// <summary>Идемпотентная инициализация. Вызывается из Awake и из Creature.EnsureSubsystemsInitialized.</summary>
        public void Initialize(Creature creature)
        {
            if (_creature == creature && _creature != null) return;
            _creature = creature;
            if (_creature == null)
                Debug.LogError($"[CreatureCommands] Нет Creature на {gameObject.name}!");
        }

        // ==========================================
        // === КОМАНДЫ (через NetState для синхронизации) ===
        // ==========================================

        // public void SetFollowing(bool value)
        // {
        //     if (!_creature.tamed) return;

        //     _creature.SetFollowing(value);

        //     if (value) SetWandering(false);
        // }

        // public void SetWandering(bool value)
        // {
        //     if (!_creature.tamed) return;

        //     _creature.SetWandering(value);

        //     if (value)
        //     {
        //         SetFollowing(false);
        //         _creature.TamedAI.ResetWanderState();
        //     }
        // }

        // public void SetMating(bool value)
        // {
        //     if (!_creature.tamed) return;

        //     _creature.SetMating(value);
        // }

        // public void SetTamedBehavior(TamedBehavior value)
        // {
        //     if (!_creature.tamed) return;

        //     _creature.SetTamedBehavior(value);
        // }

        // public void SetFollowDistance(FollowDistance value)
        // {
        //     if (!_creature.tamed) return;

        //     _creature.SetFollowDistance(value);
        // }

        // ==========================================
        // === КОМАНДЫ (через RPC на сервер) ===
        // ==========================================

        public void SetFollowing(bool value)
        {
            if (!_creature.tamed) return;

            // Сеть: клиент не пишет NetworkVariable напрямую (WritePermission.Server).
            // Отправляем RPC — сервер меняет IsFollowing, клиент получает через OnIsFollowingChanged.
            if (IsNetReady)
                _netState.RequestSetTamedCommandServerRpc((int)TamedCommand.SetFollowing, value ? 1 : 0);
            else
                _creature.SetFollowing(value);   // синглплеер fallback

            if (value) SetWandering(false);
        }

        public void SetWandering(bool value)
        {
            if (!_creature.tamed) return;

            if (IsNetReady)
                _netState.RequestSetTamedCommandServerRpc((int)TamedCommand.SetWandering, value ? 1 : 0);
            else
                _creature.SetWandering(value);

            if (value)
            {
                SetFollowing(false);
                _creature.TamedAI.ResetWanderState();
            }
        }

        public void SetMating(bool value)
        {
            if (!_creature.tamed) return;

            if (IsNetReady)
                _netState.RequestSetTamedCommandServerRpc((int)TamedCommand.SetMating, value ? 1 : 0);
            else
                _creature.SetMating(value);
        }

        public void SetTamedBehavior(TamedBehavior value)
        {
            if (!_creature.tamed) return;

            if (IsNetReady)
                _netState.RequestSetTamedCommandServerRpc((int)TamedCommand.SetTamedBehavior, (int)value);
            else
                _creature.SetTamedBehavior(value);
        }

        public void SetFollowDistance(FollowDistance value)
        {
            if (!_creature.tamed) return;

            if (IsNetReady)
                _netState.RequestSetTamedCommandServerRpc((int)TamedCommand.SetFollowDistance, (int)value);
            else
                _creature.SetFollowDistance(value);
        }

        // ==========================================
        // === RADIAL MENU ===
        // ==========================================

        public void ExecuteRadialAction(string actionId)
        {
            switch (actionId)
            {

                // Команды
                case "toggle_follow":
                    SetFollowing(!_creature.GetIsFollowing());
                    Debug.Log($"[{_creature.gameObject.name}] Follow = {_creature.GetIsFollowing()}");
                    break;

                case "toggle_wander":
                    SetWandering(!_creature.GetIsWandering());
                    Debug.Log($"[{_creature.gameObject.name}] Wander = {_creature.GetIsWandering()}");
                    break;

                case "toggle_mating":
                    SetMating(!_creature.GetIsMating());
                    Debug.Log($"[{_creature.gameObject.name}] Mating = {_creature.GetIsMating()}");
                    break;

                case "flee":
                    SetTamedBehavior(TamedBehavior.Flee);
                    Debug.Log($"[{_creature.gameObject.name}] TamedBehavior = Flee");
                    break;

                case "passive":
                    SetTamedBehavior(TamedBehavior.Passive);
                    Debug.Log($"[{_creature.gameObject.name}] TamedBehavior = Passive");
                    break;

                case "neutral":
                    SetTamedBehavior(TamedBehavior.Neutral);
                    Debug.Log($"[{_creature.gameObject.name}] TamedBehavior = Neutral");
                    break;

                case "attack_owner_target":
                    SetTamedBehavior(TamedBehavior.AttackOwnerTarget);
                    Debug.Log($"[{_creature.gameObject.name}] TamedBehavior = AttackOwnerTarget");
                    break;

                case "aggressive":
                    SetTamedBehavior(TamedBehavior.Aggressive);
                    Debug.Log($"[{_creature.gameObject.name}] TamedBehavior = Aggressive");
                    break;

                // Действия
                case "ride":
                    if (_creature.Riding.IsRidden)
                        _creature.Riding.ForceDismount();
                    else
                    {
                        var pc = PlayerController.LocalPlayer;
                        if (pc != null) _creature.Riding.Mount(pc);
                    }
                    break;

                case "open_inventory":
                    _creature.Interactable.OpenInventory();
                    Debug.Log($"[{_creature.gameObject.name}] OpenInventory");
                    break;

                case "pick_up":
                    Debug.Log($"[{_creature.gameObject.name}] Pick up (TODO)");
                    break;

                case "rename":
                    Debug.Log($"[{_creature.gameObject.name}] Rename (TODO)");
                    break;

                case "unclaim":
                    _creature.Unclaim();
                    break;

                default:
                    Debug.LogWarning($"[{_creature.gameObject.name}] Неизвестное действие: {actionId}");
                    break;
            }

            // Сохраняем изменения
            if (_creature.tamed &&
                !string.IsNullOrEmpty(_creature.TamingInstanceId) &&
                TamingManager.Instance != null)
            {
                TamingManager.Instance.UpdateSave(_creature.TamingInstanceId);
            }
        }

        public string GetRadialRadioValue(string radioGroupId)
        {
            return radioGroupId switch
            {
                "behavior" => TamedBehaviorToId(_creature.GetTamedBehavior()),
                "follow_distance" => FollowDistanceToId(_creature.GetFollowDistance()),
                _ => null,
            };
        }

        public void SetRadialRadioValue(string radioGroupId, string radioValue)
        {
            switch (radioGroupId)
            {
                case "behavior":
                    SetTamedBehavior(IdToTamedBehavior(radioValue));
                    Debug.Log($"[{_creature.gameObject.name}] Behavior = {_creature.GetTamedBehavior()}");
                    break;
                case "follow_distance":
                    SetFollowDistance(IdToFollowDistance(radioValue));
                    Debug.Log($"[{_creature.gameObject.name}] FollowDistance = {_creature.GetFollowDistance()}");
                    break;
            }

            if (_creature.tamed &&
                !string.IsNullOrEmpty(_creature.TamingInstanceId) &&
                TamingManager.Instance != null)
            {
                TamingManager.Instance.UpdateSave(_creature.TamingInstanceId);
            }
        }

        public string GetRadialDynamicLabel(string actionId)
        {
            return actionId switch
            {
                "toggle_follow" => _creature.GetIsFollowing() ? "Отключить следование" : "Включить следование",
                "toggle_wander" => _creature.GetIsWandering() ? "Отключить блуждание" : "Включить блуждание",
                "toggle_mating" => _creature.GetIsMating() ? "Отключить спаривание" : "Включить спаривание",
                "ride" => _creature.Riding.IsRidden ? "Спешиться" : "Оседлать",
                _ => null,
            };
        }

        // ==========================================
        // === ХЕЛПЕРЫ enum ↔ string ===
        // ==========================================

        public static string TamedBehaviorToId(TamedBehavior value)
        {
            return value switch
            {
                TamedBehavior.Passive => "passive",
                TamedBehavior.Flee => "flee",
                TamedBehavior.Neutral => "neutral",
                TamedBehavior.AttackOwnerTarget => "attack_owner_target",
                TamedBehavior.Aggressive => "aggressive",
                _ => "neutral",
            };
        }

        public static TamedBehavior IdToTamedBehavior(string id)
        {
            return id switch
            {
                "passive" => TamedBehavior.Passive,
                "flee" => TamedBehavior.Flee,
                "neutral" => TamedBehavior.Neutral,
                "attack_owner_target" => TamedBehavior.AttackOwnerTarget,
                "aggressive" => TamedBehavior.Aggressive,
                _ => TamedBehavior.Neutral,
            };
        }

        public static string FollowDistanceToId(FollowDistance value)
        {
            return value switch
            {
                FollowDistance.Lowest => "lowest",
                FollowDistance.Low => "low",
                FollowDistance.Medium => "medium",
                FollowDistance.High => "high",
                FollowDistance.Highest => "highest",
                _ => "medium",
            };
        }

        public static FollowDistance IdToFollowDistance(string id)
        {
            return id switch
            {
                "lowest" => FollowDistance.Lowest,
                "low" => FollowDistance.Low,
                "medium" => FollowDistance.Medium,
                "high" => FollowDistance.High,
                "highest" => FollowDistance.Highest,
                _ => FollowDistance.Medium,
            };
        }

        public string TamedBehaviorToText()
        {
            var id = TamedBehaviorToId(_creature.GetTamedBehavior());

            if (_creature.TryGetComponent<Interactables.RadialMenu>(out var menu))
            {
                var text = menu.GetMenuButtonLabelByActionId(id);
                if (text != "") return text;
            }
            return id;
        }
    }
}