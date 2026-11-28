using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace ShowWhatsTattered.Core
{
    // Logs the end and reason of each Wear job this mod issued (Q86 A86.7).
    // Order 2026-11-25: patch only public methods, which change least between
    // RimWorld updates. Three public Pawn_JobTracker methods cover every end:
    // EndCurrentJob (job finished, failed, cancelled), StopAll (stop everything)
    // and StartJob (a new order or think tree override interrupts the current
    // job; skipped when the old job is only suspended, i.e. resumeCurJobAfterwards
    // and a suspendable def).
    // Each prefix logs before the call because CleanupCurrentJob nulls curJob.
    // Uncaught: a Wear job still queued when the queue is cleared or the pawn
    // dies or despawns (private paths); its id stays until the next game load
    // (WearJobTrackerGC) and no end line is written.
    public static class WearJobTracker
    {
        private static readonly HashSet<int> ids = new HashSet<int>();

        public static void Track(Job job) { if (job != null) ids.Add(job.loadID); }
        public static void Untrack(Job job) { if (job != null) ids.Remove(job.loadID); }
        public static void Clear() { ids.Clear(); }

        // Prefix on Pawn_JobTracker.EndCurrentJob(JobCondition, bool, bool).
        public static void EndPrefix(Job ___curJob, Pawn ___pawn, JobCondition condition)
        {
            LogEnd(___curJob, ___pawn, condition);
        }

        // Prefix on Pawn_JobTracker.StopAll(bool, bool); it ends the job as InterruptForced,
        // except that a pawn lying down keeps its job when ifLayingKeepLaying is set.
        public static void StopAllPrefix(Job ___curJob, Pawn ___pawn, bool ifLayingKeepLaying)
        {
            if (ids.Count == 0) return;
            if (ifLayingKeepLaying && RestUtility.IsLayingForJobCleanup(___pawn)) return;
            LogEnd(___curJob, ___pawn, JobCondition.InterruptForced);
        }

        // Prefix on Pawn_JobTracker.StartJob(...); the old job ends with lastJobEndCondition.
        // StartJob itself turns None into InterruptForced, and only suspends (re-queues)
        // the old job when resumeCurJobAfterwards is set AND its def is suspendable.
        public static void StartJobPrefix(Job ___curJob, Pawn ___pawn, Job newJob, JobCondition lastJobEndCondition, bool resumeCurJobAfterwards)
        {
            if (ids.Count == 0 || ___curJob == null || newJob == ___curJob) return;
            if (resumeCurJobAfterwards && ___curJob.def.suspendable) return;
            LogEnd(___curJob, ___pawn, lastJobEndCondition == JobCondition.None ? JobCondition.InterruptForced : lastJobEndCondition);
        }

        // Runs for every job end of every pawn, so it exits on the first test when nothing is tracked.
        private static void LogEnd(Job curJob, Pawn pawn, JobCondition condition)
        {
            if (ids.Count == 0 || curJob == null) return;
            if (!ids.Remove(curJob.loadID)) return;
            Thing item = curJob.targetA.Thing;
            Logger.Message("replace Wear job ended: " + (pawn != null ? pawn.LabelShort : "?") + " "
                + (item != null ? item.LabelNoParenthesisCap : "?") + " - " + condition);
        }
    }

    // Constructed by the game for every new or loaded game; drops stale job ids.
    public class WearJobTrackerGC : GameComponent
    {
        public WearJobTrackerGC(Game game) { WearJobTracker.Clear(); }
    }
}
