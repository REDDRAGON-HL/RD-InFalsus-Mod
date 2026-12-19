using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CustomSong
{
    internal sealed class TextChart
    {
        internal float Bpm = 120f;
        internal float Meter = 4f;
        internal readonly List<Note> Notes = new List<Note>();
        internal readonly List<Event> Events = new List<Event>();
        internal readonly List<Note> NoInput = new List<Note>();
        internal readonly List<SceneDirectives.SkyVisual> SkyNotes = new List<SceneDirectives.SkyVisual>();
        internal readonly List<SceneDirectives.Text> Lyrics = new List<SceneDirectives.Text>();
        internal readonly List<SceneDirectives.Entry> Directives = new List<SceneDirectives.Entry>();

        internal struct Note
        {
            internal int Type;
            internal int Line;
            internal int Track;
            internal int Start;
            internal int End;
            internal int Flags;
            internal int Flick;
            internal int LeftEase;
            internal int RightEase;
            internal int TimingGroup;
            internal int[] Plains;
        }

        internal struct Event
        {
            internal int Type;
            internal int TimeMs;
            internal double Number;
            internal bool HasNumber;
            internal int Flags;
            internal float Speed;
            internal bool HasSpeed;
        }

        private const int TypeTap = 1;
        private const int TypeHold = 2;
        private const int TypeFlick = 4;
        private const int TypeSkyArea = 5;
        private static readonly int[] LeftEaseBits = { 0x04, 0x08, 0x10 };
        private static readonly int[] RightEaseBits = { 0x20, 0x40, 0x80 };
        private const int BombFlag = 0x8000;
        private const int SkyNoteFlag = 0x10000;

        internal static bool LooksJson(byte[] bytes)
        {
            if (bytes == null) return false;
            int at = 0;
            while (at < bytes.Length && Space(bytes[at])) at++;
            return at < bytes.Length && bytes[at] == 0x7B;
        }

        private static bool Space(byte b) => b == 0x20 || b == 0x09 || b == 0x0D || b == 0x0A ||
                                           b == 0xEF || b == 0xBB || b == 0xBF;

        internal static bool TryParseJson(string text, out TextChart chart, out string reason)
        {
            chart = new TextChart();
            reason = null;
            object document = Json.Parse(text, out reason);
            if (document == null) { reason = "not JSON: " + reason; return false; }

            Dictionary<string, object> root = Json.Object(document);
            if (root == null) { reason = "the document is not an object"; return false; }

            chart.Bpm = (float)Json.Number(root, "bpm", 120.0);
            chart.Meter = (float)Json.Number(root, "meter", 4.0);
            List<object> notes = Json.Array(Json.Field(root, "notes"));
            if (notes == null) { reason = "the document has no notes array"; return false; }

            foreach (object entry in notes)
            {
                Dictionary<string, object> note = Json.Object(entry);
                if (note == null) continue;
                int[] plains = new int[8];
                List<object> fractions = Json.Array(Json.Field(note, "fractions"));
                if (fractions == null || fractions.Count < 4) { reason = "a note has no fractions"; return false; }

                for (int pair = 0; pair < 4; pair++)
                {
                    List<object> one = Json.Array(fractions[pair]);
                    if (one == null || one.Count < 2) { reason = "a fraction pair is incomplete"; return false; }
                    plains[pair * 2] = (int)Json.Scalar(one[0]);
                    plains[pair * 2 + 1] = (int)Json.Scalar(one[1]);
                }

                int type = (int)Json.Number(note, "type");
                chart.Notes.Add(new Note
                {
                    Type = type,
                    Line = (int)Json.Number(note, "line"),
                    Track = (int)Json.Number(note, "track"),
                    Start = (int)Json.Number(note, "timeMs"),
                    End = (int)Json.Number(note, "endMs"),
                    Flags = Has(note, "flags") ? (int)Json.Number(note, "flags") : 0,
                    Flick = (int)Json.Number(note, "flick"),
                    LeftEase = type == TypeSkyArea ? EaseBits((int)Json.Number(note, "leftEase"), LeftEaseBits) : 0,
                    RightEase = type == TypeSkyArea ? EaseBits((int)Json.Number(note, "rightEase"), RightEaseBits) : 0,
                    Plains = plains,
                });
            }

            List<object> events = Json.Array(Json.Field(root, "events"));
            if (events != null)
            {
                foreach (object entry in events)
                {
                    Dictionary<string, object> item = Json.Object(entry);
                    if (item == null) continue;

                    var e = new Event
                    {
                        Type = (int)Json.Number(item, "type"),
                        TimeMs = (int)Json.Number(item, "timeMs"),
                        Flags = (int)Json.Number(item, "flags"),
                    };

                    if (Has(item, "bpm")) { e.Number = Json.Number(item, "bpm"); e.HasNumber = true; }
                    else if (Has(item, "value")) { e.Number = Json.Number(item, "value"); e.HasNumber = true; }

                    if (Has(item, "speed")) { e.Speed = (float)Json.Number(item, "speed"); e.HasSpeed = true; }

                    chart.Events.Add(e);
                }
            }

            chart.Order();
            chart.RenumberSkyGroups();
            chart.OrderEvents();
            chart.EnsureSpeed();
            return true;
        }

        private static bool Has(Dictionary<string, object> at, string key) => Json.Has(at, key);

        internal static bool LooksText(byte[] bytes)
        {
            if (bytes == null) return false;
            int at = SkipBlank(bytes, 0);

            while (at < bytes.Length && bytes[at] == '#')
            {
                while (at < bytes.Length && bytes[at] != '\n') at++;
                at = SkipBlank(bytes, at);
            }

            if (at + 6 > bytes.Length) return false;
            return Encoding.ASCII.GetString(bytes, at, 6) == "chart(";
        }

        private static int SkipBlank(byte[] bytes, int at)
        {
            while (at < bytes.Length && (bytes[at] == ' ' || bytes[at] == '\t' || bytes[at] == '\r' ||
                                         bytes[at] == '\n' || bytes[at] == 0xEF || bytes[at] == 0xBB ||
                                         bytes[at] == 0xBF))
                at++;
            return at;
        }

        private static bool LooksPlainText(byte[] bytes)
        {
            int limit = Math.Min(bytes.Length, 512);
            if (limit == 0) return false;

            for (int i = 0; i < limit; i++)
            {
                byte b = bytes[i];
                if (b == 0) return false;
                if (b == '\t' || b == '\r' || b == '\n') continue;
                if (b < 0x20) return false;
            }

            return true;
        }

        private static string FirstRow(byte[] bytes)
        {
            int at = SkipBlank(bytes, 0);
            int end = at;
            while (end < bytes.Length && bytes[end] != '\n' && end - at < 80) end++;
            var text = new StringBuilder();
            for (int i = at; i < end; i++)
            {
                byte b = bytes[i];
                text.Append(b >= 0x20 && b < 0x7F ? (char)b : '?');
            }

            return text.Length == 0 ? "(empty)" : text.ToString();
        }

        internal static byte[] Encoded(byte[] bytes, string seed, out string reason)
        {
            reason = null;
            string text = Encoding.UTF8.GetString(bytes);
            bool json = LooksJson(bytes);
            if (!json && !LooksText(bytes))
            {
                if (LooksPlainText(bytes))
                {
                        ModLog.WarnRelease($"chart '{seed}' is text but not a chart this loader reads " +
                                           $"(first row: '{FirstRow(bytes)}'); it is passed to the game as it is");
                }

                return bytes;
            }

            bool parsed = json ? TryParseJson(text, out TextChart chart, out reason)
                               : TryParse(text, out chart, out reason);
            if (!parsed)
            {
                reason = (json ? "json chart: " : "text chart: ") + reason;
                return null;
            }

            LengthenEmptySkyAreas(chart);
            BoundFractions(chart);
            byte[] encoded = Icp1Writer.Build(chart, seed);
            var groups = new Dictionary<long, int>();
            var skyGroups = new Dictionary<long, long>();
            for (int i = 0; i < chart.Notes.Count; i++)
            {
                Note note = chart.Notes[i];
                if (note.TimingGroup != 0) groups[i] = note.TimingGroup;
                if (note.Type == TypeSkyArea) skyGroups[i] = (long)(uint)note.Line;
            }

            foreach (Event row in chart.Events)
            {
                if (row.Type != 0 || !row.HasNumber) continue;

                chart.Directives.Add(new SceneDirectives.Entry
                {
                    Kind = SceneDirectives.Kind.GroupSpeed,
                    Time = row.TimeMs,
                    Group = 0,
                    X = (float)row.Number,
                });
            }

            var visuals = new List<SceneDirectives.SkyVisual>(chart.NoInput.Count);
            for (int i = 0; i < chart.NoInput.Count; i++)
            {
                Note note = chart.NoInput[i];
                visuals.Add(new SceneDirectives.SkyVisual
                {
                    Id = (1L << 62) | (long)i,
                    Group = (long)(uint)note.Line,
                    TimingGroup = note.TimingGroup,
                    Start = note.Start,
                    End = note.End,
                    StartCenter = Fraction(note.Plains, 0),
                    EndCenter = Fraction(note.Plains, 2),
                    StartWidth = Fraction(note.Plains, 4),
                    EndWidth = Fraction(note.Plains, 6),
                    LeftEase = note.LeftEase,
                    RightEase = note.RightEase,
                    NoClip = (note.TimingGroup & 0x40000000) != 0,
                    PrevLo = 0f, PrevHi = 1f, NextLo = 0f, NextHi = 1f,
                    IsFirst = true, IsLast = true,
                });
            }

            JoinVisuals(visuals);
            visuals.AddRange(chart.SkyNotes);
            SceneDirectives.Publish(seed, chart.Directives, groups, skyGroups, visuals, chart.Lyrics);
            return encoded;
        }

        private static float Fraction(int[] plains, int pair)
        {
            int denominator = plains[pair + 1];
            return denominator == 0 ? 0f : plains[pair] / (float)denominator;
        }

        private const int JoinToleranceMs = 2;

        internal static void JoinVisuals(List<SceneDirectives.SkyVisual> visuals)
        {
            var byGroup = new Dictionary<long, List<int>>();
            for (int i = 0; i < visuals.Count; i++)
            {
                long group = visuals[i].Group;
                if (!byGroup.TryGetValue(group, out List<int> list))
                    byGroup[group] = list = new List<int>();
                list.Add(i);
            }

            foreach (List<int> list in byGroup.Values)
            {
                list.Sort((a, b) =>
                {
                    int byTime = visuals[a].Start.CompareTo(visuals[b].Start);
                    return byTime != 0 ? byTime : a.CompareTo(b);
                });

                for (int k = 0; k < list.Count; k++)
                {
                    int ai = list[k];
                    SceneDirectives.SkyVisual a = visuals[ai];
                    int best = -1;
                    float bestLo = 0f, bestHi = 0f, bestOverlap = -1f;

                    for (int j = 0; j < list.Count; j++)
                    {
                        if (j == k) continue;
                        int bi = list[j];
                        SceneDirectives.SkyVisual b = visuals[bi];
                        if (b.Start < a.Start) continue;
                        if (Math.Abs((long)b.Start - a.End) > JoinToleranceMs) continue;
                        float aLo = a.EndCenter - a.EndWidth * 0.5f;
                        float aHi = a.EndCenter + a.EndWidth * 0.5f;
                        float bLo = b.StartCenter - b.StartWidth * 0.5f;
                        float bHi = b.StartCenter + b.StartWidth * 0.5f;
                        float lo = Math.Max(aLo, bLo);
                        float hi = Math.Min(aHi, bHi);
                        float overlap = hi - lo;
                        if (overlap < 0f || overlap <= bestOverlap) continue;
                        best = bi;
                        bestLo = lo;
                        bestHi = hi;
                        bestOverlap = overlap;
                    }

                    if (best < 0) continue;
                    SceneDirectives.SkyVisual next = visuals[best];
                    next.PrevLo = bestLo; next.PrevHi = bestHi; next.IsFirst = false;
                    a.NextLo = bestLo; a.NextHi = bestHi; a.IsLast = false;
                    visuals[ai] = a;
                    visuals[best] = next;
                }
            }
        }

        private static void LengthenEmptySkyAreas(TextChart chart)
        {
            for (int i = 0; i < chart.Notes.Count; i++)
            {
                Note note = chart.Notes[i];
                if (note.Type != TypeSkyArea) continue;
                double tempo = TempoAt(chart, note.Start);
                if (tempo <= 0) continue;
                double span = (double)(note.End - note.Start) * tempo;
                if (span > 310.0) continue;
                int minimum = (int)(310.0 / tempo) + 1;
                if (note.End - note.Start < minimum) note.End = note.Start + minimum;
                chart.Notes[i] = note;
            }
        }

        private static double TempoAt(TextChart chart, int at)
        {
            double tempo = chart.Bpm;
            foreach (Event e in chart.Events)
            {
                if ((e.Type == 1 || e.Type == 2) && e.HasNumber && e.TimeMs <= at &&
                    e.Number > 0 && e.Number < tempo)
                    tempo = e.Number;
            }
            return tempo;
        }

        private const int FractionCeiling = 8388607;

        private static void BoundFractions(TextChart chart)
        {
            for (int i = 0; i < chart.Notes.Count; i++)
            {
                Note note = chart.Notes[i];
                note.Plains = Bound(note.Plains);
                chart.Notes[i] = note;
            }
        }

        private static int[] Bound(int[] plains)
        {
            for (int pair = 0; pair < 4; pair++)
            {
                int num = plains[pair * 2];
                int den = plains[pair * 2 + 1];
                if (den == 0) continue;
                long gcd = Gcd(num, den);
                long reducedNum = num / gcd;
                long reducedDen = den / gcd;
                long magnitude = Math.Max(Math.Abs(reducedNum), Math.Abs(reducedDen));
                if (magnitude <= FractionCeiling) continue;
                double scale = (double)FractionCeiling / magnitude;
                long scaledNum = (long)Math.Round(reducedNum * scale);
                long scaledDen = (long)Math.Round(reducedDen * scale);
                if (scaledDen == 0) scaledDen = reducedDen < 0 ? -1 : 1;
                gcd = Gcd(scaledNum, scaledDen);
                plains[pair * 2] = (int)(scaledNum / gcd);
                plains[pair * 2 + 1] = (int)(scaledDen / gcd);
            }

            return plains;
        }

        private static long Gcd(long a, long b)
        {
            a = Math.Abs(a);
            b = Math.Abs(b);
            while (b != 0)
            {
                long t = a % b;
                a = b;
                b = t;
            }
            return a == 0 ? 1 : a;
        }

        internal static bool TryParse(string text, out TextChart chart, out string reason)
        {
            chart = new TextChart();
            reason = null;
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var groupNames = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int nextGroup = 0;
            foreach (string raw in lines)
            {
                string header = TimingGroupHeader(raw);
                if (header != null && Int(header, out int numeric) && numeric > nextGroup)
                    nextGroup = numeric;
            }
            foreach (string raw in lines)
            {
                string header = TimingGroupHeader(raw);
                if (header == null || Int(header, out _)) continue;
                if (!groupNames.ContainsKey(header)) groupNames[header] = ++nextGroup;
            }

            bool inBlock = false;
            bool blockNoInput = false;
            bool blockNoClip = false;
            int currentGroup = 0;
            int skyGroup = 0;
            int lastEnd = int.MinValue;
            bool seenChart = false;
            bool audioOffsetSeen = false;
            int skipped = 0;
            var noInputSky = new HashSet<long>();

            foreach (string raw in lines)
            {
                string line = Active(raw);
                if (line.Length == 0) continue;

                if (line == "}" || line.StartsWith("groupend(", StringComparison.Ordinal))
                {
                    inBlock = false;
                    blockNoInput = false;
                    blockNoClip = false;
                    currentGroup = 0;
                    continue;
                }

                int open = line.IndexOf('(');
                int close = line.LastIndexOf(')');
                if (open <= 0 || close <= open) continue;
                string command = line.Substring(0, open).Trim().ToLowerInvariant();

                if (command == "text")
                {
                    if (!Lyric(line.Substring(open + 1, close - open - 1), out SceneDirectives.Text row,
                               out reason))
                        return false;
                    chart.Lyrics.Add(row);
                    continue;
                }

                if (command == "timinggroup")
                {
                    string options = line.Substring(open + 1, close - open - 1);
                    string[] header = options.Split(',');
                    for (int i = 0; i < header.Length; i++) header[i] = header[i].Trim();
                    currentGroup = 0;
                    if (header.Length > 0)
                    {
                        if (Int(header[0], out int gid)) currentGroup = gid;
                        else if (groupNames.TryGetValue(header[0], out int named)) currentGroup = named;
                    }

                    inBlock = true;
                    blockNoClip = options.IndexOf("noclip", StringComparison.OrdinalIgnoreCase) >= 0;
                    blockNoInput = options.IndexOf("noinput", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   blockNoClip;
                    continue;
                }

                string[] args = line.Substring(open + 1, close - open - 1).Split(',');
                for (int i = 0; i < args.Length; i++) args[i] = args[i].Trim();

                if (command == "beam")
                    continue;

                if (inBlock && blockNoInput && (command == "track" || command == "bpm"))
                {
                    if (command == "track" && args.Length >= 2 &&
                        Ms(args[0], out int at) && Num(args[1], out double speed))
                    {
                        if (currentGroup != 0) GroupSpeed(chart, currentGroup, at, speed);
                        else chart.Events.Add(new Event { Type = 0, TimeMs = at, Number = speed, HasNumber = true });
                    }
                    else if (command == "bpm" && args.Length >= 2 &&
                             Ms(args[0], out int beat) && Num(args[1], out double tempo) && chart.Bpm > 0)
                    {
                        if (currentGroup != 0) GroupSpeed(chart, currentGroup, beat, tempo / chart.Bpm);
                        else
                            chart.Events.Add(new Event
                            {
                                Type = 0, TimeMs = beat, Number = tempo / chart.Bpm, HasNumber = true,
                            });
                    }

                    continue;
                }

                int notesBefore = chart.Notes.Count;
                switch (command)
                {
                    case "chart":
                        if (args.Length < 2 || !Num(args[0], out double bpm) || !Num(args[1], out double meter))
                            return Fail("chart(bpm, beats)", out reason);
                        chart.Bpm = (float)bpm;
                        chart.Meter = (float)meter;
                        seenChart = true;
                        break;

                    case "tap":
                    case "bomb":
                    {
                        if (args.Length < 3 ||
                            !Ms(args[0], out int ms) || !Int(args[1], out int width) || !Int(args[2], out int lane))
                            return Fail($"{command}(ms, width, lane)", out reason);

                        chart.Notes.Add(new Note
                        {
                            Type = TypeTap,
                            Line = chart.Notes.Count,
                            Track = Lane(lane),
                            Start = ms,
                            End = ms,
                            Flags = command == "bomb" ? BombFlag : 0,
                            Plains = Pairs(lane, 4, lane, 4, width, 4, width, 4),
                        });
                        break;
                    }

                    case "hold":
                    {
                        if (args.Length < 4 ||
                            !Ms(args[0], out int ms) || !Int(args[1], out int lane) ||
                            !Int(args[2], out int width) || !Ms(args[3], out int duration))
                            return Fail("hold(ms, lane, width, duration)", out reason);

                        chart.Notes.Add(new Note
                        {
                            Type = TypeHold,
                            Line = chart.Notes.Count,
                            Track = Lane(lane),
                            Start = ms,
                            End = ms + duration,
                            Plains = Pairs(lane, 4, lane, 4, width, 4, width, 4),
                        });
                        break;
                    }

                    case "flick":
                    {
                        if (args.Length < 5 ||
                            !Ms(args[0], out int ms) || !Int(args[1], out int x) ||
                            !Int(args[2], out int split) || !Int(args[3], out int width) ||
                            !Int(args[4], out int kind))
                            return Fail("flick(ms, x, split, width, type)", out reason);
                        if (split == 0) split = 1;

                        chart.Notes.Add(new Note
                        {
                            Type = TypeFlick,
                            Line = chart.Notes.Count,
                            Track = 4,
                            Start = ms,
                            End = ms,
                            Flick = kind,
                            Plains = Pairs(x, split, x, split, width, split, width, split),
                        });
                        break;
                    }

                    case "skyarea":
                    {
                        if (args.Length != 10 && args.Length != 11)
                            return Fail("skyarea(ms, sx, sxSplit, sw, ex, exSplit, ew, easeL, easeR, dur[, group])",
                                        out reason);
                        int[] v = new int[args.Length];
                        for (int i = 0; i < args.Length; i++)
                        {
                            bool ok = i == 0 || i == 9
                                ? Ms(args[i], out v[i])
                                : Int(args[i], out v[i]);
                            if (!ok) return Fail("skyarea with a non-number", out reason);
                        }

                        if (args.Length == 11) skyGroup = v[10];
                        else if (lastEnd == int.MinValue || Math.Abs(v[0] - lastEnd) > 2) skyGroup++;
                        lastEnd = v[0] + v[9];
                        if (v[2] == 0 || v[5] == 0) return Fail("skyarea with a zero split", out reason);

                        chart.Notes.Add(new Note
                        {
                            Type = TypeSkyArea,
                            Line = skyGroup,
                            Track = 4,
                            Start = v[0],
                            End = v[0] + v[9],
                            LeftEase = EaseBits(v[7], LeftEaseBits),
                            RightEase = EaseBits(v[8], RightEaseBits),
                            Plains = Pairs(v[1], v[2], v[4], v[5], v[3], v[2], v[6], v[5]),
                        });
                        break;
                    }

                    case "skynote":
                    {
                        if (args.Length < 4 ||
                            !Ms(args[0], out int at) || !Int(args[1], out int centre) ||
                            !Int(args[2], out int split) || !Int(args[3], out int wide))
                            return Fail("skynote(ms, centre, split, width)", out reason);
                        if (split == 0) split = 1;
                        int lane = (int)Math.Round(centre * 4.0 / split);
                        int width = (int)Math.Round(wide * 4.0 / split);
                        lane = Math.Clamp(lane, 1, 4);
                        width = Math.Clamp(width, 1, 4);

                        chart.Notes.Add(new Note
                        {
                            Type = TypeTap,
                            Line = chart.Notes.Count,
                            Track = 1,
                            Start = at,
                            End = at,
                            Flags = SkyNoteFlag,
                            Plains = Pairs(lane, 4, lane, 4, width, 4, width, 4),
                        });

                        chart.SkyNotes.Add(new SceneDirectives.SkyVisual
                        {
                            Id = (1L << 61) | (long)chart.SkyNotes.Count,
                            Start = at,
                            End = at + 1,
                            IsSkyNote = true,
                            StartCenter = centre / (float)split,
                            EndCenter = centre / (float)split,
                            StartWidth = wide / (float)split,
                            EndWidth = wide / (float)split,
                            LeftEase = 0x04,
                            RightEase = 0x20,
                            PrevLo = 0f, PrevHi = 1f, NextLo = 0f, NextHi = 1f,
                            IsFirst = true, IsLast = true,
                        });
                        break;
                    }

                    case "track":
                    {
                        if (args.Length < 2 ||
                            !Ms(args[0], out int at) || !Num(args[1], out double speed))
                            return Fail("track(ms, speed)", out reason);

                        if (currentGroup != 0)
                        {
                            GroupSpeed(chart, currentGroup, at, speed);
                            break;
                        }

                        chart.Events.Add(new Event
                        {
                            Type = 0,
                            TimeMs = at,
                            Number = speed,
                            HasNumber = true,
                        });
                        break;
                    }

                    case "bpm":
                    {
                        if (args.Length < 2 ||
                            !Ms(args[0], out int at) || !Num(args[1], out double tempo))
                            return Fail("bpm(ms, bpm[, beats[, mode]])", out reason);
                        double beats = 4.0;
                        if (args.Length > 2 && !Num(args[2], out beats)) beats = 4.0;
                        int mode = 0;
                        if (args.Length > 3 && Num(args[3], out double parsed)) mode = (int)parsed;

                        if (currentGroup != 0 && chart.Bpm > 0)
                        {
                            GroupSpeed(chart, currentGroup, at, tempo / chart.Bpm);
                            break;
                        }

                        chart.Events.Add(new Event
                        {
                            Type = mode == 0 ? 1 : 2,
                            TimeMs = at,
                            Number = tempo,
                            HasNumber = true,
                            Speed = (float)beats,
                            HasSpeed = true,
                        });
                        break;
                    }

                    case "lane":
                    {
                        if (args.Length < 3 ||
                            !Ms(args[0], out int at) || !Int(args[1], out int lane) ||
                            !Int(args[2], out int on))
                            return Fail("lane(ms, lane, enabled)", out reason);

                        chart.Events.Add(new Event
                        {
                            Type = 3,
                            TimeMs = at,
                            Flags = lane + (on != 0 ? 256 : 0),
                        });
                        break;
                    }

                    case "hidegroup":
                    {
                        if (args.Length != 2 ||
                            !Ms(args[0], out int at) || !Int(args[1], out int flag))
                            return Fail("hidegroup(ms, flag)", out reason);
                        if (flag != 0 && flag != 1)
                            return Fail("hidegroup flag 0 or 1", out reason);

                        chart.Directives.Add(new SceneDirectives.Entry
                        {
                            Kind = SceneDirectives.Kind.HideGroup,
                            Time = at,
                            Group = currentGroup,
                            Value = flag,
                        });
                        break;
                    }

                    case "noinput":
                    {
                        if (args.Length != 1 || !Int(args[0], out int group) || group < 0)
                            return Fail("noinput(group)", out reason);
                        noInputSky.Add(group);
                        break;
                    }

                    case "setcolor":
                    {
                        if (args.Length < 3 || args.Length > 4 ||
                            !Ms(args[0], out int at) || !Int(args[1], out int group))
                            return Fail("setcolor(ms, group, #RRGGBB[AA][, edgeGlow])", out reason);
                        if (!Hex(args[2], out uint rgba))
                            return Fail("setcolor colour #RRGGBB or #RRGGBBAA", out reason);
                        bool edgeGlow = true;
                        if (args.Length == 4 && !Flag(args[3], out edgeGlow))
                            return Fail("setcolor edgeGlow 0/1 or true/false", out reason);

                        chart.Directives.Add(new SceneDirectives.Entry
                        {
                            Kind = SceneDirectives.Kind.SetColor,
                            Time = at,
                            Group = group,
                            Rgba = rgba,
                            EdgeGlow = edgeGlow,
                        });
                        break;
                    }

                    case "scenecontrol":
                    {
                        if (args.Length < 2 || !Ms(args[0], out int at))
                            return Fail("scenecontrol(ms, mode, ...)", out reason);
                        string mode = args[1].Trim().ToLowerInvariant();
                        if (mode == "trackdisplay")
                        {
                            if (args.Length != 4 ||
                                !Ms(args[2], out int duration) || !Int(args[3], out int alpha))
                                return Fail("scenecontrol(ms, trackdisplay, durationMs, alpha)", out reason);
                            if (duration < 0 || alpha < 0 || alpha > 255)
                                return Fail("trackdisplay duration >= 0 and alpha 0..255", out reason);

                            chart.Directives.Add(new SceneDirectives.Entry
                            {
                                Kind = SceneDirectives.Kind.TrackDisplay,
                                Time = at,
                                Value = duration,
                                Mode = alpha,
                            });
                        }
                        else if (mode == "hidegroup")
                        {
                            if (args.Length != 4 ||
                                !Int(args[2], out int group) || !Int(args[3], out int flag))
                                return Fail("scenecontrol(ms, hidegroup, group, flag)", out reason);
                            if (flag != 0 && flag != 1)
                                return Fail("hidegroup flag 0 or 1", out reason);

                            chart.Directives.Add(new SceneDirectives.Entry
                            {
                                Kind = SceneDirectives.Kind.HideGroup,
                                Time = at,
                                Group = group,
                                Value = flag,
                            });
                        }
                        else
                        {
                            return Fail($"scenecontrol mode '{mode}' (trackdisplay or hidegroup)", out reason);
                        }
                        break;
                    }

                    case "trackmove":
                    {
                        if (args.Length != 9 || !Ms(args[0], out int at) ||
                            !Num(args[1], out double x) || !Num(args[2], out double y) ||
                            !Num(args[3], out double z) || !Num(args[4], out double xoz) ||
                            !Num(args[5], out double yoz) || !Num(args[6], out double xoy) ||
                            !Int(args[7], out int ease) || !Ms(args[8], out int duration))
                            return Fail("trackmove(ms, x,y,z, xoz,yoz,xoy, ease, durationMs)", out reason);
                        if (ease < 0 || ease > 3)
                            return Fail("trackmove ease 0..3", out reason);
                        if (duration < 0)
                            return Fail("trackmove duration >= 0", out reason);

                        chart.Directives.Add(new SceneDirectives.Entry
                        {
                            Kind = SceneDirectives.Kind.TrackMove,
                            Time = at,
                            X = (float)x, Y = (float)y, Z = (float)z,
                            Xoz = (float)xoz, Yoz = (float)yoz, Xoy = (float)xoy,
                            Mode = ease,
                            Duration = duration,
                        });
                        break;
                    }

                    case "showtext":
                    {
                        if (args.Length < 2 || args.Length > 3 ||
                            !Ms(args[0], out int at) || !Int(args[1], out int id))
                            return Fail("showtext(ms, id[, size])", out reason);
                        int size = 0;
                        if (args.Length == 3 && !Int(args[2], out size))
                            return Fail("showtext size", out reason);

                        chart.Directives.Add(new SceneDirectives.Entry
                        {
                            Kind = SceneDirectives.Kind.ShowText,
                            Time = at,
                            Value = id,
                            Size = size,
                        });
                        break;
                    }

                    case "audiooffset":
                    {
                        if (args.Length != 1 || !Ms(args[0], out int offset))
                            return Fail("audiooffset(ms)", out reason);
                        if (audioOffsetSeen) break;
                        audioOffsetSeen = true;

                        chart.Directives.Add(new SceneDirectives.Entry
                        {
                            Kind = SceneDirectives.Kind.AudioOffset,
                            Time = 0,
                            Value = offset,
                        });
                        break;
                    }

                    case "skyareapack":
                    case "packpiece":
                        return Fail($"{command} is retired: connected skyarea geometry is classified " +
                                    "at run time, not packed by hand", out reason);

                    default:

                        break;
                }

                if (chart.Notes.Count > notesBefore)
                {
                    Note added = chart.Notes[chart.Notes.Count - 1];
                    added.TimingGroup = currentGroup |
                        (blockNoInput ? unchecked((int)0x80000000) : 0) |
                        (blockNoClip ? 0x40000000 : 0);

                    if (inBlock && blockNoInput)
                    {
                        chart.Notes.RemoveAt(chart.Notes.Count - 1);
                        if (added.Type == TypeSkyArea) chart.NoInput.Add(added);
                        else skipped++;
                    }
                    else
                    {
                        chart.Notes[chart.Notes.Count - 1] = added;
                    }
                }
            }

            if (!seenChart)
            {
                reason = "the file has no chart(bpm, beats) row";
                return false;
            }

            if (noInputSky.Count > 0)
            {
                for (int i = chart.Notes.Count - 1; i >= 0; i--)
                {
                    Note note = chart.Notes[i];
                    if (note.Type != TypeSkyArea || !noInputSky.Contains(note.Line)) continue;
                    chart.Notes.RemoveAt(i);
                    chart.NoInput.Add(note);
                }
            }

            if (skipped > 0)
            {
            }

            FinishLyrics(chart.Lyrics);
            chart.Order();
            chart.RenumberSkyGroups();
            chart.OrderEvents();
            chart.EnsureSpeed();
            return true;
        }

        private void SeedScrollSpeed()
        {
            foreach (Event e in Events)
                if (e.Type == 0) return;
            Events.Insert(0, new Event { Type = 0, TimeMs = 0, Number = 1.0, HasNumber = true });
        }

        private void Order()
        {
            int count = Notes.Count;
            var order = new int[count];
            for (int i = 0; i < count; i++) order[i] = i;

            Array.Sort(order, (a, b) =>
            {
                int byTime = Notes[a].Start.CompareTo(Notes[b].Start);
                return byTime != 0 ? byTime : a.CompareTo(b);
            });
            var sorted = new List<Note>(count);
            foreach (int i in order)
            {
                Note note = Notes[i];
                if (note.Type != TypeSkyArea) note.Line = sorted.Count;
                sorted.Add(note);
            }

            Notes.Clear();
            Notes.AddRange(sorted);
        }

        private void OrderEvents()
        {
            int count = Events.Count;
            if (count < 2) return;
            var keys = new int[count];
            var order = new int[count];
            for (int i = 0; i < count; i++)
            {
                keys[i] = Events[i].TimeMs;
                order[i] = i;
            }

            Array.Sort(order, (a, b) =>
            {
                int byTime = keys[a].CompareTo(keys[b]);
                return byTime != 0 ? byTime : a.CompareTo(b);
            });
            var sorted = new List<Event>(count);
            foreach (int i in order) sorted.Add(Events[i]);
            Events.Clear();
            Events.AddRange(sorted);
        }

        private void RenumberSkyGroups()
        {
            var order = new List<int>();
            for (int i = 0; i < Notes.Count; i++)
                if (Notes[i].Type == TypeSkyArea) order.Add(i);

            order.Sort((a, b) =>
            {
                int byTime = Notes[a].Start.CompareTo(Notes[b].Start);
                return byTime != 0 ? byTime : a.CompareTo(b);
            });
            int next = 0;
            int previous = int.MinValue;

            foreach (int i in order)
            {
                Note note = Notes[i];
                if (note.Line != previous)
                {
                    next++;
                    previous = note.Line;
                }

                note.Line = next;
                Notes[i] = note;
            }
        }

        private void EnsureSpeed()
        {
            foreach (Event e in Events)
                if (e.Type == 0) return;
            Events.Insert(0, new Event { Type = 0, TimeMs = 0, Number = 1.0, HasNumber = true });
        }

        private static int Lane(int lane) => lane >= 1 && lane <= 4 ? 1 : lane == 0 ? 2 : 3;

        private static int EaseBits(int ease, int[] bits) =>
            ease >= 0 && ease < bits.Length ? bits[ease] : 0;

        internal static bool Hex(string text, out uint rgba)
        {
            rgba = 0;
            string hex = text.Trim();
            if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
            if (hex.Length == 6) hex += "FF";
            if (hex.Length != 8) return false;
            return uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgba);
        }

        private static bool Flag(string text, out bool value)
        {
            switch (text.Trim().ToLowerInvariant())
            {
                case "1": case "true": case "yes": case "on":
                    value = true; return true;
                case "0": case "false": case "no": case "off":
                    value = false; return true;
                default:
                    value = false; return false;
            }
        }

        private static void GroupSpeed(TextChart chart, int group, int time, double multiplier)
        {
            chart.Directives.Add(new SceneDirectives.Entry
            {
                Kind = SceneDirectives.Kind.GroupSpeed,
                Time = time,
                Group = group,
                X = (float)multiplier,
            });
        }

        private static int[] Pairs(int a, int b, int c, int d, int e, int f, int g, int h) =>
            new[] { a, b, c, d, e, f, g, h };

        private static bool Lyric(string body, out SceneDirectives.Text text, out string reason)
        {
            text = new SceneDirectives.Text
            {
                Size = 40f,
                Side = 0,
                X = -1f,
                Y = -1f,
                Amp = 1.5f,
                Hz = 0.5f,
                Spacing = 2f,
                FadeIn = 0f,
                FadeOut = 180f,
                Fill = 0xFFFFFFE6,
                Shadow = 0x000000A6,
                ShadowPx = 3f,
                End = -1,
            };
            reason = null;
            List<string> parts = SplitArguments(body);
            if (parts.Count < 2) return Fail("text(ms, \"line\"[, key=value…])", out reason);

            if (!LyricTime(parts[0], out text.Start))
                return Fail("text time as ms or m:ss.mmm", out reason);
            text.Value = parts[1].Trim();
            if (text.Value.Length == 0) return Fail("text with a non-empty line", out reason);

            for (int i = 2; i < parts.Count; i++)
            {
                string option = parts[i];
                int equals = option.IndexOf('=');
                if (equals <= 0) continue;
                string key = option.Substring(0, equals).Trim().ToLowerInvariant();
                string value = option.Substring(equals + 1).Trim();

                switch (key)
                {
                    case "size":
                        if (Num(value, out double size)) text.Size = (float)size;
                        break;

                    case "side":
                        text.Side = value.Equals("right", StringComparison.OrdinalIgnoreCase) ? 1
                                  : value.Equals("center", StringComparison.OrdinalIgnoreCase) ? 2
                                  : 0;
                        break;

                    case "x":
                        if (Num(value, out double x)) text.X = (float)x;
                        break;

                    case "y":
                        if (Num(value, out double y)) text.Y = (float)y;
                        break;

                    case "pos":
                    {
                        string[] box = value.Split(',');
                        if (box.Length >= 2 && Num(box[0], out double px) && Num(box[1], out double py))
                        {
                            text.X = (float)px;
                            text.Y = (float)py;
                        }
                        break;
                    }

                    case "end":
                        if (LyricTime(value, out int end)) text.End = end;
                        break;

                    case "amp":
                        if (Num(value, out double amp)) text.Amp = (float)amp;
                        break;

                    case "hz":
                        if (Num(value, out double hz)) text.Hz = (float)hz;
                        break;

                    case "spacing":
                        if (Num(value, out double spacing)) text.Spacing = (float)spacing;
                        break;

                    case "fade":
                        if (Num(value, out double fade)) text.FadeOut = (float)fade;
                        break;

                    case "entry":
                        if (Num(value, out double entry)) text.FadeIn = (float)entry;
                        break;

                    case "shadowpx":
                        if (Num(value, out double shadowPx)) text.ShadowPx = (float)shadowPx;
                        break;

                    case "fill":
                        if (Hex(value, out uint fill)) text.Fill = fill;
                        break;

                    case "shadow":
                        if (Hex(value, out uint shadow)) text.Shadow = shadow;
                        break;
                }
            }

            return true;
        }

        private static List<string> SplitArguments(string body)
        {
            var parts = new List<string>();
            var text = new StringBuilder();
            bool quoted = false;

            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];

                if (quoted)
                {
                    if (c == '\\' && i + 1 < body.Length) { text.Append(body[++i]); continue; }
                    if (c == '"') { quoted = false; continue; }
                    text.Append(c);
                    continue;
                }

                if (c == '"') { quoted = true; continue; }
                if (c == ',') { parts.Add(text.ToString()); text.Clear(); continue; }
                text.Append(c);
            }

            parts.Add(text.ToString());
            return parts;
        }

        private static bool LyricTime(string raw, out int ms)
        {
            ms = 0;
            if (raw == null) return false;

            string value = raw.Trim().ToLowerInvariant()
                              .Replace('，', ',').Replace('（', '(').Replace('）', ')');

            if (value.EndsWith("ms", StringComparison.Ordinal))
                value = value.Substring(0, value.Length - 2).Trim();
            string[] parts = value.Split(':');

            if (parts.Length == 3 && Num(parts[0], out double minutes) &&
                Num(parts[1], out double seconds) && Num(parts[2], out double millis))
            {
                ms = (int)Math.Round(minutes * 60000.0 + seconds * 1000.0 + millis);
                return true;
            }

            if (parts.Length == 2 && Num(parts[0], out minutes) && Num(parts[1], out seconds))
            {
                ms = (int)Math.Round(minutes * 60000.0 + seconds * 1000.0);
                return true;
            }

            if (parts.Length != 1 || !Num(value, out double plain)) return false;
            ms = (int)Math.Round(plain);
            return true;
        }

        private static void FinishLyrics(List<SceneDirectives.Text> lyrics)
        {
            if (lyrics.Count == 0) return;
            lyrics.Sort((a, b) => a.Start.CompareTo(b.Start));

            for (int i = 0; i < lyrics.Count; i++)
            {
                SceneDirectives.Text row = lyrics[i];
                int end = i + 1 < lyrics.Count ? lyrics[i + 1].Start : row.Start + 6000;
                if (row.End > row.Start) end = Math.Min(end, row.End);
                row.End = end;
                lyrics[i] = row;
            }
        }

        private static bool Fail(string shape, out string reason)
        {
            reason = "expected " + shape;
            return false;
        }

        private static string Active(string raw)
        {
            string text = raw.Trim();
            if (text.Length == 0 || text[0] == '#') return "";
            int comment = text.IndexOf("//", StringComparison.Ordinal);
            if (comment >= 0) text = text.Substring(0, comment).Trim();
            if (text.EndsWith(":", StringComparison.Ordinal)) text = text.Substring(0, text.Length - 1).Trim();
            return text;
        }

        private static string TimingGroupHeader(string raw)
        {
            string line = Active(raw);
            int open = line.IndexOf('(');
            int close = line.LastIndexOf(')');
            if (open <= 0 || close <= open) return null;

            if (!string.Equals(line.Substring(0, open).Trim(), "timinggroup",
                               StringComparison.OrdinalIgnoreCase))
                return null;
            string options = line.Substring(open + 1, close - open - 1);
            int comma = options.IndexOf(',');
            string first = (comma < 0 ? options : options.Substring(0, comma)).Trim();
            return first.Length == 0 ? null : first;
        }

        private static bool Int(string text, out int value)
        {
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                return true;

            bool parsed = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                                          out double number);
            value = parsed ? (int)number : 0;
            return parsed;
        }

        private static bool Ms(string text, out int value)
        {
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                return true;

            bool parsed = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                                          out double number);
            value = parsed ? (int)Math.Round(number, MidpointRounding.AwayFromZero) : 0;
            return parsed;
        }

        private static bool Num(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
