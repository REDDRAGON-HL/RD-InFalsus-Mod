using System;

namespace CustomSong
{
    internal static class ModLog
    {
        internal static string Describe(Exception e) => e.GetType().Name + ": " + e.Message;
    }
}
