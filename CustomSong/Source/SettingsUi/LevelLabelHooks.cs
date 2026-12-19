using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CustomSong
{
    internal static unsafe class LevelLabelHooks
    {
        private const string Scenes = "ifapp.Game.Scenes";
        private const string SongSelect = "ifapp.Game.Scenes.SongSelect";
        private const string GameUi = "ifapp.Game.Scenes.Game.UI";
        private const string Pack = "ifapp.Game";
        private const int RvaTransition = 0x608430;
        private const int RvaTransitionButton = 0x462680;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void CardFn(IntPtr self, IntPtr current, IntPtr animation);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ButtonFn(IntPtr self, byte a, byte b, int level, byte c, byte d);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void HudFn(IntPtr self, IntPtr songInfo, byte difficulty, IntPtr extra);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SmallCardFn(IntPtr self, int position, IntPtr current);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void ResultsFn(IntPtr self, IntPtr songInfo, byte difficulty, IntPtr extra);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void TransitionFn(IntPtr self, IntPtr songInfo, byte difficulty, IntPtr result, byte k);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void FullTransitionFn(IntPtr self, IntPtr vi, IntPtr songInfo, byte difficulty,
                                               IntPtr result, IntPtr encDetail, IntPtr encResult, byte k);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void TransitionButtonFn(IntPtr self, IntPtr receiver, IntPtr dataAccess,
                                                 IntPtr songInfo, byte difficulty, byte selected);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void PackCardFn(IntPtr self, IntPtr dataAccess, IntPtr current);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void PackSongFn(IntPtr self, IntPtr dataAccess, IntPtr current);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void PackLevelFn(IntPtr self, IntPtr dataAccess, byte difficulty);
        private static NativeHook<CardFn> _card;
        private static NativeHook<ButtonFn> _button;
        private static NativeHook<HudFn> _hud;
        private static NativeHook<SmallCardFn> _smallCard;
        private static NativeHook<ResultsFn> _results;
        private static NativeHook<TransitionFn> _transition;
        private static NativeHook<FullTransitionFn> _transitionFull;
        private static NativeHook<TransitionButtonFn> _transitionButton;
        private static NativeHook<PackCardFn> _packCard;
        private static NativeHook<PackSongFn> _packSong;
        private static NativeHook<PackLevelFn> _packLevel;
        private static CardFn _cardTramp;
        private static ButtonFn _buttonTramp;
        private static HudFn _hudTramp;
        private static SmallCardFn _smallCardTramp;
        private static ResultsFn _resultsTramp;
        private static TransitionFn _transitionTramp;
        private static FullTransitionFn _transitionFullTramp;
        private static TransitionButtonFn _transitionButtonTramp;
        private static PackCardFn _packCardTramp;
        private static PackSongFn _packSongTramp;
        private static PackLevelFn _packLevelTramp;

        internal static bool Install(out int installed, out int attempted)
        {
            int took = 0;
            int tried = 0;

            void Count(bool ok) { tried++; if (ok) took++; }

            Count(InstallCard());
            Count(InstallButton());
            Count(InstallHud());
            Count(InstallSmallCard());
            Count(InstallResults());
            Count(InstallPackCard());
            Count(InstallPackSong());
            Count(InstallPackLevel());
            Count(InstallTransition());
            Count(InstallTransitionButton());
            installed = took;
            attempted = tried;
            return took > 0;
        }

        internal static void Uninstall()
        {
            _card?.Detach();
            _button?.Detach();
            _hud?.Detach();
            _smallCard?.Detach();
            _results?.Detach();
            _packCard?.Detach();
            _packSong?.Detach();
            _packLevel?.Detach();
            _transition?.Detach();
            _transitionFull?.Detach();
            _transitionButton?.Detach();
            _card = null;
            _button = null;
            _hud = null;
            _smallCard = null;
            _results = null;
            _packCard = null;
            _packSong = null;
            _packLevel = null;
            _transition = null;
            _transitionFull = null;
            _transitionButton = null;
            _entries.Clear();
        }

        internal static bool WatchesTransition => _transition != null || _transitionFull != null;

        private static bool Attach<T>(ref NativeHook<T> hook, string label, IntPtr target, Delegate detour)
            where T : Delegate
        {
            if (target == IntPtr.Zero)
            {
                ModLog.Warn($"level labels: {label} was not found; that place keeps its number");
                return false;
            }

            hook = new NativeHook<T>
            {
                Target = target,
                Detour = Marshal.GetFunctionPointerForDelegate(detour),
            };

            if (!hook.Attach())
            {
                hook = null;
                return false;
            }

            _entries.Add((target, Marshal.GetFunctionPointerForDelegate(detour)));
            return true;
        }

        private static readonly List<(IntPtr Target, IntPtr Thunk)> _entries = new();

        private static bool InstallCard()
        {
            IntPtr target = MethodResolver.ByRuntime("LargeSongCard", "_vR", "Game.dll", SongSelect);
            if (!Attach(ref _card, "LargeSongCard._OS", target, (CardFn)CardDetour)) return false;
            _cardTramp = _card.Trampoline;
            return true;
        }

        private static bool InstallButton()
        {
            IntPtr target = MethodResolver.ByRuntime("SongSelectDifficultyButton", "_Hm", "Game.dll", Scenes);
            if (!Attach(ref _button, "SongSelectDifficultyButton._Sp", target, (ButtonFn)ButtonDetour)) return false;
            _buttonTramp = _button.Trampoline;
            return true;
        }

        private static bool InstallHud()
        {
            IntPtr target = MethodResolver.ByRuntime("SongInfoContainer", "_ecA", "Game.dll", GameUi);
            if (!Attach(ref _hud, "SongInfoContainer._qCA", target, (HudFn)HudDetour)) return false;
            _hudTramp = _hud.Trampoline;
            return true;
        }

        private static bool InstallSmallCard()
        {
            IntPtr target = MethodResolver.ByRuntime("SmallSongCard", "_as", "Game.dll", SongSelect);
            if (!Attach(ref _smallCard, "SmallSongCard._tS", target, (SmallCardFn)SmallCardDetour)) return false;
            _smallCardTramp = _smallCard.Trampoline;
            return true;
        }

        private static bool InstallResults()
        {
            IntPtr target = MethodResolver.ByRuntime("ResultsJacketContainer", "_FK", "Game.dll", Scenes);
            if (!Attach(ref _results, "ResultsJacketContainer._wm", target, (ResultsFn)ResultsDetour)) return false;
            _resultsTramp = _results.Trampoline;
            return true;
        }

        private static bool InstallPackCard()
        {
            IntPtr target = MethodResolver.ByRuntime("PackSongCardMember", "_rC", "Game.dll", Pack);
            if (!Attach(ref _packCard, "PackSongCardMember._pc", target, (PackCardFn)PackCardDetour)) return false;
            _packCardTramp = _packCard.Trampoline;
            return true;
        }

        private static bool InstallPackSong()
        {
            IntPtr target = MethodResolver.ByRuntime("PackSongCardMember", "_RC", "Game.dll", Pack);
            if (!Attach(ref _packSong, "PackSongCardMember._ef", target, (PackSongFn)PackSongDetour)) return false;
            _packSongTramp = _packSong.Trampoline;
            return true;
        }

        private static bool InstallPackLevel()
        {
            IntPtr target = MethodResolver.ByRuntime("PackSongCardMember", "_SC", "Game.dll", Pack);
            if (!Attach(ref _packLevel, "PackSongCardMember._qc", target, (PackLevelFn)PackLevelDetour)) return false;
            _packLevelTramp = _packLevel.Trampoline;
            return true;
        }

        private static bool InstallTransition()
        {
            IntPtr module = GameAssembly.Base;
            IntPtr target = module == IntPtr.Zero ? IntPtr.Zero : module + RvaTransition;

            if (!NativeEntry.IsPrologue(target))
                target = MethodResolver.ByRuntime("LayerCanvasSongTransitionLayer", "_zLA", "Game.dll",
                                                  "ifapp.Game.UI.LayerCanvas");
            bool normal = Attach(ref _transition, "SongTransitionLayer._GA", target, (TransitionFn)TransitionDetour);
            if (normal) _transitionTramp = _transition.Trampoline;

            IntPtr full = MethodResolver.ByRuntime("LayerCanvasSongTransitionLayer", "_ZLA", "Game.dll",
                                                   "ifapp.Game.UI.LayerCanvas");
            bool withEncounter = Attach(ref _transitionFull, "LayerCanvasSongTransitionLayer._ZLA", full,
                                        (FullTransitionFn)TransitionFullDetour);
            if (withEncounter) _transitionFullTramp = _transitionFull.Trampoline;
            return normal || withEncounter;
        }

        private static bool InstallTransitionButton()
        {
            IntPtr module = GameAssembly.Base;
            IntPtr target = module == IntPtr.Zero ? IntPtr.Zero : module + RvaTransitionButton;

            if (!OpensTransitionButton(target))
                target = MethodResolver.ByRuntime("SongTransitionDifficultyButton", "_vn", "Game.dll", Scenes);

            if (!Attach(ref _transitionButton, "SongTransitionDifficultyButton._JO", target,
                        (TransitionButtonFn)TransitionButtonDetour))
                return false;
            _transitionButtonTramp = _transitionButton.Trampoline;
            return true;
        }

        private static bool OpensTransitionButton(IntPtr at)
        {
            if (at == IntPtr.Zero) return false;
            byte* p = (byte*)at;
            return p[0] == 0x4C && p[1] == 0x89 && p[2] == 0x4C && p[3] == 0x24 && p[4] == 0x20;
        }

        private static void CardDetour(IntPtr self, IntPtr current, IntPtr animation)
        {
            _cardTramp(self, current, animation);

            try
            {
                IntPtr slot = current != IntPtr.Zero ? Memory.Ptr(current) : IntPtr.Zero;
                LevelLabel.Card(self, slot);
            }
            catch (Exception e)
            {
                Guard("the song card", e);
            }
        }

        private static void ButtonDetour(IntPtr self, byte a, byte b, int level, byte c, byte d)
        {
            _buttonTramp(self, a, b, level, c, d);

            try
            {
                LevelLabel.Button(self, level);
            }
            catch (Exception e)
            {
                Guard("the difficulty button", e);
            }
        }

        private static void HudDetour(IntPtr self, IntPtr songInfo, byte difficulty, IntPtr extra)
        {
            _hudTramp(self, songInfo, difficulty, extra);

            try
            {
                LevelLabel.Hud(self, songInfo, difficulty);
            }
            catch (Exception e)
            {
                Guard("the in-game hud", e);
            }
        }

        private static void SmallCardDetour(IntPtr self, int position, IntPtr current)
        {
            _smallCardTramp(self, position, current);

            try
            {
                LevelLabel.SmallCard(self, current);
            }
            catch (Exception e)
            {
                Guard("the song strip", e);
            }
        }

        private static void ResultsDetour(IntPtr self, IntPtr songInfo, byte difficulty, IntPtr extra)
        {
            _resultsTramp(self, songInfo, difficulty, extra);

            try
            {
                LevelLabel.Results(self, songInfo, difficulty);
            }
            catch (Exception e)
            {
                Guard("the results jacket", e);
            }
        }

        private static void PackCardDetour(IntPtr self, IntPtr dataAccess, IntPtr current)
        {
            _packCardTramp(self, dataAccess, current);

            try
            {
                long mark = Timing.Now;
                LevelLabel.PackCard(self, current);
            }
            catch (Exception e)
            {
                Guard("the pack screen card", e);
            }
        }

        private static void PackSongDetour(IntPtr self, IntPtr dataAccess, IntPtr current)
        {
            _packSongTramp(self, dataAccess, current);

            try
            {
                LevelLabel.PackCard(self, current);
            }
            catch (Exception e)
            {
                Guard("the pack screen card's level", e);
            }
        }

        private static void PackLevelDetour(IntPtr self, IntPtr dataAccess, byte difficulty)
        {
            _packLevelTramp(self, dataAccess, difficulty);

            try
            {
                LevelLabel.PackCardDifficulty(self);
            }
            catch (Exception e)
            {
                Guard("the pack screen card's difficulty", e);
            }
        }

        private static void TransitionDetour(IntPtr self, IntPtr songInfo, byte difficulty, IntPtr result, byte k)
        {
            Credit.PrepareTransitionFonts(self, songInfo);
            _transitionTramp(self, songInfo, difficulty, result, k);

            try
            {
                LevelLabel.Transition(self, songInfo, difficulty, "transition");
            }
            catch (Exception e)
            {
                Guard("the transition", e);
            }

            try
            {
                SongFont.ApplyTransitionFonts(self, songInfo, difficulty);
            }
            catch (Exception e)
            {
                Guard("the transition fonts", e);
            }

            if (!_transitionSeen)
            {
                _transitionSeen = true;
                ModLog.Load($"chart credit: the transition refresh is being watched " +
                            $"(layer '{Memory.ClassName(self)}')");
            }

            Credit.FromTransition(self, songInfo, difficulty);

            try
            {
                Hooks.ApplyTransitionJacket(self);
            }
            catch (Exception e)
            {
                Guard("transition jacket", e);
            }
        }

        private static void TransitionFullDetour(IntPtr self, IntPtr vi, IntPtr songInfo, byte difficulty,
                                                 IntPtr result, IntPtr encDetail, IntPtr encResult, byte k)
        {
            Credit.PrepareTransitionFonts(self, songInfo);
            _transitionFullTramp(self, vi, songInfo, difficulty, result, encDetail, encResult, k);

            try
            {
                LevelLabel.Transition(self, songInfo, difficulty, "transition");
            }
            catch (Exception e)
            {
                Guard("the transition", e);
            }

            try
            {
                SongFont.ApplyTransitionFonts(self, songInfo, difficulty);
            }
            catch (Exception e)
            {
                Guard("the transition fonts", e);
            }

            if (!_transitionSeen)
            {
                _transitionSeen = true;
                ModLog.Load($"chart credit: the transition refresh is being watched " +
                            $"(layer '{Memory.ClassName(self)}', with encounter)");
            }

            Credit.FromTransition(self, songInfo, difficulty);

            try
            {
                Hooks.ApplyTransitionJacket(self);
            }
            catch (Exception e)
            {
                Guard("transition jacket", e);
            }
        }

        private static void TransitionButtonDetour(IntPtr self, IntPtr receiver, IntPtr dataAccess,
                                                   IntPtr songInfo, byte difficulty, byte selected)
        {
            _transitionButtonTramp(self, receiver, dataAccess, songInfo, difficulty, selected);

            try
            {
                LevelLabel.TransitionButton(self, receiver, songInfo, difficulty);
            }
            catch (Exception e)
            {
                Guard("the story transition's difficulty button", e);
            }
        }

        private static bool _transitionSeen;
        private static int _errors;
        private static int _checks;
        private static bool _reported;

        internal static void Check()
        {
            if (_reported) return;
            if (++_checks % 120 != 0) return;

            foreach ((IntPtr target, IntPtr thunk) in _entries)
            {
                IntPtr now = NativeEntry.JumpTarget(target);
                if (now == IntPtr.Zero || now == thunk) continue;
                _reported = true;
                ModLog.Warn($"level labels: another mod hooked 0x{target.ToInt64():X} over this " +
                                   "one. A second detour on the same function recurses until the stack " +
                                   "ends — remove the older plugin (ChartDesignerCredit / SpecialLevel); " +
                                   "their features are part of this mod now.");
                return;
            }
        }

        private static void Guard(string what, Exception e)
        {
            if (_errors++ > 4) return;
            ModLog.Warn($"level labels: {what} threw {ModLog.Describe(e)}");
        }
    }
}
