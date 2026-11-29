using C2VM.TrafficLightsEnhancement.Systems.TrafficLightSystems.Simulation;
using Unity.Collections;
using Unity.Entities;

namespace C2VM.TrafficLightsEnhancement.Components;

// One timestamp per mappable leader movement, shared by all samples of the group.
public unsafe struct GreenWavePhaseStarts
{
    private const int MaxPhases = global::TrafficLightsEnhancement.Logic.TrafficGroups.TrafficGroupMovementMappingPolicy.MaximumMappedPhaseCount;
    private fixed uint m_Frames[MaxPhases];
    private int m_Seen;

    public int Record(byte phase, uint frame, int previousPeriod, int framesPerTick)
    {
        int index = phase - 1;
        if (index < 0 || index >= MaxPhases) return previousPeriod;
        int bit = 1 << index;
        int period = (m_Seen & bit) == 0 ? previousPeriod
            : (int)(unchecked(frame - m_Frames[index]) / framesPerTick);
        m_Frames[index] = frame;
        m_Seen |= bit;
        return period;
    }
}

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
    private int m_ObservedPeriod;

    private static int Slot(uint frame, int length) => (int)((frame / FramesPerTick) % (uint)length);

    public static void Record(DynamicBuffer<GreenWaveSignalSample> history, Entity leader, uint frame,
        TrafficGroupMasterSignalState state, ref GreenWavePhaseStarts phaseStarts)
    {
        var sample = history[Slot(unchecked(frame - FramesPerTick), history.Length)];
        if (sample.m_Leader != leader || unchecked(frame - sample.m_Frame) != FramesPerTick
            || sample.m_State.SignalGroupCount != state.SignalGroupCount)
        {
            sample = default;
            phaseStarts = default;
        }
        // Starting the same movement again measures a full cycle including its clearance.
        if (state.State == Game.Net.TrafficLightState.Ongoing && state.CustomTimer == 0 && state.CurrentSignalGroup != 0)
            sample.m_ObservedPeriod = phaseStarts.Record(state.CurrentSignalGroup, frame, sample.m_ObservedPeriod, FramesPerTick);
        sample.m_Leader = leader;
        sample.m_Frame = frame;
        sample.m_State = state;
        history[Slot(frame, history.Length)] = sample;
    }

    public static bool TryRead(DynamicBuffer<GreenWaveSignalSample> history, Entity leader, uint frame,
        int delay, out TrafficGroupMasterSignalState state)
    {
        state = default;
        if (history.Length == 0 || leader == Entity.Null)
            return false;
        if (delay < 0)
        {
            int period = ObservedPeriod(history, leader, frame);
            if (period == 0) return false;
            delay = (delay % period + period) % period;
        }
        if (delay >= history.Length) return false;
        uint target = unchecked(frame - (uint)delay * FramesPerTick);
        if (!TryGetSample(history, leader, target, out var sample)) return false;
        state = sample.m_State;
        return true;
    }

    public static int ObservedPeriod(DynamicBuffer<GreenWaveSignalSample> history, Entity leader, uint frame) =>
        history.Length > 0 && TryGetSample(history, leader, frame, out var sample) ? sample.m_ObservedPeriod : 0;

    private static bool TryGetSample(DynamicBuffer<GreenWaveSignalSample> history, Entity leader, uint target,
        out GreenWaveSignalSample sample)
    {
        // The follower may update earlier in the shard rotation than the leader.
        sample = history[Slot(target, history.Length)];
        if (unchecked(target - sample.m_Frame) >= FramesPerTick || sample.m_Leader != leader)
            sample = history[Slot(unchecked(target - FramesPerTick), history.Length)];
        return sample.m_Leader == leader && unchecked(target - sample.m_Frame) < FramesPerTick;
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
