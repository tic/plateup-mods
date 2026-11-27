using Kitchen;
using Kitchen.ShopBuilder;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace ModCommon
{
    // Locks the host's feature preferences into the run the first time a restaurant is loaded without a lock. The lock
    // is saved with the run, so later preference changes only apply to the next run. Each mod derives a concrete,
    // non-generic IModSystem from this.
    public abstract class FeatureLockSystem<TLock> : GameSystemBase where TLock : struct, IComponentData, IFeatureLock
    {
        protected abstract FeatureSet Features { get; }

        protected override void OnUpdate()
        {
            if (!Has<SKitchenMarker>() || Has<TLock>())
            {
                return;
            }
            TLock lockData = default;
            lockData.Bits = Features.PreferenceBits();
            lockData.RunId = Random.Range(1, int.MaxValue);
            Set(lockData);
            Debug.Log($"[{Features.ModName}] Locked features for this run: {Describe(lockData.Bits)}");
        }

        private string Describe(uint bits)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (Feature feature in Features.All)
            {
                sb.Append(feature.Key).Append('=').Append(FeatureSet.IsOn(bits, feature) ? "on" : "off").Append(' ');
            }
            return sb.ToString().TrimEnd();
        }
    }

    // Takes the appliances of features that are off for this run out of the shop.
    public abstract class FeatureShopFilter<TLock> : ShopBuilderFilter where TLock : struct, IComponentData, IFeatureLock
    {
        private EntityQuery Options;

        protected abstract FeatureSet Features { get; }

        protected override void Initialise()
        {
            base.Initialise();
            Options = GetEntityQuery(ComponentType.ReadWrite<CShopBuilderOption>());
        }

        protected override void Filter()
        {
            uint bits = Require(out TLock lockData) ? lockData.Bits : Features.PreferenceBits();
            using NativeArray<Entity> options = Options.ToEntityArray(Allocator.Temp);
            foreach (Entity e in options)
            {
                CShopBuilderOption option = EntityManager.GetComponentData<CShopBuilderOption>(e);
                if (option.IsRemoved)
                {
                    continue;
                }
                Feature feature = Features.FeatureForAppliance(option.Appliance);
                if (feature != null && !FeatureSet.IsOn(bits, feature))
                {
                    option.IsRemoved = true;
                    EntityManager.SetComponentData(e, option);
                }
            }
        }
    }
}
