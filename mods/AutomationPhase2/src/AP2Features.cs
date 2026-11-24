using System.Collections.Generic;
using Kitchen.Modules;
using KitchenMods;
using ModCommon;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2
{
    // AP2's run lock. See ModCommon's IFeatureLock.
    public struct SAP2Features : IComponentData, IModComponent, IFeatureLock
    {
        public uint LockedBits;
        public int LockedRunId;

        public uint Bits
        {
            readonly get => LockedBits;
            set => LockedBits = value;
        }

        public int RunId
        {
            readonly get => LockedRunId;
            set => LockedRunId = value;
        }
    }

    public static class AP2Features
    {
        public static readonly FeatureSet Set = new FeatureSet(Mod.MOD_GUID, "AP2");

        public static readonly Feature PlateReturn = Set.Add(
            "plateReturn", "Plate Return", "Customers drop dirty plates at a Plate Return on the way out",
            appliances: () => Ids(Mod.PlateReturnAppliance));

        public static readonly Feature TrashGrabbing = Set.Add(
            "trashGrabbing", "Grabbers empty full bins", "Grabbers pull the trash bag out of a full bin");

        public static readonly Feature GrabberEditing = Set.Add(
            "grabberEditing", "Edit rotating grabbers in prep", "Press Act on a rotating grabber during prep to cycle its output");

        public static readonly Feature FumeHood = Set.Add(
            "fumeHood", "Fume Hood", "Placed over an appliance; that appliance never catches fire",
            appliances: () => Ids(Mod.FumeHoodAppliance));

        public static readonly Feature GreaseTrap = Set.Add(
            "greaseTrap", "Grease Trap", "Appliances next to it make no mess",
            appliances: () => Ids(Mod.GreaseTrapAppliance));

        public static readonly Feature GarbageDisposal = Set.Add(
            "garbageDisposal", "Garbage Disposal and pre-wash", "Sinks pre-wash leftover plates into a Garbage Disposal next to them, as Food Scraps",
            appliances: () => Ids(Mod.GarbageDisposalAppliance));

        public static readonly Feature SmartGrabberPicker = Set.Add(
            "smartGrabberPicker", "Smart grabber picker in prep", "Press Act on a smart grabber during prep to pick the item it grabs");

        public static bool IsOn(EntityManager em, Feature feature) => FeatureLocks<SAP2Features>.IsOn(em, feature);

        private static IEnumerable<int> Ids(KitchenLib.Customs.CustomGameDataObject gdo)
        {
            if (gdo != null)
            {
                yield return gdo.ID;
            }
        }
    }

    public class LockAP2Features : FeatureLockSystem<SAP2Features>, IModSystem
    {
        protected override FeatureSet Features => AP2Features.Set;
    }

    public class FilterAP2Shop : FeatureShopFilter<SAP2Features>, IModSystem
    {
        protected override FeatureSet Features => AP2Features.Set;
    }

    public class AP2FeatureMenu : FeatureMenu<SAP2Features>
    {
        public AP2FeatureMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
        }

        protected override FeatureSet Features => AP2Features.Set;
    }
}
