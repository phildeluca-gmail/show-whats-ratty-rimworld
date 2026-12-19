using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace ShowWhatsTattered.Core
{
    // "Replace all ratty apparel" (swr-architecture.md section 12). For each
    // pawn the panel lists, finds an apparel that fills the same slot as the ratty
    // item (cannot be worn together with it), any kind or quality, with a higher
    // hit point percent (user's answers "yes", 2026-11-25), and gives the pawn the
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
            // Q195-A: a sleeper is woken, except one who cannot wake or is under medical care.
            // Deathrest and a medical bed block awake or asleep: a pawn can lie awake in either.
            if (pawn.Deathresting) return "deathresting";
            Building_Bed bed = pawn.CurrentBed();
            if (bed != null && bed.Medical) return "in a medical bed";
            if (!pawn.health.capacities.CanBeAwake) return "unable to wake (unconscious or comatose)";
            if (pawn.CarriedBy != null) return "being carried";
            if (pawn.IsQuestLodger()) return "a quest lodger";
            return null;
        }

        // True if the pawn is wearing or has queued a Wear job (a second press would restart it).
        private static bool HasWearOrder(Pawn pawn)
        {
            if (pawn.CurJob != null && pawn.CurJob.def == JobDefOf.Wear) return true;
            var q = pawn.jobs.jobQueue;
            for (int i = 0; i < q.Count; i++)
                if (q[i].job.def == JobDefOf.Wear) return true;
            return false;
        }

        // Hit point fraction; apparel without hit points never wears out, so it counts as whole.
        private static float Ratio(Apparel a)
        {
            if (!a.def.useHitPoints || a.MaxHitPoints <= 0) return 1f;
            return (float)a.HitPoints / (float)a.MaxHitPoints;
        }

        public static void Press(List<TatteredScan.Entry> entries)
        {
            int pawnsOrdered = 0, itemsOrdered = 0, itemsNone = 0, pawnsSkipped = 0;
            var claimed = new HashSet<Thing>();
            WearJobTracker.BeginPress();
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
                if (HasWearOrder(pawn))
                {
                    pawnsSkipped++;
                    Logger.Message("replace skipped: " + pawn.LabelShort + " already has a Wear order in progress");
                    continue;
                }
                bool first = true;
                bool any = false;
                // Q195-A: asleep now; the forced Wear job below ends its LayDown job.
                bool wasAsleep = !pawn.Awake();
                // Replacements already ordered for this pawn this press; a later one
                // that cannot be worn with them would take them off again.
                var ordered = new List<Apparel>();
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
                    Apparel best = FindReplacement(pawn, old, item.Ratio, claimed, ordered, out why);
                    if (best == null)
                    {
                        itemsNone++;
                        Logger.Message("replace: no replacement for " + pawn.LabelShort + " " + old.LabelNoParenthesisCap
                            + " (" + (item.Ratio * 100f).ToString("F0") + "%): " + why);
                        continue;
                    }
                    Job job = JobMaker.MakeJob(JobDefOf.Wear, best);
                    // Tracked before the call: the job can start, and even end, inside it.
                    WearJobTracker.Track(job, pawn, old, best);
                    if (pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, !first))
                    {
                        string alsoOff = "";
                        BodyDef body = pawn.RaceProps.body;
                        foreach (Apparel w in pawn.apparel.WornApparel)
                        {
                            if (w != old && !ApparelUtility.CanWearTogether(w.def, best.def, body))
                                alsoOff += (alsoOff.Length > 0 ? ", " : "") + w.LabelNoParenthesisCap;
                        }
                        if (alsoOff.Length > 0) Logger.Message("replace: wearing " + best.LabelNoParenthesisCap + " also takes off " + alsoOff);
                        first = false;
                        any = true;
                        claimed.Add(best);
                        ordered.Add(best);
                        itemsOrdered++;
                        // Woken only if the order ended the LayDown job; a Shift-held click queues it behind the sleep.
                        string sleep = !wasAsleep ? "" : pawn.Awake() ? " (woken)" : " (still asleep, queued until it wakes)";
                        Logger.Message("replace ordered: " + pawn.LabelShort + sleep + " swaps " + old.LabelNoParenthesisCap
                            + " (" + (item.Ratio * 100f).ToString("F0") + "%) for " + best.LabelNoParenthesisCap
                            + " (" + (Ratio(best) * 100f).ToString("F0") + "%)");
                    }
                    else
                    {
                        WearJobTracker.Untrack(job);
                        itemsNone++;
                        Logger.Message("replace refused: the game refused the Wear job for " + pawn.LabelShort + " " + best.LabelNoParenthesisCap);
                    }
                }
                if (any) pawnsOrdered++;
            }
            if (pawnsSkipped > 0)
                Messages.Message(pawnsSkipped + " pawn(s) skipped (busy, unable to wake or already changing clothes); press again later.", MessageTypeDefOf.NeutralEvent, false);
            Logger.Message("replace done: " + itemsOrdered + " Wear jobs for " + pawnsOrdered + " pawns, "
                + itemsNone + " items without a replacement, " + pawnsSkipped + " pawns skipped");
            WearJobTracker.ClosePress();
        }

        // Best condition first, then nearest. Checks follow vanilla JobGiver_OptimizeApparel
        // (policy filter, not forbidden, not burning, gender, biocoded,
        // HasPartsToWear, developmental stage, CanReserveAndReach) plus Pawn_ApparelTracker.Wear's
        // PawnCanWear, and the float menu's EquipmentUtility.CanEquip (ideology role) and
        // WouldReplaceLockedApparel. The map's Apparel group holds spawned things only, so
        // worn items (this pawn's, another pawn's, a corpse's) are never candidates.
        // Reason strings are summaries, not per candidate.
        private static Apparel FindReplacement(Pawn pawn, Apparel old, float oldRatio, HashSet<Thing> claimed, List<Apparel> ordered, out string why)
        {
            why = "nothing for that slot on the map";
            ApparelPolicy policy = pawn.outfits.CurrentApparelPolicy;
            if (policy == null)
            {
                why = "the pawn has no apparel policy";
                return null;
            }
            List<Thing> all = pawn.Map.listerThings.ThingsInGroup(ThingRequestGroup.Apparel);
            Apparel best = null;
            float bestRatio = -1f;
            float bestDist = float.MaxValue;
            int sameSlot = 0, healthy = 0, wearable = 0;
            BodyDef bodyDef = pawn.RaceProps.body;
            for (int i = 0; i < all.Count; i++)
            {
                Apparel a = all[i] as Apparel;
                if (a == null || a == old || ApparelUtility.CanWearTogether(old.def, a.def, bodyDef)) continue;
                sameSlot++;
                float ratio = Ratio(a);
                if (ratio <= oldRatio) continue;
                healthy++;
                if (!policy.filter.Allows(a) || a.IsForbidden(pawn) || a.IsBurning()
                    || (a.def.apparel.gender != Gender.None && a.def.apparel.gender != pawn.gender)
                    || (CompBiocodable.IsBiocoded(a) && !CompBiocodable.IsBiocodedFor(a, pawn))
                    || !ApparelUtility.HasPartsToWear(pawn, a.def)
                    || !a.PawnCanWear(pawn, true)
                    || !EquipmentUtility.CanEquip(a, pawn)
                    || pawn.apparel.WouldReplaceLockedApparel(a)
                    || !a.def.apparel.developmentalStageFilter.Has(pawn.DevelopmentalStage)
                    || !pawn.CanReserveAndReach(a, PathEndMode.OnCell, pawn.NormalMaxDanger()))
                {
                    continue;
                }
                wearable++;
                if (claimed.Contains(a)) continue;
                bool clashes = false;
                for (int k = 0; k < ordered.Count && !clashes; k++)
                    clashes = !ApparelUtility.CanWearTogether(a.def, ordered[k].def, bodyDef);
                if (clashes) continue;
                float dist = a.Position.DistanceToSquared(pawn.Position);
                if (ratio > bestRatio || (ratio == bestRatio && dist < bestDist))
                {
                    best = a;
                    bestRatio = ratio;
                    bestDist = dist;
                }
            }
            if (best == null && sameSlot > 0)
            {
                if (healthy == 0) why = sameSlot + " for that slot, none with a higher percent than the worn one";
                else if (wearable == 0) why = healthy + " with a higher percent, none usable (policy, forbidden, role, locked apparel, unreachable or reserved)";
                else why = wearable + " usable, all already given to a pawn this press or clashing with this pawn's other replacements";
            }
            return best;
        }
    }
}
