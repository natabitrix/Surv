namespace Assets.Scripts.InventorySystem
{
    public enum InventoryAction : int
    {
        AddItem = 0,       // положить предмет (любой) в инвентарь существа
        RemoveItem = 1,    // забрать предмет из слота
        MoveItem = 2,      // переместить внутри инвентаря (from → to)
        UseFood = 3,       // использовать еду (для прирученного — отхиливание)
        UseNarcotic = 4,   // использовать наркотик (torpor)
    }
}