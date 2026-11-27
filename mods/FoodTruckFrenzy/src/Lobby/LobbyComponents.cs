using KitchenMods;
using Unity.Entities;

namespace FoodTruckFrenzy.Lobby
{
    // The HQ lobby (milestone G), host only. Everything here lives in the HQ scene, which is rebuilt on every HQ load and
    // never saved, so none of it outlives the HQ.

    // One per HQ load, made by CreateLobby. Disabled: the lot is too small or missing, so there is no lobby (logged once).
    // Progress: the shared launch fill, 0..1, like vanilla's start pad (UpdateSelectorProgress: +0.5/s, -3/s). Launched:
    // the match has been prepared and the scene transition requested; every lobby system stops.
    public struct SFtfLobby : IComponentData, IModComponent
    {
        public bool Disabled;
        public float Progress;
        public bool Launched;
        public LobbyStatus Status;
    }

    public enum LobbyStatus
    {
        NoPlayers = 0,
        NotEveryoneInZone = 1,
        HoldingSomething = 2,
        ZoneFull = 3,
        NeedTwoTrucks = 4,
        NeedRecipe = 5,
        Ready = 6,
    }

    // A parked truck in the lot, and its start zone: this entity also carries vanilla CGroupSelector (the zone's bounds and
    // the fill vanilla's GroupSelectorView draws on every machine), CSelectorActivated (so vanilla UpdateSelectorProgress,
    // whose query excludes it, leaves the fill to FTF) and CRequiresView { GroupSelector }.
    //  - Hue: the stripe colour, 0..19 (Identity.TruckColours), cycled at the paint station.
    //  - Members, PlayerA, PlayerB: who stands in the zone this frame (CPlayer.ID; 0 when absent). Dish: the recipe on
    //    its pedestal (0: none). Written every frame by LobbyStartRule, for the launch and for tests.
    public struct CFtfParkedTruck : IComponentData, IModComponent
    {
        public int Index;
        public int Hue;
        public int Members;
        public int PlayerA;
        public int PlayerB;
        public int Dish;
    }

    // On a parked truck's recipe pedestal (a vanilla DishPedestal appliance).
    public struct CFtfTruckPedestal : IComponentData, IModComponent
    {
        public int Truck;
    }

    // On a parked truck's paint station (FtfPaintStation appliance): Act cycles the truck's stripe forward, Grab back.
    public struct CFtfPaintStation : IComponentData, IModComponent
    {
        public int Truck;
    }

    // On a recipe table pedestal (a vanilla DishPedestal appliance): the dish whose card lives here (the card's CHome).
    public struct CFtfRecipeSlot : IComponentData, IModComponent
    {
        public int Dish;
    }

    // On a recipe card: a vanilla dish paper (CCreateItem DishPaper + CDishChoice, as FM CreateDishOptions makes them).
    public struct CFtfRecipeCard : IComponentData, IModComponent
    {
    }

    // On a recipe card standing on a truck pedestal: which truck, so its arrival is logged once. Not a lock: anyone may
    // move any card (user decision 2026-11-26).
    public struct CFtfCardOnTruck : IComponentData, IModComponent
    {
        public int Truck;
    }

    public enum LobbySign
    {
        Settings = 0,
        Status = 1,
    }

    // On a lobby sign (a vanilla Nameplate appliance whose CRenameRestaurant.Name the host writes; vanilla NameplateView
    // shows it on every machine). Not interactive.
    public struct CFtfLobbySign : IComponentData, IModComponent
    {
        public LobbySign Kind;
    }

    // On the four camera bound markers vanilla CreateFranchise puts round the HQ: FollowPlayersIntoLot takes them out of
    // the camera's frame while every player is in the lot.
    public struct CFtfHqBoundPoint : IComponentData, IModComponent
    {
    }

    // The singleton KitchenLib's ViewCreator keeps alive so every machine has a lobby view (LobbyChannel.cs).
    public struct SFtfLobbyChannel : IComponentData, IModComponent
    {
    }
}
