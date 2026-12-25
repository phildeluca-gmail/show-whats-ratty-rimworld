using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace ShowWhatsTattered.Core
{
    // Logs the end and reason of each removal job this mod issued, and once per
    // press a summary line when the last of its jobs has ended
    // (swr-architecture.md sections 13 and 14). Also makes the pawn's next
    // clothing check due when its item comes off. The class names are older
    // than the job they track; the saved game names WearJobTrackerGC.
    // Order 2026-11-25: patch only public methods, which change least between
    // RimWorld updates. Three public Pawn_JobTracker methods cover every end:
    // EndCurrentJob (job finished, failed, cancelled), StopAll (stop everything)
    // and StartJob (a new order or think tree override interrupts the current
    // job; skipped when the old job is only suspended, i.e. resumeCurJobAfterwards
    // and a suspendable def).
    // Each prefix logs before the call because CleanupCurrentJob nulls curJob.
    // A job still queued when the queue is cleared, or whose pawn dies or
    // despawns, ends on private paths; WearJobTrackerGC finds those on a slow
    // tick (the job is neither current nor queued any more) and ends them there.
    public static class WearJobTracker
    {
        private class Pending
        {
            public Press Press;
            public Pawn Pawn;
            public Apparel Old;
        }

        private class Press
        {
            public int Id;
            public int Open;
            public int Finished;
            public List<string> NotFinished = new List<string>();
        }

        private static readonly Dictionary<int, Pending> pending = new Dictionary<int, Pending>();
        private static Press current;
        private static int nextPressId = 1;

        // Starts a press; jobs tracked until the next BeginPress belong to it.
        public static void BeginPress()
        {
            current = new Press { Id = nextPressId++ };
        }

        public static void Track(Job job, Pawn pawn, Apparel old)
        {
            if (job == null || current == null) return;
            pending[job.loadID] = new Pending { Press = current, Pawn = pawn, Old = old };
            current.Open++;
        }

        public static void Untrack(Job job)
        {
            Pending p;
            if (job == null || !pending.TryGetValue(job.loadID, out p)) return;
            pending.Remove(job.loadID);
            p.Press.Open--;
        }

        public static void Clear() { pending.Clear(); current = null; }

        // Prefix on Pawn_JobTracker.EndCurrentJob(JobCondition, bool, bool).
        public static void EndPrefix(Job ___curJob, Pawn ___pawn, JobCondition condition)
        {
            LogEnd(___curJob, ___pawn, condition);
        }

        // Prefix on Pawn_JobTracker.StopAll(bool, bool); it ends the job as InterruptForced,
        // except that a pawn lying down keeps its job when ifLayingKeepLaying is set.
        public static void StopAllPrefix(Job ___curJob, Pawn ___pawn, bool ifLayingKeepLaying)
        {
            if (pending.Count == 0) return;
            if (ifLayingKeepLaying && RestUtility.IsLayingForJobCleanup(___pawn)) return;
            LogEnd(___curJob, ___pawn, JobCondition.InterruptForced);
        }

        // Prefix on Pawn_JobTracker.StartJob(...); the old job ends with lastJobEndCondition.
        // StartJob itself turns None into InterruptForced, and only suspends (re-queues)
        // the old job when resumeCurJobAfterwards is set AND its def is suspendable.
        public static void StartJobPrefix(Job ___curJob, Pawn ___pawn, Job newJob, JobCondition lastJobEndCondition, bool resumeCurJobAfterwards)
        {
            if (pending.Count == 0 || ___curJob == null || newJob == ___curJob) return;
            if (resumeCurJobAfterwards && ___curJob.def.suspendable) return;
            LogEnd(___curJob, ___pawn, lastJobEndCondition == JobCondition.None ? JobCondition.InterruptForced : lastJobEndCondition);
        }

        // Runs for every job end of every pawn, so it exits on the first test when nothing is tracked.
        private static void LogEnd(Job curJob, Pawn pawn, JobCondition condition)
        {
            if (pending.Count == 0 || curJob == null) return;
            Pending p;
            if (!pending.TryGetValue(curJob.loadID, out p)) return;
            pending.Remove(curJob.loadID);
            Finish(p, condition.ToString());
        }

        // JobGiver_OptimizeApparel only looks for clothes once this tick has passed, and
        // after finding nothing waits 6000 to 9000 ticks. Same write as Pawn_MindState.Notify_OutfitChanged.
        public static void MakeClothingCheckDue(Pawn pawn)
        {
            if (pawn.mindState != null) pawn.mindState.nextApparelOptimizeTick = Find.TickManager.TicksGame;
        }

        // Slow check from WearJobTrackerGC: a tracked job that is neither the pawn's
        // current job nor in its queue ended on a path no prefix sees.
        public static void SweepLost()
        {
            if (pending.Count == 0) return;
            List<int> lost = null;
            foreach (KeyValuePair<int, Pending> kv in pending)
            {
                if (!StillHeld(kv.Value.Pawn, kv.Key))
                {
                    if (lost == null) lost = new List<int>();
                    lost.Add(kv.Key);
                }
            }
            if (lost == null) return;
            for (int i = 0; i < lost.Count; i++)
            {
                Pending p = pending[lost[i]];
                pending.Remove(lost[i]);
                string why = p.Pawn == null || p.Pawn.Dead ? "pawn died"
                    : !p.Pawn.Spawned ? "pawn left the map"
                    : "dropped from the queue before it started";
                Finish(p, why);
            }
        }

        private static bool StillHeld(Pawn pawn, int loadID)
        {
            if (pawn == null || pawn.Dead || pawn.jobs == null) return false;
            if (pawn.CurJob != null && pawn.CurJob.loadID == loadID) return true;
            JobQueue q = pawn.jobs.jobQueue;
            for (int i = 0; i < q.Count; i++)
                if (q[i].job != null && q[i].job.loadID == loadID) return true;
            return false;
        }

        // Finished means the item is off, whatever the condition says (no storage for it ends the job early).
        private static void Finish(Pending p, string condition)
        {
            Pawn pawn = p.Pawn;
            string who = pawn != null ? pawn.LabelShort : "?";
            string oldLabel = p.Old != null ? p.Old.LabelNoParenthesisCap : "?";
            bool finished = pawn != null && pawn.apparel != null && p.Old != null && !pawn.apparel.WornApparel.Contains(p.Old);
            if (finished && !pawn.Dead) MakeClothingCheckDue(pawn);
            Logger.Message("replace removal job ended (press #" + p.Press.Id + "): " + who + " " + oldLabel
                + " - " + (finished ? "taken off" : "NOT taken off") + " (" + condition + ")");

            Press press = p.Press;
            press.Open--;
            if (finished) press.Finished++;
            else press.NotFinished.Add(who + " " + oldLabel + " (" + condition + ")");
            if (press.Open <= 0 && press != current)
            {
                Logger.Message("replace press #" + press.Id + " ended: " + press.Finished + " of "
                    + (press.Finished + press.NotFinished.Count) + " items taken off"
                    + (press.NotFinished.Count > 0 ? "; not finished: " + string.Join(", ", press.NotFinished.ToArray()) : ""));
            }
        }

        // Called after a press's jobs are all ordered: if every one already ended inside the call, log its summary now.
        public static void ClosePress()
        {
            Press press = current;
            current = null;
            if (press == null || press.Open > 0) return;
            int total = press.Finished + press.NotFinished.Count;
            if (total == 0) return;
            Logger.Message("replace press #" + press.Id + " ended: " + press.Finished + " of " + total + " items taken off"
                + (press.NotFinished.Count > 0 ? "; not finished: " + string.Join(", ", press.NotFinished.ToArray()) : ""));
        }
    }

    // Constructed by the game for every new or loaded game; drops stale job ids,
    // and every 250 ticks ends tracked jobs that vanished without a prefix seeing them.
    public class WearJobTrackerGC : GameComponent
    {
        public WearJobTrackerGC(Game game) { WearJobTracker.Clear(); }

        public override void GameComponentTick()
        {
            if (Find.TickManager.TicksGame % 250 == 0) WearJobTracker.SweepLost();
        }
    }
}
