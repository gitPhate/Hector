using System;
using System.Collections;
using System.Reflection;

namespace Hector
{
    public static class BitArrayExtensionMethods
    {
        //credits: https://stackoverflow.com/a/14354311/4499267
        public static int GetCardinality(this BitArray bitArray)
        {
            int[] ints = new int[(bitArray.Count >> 5) + 1];

            bitArray.CopyTo(ints, 0);

            int count = 0;

            // fix for not truncated bits in last integer that may have been set to true with SetAll()
            ints[^1] &= ~(-1 << (bitArray.Count % 32));

            for (int i = 0; i < ints.Length; i++)
            {

                int c = ints[i];

                // magic (http://graphics.stanford.edu/~seander/bithacks.html#CountBitsSetParallel)
                unchecked
                {
                    c = c - ((c >> 1) & 0x55555555);
                    c = (c & 0x33333333) + ((c >> 2) & 0x33333333);
                    c = ((c + (c >> 4) & 0xF0F0F0F) * 0x1010101) >> 24;
                }

                count += c;

            }

            return count;
        }

        /// <summary>Index of the highest bit set to true in the whole array, or -1 when no bit is set.</summary>
        public static int IndexOfMaxSignificantBit(this BitArray array)
        {
            for (int i = array.Length - 1; i >= 0; i--)
            {
                if (array[i])
                {
                    return i;
                }
            }

            return -1;
        }

        public static bool[] ToArray(this BitArray bitArray)
        {
            bool[] bits = new bool[bitArray.Count];
            bitArray.CopyTo(bits, 0);

            return bits;
        }

        public static byte[] ToByteArray(this BitArray bits)
        {
            int length = Math.Max(1, Math.Ceiling((double)bits.Length / 8).ConvertTo<int>());
            byte[] bytes = new byte[length];
            bits.CopyTo(bytes, 0);
            return bytes;
        }

        public static int[] ToIntArray(this BitArray bits)
        {
            int length = Math.Max(1, Math.Ceiling((double)bits.Length / 32).ConvertTo<int>());
            int[] ints = new int[length];
            bits.CopyTo(ints, 0);
            return ints;
        }
    }
}
