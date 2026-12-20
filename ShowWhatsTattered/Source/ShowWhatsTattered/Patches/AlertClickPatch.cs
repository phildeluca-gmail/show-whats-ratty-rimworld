using RimWorld;
using ShowWhatsTattered.Core;
using ShowWhatsTattered.UI;
using UnityEngine;
using Verse;

namespace ShowWhatsTattered.Patches
{
    // Postfix on Alert.OnClick (protected virtual, declared on Alert). The
    // vanilla camera jump has already happened by the time this runs. Opens
    // our panel for a left-click on the tattered apparel alert only.
    public static class AlertClickPatch
    {
        public static void Postfix(Alert __instance)
        {
            var alert = __instance as Alert_TatteredApparel;
            if (alert == null || Event.current == null || Event.current.button != 0)
            {
                return;
            }
            if (Find.WindowStack.WindowOfType<TatteredPanel>() != null)
            {
                return;
            }
            var entries = TatteredScan.Scan(alert);
            if (entries.Count == 0)
            {
                return;
            }
            // LOCKED (swr H3) - passed 5x in play 2026-12-19; do not change without the user's explicit order.
            Find.WindowStack.Add(new TatteredPanel(alert));
            Core.Logger.Message("panel opened (" + entries.Count + " pawns, " + TatteredScan.ItemCount(entries) + " items)");
        }
    }
}
