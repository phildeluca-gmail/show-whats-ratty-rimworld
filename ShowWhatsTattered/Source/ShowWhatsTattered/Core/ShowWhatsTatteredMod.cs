using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ShowWhatsTattered.Core
{
    // Entry point. Applies the two Harmony postfixes by hand (not PatchAll)
    // so the load line can say which one worked. swt-architecture.md 4 and 7.1.
    public class ShowWhatsTatteredMod : Mod
    {
        public const string HarmonyId = "phildeluca.showwhatstattered";

        public ShowWhatsTatteredMod(ModContentPack content) : base(content)
        {
            var harmony = new Harmony(HarmonyId);

            // Alert_Thought.GetExplanation: builds the hover tooltip text.
            MethodInfo explanation = AccessTools.Method(typeof(Alert_Thought), "GetExplanation");
            // Alert.OnClick: protected virtual, runs the vanilla camera jump.
            MethodInfo onClick = AccessTools.Method(typeof(Alert), "OnClick");

            bool explanationOk = TryPatch(harmony, explanation, typeof(Patches.TatteredExplanationPatch));
            bool clickOk = TryPatch(harmony, onClick, typeof(Patches.AlertClickPatch));

            Logger.Message("Loaded. Tooltip patch (Alert_Thought.GetExplanation): "
                + (explanationOk ? "applied" : "FAILED - the tooltip will not be expanded")
                + ". Click patch (Alert.OnClick): "
                + (clickOk ? "applied" : "FAILED - the panel will not open") + ".");
        }

        private static bool TryPatch(Harmony harmony, MethodInfo original, System.Type patchClass)
        {
            if (original == null)
            {
                return false;
            }
            try
            {
                harmony.Patch(original, postfix: new HarmonyMethod(patchClass, "Postfix"));
                return harmony.GetPatchedMethods().Contains(original);
            }
            catch (System.Exception e)
            {
                Logger.Message("Patch error on " + original.Name + ": " + e.Message);
                return false;
            }
        }
    }
}
