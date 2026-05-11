using HarmonyLib;
using Verse;

namespace TakeItToStorage
{
    public sealed class TakeItToStorageMod : Mod
    {
        public const string HarmonyId = "shipovskijkorp.takeittostorage.continued";

        public TakeItToStorageMod(ModContentPack content) : base(content)
        {
            new Harmony(HarmonyId).PatchAll();
        }
    }
}
