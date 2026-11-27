using Kitchen;
using KitchenMods;
using Unity.Entities;

namespace FoodTruckFrenzy.Cards
{
    // FTF has no cards for now (see docs/RESEARCH.md, "Future: cards"). The end-of-day dealer still runs, but every
    // option it deals is destroyed before the choice popup is built, so no card popup ever opens. FindBonusUnlocks
    // sees no options left and moves on to the next pack, which is dropped the same way.
    //
    // Options that are already Selected are left alone: CreateStartingItems turns the run's dish (and each FTF truck's
    // dish) into a Selected CProgressionOption, and CreateNewKitchen does the same for heat cards. DelegateUnlockSystem
    // applies those; destroying them would leave the run without its menu.
    [UpdateInGroup(typeof(EndOfDayProgressionGroup))]
    [UpdateAfter(typeof(FindBonusUnlocks))]
    [UpdateBefore(typeof(CreateUnlockChoicePopup))]
    public class RemoveCardOptions : GameSystemBase, IModSystem
    {
        private EntityQuery Options;

        protected override void Initialise()
        {
            base.Initialise();
            Options = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CProgressionOption) },
                None = new ComponentType[] { typeof(CProgressionOption.Selected) },
            });
        }

        protected override void OnUpdate()
        {
            if (!Options.IsEmpty && FTFFeatures.IsMatch(EntityManager))
            {
                EntityManager.DestroyEntity(Options);
            }
        }
    }
}
