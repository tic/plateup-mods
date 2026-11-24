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

    // On a leaving customer group with at least one member returning a plate. Tracks collection from the table.
    public struct CPlateReturnTrip : IComponentData, IModComponent
    {
        public Entity Table;
        // Whether the leftovers roll applies (picky eaters, and no leftovers bag in the group).
        public bool LeftoversRoll;
        public float CollectTime;
        public float Elapsed;
        public bool Started;
    }

    // On an individual customer who has claimed one slot on a Plate Return and is taking one plate to it.
    public struct CPlateReturnCourier : IComponentData, IModComponent
    {
        public Entity Return;
        public Vector3 Target;
        // Item ID of the plate being carried; 0 until a plate is collected from the table.
        public int ItemID;
    }
}
