using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dsp.Extract;
using UnityEngine;

namespace Dsp.GameCode;

/// <summary>
/// The graphics card's buffers. The game keeps some of what a save holds only there, such as the place of
/// every solar sail, and reads it back to write it, so here a buffer keeps what it is given.
/// </summary>
public static class UnityBuffers
{
    private sealed record Memory(int Count, int Stride, byte[] Bytes);

    private static readonly ConditionalWeakTable<ComputeBuffer, Memory> Buffers = [];
    private static readonly FieldInfo Pointer = Hidden.Field(typeof(ComputeBuffer), "m_Ptr");

    [StandsInFor("UnityEngine.ComputeBuffer", ".ctor")]
    public static void Create(ComputeBuffer self, int count, int stride, ComputeBufferType type, ComputeBufferMode usage, int stackDepth)
    {
        Buffers.Add(self, new Memory(count, stride, new byte[(long)count * stride]));
        Pointer.SetValue(self, (nint)1);
    }

    [StandsInFor("UnityEngine.ComputeBuffer", "DestroyBuffer")]
    public static void Destroy(ComputeBuffer buffer)
    {
        Buffers.Remove(buffer);
    }

    [StandsInFor("UnityEngine.ComputeBuffer", "IsValidBuffer")]
    public static bool IsValid(ComputeBuffer buffer)
    {
        return Buffers.TryGetValue(buffer, out _);
    }

    [StandsInFor("UnityEngine.ComputeBuffer", "get_count")]
    public static int Count(ComputeBuffer self)
    {
        return Of(self).Count;
    }

    [StandsInFor("UnityEngine.ComputeBuffer", "get_stride")]
    public static int Stride(ComputeBuffer self)
    {
        return Of(self).Stride;
    }

    [StandsInFor("UnityEngine.ComputeBuffer", "InternalSetData")]
    public static void Put(ComputeBuffer self, Array data, int managedBufferStartIndex, int computeBufferStartIndex, int count, int elemSize)
    {
        Bytes(data, managedBufferStartIndex, count, elemSize).CopyTo(Of(self).Bytes.AsSpan(computeBufferStartIndex * elemSize));
    }

    [StandsInFor("UnityEngine.ComputeBuffer", "InternalGetData")]
    public static void Get(ComputeBuffer self, Array data, int managedBufferStartIndex, int computeBufferStartIndex, int count, int elemSize)
    {
        Of(self).Bytes.AsSpan(computeBufferStartIndex * elemSize, count * elemSize).CopyTo(Bytes(data, managedBufferStartIndex, count, elemSize));
    }

    [StandsInFor("Unity.Collections.LowLevel.Unsafe.UnsafeUtility", "IsArrayBlittable")]
    public static bool IsPlain(Array data)
    {
        return true;
    }

    [StandsInFor("Unity.Collections.LowLevel.Unsafe.UnsafeUtility", "SizeOf")]
    public static int Size(Type type)
    {
        return Marshal.SizeOf(type);
    }

    [StandsInFor("UnityEngine.SystemInfo", "get_maxGraphicsBufferSize")]
    public static long LargestBuffer()
    {
        return int.MaxValue;
    }

    private static Memory Of(ComputeBuffer buffer)
    {
        return Buffers.TryGetValue(buffer, out var memory) ? memory : throw new ObjectDisposedException("a graphics buffer that has been released");
    }

    private static Span<byte> Bytes(Array data, int start, int count, int size)
    {
        ref var first = ref MemoryMarshal.GetArrayDataReference(data);
        return MemoryMarshal.CreateSpan(ref Unsafe.AddByteOffset(ref first, (nint)start * size), count * size);
    }
}
