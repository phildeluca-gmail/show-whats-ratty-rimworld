using System.Collections.Generic;
using RimWorld;
using ShowWhatsTattered.Core;
using UnityEngine;
using Verse;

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
        private const int RebuildFrames = 30;
        private List<TatteredScan.Entry> cached;
        private int cachedFrame;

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
            // Rescan at most every RebuildFrames frames (DoWindowContents runs per GUI event).
            if (cached == null || Time.frameCount - cachedFrame >= RebuildFrames)
            {
                cached = TatteredScan.Scan(alert);
                cachedFrame = Time.frameCount;
            }
            List<TatteredScan.Entry> entries = cached;
            if (entries.Count == 0)
            {
                closeReason = "alert gone";
                Close();
                return;
            }

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 30f, 32f), "Tattered apparel");
            Text.Font = GameFont.Small;

            Rect outRect = new Rect(inRect.x, inRect.y + 36f, inRect.width, inRect.height - 36f);
            float height = entries.Count * RowH + TatteredScan.ItemCount(entries) * RowH;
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
                    Widgets.Label(new Rect(16f, y, viewRect.width - 16f, RowH), TatteredScan.ItemText(e.Items[j]));
                    y += RowH;
                }
            }
            Widgets.EndScrollView();
        }

        public override void PostClose()
        {
            base.PostClose();
            Core.Logger.Message("panel closed (" + closeReason + ")");
        }
    }
}
