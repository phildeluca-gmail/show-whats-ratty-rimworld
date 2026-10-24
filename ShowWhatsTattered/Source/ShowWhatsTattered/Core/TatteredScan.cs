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
            // The game's list is reused and can hold a pawn twice.
            var seen = new HashSet<Pawn>();
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.apparel == null || !seen.Add(p))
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
            return item.Apparel.LabelNoParenthesisCap + " - " + (item.Tattered ? "tattered" : "frayed")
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
