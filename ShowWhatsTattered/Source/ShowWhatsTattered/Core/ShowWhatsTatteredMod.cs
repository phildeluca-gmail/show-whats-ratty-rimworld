using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ShowWhatsTattered.Core
{
    // Entry point. Applies the Harmony patches by hand (not PatchAll) so the
    // load lines can say which one worked. swr-architecture.md 4, 7.1 and 12.13.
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

            // Public Pawn_JobTracker methods only; together they see every removal job end.
            int endCount = 0;
            endCount += TryPrefix(harmony, "EndCurrentJob", "EndPrefix");
            endCount += TryPrefix(harmony, "StopAll", "StopAllPrefix");
            endCount += TryPrefix(harmony, "StartJob", "StartJobPrefix");
            Logger.Message("Replace job end log (Pawn_JobTracker EndCurrentJob, StopAll, StartJob): " + endCount + " of 3 applied"
                + (endCount == 3 ? "." : " - FAILED, some replace job endings will not be logged."));

            Logger.Message("Loaded. Tooltip patch (Alert_Thought.GetExplanation): "
                + (explanationOk ? "applied" : "FAILED - the tooltip will not be expanded")
                + ". Click patch (Alert.OnClick): "
                + (clickOk ? "applied" : "FAILED - the panel will not open") + ".");
        }

        private static int TryPrefix(Harmony harmony, string method, string prefix)
        {
            try
            {
                MethodInfo m = AccessTools.Method(typeof(Verse.AI.Pawn_JobTracker), method);
                if (m == null) return 0;
                harmony.Patch(m, prefix: new HarmonyMethod(typeof(WearJobTracker), prefix));
                return harmony.GetPatchedMethods().Contains(m) ? 1 : 0;
            }
            catch (System.Exception e) { Logger.Message("Patch error on " + method + ": " + e.Message); return 0; }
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
