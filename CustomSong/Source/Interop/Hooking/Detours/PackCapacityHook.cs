extern alias UnityEngineCore;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngineCore::UnityEngine;

namespace CustomSong
{
    internal static unsafe partial class Hooks
    {
        private const string PackSceneNamespace = "ifapp.Game.Scenes";
        private static int InitialPooledField = Offsets.Unresolved;
        private static int FreeCardsField = Offsets.Unresolved;
        private static int ActiveCardsField = Offsets.Unresolved;
        private static bool _packPoolFieldsResolved;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void PackInitFn(IntPtr self, IntPtr rows, int initialIndex);
        private static NativeHook<PackInitFn> _packInit;
        private static PackInitFn _packInitTrampoline;
        private static IntPtr _poolCardType;

        private static bool InstallPackCapacity()
        {
            IntPtr target = MethodResolver.ByRuntime("PackSelectScrollContainer", "_Em", PackImage,
                                                     PackSceneNamespace);
            if (target == IntPtr.Zero)
            {
                ModLog.Warn("PackSelectScrollContainer._Em could not be found; the pack list keeps the " +
                            "prefab's card count");
                return false;
            }

            byte[] prologue = Prologue(target);
            _packInit = new NativeHook<PackInitFn>
            {
                Target = target,
                Detour = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, void>)&PackInitDetour,
            };
            _packInit.Attach();
            _packInitTrampoline = _packInit.Trampoline;
            return Landed(Hook.PackCapacity, target, prologue);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static void PackInitDetour(IntPtr self, IntPtr rows, int initialIndex)
        {
            Alive(Hook.PackCapacity);
            if (!CustomSongCore.HasCustomPacks)
            {
                _packInitTrampoline(self, rows, initialIndex);
                return;
            }

            if (!Faulted)
            {
                try
                {
                    GrowPackCards(self, rows);
                }
                catch (Exception e)
                {
                    Fault(Hook.PackCapacity, e);
                }
            }

            _packInitTrampoline(self, rows, initialIndex);
        }

        private static void GrowPackCards(IntPtr container, IntPtr rows)
        {
            if (!Memory.LooksLikeObject(container) || !Memory.LooksLikeObject(rows)) return;
            if (!ResolvePackPoolFields()) return;
            int required = Memory.I32(rows + Offsets.Runtime.ListSize);
            if (required <= 0) return;
            IntPtr initial = Memory.Ptr(container + InitialPooledField);
            IntPtr free = Memory.Ptr(container + FreeCardsField);
            IntPtr active = Memory.Ptr(container + ActiveCardsField);
            if (!Memory.LooksLikeObject(initial) || !Memory.LooksLikeObject(free) ||
                !Memory.LooksLikeObject(active))
            {
                ModLog.Warn("pack card pool: the scroll container's card lists are missing");
                return;
            }

            int existing = PoolCount(initial) + PoolCount(free) + PoolCount(active);
            int extra = required - existing;
            if (extra <= 0) return;
            IntPtr source = PoolFirst(initial);
            if (source == IntPtr.Zero) source = PoolFirst(active);
            if (source == IntPtr.Zero) source = PoolTop(free);
            if (source == IntPtr.Zero)
            {
                ModLog.Warn($"pack card pool: no dormant template card to clone {extra} from");
                return;
            }

            GameObject template;
            Transform parent;
            try
            {
                template = new Component(source).gameObject;
                parent = template == null ? null : template.transform.parent;
            }
            catch (Exception)
            {
                template = null;
                parent = null;
            }

            if (template == null || parent == null)
            {
                ModLog.Warn("pack card pool: the template card has no game object to clone");
                return;
            }

            int added = 0;
            for (int i = 0; i < extra; i++)
            {
                IntPtr card = ClonePackCard(template, parent);
                if (card == IntPtr.Zero) break;
                if (!AppendCard(initial, card))
                {
                    try { UnityEngineCore::UnityEngine.Object.Destroy(new GameObject(card)); }
                    catch (Exception) { }
                    break;
                }
                added++;
            }
        }

