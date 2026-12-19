using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ShowWhatsTattered.Core
{
    // One place for the threshold and skip rules. Verified 2026-10-22 by
    // decompiling ThoughtWorker_ApparelDamaged.CurrentStateInternal: an item
    // counts only if def.useHitPoints, not apparel.IsLocked(item), and
    // def.apparel.careIfDamaged. Thresholds are the game's own constants.
    public static class TatteredScan
    {
        public class Item
        {
            public Apparel Apparel;
            public float Ratio;
            public bool Tattered;
        }

        public class Entry
        {
            public Pawn Pawn;
            public List<Item> Items = new List<Item>();
            public float Worst;
        }

        // Alert_Thought.AffectedPawns is a private property; read its getter.
        private static readonly MethodInfo affectedGetter =
            AccessTools.PropertyGetter(typeof(Alert_Thought), "AffectedPawns");

        // The pawns the game names, each with worn items below MinForFrayed.
        // Pawns by worst item first, items worst first. Pawns with no
        // qualifying item (stale cache) are dropped.
        public static List<Entry> Scan(Alert_Thought alert)
        {
            var result = new List<Entry>();
            if (affectedGetter == null)
            {
                return result;
            }
            var pawns = affectedGetter.Invoke(alert, null) as List<Pawn>;
            if (pawns == null)
            {
                return result;
            }
            return Build(pawns, false);
        }

        // The panel's list: the same pawns and rules as the alert, but read live.
        // The alert's list comes from each pawn's mood thoughts, which the game
        // recalculates on its own schedule and not while paused, so a replaced
        // item would stay listed. This reads the same source list the alert
        // does (free colonists on maps, in caravans and in transit, not
        // suspended) and the worn apparel directly; a pawn for whom the thought
        // is nullified (as the alert skips) is left out. Copied: the game reuses it.
        public static List<Entry> ScanLive()
        {
            var pawns = new List<Pawn>(PawnsFinder.AllMapsCaravansAndTravelingTransportPods_Alive_FreeColonists_NoSuspended);
            return Build(pawns, true);
        }

        private static List<Entry> Build(List<Pawn> pawns, bool live)
        {
            var result = new List<Entry>();
            // The game's list is reused and can hold a pawn twice.
            var seen = new HashSet<Pawn>();
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || p.Destroyed || p.apparel == null || !seen.Add(p))
                {
                    continue;
                }
                var entry = new Entry { Pawn = p, Worst = 999f };
                List<Apparel> worn = p.apparel.WornApparel;
                for (int j = 0; j < worn.Count; j++)
                {
                    Apparel a = worn[j];
                    if (!a.def.useHitPoints || p.apparel.IsLocked(a) || !a.def.apparel.careIfDamaged)
                    {
                        continue;
                    }
                    float ratio = (float)a.HitPoints / (float)a.MaxHitPoints;
                    if (ratio >= ThoughtWorker_ApparelDamaged.MinForFrayed)
                    {
                        continue;
                    }
                    entry.Items.Add(new Item
                    {
                        Apparel = a,
                        Ratio = ratio,
                        Tattered = ratio < ThoughtWorker_ApparelDamaged.MinForTattered
                    });
                    if (ratio < entry.Worst)
                    {
                        entry.Worst = ratio;
                    }
                }
                if (entry.Items.Count == 0)
                {
                    continue;
                }
                // Checked last: only for a pawn with a listed item, as the alert does.
                if (live && (p.needs == null || p.needs.mood == null || ThoughtUtility.ThoughtNullified(p, ThoughtDefOf.ApparelDamaged)))
                {
                    continue;
                }
                entry.Items.Sort((x, y) =>
                {
                    int c = x.Ratio.CompareTo(y.Ratio);
                    return c != 0 ? c : x.Apparel.thingIDNumber.CompareTo(y.Apparel.thingIDNumber);
                });
                result.Add(entry);
            }
            result.Sort((x, y) =>
            {
                int c = x.Worst.CompareTo(y.Worst);
                return c != 0 ? c : x.Pawn.thingIDNumber.CompareTo(y.Pawn.thingIDNumber);
            });
            return result;
        }

        public static string ItemText(Item item)
        {
            return item.Apparel.LabelNoParenthesisCap + " - " + (item.Tattered ? "ratty" : "frayed")
                + ", " + (item.Ratio * 100f).ToString("F0") + "%";
        }

        public static int ItemCount(List<Entry> entries)
        {
            int n = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                n += entries[i].Items.Count;
            }
            return n;
        }

        // Which pawn/item pairs are listed (ids only, not percents), used to
        // detect a change in what is listed.
        public static string Signature(List<Entry> entries)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < entries.Count; i++)
            {
                sb.Append(entries[i].Pawn.thingIDNumber).Append(':');
                for (int j = 0; j < entries[i].Items.Count; j++)
                {
                    sb.Append(entries[i].Items[j].Apparel.thingIDNumber).Append(',');
                }
                sb.Append(';');
            }
            return sb.ToString();
        }

        public static string Names(List<Entry> entries)
        {
            var names = new List<string>();
            for (int i = 0; i < entries.Count; i++)
            {
                names.Add(entries[i].Pawn.LabelShort);
            }
            return string.Join(", ", names.ToArray());
        }
    }
}
