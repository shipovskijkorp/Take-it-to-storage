using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TakeItToStorage
{
    [HarmonyPatch(typeof(Bill), nameof(Bill.ExposeData))]
    public static class Bill_ExposeData_Patch
    {
        public static void Postfix(Bill __instance)
        {
            BillIngredientSourceDatabase.ExposeFor(__instance);
        }
    }

    [HarmonyPatch]
    public static class BillProduction_Clone_Patch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(Bill_Production), "Clone");
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        public static void Postfix(Bill_Production __instance, Bill __result)
        {
            BillIngredientSourceSettings source = BillIngredientSourceDatabase.For(__instance);
            if (source == null || __result == null)
            {
                return;
            }

            BillIngredientSourceSettings copy = new BillIngredientSourceSettings
            {
                mode = source.mode,
                targetLoadId = source.targetLoadId,
                cachedLabel = source.cachedLabel
            };
            BillIngredientSourceDatabase.Set(__result, copy);
        }
    }

    [HarmonyPatch(typeof(Dialog_BillConfig), nameof(Dialog_BillConfig.DoWindowContents))]
    public static class DialogBillConfig_DoWindowContents_Patch
    {
        private static readonly FieldInfo billField = AccessTools.Field(typeof(Dialog_BillConfig), "bill");

        public static void Postfix(Dialog_BillConfig __instance, Rect inRect)
        {
            Bill bill = billField?.GetValue(__instance) as Bill;
            if (!StorageSourceUtility.ShouldShowFor(bill))
            {
                return;
            }

            BillIngredientSourceSettings settings = BillIngredientSourceDatabase.For(bill);
            const float buttonWidth = 250f;
            Rect rect = new Rect(inRect.xMax - buttonWidth - 5f, inRect.yMax - 38f, buttonWidth, 32f);
            string label = "TITS.TakeFrom.Button".Translate(settings.Label());

            TooltipHandler.TipRegion(rect, "TITS.TakeFrom.Tooltip".Translate());
            if (Widgets.ButtonText(rect, label, true, true, true))
            {
                Find.WindowStack.Add(new FloatMenu(StorageSourceMenuOptions(bill)));
            }
        }

        private static List<FloatMenuOption> StorageSourceMenuOptions(Bill bill)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            BillIngredientSourceSettings settings = BillIngredientSourceDatabase.For(bill);

            options.Add(new FloatMenuOption("TITS.TakeFrom.Any".Translate(), delegate
            {
                settings.mode = IngredientSourceMode.Any;
                settings.targetLoadId = null;
                settings.cachedLabel = null;
            }));

            options.Add(new FloatMenuOption("TITS.TakeFrom.BestStockpile".Translate(), delegate
            {
                settings.mode = IngredientSourceMode.BestStockpile;
                settings.targetLoadId = null;
                settings.cachedLabel = null;
            }));

            options.Add(new FloatMenuOption("TITS.TakeFrom.NearestStockpile".Translate(), delegate
            {
                settings.mode = IngredientSourceMode.NearestStockpile;
                settings.targetLoadId = null;
                settings.cachedLabel = null;
            }));

            Bill_Production production = bill as Bill_Production;
            Map map = production?.billStack?.billGiver is Thing thing ? thing.MapHeld : Find.CurrentMap;
            IntVec3 root = production?.billStack?.billGiver is Thing giver && giver.Spawned ? giver.Position : IntVec3.Invalid;

            if (map != null)
            {
                options.Add(new FloatMenuOption("---", null));
                foreach (StorageTarget target in StorageSourceUtility.GetStorageTargets(map, root)
                    .OrderByDescending(t => t.kind == StorageTargetKind.StorageGroup)
                    .ThenByDescending(t => t.priority)
                    .ThenBy(t => root.IsValid ? t.closestCell.DistanceToSquared(root) : 0f)
                    .ThenBy(t => t.label))
                {
                    options.Add(target.ToFloatMenuOption(bill));
                }
            }

            return options;
        }
    }

    [HarmonyPatch]
    public static class WorkGiverDoBill_TryFindBestBillIngredients_Patch
    {
        private static readonly Dictionary<Bill, float> oldRadii = new Dictionary<Bill, float>();

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(WorkGiver_DoBill), "TryFindBestBillIngredients");
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        public static void Prefix(Bill bill)
        {
            BillIngredientSourceSettings settings = BillIngredientSourceDatabase.For(bill);
            if (settings == null)
            {
                return;
            }

            oldRadii[bill] = bill.ingredientSearchRadius;
            bill.ingredientSearchRadius = 999f;
        }

        public static void Postfix(Bill bill)
        {
            if (bill != null && oldRadii.TryGetValue(bill, out float oldRadius))
            {
                bill.ingredientSearchRadius = oldRadius;
                oldRadii.Remove(bill);
            }
        }
    }

    [HarmonyPatch]
    public static class WorkGiverDoBill_TryFindBestBillIngredientsInSet_Patch
    {
        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(typeof(WorkGiver_DoBill), "TryFindBestBillIngredientsInSet");
        }

        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        public static void Prefix(List<Thing> availableThings, Bill bill, IntVec3 rootCell)
        {
            if (availableThings == null || bill == null)
            {
                return;
            }

            BillIngredientSourceSettings settings = BillIngredientSourceDatabase.For(bill);
            if (settings == null)
            {
                return;
            }

            if (settings.mode != IngredientSourceMode.Any)
            {
                availableThings.RemoveAll(t => !StorageSourceUtility.CandidateAllowed(t, settings));
            }

            availableThings.Sort((a, b) => StorageSourceUtility.CompareThingsForMode(a, b, settings.mode, rootCell));
        }
    }
}
