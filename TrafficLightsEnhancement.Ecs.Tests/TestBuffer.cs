using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Unity.Entities;
using Xunit;

namespace TrafficLightsEnhancement.Ecs.Tests;

internal sealed unsafe class TestBuffer<T> : IDisposable where T : unmanaged
{
    private const int BufferHeaderSize = 16;
    private const int BufferHeaderPointerOffset = 0;
    private const int BufferHeaderLengthOffset = 8;
    private const int BufferHeaderCapacityOffset = 12;

    private readonly IntPtr _header;
    private readonly IntPtr _data;

    public TestBuffer(params T[] elements)
    {
        AssertLayoutCompatible();

        // Unity World allocation calls engine ECalls that are unavailable under dotnet test.
        // DynamicBuffer<T> itself only needs a BufferHeader pointer for these no-resize cases.
        int elementSize = Marshal.SizeOf(typeof(T));
        int capacity = Math.Max(elements.Length, 1);
        _header = Marshal.AllocHGlobal(BufferHeaderSize);
        _data = Marshal.AllocHGlobal(elementSize * capacity);

        Marshal.WriteIntPtr(_header, BufferHeaderPointerOffset, _data);
        Marshal.WriteInt32(_header, BufferHeaderLengthOffset, elements.Length);
        Marshal.WriteInt32(_header, BufferHeaderCapacityOffset, capacity);

        for (int i = 0; i < elements.Length; i++)
        {
            Marshal.StructureToPtr(elements[i], IntPtr.Add(_data, i * elementSize), fDeleteOld: false);
        }

        Buffer = CreateBuffer(_header, capacity);
    }

    public DynamicBuffer<T> Buffer { get; }

    public void Dispose()
    {
        if (_data != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_data);
        }

        if (_header != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_header);
        }
    }

    private static DynamicBuffer<T> CreateBuffer(IntPtr header, int internalCapacity)
    {
        object boxed = default(DynamicBuffer<T>);
        Type bufferType = typeof(DynamicBuffer<T>);
        FieldInfo bufferField = RequireField(bufferType, "m_Buffer");
        FieldInfo capacityField = RequireField(bufferType, "m_InternalCapacity");

        bufferField.SetValue(boxed, Pointer.Box(header.ToPointer(), bufferField.FieldType));
        capacityField.SetValue(boxed, internalCapacity);
        return (DynamicBuffer<T>)boxed;
    }

    public static void AssertLayoutCompatible()
    {
        Type bufferType = typeof(DynamicBuffer<T>);
        FieldInfo bufferField = RequireField(bufferType, "m_Buffer");
        FieldInfo capacityField = RequireField(bufferType, "m_InternalCapacity");

        Assert.True(
            bufferField.FieldType.IsPointer,
            "DynamicBuffer<T>.m_Buffer must remain a pointer field for the synthetic ECS test buffer.");
        Assert.Equal(typeof(int), capacityField.FieldType);

        Type headerType = bufferField.FieldType.GetElementType()
            ?? throw new InvalidOperationException("DynamicBuffer<T>.m_Buffer pointer element type is unavailable.");
        Assert.Equal("Unity.Entities.BufferHeader", headerType.FullName);

        Assert.Equal(8, IntPtr.Size);
        Assert.Equal(BufferHeaderSize, IntPtr.Size + sizeof(int) + sizeof(int));
        AssertBufferHeaderOffset(headerType, "Pointer", BufferHeaderPointerOffset);
        AssertBufferHeaderOffset(headerType, "Length", BufferHeaderLengthOffset);
        AssertBufferHeaderOffset(headerType, "Capacity", BufferHeaderCapacityOffset);
    }

    private static FieldInfo RequireField(Type type, string name)
    {
        return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(type.FullName, name);
    }

    private static void AssertBufferHeaderOffset(Type headerType, string fieldName, int expectedOffset)
    {
        int actualOffset = Marshal.OffsetOf(headerType, fieldName).ToInt32();
        Assert.Equal(expectedOffset, actualOffset);
    }
}
