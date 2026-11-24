using KitchenMods;
using Unity.Entities;

namespace FoodTruckFrenzy.Match
{
    // One per FTF match, created on the host when the match starts. Saved with the run.
    public struct SFtfMatch : IComponentData, IModComponent
    {
        public int TruckCount;
        public bool Ended;
        // Index of the winning truck once Ended, or -1 if no truck was left.
        public int Winner;
    }

    // A truck as game state. One entity per truck, created with the match. The truck's room, queue, money and so on
    // attach to this entity in later milestones.
    public struct CFtfTruck : IComponentData, IModComponent
    {
        public int Index;
    }

    // The truck's health bar.
    public struct CFtfReputation : IComponentData, IModComponent
    {
        public int Value;
    }

    // The truck's reputation reached 0. It takes no more customers and its team spectates.
    public struct CFtfEliminated : IComponentData, IModComponent
    {
    }

    // On a customer: the truck it is queuing at and how many times it has walked away already.
    public struct CFtfCustomer : IComponentData, IModComponent
    {
        public int Truck;
        public int WalkAways;
    }

    // The customer has walked away for the last time and should leave the lot. Consumed by the per-truck queue
    // systems (milestone M3).
    public struct CFtfLeaving : IComponentData, IModComponent
    {
    }

    // Event: a customer's queue patience ran out at Truck. Customer may be Entity.Null (dev menu); then
    // PriorWalkAways says which walk-away this is.
    public struct CFtfWalkAwayEvent : IComponentData, IModComponent
    {
        public Entity Customer;
        public int Truck;
        public int PriorWalkAways;
    }

    // Event: Truck served a customer.
    public struct CFtfServedEvent : IComponentData, IModComponent
    {
        public int Truck;
    }
}
