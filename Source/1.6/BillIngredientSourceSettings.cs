using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace TakeItToStorage
{
    public enum IngredientSourceMode
    {
        Any = 0,
        BestStockpile = 1,
        NearestStockpile = 2,
        SpecificStorageGroup = 3,
        SpecificStorage = 4
    }

    public sealed class BillIngredientSourceSettings : IExposable
    {
        public IngredientSourceMode mode = IngredientSourceMode.Any;
        public string targetLoadId;
        public string cachedLabel;

        public bool UsesStorageFilter => mode != IngredientSourceMode.Any;
        public bool UsesSpecificTarget => mode == IngredientSourceMode.SpecificStorageGroup || mode == IngredientSourceMode.SpecificStorage;

        public void ExposeData()
        {
            Scribe_Values.Look(ref mode, "mode", IngredientSourceMode.Any);
            Scribe_Values.Look(ref targetLoadId, "targetLoadId");
            Scribe_Values.Look(ref cachedLabel, "cachedLabel");
        }

        public string Label()
        {
            switch (mode)
            {
                case IngredientSourceMode.BestStockpile:
                    return "TITS.TakeFrom.BestStockpile".Translate();
                case IngredientSourceMode.NearestStockpile:
                    return "TITS.TakeFrom.NearestStockpile".Translate();
                case IngredientSourceMode.SpecificStorageGroup:
                case IngredientSourceMode.SpecificStorage:
                    return cachedLabel ?? "?";
                default:
                    return "TITS.TakeFrom.Any".Translate();
            }
        }
    }

    public static class BillIngredientSourceDatabase
    {
        private static readonly ConditionalWeakTable<Bill, BillIngredientSourceSettings> settings = new ConditionalWeakTable<Bill, BillIngredientSourceSettings>();
        private static readonly Dictionary<int, BillIngredientSourceSettings> loadBackup = new Dictionary<int, BillIngredientSourceSettings>();

        public static BillIngredientSourceSettings For(Bill bill)
        {
            if (bill == null)
            {
                return null;
            }
            return settings.GetValue(bill, _ => new BillIngredientSourceSettings());
        }

        public static void Set(Bill bill, BillIngredientSourceSettings value)
        {
            if (bill == null || value == null)
            {
                return;
            }
            settings.Remove(bill);
            settings.Add(bill, value);
        }

        public static void ExposeFor(Bill bill)
        {
            if (bill == null)
            {
                return;
            }

            BillIngredientSourceSettings data = For(bill);
            Scribe_Deep.Look(ref data, "takeItToStorageIngredientSource");

            if (Scribe.mode == LoadSaveMode.LoadingVars && data != null)
            {
                loadBackup[bill.GetHashCode()] = data;
                Set(bill, data);
            }
            else if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (loadBackup.TryGetValue(bill.GetHashCode(), out BillIngredientSourceSettings loaded))
                {
                    Set(bill, loaded);
                    loadBackup.Remove(bill.GetHashCode());
                }
            }
        }
    }
}
