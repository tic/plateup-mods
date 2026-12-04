using KitchenData;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Marks an appliance as a Plate Return.
    public struct CPlateReturn : IApplianceProperty, IAttachableProperty, IComponentData, IModComponent
    {
    }

    // On a leaving customer group that may return plates. The group sits on for PlateReturnRules.CollectWindow seconds
    // while the table's plates appear, then shares them out and sends members to Plate Returns (Decided).
    public struct CPlateReturnTrip : IComponentData, IModComponent
    {
        public Entity Table;
        // Whether the leftovers roll applies (picky eaters, and no leftovers bag in the group).
        public bool LeftoversRoll;
        public float CollectTime;
        public float Elapsed;
        public bool Decided;
    }

    // On an individual customer taking Count plates (1 to PlateReturnRules.MaxCarry) to a Plate Return on which they
    // reserved Count slots.
    public struct CPlateReturnCourier : IComponentData, IModComponent
    {
        public Entity Return;
        public Vector3 Target;
        // Item IDs of the carried plates; ItemID2 is 0 when carrying one.
        public int ItemID;
        public int ItemID2;
        public int Count;
    }
}
