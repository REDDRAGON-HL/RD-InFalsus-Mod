namespace CustomSong.Auto
{
    internal static class AutoOffsets
    {
        internal static class Engine
        {
            internal static int CursorRaw = 0x10;
            internal static int CursorClamped = 0x98;
            internal static int FlickLeft = 0x88;
            internal static int FlickRight = 0x90;
            internal static int ChartTime = 0xD0;
            internal static int Input = 0x58;
            internal static int NoteFlags = 0x68;
        }

        internal static class SafeArea
        {
            internal static int SafeDuration = 0x18;
            internal static int ForcedMiss = 0x20;
            internal static int GroupMark = 0x40;
            internal static int NoteMark = 0x48;
            internal static int InWindow = 0x50;
            internal static int OnBar = 0x51;
            internal static int StartOk = 0x52;
            internal const double SafeDurationFull = 300.0;
        }

        internal static class InputLane
        {
            internal static int Stride = 24;
            internal static int PressEdge = 0;
            internal static int Held = 1;
            internal static int Consumed = 2;
            internal static int JudgeTime = 8;
            internal static int LastInput = 16;
        }

        internal static class Note
        {
            internal static int Size = 128;
            internal static int Id = 0x00;
            internal static int Side = 0x10;
            internal static int Type = 0x14;
            internal static int StartMs = 0x18;
            internal static int EndMs = 0x1C;
            internal static int StartX = 0x28;
            internal static int EndX = 0x34;
            internal static int StartWidth = 0x40;
            internal static int EndWidth = 0x4C;
            internal static int DeltaMs = 0x50;
            internal static int Flags = 0x74;
            internal static int LaneFirst = 0x78;
            internal static int LaneLast = 0x7C;
            internal const int Finished = 0x70;
        }

        internal static class Plane
        {
            internal const int None = 0;
            internal const int Main = 1;
            internal const int Shift = 2;
            internal const int Space = 3;
            internal const int Sky = 4;
            internal const int LaneCount = 6;
        }

        internal static class NoteType
        {
            internal const int SkyFlick = 4;
            internal const int SkyBar = 5;
        }

        internal static class Track
        {
            internal static int SkyCursor = 0x198;
            internal static int SkyCursorRenderer = 0x1A0;
            internal static int SkyGhostCursor = 0x1C8;
            internal static int CursorExtras = 0x1D0;
            internal static int Engine = 0x878;
        }

        internal static class NotePlayer
        {
            internal static int ChartObject = 0x40;
        }

        internal static class ChartObject
        {
            internal static int PlaneArrays = 0x10;
            internal static int Judgements = 0x38;
        }

        internal static class JudgementRecord
        {
            internal const int Size = 40;
            internal const int RelativeMs = 8;
            internal const int Kind = 0x18;
            internal const int Grade = 0x20;
            internal const int Judged = 0x21;
        }

        internal static class JudgementDict
        {
            internal const int EntrySize = 32;
            internal const int EntryKey = 8;
            internal const int EntryValue = 16;
            internal const int MemoryIndex = 8;
            internal const int MemoryCount = 12;
        }

        internal static class PlaneHolder
        {
            internal static int NoteArray = 0x10;
            internal static int Count = 0x28;
        }

        internal static class Runtime
        {
            internal const int ArrayDataOffset = 0x20;
            internal const int ListSize = 0x18;
            internal const int DictEntries = 0x18;
            internal const int DictEntrySize = 24;
            internal const int DictEntryValue = 16;
        }

        internal static void Resolve()
        {
            Engine.CursorRaw = F("_lD", "_ReA", Engine.CursorRaw);
            Engine.CursorClamped = F("_lD", "_WeA", Engine.CursorClamped);
            Engine.ChartTime = F("_lD", "_AEA", Engine.ChartTime);
            Engine.Input = F("_lD", "_SeA", Engine.Input);
            SafeArea.SafeDuration = E("_lD", "_seA", "_qD", "_OfA", SafeArea.SafeDuration);
            SafeArea.ForcedMiss = E("_lD", "_seA", "_qD", "_pfA", SafeArea.ForcedMiss);
            SafeArea.GroupMark = E("_lD", "_seA", "_qD", "_rfA", SafeArea.GroupMark);
            SafeArea.NoteMark = E("_lD", "_seA", "_qD", "_RfA", SafeArea.NoteMark);
            SafeArea.InWindow = E("_lD", "_seA", "_qD", "_sfA", SafeArea.InWindow);
            SafeArea.OnBar = E("_lD", "_seA", "_qD", "_SfA", SafeArea.OnBar);
            SafeArea.StartOk = E("_lD", "_seA", "_qD", "_tfA", SafeArea.StartOk);
            Note.Id = F("_cA", "_mD", Note.Id);
            Note.Side = F("_cA", "_nD", Note.Side);
            Note.Type = F("_cA", "_ND", Note.Type);
            Note.StartMs = F("_cA", "_oD", Note.StartMs);
            Note.EndMs = F("_cA", "_OD", Note.EndMs);
            Note.StartX = E("_cA", "_pD", "_Y", "_LD", Note.StartX);
            Note.EndX = E("_cA", "_PD", "_Y", "_LD", Note.EndX);
            Note.StartWidth = E("_cA", "_qD", "_Y", "_LD", Note.StartWidth);
            Note.EndWidth = E("_cA", "_QD", "_Y", "_LD", Note.EndWidth);
            Note.DeltaMs = F("_cA", "_rD", Note.DeltaMs);
            Note.Flags = F("_cA", "_TD", Note.Flags);
            Note.LaneFirst = F("_cA", "_uD", Note.LaneFirst);
            Note.LaneLast = F("_cA", "_UD", Note.LaneLast);
            Track.SkyCursor = F("Track", "skyCursor", Track.SkyCursor);
            Track.SkyCursorRenderer = F("Track", "skyCursorMeshRenderer", Track.SkyCursorRenderer);
            Track.SkyGhostCursor = F("Track", "skyGhostCursor", Track.SkyGhostCursor);
            Track.CursorExtras = F("Track", "cursorExtrasContainer", Track.CursorExtras);
            Track.Engine = F("Track", "_dnA", Track.Engine);
            NotePlayer.ChartObject = F("LogicalNotePlayer", "_He", NotePlayer.ChartObject);
            ChartObject.PlaneArrays = F("_R", "_qC", ChartObject.PlaneArrays);
            ChartObject.Judgements = F("_R", "_SC", ChartObject.Judgements);
            PlaneHolder.NoteArray = F("_eA", "_Ke", PlaneHolder.NoteArray);
            PlaneHolder.Count = F("_eA", "_Le", PlaneHolder.Count);
            InputLane.PressEdge = F("_OD", "_pEA", InputLane.PressEdge);
            InputLane.Held = F("_OD", "_PEA", InputLane.Held);
            InputLane.Consumed = F("_OD", "_qEA", InputLane.Consumed);
            InputLane.JudgeTime = F("_OD", "_QEA", InputLane.JudgeTime);
            InputLane.LastInput = F("_OD", "_rEA", InputLane.LastInput);
        }

        private static int F(string type, string field, int fallback)
        {
            int offset = FieldResolver.Field(type, field);
            return offset < 0 ? fallback : offset;
        }

        private static int E(string type, string structField, string structType, string field, int fallback)
        {
            int outer = FieldResolver.Lookup(type, structField);
            int inner = FieldResolver.Lookup(structType, field);
            if (outer < 0 || inner < 0) return fallback;
            return outer + inner;
        }
    }
}
