using System.Runtime.CompilerServices;
using Dsp.Extract;

namespace Dsp.GameCode;

/// <summary>Unity's copying of memory, with which the game reads and writes a save's long lists.</summary>
public static unsafe class UnityMemory
{
    [StandsInFor("Unity.Collections.LowLevel.Unsafe.UnsafeUtility", "MemCpy")]
    public static void Copy(void* destination, void* source, long size)
    {
        Buffer.MemoryCopy(source, destination, size, size);
    }

    [StandsInFor("Unity.Collections.LowLevel.Unsafe.UnsafeUtility", "MemClear")]
    public static void Clear(void* destination, long size)
    {
        Set(destination, 0, size);
    }

    [StandsInFor("Unity.Collections.LowLevel.Unsafe.UnsafeUtility", "MemSet")]
    public static void Set(void* destination, byte value, long size)
    {
        for (var done = 0L; done < size; done += int.MaxValue)
        {
            Unsafe.InitBlockUnaligned((byte*)destination + done, value, (uint)Math.Min(int.MaxValue, size - done));
        }
    }
}
