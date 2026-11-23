using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace ShowWhatsTattered.Core
{
    // "Replace all ratty apparel" (swr-architecture.md section 12). For each
    // pawn the panel lists, finds an apparel of the SAME ThingDef, same or better
    // quality, better condition and not itself ratty/frayed, and gives the pawn the
    // vanilla Wear job. Vanilla JobDriver_Wear drops the worn item that conflicts
    // with the new one (TryUnequipSomething / Pawn_ApparelTracker.Wear, decompiled
    // 2026-11-21), so no separate remove job is needed. No Harmony patch.
    public static class RattyReplace
    {
        // Returns the reason the pawn cannot be given orders, or null.
        private static string PawnBlock(Pawn pawn)
        {
            if (pawn.apparel == null || pawn.jobs == null || pawn.outfits == null) return "cannot take jobs";
            if (!pawn.Spawned) return "not spawned (caravan or carried)";
            if (pawn.Downed) return "downed";
            if (pawn.Drafted) return "drafted";
            if (pawn.InMentalState) return "in a mental state";
            if (!pawn.Awake()) return "asleep";
            if (pawn.CarriedBy != null) return "being carried";
            if (pawn.IsQuestLodger()) return "a quest lodger";
            return null;
        }

        private static bool QualityOk(Apparel candidate, Apparel old)
        {
            QualityCategory oldQ;
            if (!old.TryGetQuality(out oldQ)) return true;
            QualityCategory newQ;
            return candidate.TryGetQuality(out newQ) && newQ >= oldQ;
        }

        public static void Press(List<TatteredScan.Entry> entries)
        {
            int pawnsOrdered = 0, itemsOrdered = 0, itemsNone = 0, pawnsSkipped = 0;
            var claimed = new HashSet<Thing>();
            Logger.Message("replace pressed: " + entries.Count + " pawns, " + TatteredScan.ItemCount(entries) + " ratty or frayed items");
            for (int i = 0; i < entries.Count; i++)
            {
                Pawn pawn = entries[i].Pawn;
                string block = PawnBlock(pawn);
                if (block != null)
                {
                    pawnsSkipped++;
                    Logger.Message("replace skipped: " + pawn.LabelShort + " is " + block);
                    continue;
                }
                bool first = true;
                bool any = false;
                foreach (TatteredScan.Item item in new List<TatteredScan.Item>(entries[i].Items))
                {
                    Apparel old = item.Apparel;
                    // The panel's list is up to 30 frames old; the item may already be off.
                    if (!pawn.apparel.WornApparel.Contains(old))
                    {
                        itemsNone++;
                        Logger.Message("replace: " + pawn.LabelShort + " no longer wears " + old.LabelNoParenthesisCap);
                        continue;
                    }
                    string why;
                    Apparel best = FindReplacement(pawn, old, item.Ratio, claimed, out why);
                    if (best == null)
                    {
                        itemsNone++;
                        Logger.Message("replace: no replacement for " + pawn.LabelShort + " " + old.LabelNoParenthesisCap
                            + " (" + (item.Ratio * 100f).ToString("F0") + "%): " + why);
                        continue;
                    }
                    Job job = JobMaker.MakeJob(JobDefOf.Wear, best);
                    if (pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, !first))
                    {
                        first = false;
                        any = true;
                        claimed.Add(best);
                        itemsOrdered++;
                        Logger.Message("replace ordered: " + pawn.LabelShort + " swaps " + old.LabelNoParenthesisCap
                            + " (" + (item.Ratio * 100f).ToString("F0") + "%) for " + best.LabelNoParenthesisCap
                            + " (" + ((float)best.HitPoints / best.MaxHitPoints * 100f).ToString("F0") + "%)");
                    }
                    else
                    {
                        itemsNone++;
                        Logger.Message("replace refused: the game refused the Wear job for " + pawn.LabelShort + " " + best.LabelNoParenthesisCap);
                    }
                }
                if (any) pawnsOrdered++;
            }
            Logger.Message("replace done: " + itemsOrdered + " Wear jobs for " + pawnsOrdered + " pawns, "
                + itemsNone + " items without a replacement, " + pawnsSkipped + " pawns skipped");
        }

        // Best condition first, then nearest. Checks follow vanilla JobGiver_OptimizeApparel
        // (policy filter, in storage, not forbidden, not burning, gender, biocoded,
        // HasPartsToWear, developmental stage, CanReserveAndReach) plus Pawn_ApparelTracker.Wear's
        // PawnCanWear. Reason strings are summaries, not per candidate.
        private static Apparel FindReplacement(Pawn pawn, Apparel old, float oldRatio, HashSet<Thing> claimed, out string why)
        {
            why = "none of that kind on the map";
            ApparelPolicy policy = pawn.outfits.CurrentApparelPolicy;
            List<Thing> all = pawn.Map.listerThings.ThingsInGroup(ThingRequestGroup.Apparel);
            Apparel best = null;
            float bestRatio = -1f;
            float bestDist = float.MaxValue;
            int sameDef = 0, healthy = 0, quality = 0, wearable = 0;
            for (int i = 0; i < all.Count; i++)
            {
                Apparel a = all[i] as Apparel;
                if (a == null || a.def != old.def || a == old) continue;
                sameDef++;
                if (!a.def.useHitPoints) continue;
                float ratio = (float)a.HitPoints / (float)a.MaxHitPoints;
                if (ratio < ThoughtWorker_ApparelDamaged.MinForFrayed || ratio <= oldRatio) continue;
                healthy++;
                if (!QualityOk(a, old)) continue;
                quality++;
                if (!policy.filter.Allows(a) || !a.IsInAnyStorage() || a.IsForbidden(pawn) || a.IsBurning()
                    || (a.def.apparel.gender != Gender.None && a.def.apparel.gender != pawn.gender)
                    || (CompBiocodable.IsBiocoded(a) && !CompBiocodable.IsBiocodedFor(a, pawn))
                    || !ApparelUtility.HasPartsToWear(pawn, a.def)
                    || !a.PawnCanWear(pawn, true)
                    || !a.def.apparel.developmentalStageFilter.Has(pawn.DevelopmentalStage)
                    || !pawn.CanReserveAndReach(a, PathEndMode.OnCell, pawn.NormalMaxDanger()))
                {
                    continue;
                }
                wearable++;
                if (claimed.Contains(a)) continue;
                float dist = a.Position.DistanceToSquared(pawn.Position);
                if (ratio > bestRatio || (ratio == bestRatio && dist < bestDist))
                {
                    best = a;
                    bestRatio = ratio;
                    bestDist = dist;
                }
            }
            if (best == null && sameDef > 0)
            {
                if (healthy == 0) why = sameDef + " of that kind, none in good condition (above 50% and better than the worn one)";
                else if (quality == 0) why = healthy + " in good condition, all lower quality than the worn one";
                else if (wearable == 0) why = quality + " of same quality, none usable (policy, storage, forbidden, unreachable or reserved)";
                else why = wearable + " usable, all already given to other pawns this press";
            }
            return best;
        }
    }
}
