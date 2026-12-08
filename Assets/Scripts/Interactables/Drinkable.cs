using Assets.Scripts.Core;
using Assets.Scripts.InventorySystem;
using Assets.Scripts.Player;
using UnityEngine;

namespace Assets.Scripts.Interactables
{
    public class Drinkable : MonoBehaviour, IInteractable // ← реализует IInteractable напрямую
    {

        public InteractType GetInteractType() => InteractType.Drink;
        public ChestInventory GetInventory() => null;
        public bool HasInventory() => false;
        public bool ShouldDetachAfterInteract() => false;

        public void Interact(InteractContext context)
        {
            PlayerInteraction playerInteraction = context.PlayerInteraction;
            if (playerInteraction != null)
            {
                var survival = playerInteraction.GetComponent<PlayerSurvivalSystem>();

                if (survival != null) survival.AddWater();
            }

        }
    }
}