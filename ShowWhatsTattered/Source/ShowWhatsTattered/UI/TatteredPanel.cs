using System.Collections.Generic;
using RimWorld;
using ShowWhatsTattered.Core;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ShowWhatsTattered.UI
{
    // Small window listing the pawns and items of the tattered apparel alert.
    // A pawn's name is a button that jumps to and selects that pawn. Clicking
    // a name KEEPS the panel open so the player can walk down the list; it
    // closes by the X / Escape, or by itself when nothing is tattered any
    // more. Only one is opened at a time (checked in AlertClickPatch).
    public class TatteredPanel : Window
    {
        private readonly Alert_TatteredApparel alert;
        private Vector2 scroll;
        private string closeReason = "closed by player";
        private const float RowH = 24f;
        private const float DropW = 56f;
        // Real seconds between live rescans; a scan reads every colonist's worn apparel.
        private const float RebuildSeconds = 0.5f;
        private List<TatteredScan.Entry> cached;
        private float cachedTime;

        public TatteredPanel(Alert_TatteredApparel alert)
        {
            this.alert = alert;
            doCloseX = true;
            doCloseButton = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = false;
            preventCameraMotion = false;
            draggable = true;
            forcePause = false;
        }

        public override Vector2 InitialSize => new Vector2(420f, 400f);

        public override void DoWindowContents(Rect inRect)
        {
            // Rescan at most every RebuildSeconds of real time (DoWindowContents runs per GUI
            // event, and real time keeps the panel updating while the game is paused).
            if (cached == null || Time.realtimeSinceStartup - cachedTime >= RebuildSeconds)
            {
                cached = TatteredScan.ScanLive();
                cachedTime = Time.realtimeSinceStartup;
            }
            List<TatteredScan.Entry> entries = cached;
            if (entries.Count == 0)
            {
                closeReason = "alert gone";
                Close();
                return;
            }

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 30f, 32f), "Ratty apparel");
            Text.Font = GameFont.Small;

            // Replace all ratty apparel: each listed pawn takes the items off and the game dresses them.
            if (Widgets.ButtonText(new Rect(inRect.x, inRect.y + 36f, inRect.width, 28f), "Replace all ratty apparel"))
            {
                RattyReplace.Press(entries);
                cached = null; // rebuild the list on the next draw
            }

            Rect outRect = new Rect(inRect.x, inRect.y + 68f, inRect.width, inRect.height - 68f);
            // One row per pawn name, one per item, one per pawn for the Drop all button.
            float height = entries.Count * RowH * 2f + TatteredScan.ItemCount(entries) * RowH;
            Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, height);
            Widgets.BeginScrollView(outRect, ref scroll, viewRect);
            float y = 0f;
            for (int i = 0; i < entries.Count; i++)
            {
                TatteredScan.Entry e = entries[i];
                // LOCKED (swt H1) - passed 5x in play 2026-10-22; do not change without the user's explicit order.
                if (Widgets.ButtonText(new Rect(0f, y, viewRect.width, RowH - 2f), e.Pawn.LabelShortCap, true, true, true))
                {
                    CameraJumper.TryJumpAndSelect(e.Pawn);
                    Core.Logger.Message("jumped to " + e.Pawn.LabelShort);
                }
                y += RowH;
                for (int j = 0; j < e.Items.Count; j++)
                {
                    Widgets.Label(new Rect(16f, y, viewRect.width - 16f - DropW - 4f, RowH), TatteredScan.ItemText(e.Items[j]));
                    if (CanOfferDrop(e.Pawn, e.Items[j]) && Widgets.ButtonText(new Rect(viewRect.width - DropW, y, DropW, RowH - 2f), "Drop"))
                    {
                        DropItems(e.Pawn, new List<TatteredScan.Item> { e.Items[j] }, false);
                    }
                    y += RowH;
                }
                if (AnyDroppable(e) && Widgets.ButtonText(new Rect(16f, y, 110f, RowH - 2f), "Drop all"))
                {
                    DropItems(e.Pawn, e.Items, true);
                }
                y += RowH;
            }
            Widgets.EndScrollView();
        }

        // Mirrors vanilla ITab_Pawn_Gear.CanControl (members checked by reflection 2026-11-10):
        // the pawn must be spawned, up, sane and not carried. Returns the reason, or null if controllable.
        private static string ControlBlock(Pawn pawn)
        {
            if (!pawn.Spawned) return "not spawned";
            if (pawn.Downed) return "downed";
            if (pawn.InMentalState) return "in a mental state";
            if (pawn.CarriedBy != null) return "being carried";
            // Vanilla ITab_Pawn_Gear refuses too: such a pawn's gear is destroyed on drop.
            if (pawn.kindDef != null && pawn.kindDef.destroyGearOnDrop) return "a kind whose gear is destroyed on drop";
            return null;
        }

        // True if at least one listed item for this pawn can be dropped (Drop all is shown only then).
        private static bool AnyDroppable(TatteredScan.Entry e)
        {
            for (int j = 0; j < e.Items.Count; j++)
            {
                if (CanOfferDrop(e.Pawn, e.Items[j])) return true;
            }
            return false;
        }

        // A quest lodger may only take off what the quest lets them (EquipmentUtility.QuestLodgerCanUnequip).
        private static bool LodgerBlock(Pawn pawn, Apparel apparel)
        {
            return pawn.IsQuestLodger() && !EquipmentUtility.QuestLodgerCanUnequip(apparel, pawn);
        }

        private static bool CanOfferDrop(Pawn pawn, TatteredScan.Item item)
        {
            return ControlBlock(pawn) == null && !LodgerBlock(pawn, item.Apparel) && !(pawn.apparel != null && pawn.apparel.IsLocked(item.Apparel));
        }

        // Same job the vanilla gear tab's drop button gives (ITab_Pawn_Gear.InterfaceDrop,
        // decompiled 2026-11-10): JobDefOf.RemoveApparel on the worn apparel, ordered
        // with TryTakeOrderedJob(..., JobTag.Misc). Several items queue behind the first.
        private static void DropItems(Pawn pawn, List<TatteredScan.Item> items, bool all)
        {
            string source = all ? "Drop all button" : "Drop button";
            if (pawn.jobs == null || pawn.apparel == null)
            {
                Core.Logger.Message("drop not ordered: " + pawn.LabelShort + " cannot take jobs (" + source + ")");
                return;
            }
            string block = ControlBlock(pawn);
            if (block != null)
            {
                Core.Logger.Message("drop refused: " + pawn.LabelShort + " is " + block + " (" + source + ")");
                return;
            }
            bool first = true;
            // Copy: the scan list can be replaced while we iterate.
            foreach (TatteredScan.Item item in new List<TatteredScan.Item>(items))
            {
                Apparel apparel = item.Apparel;
                string label = apparel.LabelNoParenthesisCap;
                if (!pawn.apparel.WornApparel.Contains(apparel))
                {
                    Core.Logger.Message("drop skipped: " + pawn.LabelShort + " is not wearing " + label + " (" + source + ")");
                    continue;
                }
                if (LodgerBlock(pawn, apparel))
                {
                    Core.Logger.Message("drop refused: " + pawn.LabelShort + " is a quest lodger and may not take off " + label + " (" + source + ")");
                    continue;
                }
                if (pawn.apparel.IsLocked(apparel))
                {
                    Core.Logger.Message("drop refused: " + pawn.LabelShort + " " + label + " is locked (" + source + ")");
                    continue;
                }
                Job job = JobMaker.MakeJob(JobDefOf.RemoveApparel, apparel);
                if (pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, !first))
                {
                    first = false;
                    Core.Logger.Message("drop ordered: " + pawn.LabelShort + " takes off " + label + " (from " + source + ")");
                }
                else
                {
                    Core.Logger.Message("drop refused: " + pawn.LabelShort + " " + label + " (from " + source + ")");
                }
            }
        }

        public override void PostClose()
        {
            base.PostClose();
            Core.Logger.Message("panel closed (" + closeReason + ")");
        }
    }
}
