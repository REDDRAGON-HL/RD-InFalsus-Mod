using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CustomSong
{
    internal static unsafe class LevelLabel
    {
        private const int CardLevels = 0xA8;
        private const int CardTitles = 0x90;
        private const int CardArtists = 0xA0;
        private const int ButtonLevels = 0x48;
        private const int ButtonDifficulty = 0x28;
        private const int HudLevels = 0x68;
        private const int HudTitle = 0x30;

        private static int TransitionLevels
        {
            get
            {
                int outer = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", "difficultyElements");
                int inner = FieldResolver.Lookup("DifficultyElements", "LevelTextValue");
                return outer >= 0 && inner >= 0 ? outer + inner : 0x90;
            }
        }

        private static int TransitionButtonLevels
        {
            get
            {
                int at = FieldResolver.Lookup("SongTransitionDifficultyButton", "ratingText");
                return at >= 0 ? at : 0x58;
            }
        }

        private const int SmallCardLevel = 0x98;
        private const int SmallCardTitle = 0x50;
        private const int ResultsNode = 0x58;
        private const int ResultsTexts = 0x68;
        private static int _viewModelSong = Offsets.Unresolved;
        private static int _viewModelDifficulty = Offsets.Unresolved;
        private static bool _viewModelResolved;

        private static bool ResolveViewModel()
        {
            if (_viewModelResolved) return true;
            _viewModelSong = FieldResolver.Field("_vI", "_Apb");
            _viewModelDifficulty = FieldResolver.Field("_vI", "_bpb");

            if (_viewModelSong < 0 || _viewModelDifficulty < 0)
            {
                ModLog.WarnRelease("level labels: the song card's view model could not be read by " +
                                   "name; the card and the strip keep their numbers");
                return false;
            }

            _viewModelResolved = true;
            return true;
        }

        private const int TextFont = 0x20;
        private const int TextLocalization = 0x120;

        private static readonly Dictionary<IntPtr, (IntPtr Family, int Localization)> Borrowed =
            new Dictionary<IntPtr, (IntPtr, int)>();
        private static IntPtr _levelFamily;
        private static readonly List<IntPtr> Donors = new List<IntPtr>();
        private static readonly Dictionary<IntPtr, int> DonorLocalization = new Dictionary<IntPtr, int>();
        private static int _diagnosed;
        private static int _saidCardFamilies;
        private static int _errors;
        private static string _said;

        private static void Say(string place, string id, int index, string label)
        {
            string line = $"{place}: {id} [{Name(index)}] -> '{label}'";
            if (line == _said) return;
            _said = line;
        }

        private static string Name(int index) => index switch
        {
            0 => "MIN",
            1 => "EVO",
            2 => "ULT",
            3 => "FBD",
            _ => "?",
        };
        private static int SelectedId => FieldResolver.Lookup("SongSelectScene", "_Hq");
        private static int SelectedDifficulty => FieldResolver.Lookup("SongSelectScene", "_iq");

        internal static void CurrentSelection(out string baseName, out byte difficulty)
        {
            baseName = null;
            difficulty = 0;
            IntPtr scene = Hooks.SongSelect;
            if (!Memory.LooksLikeObject(scene)) return;
            ushort id = Memory.U16(scene + SelectedId);
            byte flag = Memory.U8(scene + SelectedDifficulty);
            if (id == 0 || SongCatalog.DifficultyIndexOf(flag) < 0) return;

            foreach (KeyValuePair<ushort, ChartInfo> entry in SongCatalog.ById)
            {
                if (entry.Key != id) continue;
                baseName = entry.Value.BaseName;
                difficulty = flag;
                return;
            }
        }

        internal static int IndexOf(byte flag) => SongCatalog.DifficultyIndexOf(flag);

        private static string LabelOf(string baseName, int index, out int rating)
        {
            rating = 0;
            if (index < 0 || string.IsNullOrEmpty(baseName)) return null;
            if (!SongCatalog.TryByName(baseName, out ChartInfo info)) return null;
            rating = info.Level?[index] ?? 0;
            if (rating <= 0) return null;
            string label = info.Special?[index];
            return string.IsNullOrEmpty(label) ? null : label;
        }

        internal static void PackCard(IntPtr card, IntPtr current)
        {
            if (!Memory.LooksLikeObject(card) || !Memory.LooksLikeObject(current)) return;
            if (!ResolveViewModel()) return;
            string id = Memory.Text(Memory.Ptr(current + _viewModelSong + Offsets.Song.BaseName), 128);
            int index = IndexOf(Memory.U8(current + _viewModelDifficulty));
            string label = LabelOf(id, index, out int rating);
            SongFont.TextsOf(id, index, out string titleWord, out string artistWord);
            int packArtistAt = FieldResolver.Lookup("PackSongCardMember", "artistNameTexts");
            if (packArtistAt < 0) packArtistAt = 0x88;
            FitFastTexts(Memory.Ptr(card + PackCardNames), true, titleWord);
            FitFastTexts(Memory.Ptr(card + packArtistAt), true, artistWord);
            IntPtr node = Memory.Ptr(card + PackCardRating);
            if (!Memory.LooksLikeObject(node)) return;
            IntPtr text = Memory.Ptr(node + WidgetText.ConstrainedText);
            if (!Memory.LooksLikeObject(text)) return;
            NoteLevelFamily(text);

            if (label == null)
            {
                WidgetText.RestoreNode(node, rating);
                return;
            }

            ConsiderDonor(FirstText(Memory.Ptr(card + PackCardNames), true));
            Dress(text, label);

            if (WidgetText.Write(text, label) != IntPtr.Zero)
            {
                WidgetText.Relayout(node);
                Say("pack card", id, index, label);
            }
        }

        internal static void PackCardDifficulty(IntPtr card)
        {
            if (!Memory.LooksLikeObject(card)) return;
            IntPtr current = Memory.Ptr(card + PackCardViewModel);
            if (Memory.LooksLikeObject(current)) PackCard(card, current);
        }

        private const int PackCardRating = 0x38;
        private const int PackCardNames = 0x80;
        private const int PackCardViewModel = 0x98;

        internal static void Card(IntPtr card, IntPtr current)
        {
            if (!Memory.LooksLikeObject(card) || !Memory.LooksLikeObject(current)) return;
            if (!ResolveViewModel()) return;
            string id = Memory.Text(Memory.Ptr(current + _viewModelSong + Offsets.Song.BaseName), 128);
            int index = IndexOf(Memory.U8(current + _viewModelDifficulty));
            string label = LabelOf(id, index, out int rating);
            IntPtr numbers = Memory.Ptr(card + CardLevels);
            IntPtr titleText = FirstText(Memory.Ptr(card + CardTitles));
            IntPtr artText = FirstText(Memory.Ptr(card + CardArtists));
            SongFont.TextsOf(id, index, out string titleWord, out string artistWord);
            FitFastTexts(Memory.Ptr(card + CardTitles), false, titleWord);
            FitFastTexts(Memory.Ptr(card + CardArtists), false, artistWord);

            if (_saidCardFamilies < 6)
            {
                _saidCardFamilies++;
                if (Memory.LooksLikeObject(titleText))
                {
                    SongFont.LogFamily(Memory.Ptr(titleText + TextFont), "card title");
                }
                if (Memory.LooksLikeObject(artText))
                {
                    SongFont.LogFamily(Memory.Ptr(artText + TextFont), "card artist");
                }
                IntPtr levelText = FirstText(numbers, true);
                if (Memory.LooksLikeObject(levelText))
                {
                    SongFont.LogFamily(Memory.Ptr(levelText + TextFont), "card level");
                }
            }

            NoteLevelFamily(FirstText(numbers, true));
            LearnDonors(card);

            if (label == null)
            {
                WidgetText.RestoreConstrained(numbers, rating);
                return;
            }

            if (WidgetText.WriteConstrained(numbers, label) > 0) Say("song card", id, index, label);
        }

        internal static void Button(IntPtr button, int rating)
        {
            if (!Memory.LooksLikeObject(button)) return;
            CurrentSelection(out string baseName, out byte selected);
            int index = IndexOf(Memory.U8(button + ButtonDifficulty));
            if (index < 0) index = IndexOf(selected);
            string label = LabelOf(baseName, index, out int known);
            if (label != null && (known <= 0 || known != rating)) return;
            IntPtr texts = Memory.Ptr(button + ButtonLevels);
            NoteLevelFamily(FirstText(texts));

            if (label == null)
            {
                WidgetText.RestoreTexts(texts, rating);
                return;
            }

            if (WidgetText.WriteTexts(texts, label) > 0) Say("difficulty button", baseName, index, label);
        }

        internal static void Hud(IntPtr hud, IntPtr songInfo, byte difficulty)
        {
            if (!Memory.LooksLikeObject(hud) || !Memory.LooksLikeObject(songInfo)) return;
            string id = Memory.Text(Memory.Ptr(songInfo + Offsets.Song.BaseName), 128);
            int index = IndexOf(difficulty);
            string label = LabelOf(id, index, out int rating);
            SongFont.TextsOf(id, index, out string titleWord, out string artistWord);
            IntPtr hudTitles = Memory.Ptr(hud + HudTitle);
            IntPtr hudTitle = FirstText(hudTitles, true);
            FitFastTexts(hudTitles, true, titleWord);
            int hudArtistAt = FieldResolver.Lookup("SongInfoContainer", "songArtist");
            if (hudArtistAt < 0) hudArtistAt = 0x58;
            FitFastTexts(Memory.Ptr(hud + hudArtistAt), false, artistWord);
            IntPtr texts = Memory.Ptr(hud + HudLevels);
            NoteLevelFamily(FirstText(texts));

            if (label == null)
            {
                WidgetText.RestoreTexts(texts, rating);
                return;
            }

            ConsiderDonor(hudTitle);
            if (WidgetText.WriteTexts(texts, label) > 0) Say("in-game hud", id, index, label);
        }

        private static bool _saidTransitionOffsets;

        internal static void Transition(IntPtr layer, IntPtr songInfo, byte difficulty, string place)
        {
            if (!Memory.LooksLikeObject(layer) || !Memory.LooksLikeObject(songInfo)) return;

            if (!_saidTransitionOffsets)
            {
                _saidTransitionOffsets = true;
            }

            string id = Memory.Text(Memory.Ptr(songInfo + Offsets.Song.BaseName), 128);
            int index = IndexOf(difficulty);
            string label = LabelOf(id, index, out int rating);
            IntPtr numbers = Memory.Ptr(layer + TransitionLevels);
            string nodeClass = Memory.ClassName(numbers);
            if (nodeClass != null && nodeClass.IndexOf("TextNode", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (label == null)
                {
                    if (_layerLevelNode == numbers && _layerLevelLabel != null)
                    {
                        _layerLevelNode = IntPtr.Zero;
                        _layerLevelLabel = null;
                        if (rating > 0)
                        {
                            string digits = rating.ToString(System.Globalization.CultureInfo.InvariantCulture);
                            LayerText.Set(numbers, digits);
                            SongFont.EnsureNodeFont(numbers, digits);
                        }
                    }
                    return;
                }

                int familyAt = FieldResolver.Lookup("LayerCanvasSongTransitionLayer", "defaultSongFontFamily");
                if (familyAt < 0) familyAt = 0x288;
                IntPtr family = Memory.Ptr(layer + familyAt);
                if (Memory.LooksLikeObject(family)) LayerText.SetFont(numbers, family);

                if (LayerText.Set(numbers, label))
                {
                    SongFont.EnsureNodeFont(numbers, label);
                    _layerLevelNode = numbers;
                    _layerLevelLabel = label;
                    Say(place, id, index, label);
                }
                return;
            }

            NoteLevelFamily(FirstText(numbers, true));

            if (label == null)
            {
                WidgetText.RestoreConstrained(numbers, rating);
                return;
            }

            if (WidgetText.WriteConstrained(numbers, label) > 0) Say(place, id, index, label);
        }

        private static IntPtr _layerLevelNode;
        private static string _layerLevelLabel;

        internal static void TransitionButton(IntPtr button, IntPtr page, IntPtr songInfo, byte difficulty)
        {
            if (!Memory.LooksLikeObject(button) || !Memory.LooksLikeObject(songInfo)) return;
            string id = Memory.Text(Memory.Ptr(songInfo + Offsets.Song.BaseName), 128);
            int index = IndexOf(difficulty);
            string label = LabelOf(id, index, out int rating);
            IntPtr numbers = Memory.Ptr(button + TransitionButtonLevels);
            NoteLevelFamily(FirstText(numbers, true));

            if (label == null)
            {
                WidgetText.RestoreConstrained(numbers, rating);
                return;
            }

            LearnPageDonors(page);

            if (WidgetText.WriteConstrained(numbers, label) > 0)
                Say("story difficulty button", id, index, label);
        }

        private static int PageTitle
        {
            get
            {
                int at = FieldResolver.Lookup("StorySongTransitionScene", "songTitle");
                return at >= 0 ? at : 0x78;
            }
        }

        private static int PageArtist
        {
            get
            {
                int at = FieldResolver.Lookup("StorySongTransitionScene", "artistText");
                return at >= 0 ? at : 0x90;
            }
        }

        private static void LearnPageDonors(IntPtr page)
        {
            if (!Memory.LooksLikeObject(page)) return;
            ConsiderDonor(FirstText(Memory.Ptr(page + PageTitle), true));
            ConsiderDonor(FirstText(Memory.Ptr(page + PageArtist), true));
        }

        internal static void SmallCard(IntPtr card, IntPtr current)
        {
            if (!Memory.LooksLikeObject(card) || !Memory.LooksLikeObject(current)) return;
            if (!ResolveViewModel()) return;
            string id = Memory.Text(Memory.Ptr(current + _viewModelSong + Offsets.Song.BaseName), 128);
            int index = IndexOf(Memory.U8(current + _viewModelDifficulty));
            string label = LabelOf(id, index, out int rating);
            SongFont.TextsOf(id, index, out string titleWord, out string artistWord);
            int smallArtistAt = FieldResolver.Lookup("SmallSongCard", "artistName");
            if (smallArtistAt < 0) smallArtistAt = 0x70;
            IntPtr titleText = Memory.Ptr(card + SmallCardTitle);
            IntPtr artistText = Memory.Ptr(card + smallArtistAt);
            if (Memory.LooksLikeObject(titleText)) SongFont.FitFastText(titleText, titleWord);
            if (Memory.LooksLikeObject(artistText)) SongFont.FitFastText(artistText, artistWord);
            IntPtr node = Memory.Ptr(card + SmallCardLevel);
            if (!Memory.LooksLikeObject(node)) return;
            IntPtr text = Memory.Ptr(node + WidgetText.ConstrainedText);
            if (!Memory.LooksLikeObject(text)) return;
            NoteLevelFamily(text);

            if (label == null)
            {
                WidgetText.RestoreNode(node, rating);
                return;
            }

            ConsiderDonor(Memory.Ptr(card + SmallCardTitle));
            Dress(text, label);

            if (WidgetText.Write(text, label) != IntPtr.Zero)
            {
                WidgetText.Relayout(node);
                Say("song strip", id, index, label);
            }
        }

        internal static void Results(IntPtr panel, IntPtr songInfo, byte difficulty)
        {
            if (!Memory.LooksLikeObject(panel) || !Memory.LooksLikeObject(songInfo)) return;
            string id = Memory.Text(Memory.Ptr(songInfo + Offsets.Song.BaseName), 128);
            int index = IndexOf(difficulty);
            string label = LabelOf(id, index, out int rating);
            IntPtr node = Memory.Ptr(panel + ResultsNode);
            IntPtr texts = Memory.Ptr(panel + ResultsTexts);
            NoteLevelFamily(FirstText(texts));

            if (label == null)
            {
                WidgetText.RestoreNode(node, rating);
                WidgetText.RestoreTexts(texts, rating);
                return;
            }

            int written = 0;

            if (Memory.LooksLikeObject(node))
            {
                IntPtr text = Memory.Ptr(node + WidgetText.ConstrainedText);
                if (Memory.LooksLikeObject(text) && WidgetText.Write(text, label) != IntPtr.Zero)
                {
                    WidgetText.Relayout(node);
                    written++;
                }
            }

            written += WidgetText.WriteTexts(texts, label);
            if (written > 0) Say("results", id, index, label);
        }

        internal static void FitResults(IntPtr scene, ushort songId, byte difficulty)
        {
            if (!Memory.LooksLikeObject(scene)) return;
            if (!SongCatalog.ById.TryGetValue(songId, out ChartInfo info)) return;
            int index = IndexOf(difficulty);
            if (index < 0) return;
            SongFont.TextsOf(info.BaseName, index, out string titleWord, out string artistWord);
            int topAt = FieldResolver.Lookup("ResultsScene", "resultsTopBannerContainer");
            if (topAt < 0) topAt = 0x158;
            IntPtr top = Memory.Ptr(scene + topAt);
            if (Memory.LooksLikeObject(top))
            {
                int titleAt = FieldResolver.Lookup("ResultsTopBannerContainer", "songTitle");
                if (titleAt < 0) titleAt = 0x38;
                int artistAt = FieldResolver.Lookup("ResultsTopBannerContainer", "artistTitle");
                if (artistAt < 0) artistAt = 0x40;
                IntPtr titleNode = Memory.Ptr(top + titleAt);
                IntPtr artistNode = Memory.Ptr(top + artistAt);
                IntPtr titleText = Memory.LooksLikeObject(titleNode)
                    ? Memory.Ptr(titleNode + WidgetText.ConstrainedText) : IntPtr.Zero;
                IntPtr artistText = Memory.LooksLikeObject(artistNode)
                    ? Memory.Ptr(artistNode + WidgetText.ConstrainedText) : IntPtr.Zero;
                if (Memory.LooksLikeObject(titleText)) SongFont.FitFastText(titleText, titleWord);
                if (Memory.LooksLikeObject(artistText)) SongFont.FitFastText(artistText, artistWord);
            }

            int mappingOffset = FieldResolver.Lookup("ResultsScene", "textMapping");
            if (mappingOffset < 0) mappingOffset = 0xB0;
            IntPtr mapping = Memory.Ptr(scene + mappingOffset);
            if (Memory.LooksLikeObject(mapping))
            {
                int songTitleAt = FieldResolver.Lookup("ResultsSceneTextMapping", "SongTitle");
                if (songTitleAt < 0) songTitleAt = 0x20;
                int artistAt2 = FieldResolver.Lookup("ResultsSceneTextMapping", "Artist");
                if (artistAt2 < 0) artistAt2 = 0x30;
                FitFastTexts(Memory.Ptr(mapping + songTitleAt), false, titleWord);
                FitFastTexts(Memory.Ptr(mapping + artistAt2), false, artistWord);
            }
        }

        private static void FitFastTexts(IntPtr array, bool throughConstrained, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            int length = WidgetText.ArrayLength(array);
            for (int i = 0; i < length; i++)
            {
                IntPtr item = WidgetText.Element(array, i);
                if (!Memory.LooksLikeObject(item)) continue;
                IntPtr fastText = throughConstrained
                    ? Memory.Ptr(item + WidgetText.ConstrainedText)
                    : item;
                if (Memory.LooksLikeObject(fastText)) SongFont.FitFastText(fastText, text);
            }
        }

        private static void LearnDonors(IntPtr card)
        {
            ConsiderDonor(FirstText(Memory.Ptr(card + CardArtists)));
            ConsiderDonor(FirstText(Memory.Ptr(card + CardTitles)));
        }

        private static IntPtr FirstText(IntPtr array)
        {
            int length = WidgetText.ArrayLength(array);
            for (int i = 0; i < length; i++)
            {
                IntPtr text = WidgetText.Element(array, i);
                if (Memory.LooksLikeObject(text)) return text;
            }

            return IntPtr.Zero;
        }

        private static IntPtr FirstText(IntPtr array, bool throughConstrained)
        {
            if (!throughConstrained) return FirstText(array);
            int length = WidgetText.ArrayLength(array);
            for (int i = 0; i < length; i++)
            {
                IntPtr node = WidgetText.Element(array, i);
                if (!Memory.LooksLikeObject(node)) continue;
                IntPtr text = Memory.Ptr(node + WidgetText.ConstrainedText);
                if (Memory.LooksLikeObject(text)) return text;
            }

            return IntPtr.Zero;
        }

        private static void NoteLevelFamily(IntPtr levelText)
        {
            if (_levelFamily != IntPtr.Zero || !Memory.LooksLikeObject(levelText)) return;
            IntPtr family = Memory.Ptr(levelText + TextFont);
            if (Memory.LooksLikeObject(family)) _levelFamily = family;
        }

        private static void ConsiderDonor(IntPtr fastText)
        {
            if (!Memory.LooksLikeObject(fastText)) return;

            try
            {
                IntPtr family = Memory.Ptr(fastText + TextFont);
                if (!Memory.LooksLikeObject(family)) return;
                if (family == _levelFamily) return;
                if (Donors.Contains(family)) return;
                int localization = Memory.I32(fastText + TextLocalization);
                if (localization < 1 || localization > 5) return;
                int assets = WidgetText.ArrayLength(Memory.Ptr(family + 0x20));
                if (assets <= 0) return;
                if (Donors.Count >= 8) return;
                Donors.Add(family);
                DonorLocalization[family] = localization;

                if (_diagnosed++ == 0)
                    {
                    }
            }
            catch (Exception e)
            {
                Guard("the font lookup", e);
            }
        }

        private static string Shorten(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Length <= 24 ? text : text.Substring(0, 24) + "…";
        }

        private static IntPtr DonorFor(string label)
        {
            if (NeedsMoreThanAscii(label) && Donors.Count > 0) return Donors[0];
            return IntPtr.Zero;
        }

        internal static void Dress(IntPtr fastText, string label)
        {
            if (!Memory.LooksLikeObject(fastText)) return;

            try
            {
                IntPtr donor = DonorFor(label);

                if (donor == IntPtr.Zero)
                {
                    ReleaseFont(fastText);
                    return;
                }

                IntPtr face = SongFont.LabelFamily(donor, label);
                if (Memory.Ptr(fastText + TextFont) == face) return;
                if (Borrowed.ContainsKey(fastText)) return;
                Borrowed[fastText] = (Memory.Ptr(fastText + TextFont), Memory.I32(fastText + TextLocalization));
                Memory.WritePtr(fastText + TextFont, face);
                if (DonorLocalization.TryGetValue(donor, out int localization))
                    Memory.WriteI32(fastText + TextLocalization, localization);
            }
            catch (Exception e)
            {
                Guard("the font swap", e);
            }
        }

        internal static bool ReleaseFont(IntPtr fastText)
        {
            if (!Memory.LooksLikeObject(fastText)) return false;
            if (!Borrowed.TryGetValue(fastText, out (IntPtr Family, int Localization) original)) return false;
            Borrowed.Remove(fastText);

            try
            {
                Memory.WritePtr(fastText + TextFont, original.Family);
                Memory.WriteI32(fastText + TextLocalization, original.Localization);
                return true;
            }
            catch (Exception e)
            {
                Guard("the font restore", e);
                return false;
            }
        }

        private static bool NeedsMoreThanAscii(string label)
        {
            if (string.IsNullOrEmpty(label)) return false;

            foreach (char c in label)
                if (c > 0x7E) return true;
            return false;
        }

        private static void Guard(string what, Exception e)
        {
            if (_errors++ > 4) return;
            ModLog.Warn($"level labels: {what} threw {ModLog.Describe(e)}");
        }
    }
}
