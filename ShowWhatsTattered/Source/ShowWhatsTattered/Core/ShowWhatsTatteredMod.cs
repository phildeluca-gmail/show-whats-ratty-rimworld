using Verse;

namespace ShowWhatsTattered.Core
{
    // Scaffold, created 2026-09-04. Loads and does nothing else - there is
    // no agreed behaviour for this mod yet, only a name and a one-line ask.
    // See RW-Wishlist.md entry 8 at umbrella level, which is explicitly
    // marked NOT DESIGNED.
    //
    // RimWorld constructs one instance of this per load, passing the
    // ModContentPack. The log line is the only thing here, and it exists so
    // "did the scaffold actually load" is answerable without guessing.
    public class ShowWhatsTatteredMod : Mod
    {
        public ShowWhatsTatteredMod(ModContentPack content) : base(content)
        {
            Log.Message("[ShowWhatsTattered] Loaded (scaffold - no behaviour yet).");
        }
    }
}
