using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TakeItToStorage
{
    public enum StorageTargetKind
    {
        Storage,
        StorageGroup
    }

    public sealed class StorageTarget
    {
        public string loadId;
        public string label;
        public StorageTargetKind kind;
        public StoragePriority priority;
        public IntVec3 closestCell;
        public int memberCount;

        public FloatMenuOption ToFloatMenuOption(Bill bill)
        {
            return new FloatMenuOption(LabelForMenu(), delegate
            {
                BillIngredientSourceSettings s = BillIngredientSourceDatabase.For(bill);
                s.mode = kind == StorageTargetKind.StorageGroup ? IngredientSourceMode.SpecificStorageGroup : IngredientSourceMode.SpecificStorage;
                s.targetLoadId = loadId;
                s.cachedLabel = label;
            });
        }

        private string LabelForMenu()
        {
            return label;
        }
    }

    public static class StorageSourceUtility
    {
        private static readonly FieldInfo slotGroupParentField = AccessTools.Field(typeof(SlotGroup), "parent");
        private static readonly FieldInfo buildingStorageGroupField = AccessTools.Field(typeof(Building_Storage), "storageGroup");
        private static readonly FieldInfo storageGroupLoadIdField = AccessTools.Field(typeof(StorageGroup), "loadID") ?? AccessTools.Field(typeof(StorageGroup), "loadId");

        public static bool ShouldShowFor(Bill bill)
        {
            return bill is Bill_Production;
        }

        public static IEnumerable<StorageTarget> GetStorageTargets(Map map, IntVec3 rootCell)
        {
            if (map == null)
            {
                yield break;
            }

            HashSet<string> seen = new HashSet<string>();

            foreach (Zone_Stockpile zone in map.zoneManager.AllZones.OfType<Zone_Stockpile>())
            {
                string id = LoadIdOf(zone);
                if (id.NullOrEmpty() || !seen.Add(id))
                {
                    continue;
                }

                yield return new StorageTarget
                {
                    loadId = id,
                    label = CleanLabel(zone.label),
                    kind = StorageTargetKind.Storage,
                    priority = zone.settings.Priority,
                    closestCell = ClosestCell(zone.Cells, rootCell),
                    memberCount = zone.Cells.Count
                };
            }

            foreach (Building_Storage building in map.listerBuildings.allBuildingsColonist.OfType<Building_Storage>())
            {
                StorageGroup storageGroup = SafeStorageGroup(building);
                if (storageGroup != null)
                {
                    string groupId = LoadIdOf(storageGroup);
                    if (!groupId.NullOrEmpty() && seen.Add(groupId))
                    {
                        List<Building_Storage> members = GroupMembers(map, storageGroup).ToList();
                        yield return new StorageTarget
                        {
                            loadId = groupId,
                            label = CleanLabel(LabelOf(storageGroup)),
                            kind = StorageTargetKind.StorageGroup,
                            priority = building.GetStoreSettings().Priority,
                            closestCell = ClosestCell(members.SelectMany(m => m.OccupiedRect().Cells), rootCell),
                            memberCount = members.Count
                        };
                    }
                }
                else
                {
                    // Intentionally do not expose individual shelf/storage buildings in the menu.
                    // Vanilla storage destination pickers show stockpile zones and storage groups,
                    // not every single shelf, so keep this list compact and readable.
                    continue;
                }
            }
        }

        public static bool CandidateAllowed(Thing thing, BillIngredientSourceSettings settings)
        {
            if (settings == null || settings.mode == IngredientSourceMode.Any)
            {
                return true;
            }

            SlotGroup slotGroup = SafeSlotGroup(thing);
            if (slotGroup == null)
            {
                return false;
            }

            if (!settings.UsesSpecificTarget)
            {
                return true;
            }

            return CandidateLoadIds(thing, slotGroup).Contains(settings.targetLoadId);
        }

        public static int CompareThingsForMode(Thing a, Thing b, IngredientSourceMode mode, IntVec3 rootCell)
        {
            if (a == b)
            {
                return 0;
            }

            float da = DistanceToRoot(a, rootCell);
            float db = DistanceToRoot(b, rootCell);

            if (mode == IngredientSourceMode.BestStockpile)
            {
                StoragePriority pa = PriorityOf(a);
                StoragePriority pb = PriorityOf(b);
                int p = pb.CompareTo(pa);
                if (p != 0)
                {
                    return p;
                }
            }

            int d = da.CompareTo(db);
            if (d != 0)
            {
                return d;
            }

            return a.thingIDNumber.CompareTo(b.thingIDNumber);
        }

        public static SlotGroup SafeSlotGroup(Thing thing)
        {
            try
            {
                return thing == null ? null : StoreUtility.GetSlotGroup(thing);
            }
            catch
            {
                return null;
            }
        }

        public static StoragePriority PriorityOf(Thing thing)
        {
            SlotGroup group = SafeSlotGroup(thing);
            if (group?.Settings != null)
            {
                return group.Settings.Priority;
            }
            return StoragePriority.Unstored;
        }

        private static float DistanceToRoot(Thing thing, IntVec3 rootCell)
        {
            if (thing == null || !thing.Position.IsValid || !rootCell.IsValid)
            {
                return float.MaxValue;
            }
            return thing.Position.DistanceToSquared(rootCell);
        }

        private static IEnumerable<string> CandidateLoadIds(Thing thing, SlotGroup slotGroup)
        {
            ISlotGroupParent parent = SafeParent(slotGroup);
            if (parent is ILoadReferenceable parentRef)
            {
                yield return parentRef.GetUniqueLoadID();
            }

            if (parent is Building_Storage storage)
            {
                StorageGroup group = SafeStorageGroup(storage);
                if (group != null)
                {
                    string groupId = LoadIdOf(group);
                    if (!groupId.NullOrEmpty())
                    {
                        yield return groupId;
                    }
                }
            }

            if (thing.Position.IsValid && thing.Map != null)
            {
                Zone_Stockpile zone = thing.Position.GetZone(thing.Map) as Zone_Stockpile;
                if (zone != null)
                {
                    yield return LoadIdOf(zone);
                }
            }
        }

        private static IEnumerable<Building_Storage> GroupMembers(Map map, StorageGroup group)
        {
            foreach (Building_Storage storage in map.listerBuildings.allBuildingsColonist.OfType<Building_Storage>())
            {
                if (SafeStorageGroup(storage) == group)
                {
                    yield return storage;
                }
            }
        }

        private static ISlotGroupParent SafeParent(SlotGroup slotGroup)
        {
            try
            {
                return slotGroup == null ? null : slotGroupParentField?.GetValue(slotGroup) as ISlotGroupParent;
            }
            catch
            {
                return null;
            }
        }

        private static StorageGroup SafeStorageGroup(Building_Storage storage)
        {
            try
            {
                return storage == null ? null : buildingStorageGroupField?.GetValue(storage) as StorageGroup;
            }
            catch
            {
                return null;
            }
        }

        private static string LoadIdOf(object obj)
        {
            try
            {
                if (obj is ILoadReferenceable loadRef)
                {
                    return loadRef.GetUniqueLoadID();
                }

                if (obj is StorageGroup group && storageGroupLoadIdField != null)
                {
                    object value = storageGroupLoadIdField.GetValue(group);
                    return value == null ? null : "StorageGroup_" + value;
                }
            }
            catch
            {
            }
            return null;
        }

        private static string LabelOf(object obj)
        {
            try
            {
                if (obj is Zone_Stockpile zone)
                {
                    return zone.label;
                }
                if (obj is Thing thing)
                {
                    return thing.LabelCap.ToString();
                }

                string result = Traverse.Create(obj).Property("RenamableLabel").GetValue<string>();
                if (!result.NullOrEmpty())
                {
                    return result;
                }

                result = Traverse.Create(obj).Property("Label").GetValue<string>();
                if (!result.NullOrEmpty())
                {
                    return result;
                }
            }
            catch
            {
            }
            return obj?.ToString() ?? "?";
        }

        private static string CleanLabel(string label)
        {
            return label.NullOrEmpty() ? "TITS.TakeFrom.UnnamedStorage".Translate() : label.CapitalizeFirst();
        }

        private static IntVec3 ClosestCell(IEnumerable<IntVec3> cells, IntVec3 rootCell)
        {
            IntVec3 best = IntVec3.Invalid;
            float bestDist = float.MaxValue;
            if (cells == null || !rootCell.IsValid)
            {
                return best;
            }

            foreach (IntVec3 cell in cells)
            {
                float dist = cell.DistanceToSquared(rootCell);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = cell;
                }
            }
            return best;
        }
    }
}
