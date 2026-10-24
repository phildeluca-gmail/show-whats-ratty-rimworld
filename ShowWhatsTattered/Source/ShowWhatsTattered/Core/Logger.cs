using Verse;

namespace ShowWhatsTattered.Core
{
    // Thin wrapper; every line is prefixed and goes to Player.log. Each call
    // site is once per event (load, list change, panel open/close, jump),
    // never per frame.
    public static class Logger
    {
        private const string Prefix = "[ShowWhatsTattered] ";

        public static void Message(string text)
        {
            Log.Message(Prefix + text);
        }
    }
}
