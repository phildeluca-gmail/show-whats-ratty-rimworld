using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace ShowWhatsTattered.Core
{
    // "Replace all ratty apparel" (swr-architecture.md section 14). Each pawn the
    // panel lists takes off its ratty and frayed items, and the game then dresses
    // it by its own rules and apparel policy (JobGiver_OptimizeApparel). This
    // picks no clothes and leaves no forced mark: vanilla clears the mark itself
    // when an item comes off (Pawn_ApparelTracker.Notify_ApparelRemoved).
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
            // Same check as the single Drop button: such a pawn's clothes are destroyed when taken off.
            if (pawn.kindDef != null && pawn.kindDef.destroyGearOnDrop) return "a kind whose gear is destroyed on drop";
            return null;
        }

        // True if a Wear or RemoveApparel job is current or queued (a second press would restart it).
        private static bool IsChangingClothes(Pawn pawn)
        {
            if (pawn.CurJob != null && IsClothingJob(pawn.CurJob)) return true;
            var q = pawn.jobs.jobQueue;
            for (int i = 0; i < q.Count; i++)
                if (IsClothingJob(q[i].job)) return true;
            return false;
        }

        private static bool IsClothingJob(Job job)
        {
            return job.def == JobDefOf.Wear || job.def == JobDefOf.RemoveApparel;
        }

        public static void Press(List<TatteredScan.Entry> entries)
        {
            int pawnsOrdered = 0, itemsOrdered = 0, pawnsSkipped = 0;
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
                if (IsChangingClothes(pawn))
                {
                    pawnsSkipped++;
                    Logger.Message("replace skipped: " + pawn.LabelShort + " is already changing clothes");
                    continue;
                }
                bool first = true;
                // Q195-A: asleep now; the ordered job below ends its LayDown job.
                bool wasAsleep = !pawn.Awake();
                foreach (TatteredScan.Item item in new List<TatteredScan.Item>(entries[i].Items))
                {
                    Apparel old = item.Apparel;
                    // The panel's list is up to half a second old; the item may already be off.
                    if (!pawn.apparel.WornApparel.Contains(old))
                    {
                        Logger.Message("replace: " + pawn.LabelShort + " no longer wears " + old.LabelNoParenthesisCap);
                        continue;
                    }
                    // As the game's optimiser removes clothing: take it off, then haul it to storage.
                    Job job = JobMaker.MakeJob(JobDefOf.RemoveApparel, old);
                    job.haulDroppedApparel = true;
                    // Tracked before the call: the job can start, and even end, inside it.
                    WearJobTracker.Track(job, pawn, old);
                    if (pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, !first))
                    {
                        first = false;
                        itemsOrdered++;
                        // Woken only if the order ended the LayDown job; a Shift-held click queues it behind the sleep.
                        string sleep = !wasAsleep ? "" : pawn.Awake() ? " (woken)" : " (still asleep, queued until it wakes)";
                        Logger.Message("replace ordered: " + pawn.LabelShort + sleep + " takes off " + old.LabelNoParenthesisCap
                            + " (" + (item.Ratio * 100f).ToString("F0") + "%)");
                    }
                    else
                    {
                        WearJobTracker.Untrack(job);
                        Logger.Message("replace refused: the game refused the removal for " + pawn.LabelShort + " " + old.LabelNoParenthesisCap);
                    }
                }
                if (!first)
                {
                    pawnsOrdered++;
                    WearJobTracker.MakeClothingCheckDue(pawn);
                }
            }
            if (pawnsSkipped > 0)
                Messages.Message(pawnsSkipped + " pawn(s) skipped (busy, unable to wake or already changing clothes); press again later.", MessageTypeDefOf.NeutralEvent, false);
            Logger.Message("replace done: " + itemsOrdered + " removal jobs for " + pawnsOrdered + " pawns, "
                + pawnsSkipped + " pawns skipped");
            WearJobTracker.ClosePress();
        }
    }
}
