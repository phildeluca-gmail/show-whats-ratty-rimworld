using System.Text;
using HarmonyLib;
using RimWorld;
using ShowWhatsTattered.Core;
using Verse;

namespace ShowWhatsTattered.Patches
{
    // Postfix on Alert_Thought.GetExplanation (applied by hand in the mod
    // class). Replaces the tooltip's plain pawn list with one that also
    // lists each pawn's tattered and frayed items. Runs while the alert is
    // hovered, so it only logs when the listed set changes.
    // LOCKED (swt H2) - passed 5x in play 2026-10-24; do not change without the user's explicit order.
    public static class TatteredExplanationPatch
    {
        private static readonly System.Reflection.FieldInfo keyField =
            AccessTools.Field(typeof(Alert_Thought), "explanationKey");

        private static string lastSignature = "";

        public static void Postfix(Alert_Thought __instance, ref TaggedString __result)
        {
            if (!(__instance is Alert_TatteredApparel) || keyField == null)
            {
                return;
            }
            var entries = TatteredScan.Scan(__instance);
            if (entries.Count == 0)
            {
                if (lastSignature.Length > 0)
                {
                    lastSignature = "";
                    Logger.Message("tooltip list empty: no tattered apparel left");
                }
                return;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < entries.Count; i++)
            {
                sb.AppendLine("  - " + entries[i].Pawn.NameShortColored.Resolve());
                for (int j = 0; j < entries[i].Items.Count; j++)
                {
                    sb.AppendLine("      " + TatteredScan.ItemText(entries[i].Items[j]));
                }
            }
            string key = (string)keyField.GetValue(__instance);
            __result = key.Translate(sb.ToString());

            string sig = TatteredScan.Signature(entries);
            if (sig != lastSignature)
            {
                lastSignature = sig;
                Logger.Message("tooltip list changed: " + entries.Count + " pawns, "
                    + TatteredScan.ItemCount(entries) + " items: " + TatteredScan.Names(entries));
            }
        }
    }
}