        private static IntPtr ClonePackCard(GameObject template, Transform parent)
        {
            UnityEngineCore::UnityEngine.Object spawned = UnityEngineCore::UnityEngine.Object.Instantiate(template, parent);
            if (spawned == null) return IntPtr.Zero;
            GameObject copy = new GameObject(spawned.Pointer);
            if (copy == null) return IntPtr.Zero;

            try
            {
                copy.SetActive(false);
            }
            catch (Exception)
            {
            }

            IntPtr card = ComponentOf(copy, ref _poolCardType, "ifapp.Game", "PackVisualMemberSmall");
            if (card != IntPtr.Zero) return card;

            try { UnityEngineCore::UnityEngine.Object.Destroy(copy); }
            catch (Exception) { }
            return IntPtr.Zero;
        }

        private static int PoolCount(IntPtr pool)
        {
            if (!Memory.LooksLikeObject(pool)) return 0;
            int count = Memory.I32(pool + Offsets.Runtime.ListSize);
            return count > 0 && count < 4096 ? count : 0;
        }

        private static IntPtr PoolFirst(IntPtr pool)
        {
            if (!Memory.LooksLikeObject(pool)) return IntPtr.Zero;
            IntPtr items = Memory.Ptr(pool + Offsets.Runtime.ListItems);
            int count = Memory.I32(pool + Offsets.Runtime.ListSize);
            if (!Memory.LooksLikeObject(items) || count <= 0) return IntPtr.Zero;
            uint length = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_length(items);
            if (length == 0 || count > length) return IntPtr.Zero;
            return Memory.Ptr(items + Offsets.Runtime.ArrayDataOffset);
        }

        private static IntPtr PoolTop(IntPtr pool)
        {
            if (!Memory.LooksLikeObject(pool)) return IntPtr.Zero;
            IntPtr items = Memory.Ptr(pool + Offsets.Runtime.ListItems);
            int count = Memory.I32(pool + Offsets.Runtime.ListSize);
            if (!Memory.LooksLikeObject(items) || count <= 0) return IntPtr.Zero;
            uint length = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_length(items);
            if (length == 0 || count > length) return IntPtr.Zero;
            return Memory.Ptr(items + Offsets.Runtime.ArrayDataOffset + (count - 1) * IntPtr.Size);
        }

        private static bool AppendCard(IntPtr list, IntPtr card)
        {
            IntPtr items = Memory.Ptr(list + Offsets.Runtime.ListItems);
            int count = Memory.I32(list + Offsets.Runtime.ListSize);
            if (!Memory.LooksLikeObject(items) || count < 0) return false;
            uint length = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_length(items);
            if (length == 0 || count >= length)
            {
                int wanted = length == 0 ? count + 1 : Math.Max((int)length * 2, count + 1);
                IntPtr grown = SongCatalog.NewArray(items, wanted);
                if (grown == IntPtr.Zero) return false;

                if (length > 0)
                {
                    long bytes = Il2CppInterop.Runtime.IL2CPP.il2cpp_array_get_byte_length(items);
                    int stride = (int)(bytes / length);
                    if (stride > 0)
                    {
                        long copy = (long)length * stride;
                        Buffer.MemoryCopy((void*)(items + Offsets.Runtime.ArrayDataOffset),
                                          (void*)(grown + Offsets.Runtime.ArrayDataOffset), copy, copy);
                    }
                }

                Memory.WritePtr(list + Offsets.Runtime.ListItems, grown);
                items = grown;
            }

            Memory.WritePtr(items + Offsets.Runtime.ArrayDataOffset + count * IntPtr.Size, card);
            Memory.WriteI32(list + Offsets.Runtime.ListSize, count + 1);
            Memory.WriteI32(list + 0x1C, Memory.I32(list + 0x1C) + 1);
            return true;
        }

        private static bool ResolvePackPoolFields()
        {
            if (_packPoolFieldsResolved) return true;
            InitialPooledField = FieldResolver.Lookup("PackSelectScrollContainer", "initialPooledPacks");
            if (InitialPooledField < 0) InitialPooledField = 0x40;
            FreeCardsField = FieldResolver.Lookup("PackSelectScrollContainer", "_WP");
            if (FreeCardsField < 0) FreeCardsField = 0x58;
            ActiveCardsField = FieldResolver.Lookup("PackSelectScrollContainer", "_XP");
            if (ActiveCardsField < 0) ActiveCardsField = 0x68;
            _packPoolFieldsResolved = true;
            return true;
        }

        private static void DetachPackCapacity()
        {
            _packInit?.Detach();
            _packInit = null;
            _packInitTrampoline = null;
        }
    }
}
