using KitchenMods;
using Unity.Collections;
using Unity.Entities;

namespace FoodTruckFrenzy.Match
{
    // Marks a run as an FTF match. Put on the layout entity in HQ by FtfMatchStart.Prepare together with the lot
    // floorplan, so it becomes part of the run's SLayout singleton and is saved with it. FTFFeatures.IsMatch checks it.
    public struct SFtfLot : IComponentData, IModComponent
    {
        public int TruckCount;
    }

    // One per FTF match, created on the host when the match starts. Saved with the run.
    public struct SFtfMatch : IComponentData, IModComponent
    {
        public int TruckCount;
        public bool Ended;
        // Index of the winning truck once Ended, or -1 if no truck was left.
        public int Winner;
        // Random per match. Player entities persist through scene changes, so a CFtfCrew from an earlier match is
        // recognised as stale by its MatchId.
        public int MatchId;
        // Join-order counter for round-robin crew assignment: the next player who is new to the roster crews truck
        // NextCrewSlot mod TruckCount.
        public int NextCrewSlot;
        // The last service day CustomerArrivals opened (gave every truck its first customer). A new match starts from 0.
        public int OpenedDay;

        // Match settings, snapshotted when the match is created (from CFtfMatchSettings, which FtfMatchStart.Prepare fills
        // from FtfMatchSetup or the config), so changing preferences mid-match changes nothing.
        public int FinalDay;
        public int SetupSeconds;
        // Milestone G's launch: every player was named in the setup, so the roster is closed from the start.
        public bool FromLobby;
        // No player can join a truck any more: a player not on the roster spectates. Set when day 1's service starts, or at
        // creation for a lobby launch.
        public bool RosterClosed;
        // The final day ended with a tie at the top: only the tied trucks are left, reputation is frozen and hidden, the
        // day clock is stopped and patience shrinks (FtfMatchFlow, ApplyReputationEvents).
        public bool SuddenDeath;
        // Game seconds of sudden-death service so far (STime.SecondsSinceDayBegan stops with the clock).
        public float SuddenDeathElapsed;
        // Elimination moments so far (FtfTrucks.Eliminate): trucks eliminated in the same frame share one Order, so the
        // results rank them by reputation instead of by the order of the calls.
        public int Eliminations;
        public int LastEliminationFrame;
    }

    // The match settings carried from HQ into the run (CSceneChangeData), written by FtfMatchStart.Prepare and read once
    // by CreateFtfMatch into SFtfMatch, then destroyed.
    public struct CFtfMatchSettings : IComponentData, IModComponent
    {
        public int SetupSeconds;
        public int FinalDay;
        public bool FromLobby;
    }

    // Where the match is in its day (FtfMatchFlow). One per match, host only.
    public enum FtfPhase
    {
        // Night 0, before every player has finished joining.
        Waiting = 0,
        Setup = 1,
        Countdown = 2,
        Service = 3,
        // The night's short results banner, before the setup timer starts.
        Banner = 4,
        // The match is over: the results screen, then everyone goes back to HQ.
        Results = 5,
    }

    public struct SFtfPhase : IComponentData, IModComponent
    {
        public FtfPhase Phase;
        // Game seconds left in a timed phase (setup, countdown, banner, results).
        public float Remaining;
        // The day the phase belongs to: the day being set up or served, or the day that just ended (banner).
        public int Day;
        // Bit i set: truck i's whole live crew stands on its ready pad (UpdateReadyPads).
        public int ReadyMask;
        // Bit i set: truck i is taking part (running contestant) and must be ready for an early countdown.
        public int NeededMask;
    }

    // A truck as game state. One entity per truck, created in HQ by FtfMatchStart.Prepare (it crosses into the run with
    // CSceneChangeData) and completed by CreateFtfMatch. Every per-truck component (reputation, crew size, and later
    // the queue, money and so on) attaches to this entity.
    public struct CFtfTruck : IComponentData, IModComponent
    {
        public int Index;
        // The truck's recipe (a Dish ID), or 0 if none was chosen.
        public int Dish;
    }

