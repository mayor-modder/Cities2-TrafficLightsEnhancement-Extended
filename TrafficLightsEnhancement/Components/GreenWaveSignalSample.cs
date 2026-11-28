using C2VM.TrafficLightsEnhancement.Systems.TrafficLightSystems.Simulation;
using Unity.Collections;
using Unity.Entities;

namespace C2VM.TrafficLightsEnhancement.Components;

// Transient history of actual controller decisions, including amber and clearance states.
[InternalBufferCapacity(0)]
public struct GreenWaveSignalSample : IBufferElementData
{
    public const int UpdateInterval = 4;
    public const int ShardCount = 16;
    private const int FramesPerTick = UpdateInterval * ShardCount;
    // A uint simulation frame timestamps at most this many distinct controller ticks.
    private const int MaxSlots = (int)((1L << 32) / FramesPerTick);

    public static bool CanRetainDelay(int delay) => delay > 0 && delay < MaxSlots - 1;

    private Entity m_Leader;
    private uint m_Frame;
    private TrafficGroupMasterSignalState m_State;

    private static int Slot(uint frame, int length) => (int)((frame / FramesPerTick) % (uint)length);

    public static void Record(DynamicBuffer<GreenWaveSignalSample> history, Entity leader, uint frame,
        TrafficGroupMasterSignalState state)
    {
        history[Slot(frame, history.Length)] = new GreenWaveSignalSample
        {
            m_Leader = leader, m_Frame = frame, m_State = state
        };
    }

    public static bool TryRead(DynamicBuffer<GreenWaveSignalSample> history, Entity leader, uint frame,
        int delay, out TrafficGroupMasterSignalState state)
    {
        state = default;
        if (delay <= 0 || delay >= history.Length || leader == Entity.Null)
            return false;

        uint target = unchecked(frame - (uint)delay * FramesPerTick);
        // The follower may update earlier in the shard rotation than the leader.
        var sample = history[Slot(target, history.Length)];
        if (unchecked(target - sample.m_Frame) >= FramesPerTick || sample.m_Leader != leader)
            sample = history[Slot(unchecked(target - FramesPerTick), history.Length)];
        if (sample.m_Leader != leader || unchecked(target - sample.m_Frame) >= FramesPerTick)
            return false;
        state = sample.m_State;
        return true;
    }

    public static int NextLength(DynamicBuffer<GreenWaveSignalSample> history, int delay, uint frame)
    {
        if (!CanRetainDelay(delay) || history.Length >= delay + 2)
            return history.Length;
        if (history.Length == 0)
            return 4;

        // Grow only as real samples approach eviction. A large requested delay on a
        // newly loaded group should never allocate an entire empty history up front.
        var oldest = history[Slot(unchecked(frame + 2 * FramesPerTick), history.Length)];
        if (oldest.m_Leader == Entity.Null)
            return history.Length;
        uint age = unchecked(frame - oldest.m_Frame) / FramesPerTick;
        return age >= history.Length - 3 && age < history.Length ? history.Length * 2 : history.Length;
    }

    public static void Grow(DynamicBuffer<GreenWaveSignalSample> history, int length)
    {
        using var previous = history.ToNativeArray(Allocator.Temp);
        history.ResizeUninitialized(length);
        for (int i = 0; i < length; i++)
            history[i] = default;
        foreach (var sample in previous)
            if (sample.m_Leader != Entity.Null)
                history[Slot(sample.m_Frame, length)] = sample;
    }
}
