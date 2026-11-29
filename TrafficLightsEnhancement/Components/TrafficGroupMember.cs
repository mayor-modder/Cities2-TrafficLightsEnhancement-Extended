using C2VM.TrafficLightsEnhancement.Systems.Serialization;
using Colossal.Serialization.Entities;
using TrafficLightsEnhancement.Logic.TrafficGroups;
using Unity.Entities;

namespace C2VM.TrafficLightsEnhancement.Components;

public struct TrafficGroupMember : IComponentData, ISerializable
{
    public Entity m_GroupEntity;
    public Entity m_LeaderEntity;
    public int m_GroupIndex;
    public float m_DistanceToGroupCenter;
    public float m_DistanceToLeader;
    /// <summary>
    /// Signed zero-based phase offset. Wrap before converting to a one-based signal group.
    /// </summary>
    public int m_PhaseOffset;
    public int m_SignalDelay;
    public float m_MemberCycleTimer;
    public bool m_IsGroupLeader;

    // Runtime inputs to the saved offset. Road initialization can change these between UI edits.
    private Entity m_TimingLeader;
    private int m_TimingPhaseCount;
    private int m_TimingLeaderPhaseCount;
    private CustomTrafficLights.Patterns m_TimingLeaderPattern;
    public int GreenWaveHistoryDelay { get; private set; }

    // Shared by normal load validation and legacy migration. Signal delays can be negative.
    public bool NormalizeLoadedValues()
    {
        bool changed = false;
        if (m_PhaseOffset < -300 || m_PhaseOffset > 300)
        {
            m_PhaseOffset = 0;
            changed = true;
        }
        if (m_GroupIndex < 0)
        {
            m_GroupIndex = 0;
            changed = true;
        }
        if (m_DistanceToGroupCenter < 0)
        {
            m_DistanceToGroupCenter = 0;
            changed = true;
        }
        if (m_DistanceToLeader < 0)
        {
            m_DistanceToLeader = 0;
            changed = true;
        }
        return changed;
    }

    public void ClearGreenWaveTimingInputs()
    {
        m_TimingLeader = Entity.Null;
        m_TimingPhaseCount = 0;
        m_TimingLeaderPhaseCount = 0;
        m_TimingLeaderPattern = default;
        GreenWaveHistoryDelay = 0;
    }

    public bool NeedsGreenWaveRefresh(int phaseCount, CustomTrafficLights.Patterns leaderPattern, int liveLeaderPhaseCount) =>
        m_TimingLeader != m_LeaderEntity || m_TimingPhaseCount != phaseCount || m_TimingLeaderPattern != leaderPattern
        || m_TimingLeaderPhaseCount != liveLeaderPhaseCount;

    public void RefreshGreenWaveTiming(in TrafficGroup group, float[] leaderPhaseEnds, int phaseCount,
        CustomTrafficLights.Patterns leaderPattern, float mainPhaseStartTime = 0f)
    {
        m_TimingLeader = m_LeaderEntity;
        m_TimingPhaseCount = phaseCount;
        m_TimingLeaderPhaseCount = group.m_MasterSignalGroupCount;
        m_TimingLeaderPattern = leaderPattern;
        float cycleLength = leaderPhaseEnds.Length == 0 ? 0f : leaderPhaseEnds[leaderPhaseEnds.Length - 1];
        float arrivalTime = mainPhaseStartTime + m_SignalDelay;
        GreenWaveHistoryDelay = 0;
        if (leaderPattern == CustomTrafficLights.Patterns.CustomPhase)
        {
            // Replay resolves advances once it has measured a complete controller cycle.
            double delay = (double)m_SignalDelay + mainPhaseStartTime;
            GreenWaveHistoryDelay = (int)System.Math.Max(int.MinValue, System.Math.Min(delay, int.MaxValue));
        }
        // Group setup also gives vanilla and predefined leaders a placeholder phase buffer.
        if (leaderPattern == CustomTrafficLights.Patterns.CustomPhase)
        {
            int sharedCount = System.Math.Min(phaseCount, leaderPhaseEnds.Length);
            m_PhaseOffset = TrafficGroupTimingPolicy.CalculateZeroBasedPhaseOffset(arrivalTime, leaderPhaseEnds, sharedCount);
        }
        else
        {
            int sharedCount = group.m_MasterSignalGroupCount == 0 ? phaseCount : System.Math.Min(phaseCount, (int)group.m_MasterSignalGroupCount);
            m_PhaseOffset = TrafficGroupTimingPolicy.CalculateZeroBasedPhaseOffset(arrivalTime, cycleLength, sharedCount);
        }
        m_MemberCycleTimer = TrafficGroupTimingPolicy.WrapCyclePosition(group.m_CycleTimer, m_SignalDelay, group.m_CycleLength);
    }

    public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
    {
        writer.Write(TLEDataVersion.V2);
        writer.Write(m_GroupEntity);
        writer.Write(m_LeaderEntity);
        writer.Write(m_GroupIndex);
        writer.Write(m_DistanceToGroupCenter);
        writer.Write(m_DistanceToLeader);
        writer.Write(m_PhaseOffset);
        writer.Write(m_SignalDelay);
        writer.Write(m_MemberCycleTimer);
        writer.Write(m_IsGroupLeader);
    }

    public void Deserialize<TReader>(TReader reader) where TReader : IReader
    {
        ClearGreenWaveTimingInputs();
        reader.Read(out int version);  // Read but validate if needed
        reader.Read(out m_GroupEntity);
        reader.Read(out m_LeaderEntity);
        reader.Read(out m_GroupIndex);
        reader.Read(out m_DistanceToGroupCenter);
        reader.Read(out m_DistanceToLeader);
        reader.Read(out m_PhaseOffset);
        reader.Read(out m_SignalDelay);
        if (version >= TLEDataVersion.V2)
        {
            reader.Read(out m_MemberCycleTimer);
        }
        else
        {
            m_MemberCycleTimer = 0f;
        }
        reader.Read(out m_IsGroupLeader);
    }


    public TrafficGroupMember()
    {
        m_GroupEntity = Entity.Null;
        m_LeaderEntity = Entity.Null;
        m_GroupIndex = -1;
        m_DistanceToGroupCenter = 0f;
        m_DistanceToLeader = 0f;
        m_PhaseOffset = 0;
        m_SignalDelay = 0;
        m_MemberCycleTimer = 0f;
        m_IsGroupLeader = false;
    }

    public TrafficGroupMember(Entity groupEntity, Entity leaderEntity, int groupIndex, float distanceToCenter = 0f, float distanceToLeader = 0f, int phaseOffset = 0, int signalDelay = 0, float memberCycleTimer = 0f, bool isGroupLeader = false)
    {
        m_GroupEntity = groupEntity;
        m_LeaderEntity = leaderEntity;
        m_GroupIndex = groupIndex;
        m_DistanceToGroupCenter = distanceToCenter;
        m_DistanceToLeader = distanceToLeader;
        m_PhaseOffset = phaseOffset;
        m_SignalDelay = signalDelay;
        m_MemberCycleTimer = memberCycleTimer;
        m_IsGroupLeader = isGroupLeader;
    }
}