    // The truck's health bar. DayStart: its value when the current day's service began, for the night banner.
    public struct CFtfReputation : IComponentData, IModComponent
    {
        public int Value;
        public int DayStart;
    }

    // How many players crew the truck right now. Recounted every frame by AssignCrews. A truck with 0 is uncrewed and
    // inert (see FtfTrucks.IsRunning).
    //  - EverCrewed: someone has crewed it in this match, so it is a contestant. A truck that never had crew (dev
    //    matches) stays inert and takes no part in the result.
    //  - UncrewedSince: game time its last crew member left (-1 while crewed or never crewed). A contestant left without
    //    crew for FtfConfig.CrewLeftGraceSeconds is eliminated (ApplyReputationEvents).
    public struct CFtfCrewSize : IComponentData, IModComponent
    {
        public int Count;
        public bool EverCrewed;
        public float UncrewedSince;
    }

    public enum FtfElimination
    {
        Reputation = 0,
        CrewLeft = 1,
        FinalDay = 2,
        SuddenDeath = 3,
    }

    // The truck is out (FtfTrucks.Eliminate, the only place that adds it). It takes no more customers, goes dark and its
    // players spectate. Order: 1 for the first truck out; later is better in the results.
    public struct CFtfEliminated : IComponentData, IModComponent
    {
        public int Order;
        public int Day;
        public FtfElimination Reason;
    }

    // On every contestant truck once the match is over: its place (1 = winner), for the results screen.
    public struct CFtfResult : IComponentData, IModComponent
    {
        public int Place;
    }

    // Seams for later milestones. FTF reads them if present; nothing writes them yet.
    // Milestone H: the truck's stripe colour, an index 0..19 into vanilla's colour palette
    // (Color.HSVToRGB(0.05 * Hue, 0.75, 0.75), ColourGrid.BuildColours). Absent: FtfTrucks.DefaultHue.
    public struct CFtfTruckLook : IComponentData, IModComponent
    {
        public int Hue;
    }

    // Milestone H: the truck's name. Absent or empty: "Truck N".
    public struct CFtfTruckName : IComponentData, IModComponent
    {
        public FixedString64 Name;
    }

    // Milestone F: the truck's own money, on the truck entity (src/Economy/). Customers pay it, its purchases and rerolls
    // are charged to it. Absent: every truck shows the shared vanilla SMoney (which stays 0 in a match).
    public struct CFtfMoney : IComponentData, IModComponent
    {
        public int Amount;
    }

    // Milestone F: what the truck's next shop reroll costs. Climbs per truck (DifficultyHelpers.IncreasedRerollCost) and is
    // never reset, as vanilla's SRerollCost for a whole run.
    public struct CFtfRerollCost : IComponentData, IModComponent
    {
        public int Cost;
    }

    // Milestone F: a parcel FTF itself posted for a truck (test hooks). Every parcel without it is vanilla's and is dropped
    // in a match (DropVanillaParcels); everything else belongs to the truck whose area it stands in.
    public struct CFtfOwned : IComponentData, IModComponent
    {
        public int Truck;
    }

    // Milestone F: on a vanilla money popup SettleCustomerPayments has booked to a truck.
    public struct CFtfMoneyCounted : IComponentData, IModComponent
    {
    }

    // Milestone F's once-per-match economy state (host).
    //  - KitsGiven: every truck's starting kit has been placed (TruckKits).
    //  - FreeMoneyGranted / TreatMoneyGranted: vanilla's FreeMoneyOnStart / HalloweenTreatFreeMoney grant has been given
    //    to every truck (EconomyPatches), as vanilla gives it once per run.
    public struct SFtfEconomy : IComponentData, IModComponent
    {
        public bool KitsGiven;
        public bool FreeMoneyGranted;
        public bool TreatMoneyGranted;
        // The night whose blueprint letters have been delivered, as SDay + 1 (0: none yet), so each night gets its shop once,
        // night 0 included (CreateTruckShopRequests).
        public int ShopNight;
    }

