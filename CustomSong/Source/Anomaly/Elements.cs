using System;

namespace CustomSong
{
    internal static class Elements
    {
        internal static bool Read(IntPtr container, out IntPtr items, out int count, out int stride)
        {
            items = IntPtr.Zero;
            count = 0;
            stride = 0;
            if (!Memory.LooksLikeObject(container)) return false;
            string name = Memory.ClassName(container);
            if (name != null && name.EndsWith("[]", StringComparison.Ordinal))
            {
                count = Memory.I32(container + Offsets.Runtime.ArrayLength);
                if (count <= 0 || count > 100000) return false;
                items = container + Offsets.Runtime.ArrayDataOffset;
                stride = FieldResolver.ElementSize(container, name);
                return stride > 0;
            }

            if (!Memory.TryList(container, out items, out count) || count <= 0) return false;
            IntPtr array = Memory.Ptr(container + Offsets.Runtime.ListItems);
            stride = FieldResolver.ElementSize(array, name + ".Item");
            return stride > 0;
        }

        internal static IntPtr At(IntPtr items, int index, int stride)
        {
            IntPtr slot = items + index * stride;
            if (stride != IntPtr.Size) return slot;
            IntPtr reference = Memory.Ptr(slot);
            return Memory.LooksLikeObject(reference) ? reference : IntPtr.Zero;
        }
    }
}