    // On a ready-pad entity (with vanilla CGroupSelector and a GroupSelector view): the truck whose crew readies on it.
    public struct CFtfReadyPad : IComponentData, IModComponent
    {
        public int Truck;
    }

    public enum FtfSpectateReason
    {
        Eliminated = 0,
        JoinedMidMatch = 1,
    }

    // On a player entity: the player spectates (FtfSpectators). Their vanilla CIsInteractor was removed, so they can't
    // interact with anything, and their view is vanilla's crane. The removed CIsInteractor values are kept here so
    // FtfSpectators.Restore can put it back when the match ends.
    public struct CFtfSpectator : IComponentData, IModComponent
    {
        public float InteractionOffset;
        public float InteractionRadius;
        public int Mode;
        public FtfSpectateReason Reason;
    }

    // On an appliance a crew member is carrying: their truck, kept so the appliance can go back to that truck if the
    // carrier disconnects (ReturnCarriedAppliances).
    public struct CFtfCarriedBy : IComponentData, IModComponent
    {
        public int Truck;
    }

    // The singleton KitchenLib's ViewCreator keeps alive so every machine has an FTF HUD view (src/Hud/).
    public struct SFtfHudChannel : IComponentData, IModComponent
    {
    }

    // One entry of the match's crew roster, an entity of its own (saved with the run): every player who has crewed a
    // truck in this match, so a player who leaves and comes back (a new player entity) returns to the same truck. Matched
    // by CPlayer.ID first, then, for remote players only, by a hash of the network peer's display name. Which of the two
    // survives a reconnect is unverified (docs/GAME_INTERNALS.md, "Crews"). Not a DynamicBuffer: a buffer of this mod type
    // on SFtfMatch crashed the game natively (DynamicBuffer.Add -> BufferHeader.SetCapacity -> MemCpy, stack in
    // Player.log) in the first frames of a later match in the same process.
    public struct CFtfRosterEntry : IComponentData, IModComponent
    {
        public int MatchId;
        public int PlayerId;
        // 0 for players on the host's machine (they share the host's name).
        public int PeerNameHash;
        public int Truck;
    }

    // On a player entity: the truck this player crews in match MatchId, or -1 for a player who joined after the roster
    // closed and spectates.
    public struct CFtfCrew : IComponentData, IModComponent
    {
        public int Truck;
        public int MatchId;
    }

    // A fixed crew choice made before the match (milestone G's lobby): the player with this CPlayer.ID crews Truck.
    // Created in HQ by FtfMatchStart.Prepare with CSceneChangeData; players without one are assigned round-robin.
    public struct CFtfCrewRequest : IComponentData, IModComponent
    {
        public int PlayerId;
        public int Truck;
    }

    // On an FTF customer group (vanilla CCustomerGroup, always one member): the truck whose line or window it is in or
    // heading for, and how many times it has transferred from one truck's line to another. Truck is also the truck the
    // customer pays (milestone F). Added by FtfWindow.SpawnCustomer; every group without it is turned away in a match
    // (TurnAwayStrayCustomers). A customer with Transfers > 0 always leaves the lot when it is lost again.
    public struct CFtfCustomer : IComponentData, IModComponent
    {
        public int Truck;
        public int Transfers;
    }

    // The customer group is leaving the lot without being served (lost, sent away, nothing to order, match over); FTF's
    // systems leave it alone from then on.
    public struct CFtfLeaving : IComponentData, IModComponent
    {
    }

    // On a parcel or blueprint letter (CLetter) that MoveLettersIntoTrucks has settled (it was delivered onto, or found on,
    // a good tile) or that a player has carried. Such a letter is only moved again if it leaves its owning truck's area.
    public struct CFtfLetterSettled : IComponentData, IModComponent
    {
    }

    // On a truck's serving hatch appliance (src/Hatch/ServingHatch.cs): which truck it belongs to. Created with the hatch
    // by CreateServingHatches and saved with the run.
    public struct CFtfHatch : IComponentData, IModComponent
    {
        public int Truck;
    }

    // On a customer group FtfWindow.Seat put at a truck's window (its hatch table set). SeatedAt is SGameTime.TotalTime
    // at seating, for the arrival watchdog.
    public struct CFtfAtWindow : IComponentData, IModComponent
    {
        public float SeatedAt;
    }

    // The window customer got its whole order and is leaving; CFtfServedEvent has been raised for it.
    public struct CFtfServed : IComponentData, IModComponent
    {
    }

    // On a leaving FTF customer group: SGameTime.TotalTime when FTF first saw it leaving, for the leave watchdog.
    public struct CFtfLeftAt : IComponentData, IModComponent
    {
        public float Since;
    }

    // Request (dev menu): bring one customer to the back of Truck's line now, on top of the normal arrivals.
    public struct CFtfBringCustomerRequest : IComponentData, IModComponent
    {
        public int Truck;
    }

    // Event: Truck lost a customer (its window or line patience ran out). TransferredIn: the customer had already
    // transferred from another truck, so the smaller penalty applies. MovedTo: the truck whose line it joined, or -1 if it
    // left the lot. Raised by FtfLines.Lose (and the dev menu) and consumed by ApplyReputationEvents, the one place that
    // turns it into reputation and counters. Milestone E's sudden death can read it before that
    // ([UpdateBefore(typeof(ApplyReputationEvents))]) to eliminate the truck.
    public struct CFtfCustomerLostEvent : IComponentData, IModComponent
    {
        public int Truck;
        public bool TransferredIn;
        public int MovedTo;
    }

    // Event: Truck served a customer.
    public struct CFtfServedEvent : IComponentData, IModComponent
    {
        public int Truck;
    }

    // On a truck entity (added by CreateFtfMatch, or by ManageLines if missing): the truck's line and its customer
    // counters, saved with the run.
    //  - BarRemaining: the line bar, the shared patience of everyone waiting behind the window customer (1 full, 0 the
    //    longest-waiting customer is lost). BarRunning: someone has reached the line, so the bar is draining and drawn.
    //    It resets to 1 whenever the line advances.
    //  - Length: customers in the line now, not counting the window, written every frame by ManageLines.
    //    FtfLines.Length adds the window customer.
    //  - NextSeq: the next place number; the lowest number in a line has waited longest.
    //  - Served/Lost Today and Total: customers served and lost (dev menu, milestone E's results). The Today counts
    //    belong to CountedDay (SDay.Day); ApplyReputationEvents resets them when it counts on a new day.
    public struct CFtfLine : IComponentData, IModComponent
    {
        public float BarRemaining;
        public bool BarRunning;
        public int Length;
        public int NextSeq;
        public int CountedDay;
        public int ServedToday;
        public int LostToday;
        // Coins its customers paid it today (SettleCustomerPayments, after the handicap factor), for the night summary.
        public int TakenToday;
        public int ServedTotal;
        public int LostTotal;
    }

    // On a customer group waiting in its truck's line (behind the window). Seq orders the line, lowest at the front.
    // JoinedAt is the game time it joined this line (arrival watchdog). Arrived turns true the first time it reaches its
    // place; only arrived customers make the line bar run, so nobody loses patience while still walking across the lot.
    public struct CFtfInLine : IComponentData, IModComponent
    {
        public int Seq;
        public float JoinedAt;
        public bool Arrived;
    }

    // On the entity that draws a truck's line bar (a vanilla CCustomerIndicator view, see TickLineBars).
    public struct CFtfLineBarIndicator : IComponentData, IModComponent
    {
        public int Truck;
    }

    // Optional singleton: multiplies the length of every patience bar FTF sets (window and line, every truck). Absent
    // means 1. Milestone E's sudden death shrinks it; FtfPatience reads it every frame.
    public struct SFtfPatienceScale : IComponentData, IModComponent
    {
        public float Multiplier;
    }
}
