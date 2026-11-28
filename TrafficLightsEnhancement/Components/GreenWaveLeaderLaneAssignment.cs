using Game.Net;
using Game.Pathfind;
using Unity.Entities;

namespace C2VM.TrafficLightsEnhancement.Components;

public struct GreenWaveLeaderLanesRebuilt : IComponentData { }

// Runtime snapshot of the lanes and phase assignments used to interpret leader samples.
[InternalBufferCapacity(0)]
public struct GreenWaveLeaderLaneAssignment : IBufferElementData
{
    private Entity m_Lane;
    private PathNode m_Start;
    private PathNode m_End;
    private Entity m_SourceLane;
    private ushort m_GoMask;
    private ushort m_YieldMask;
    private ushort m_IgnorePriorityMask;

    public GreenWaveLeaderLaneAssignment(Entity laneEntity, Lane lane, LaneSignal signal, ExtraLaneSignal extra)
    {
        m_Lane = laneEntity;
        m_Start = lane.m_StartNode;
        m_End = lane.m_EndNode;
        m_SourceLane = extra.m_SourceSubLane;
        m_GoMask = signal.m_GroupMask;
        m_YieldMask = extra.m_YieldGroupMask;
        m_IgnorePriorityMask = extra.m_IgnorePriorityGroupMask;
    }

    public bool Matches(in GreenWaveLeaderLaneAssignment other) =>
        m_Lane == other.m_Lane && m_Start.Equals(other.m_Start) && m_End.Equals(other.m_End)
        && m_SourceLane == other.m_SourceLane && m_GoMask == other.m_GoMask
        && m_YieldMask == other.m_YieldMask && m_IgnorePriorityMask == other.m_IgnorePriorityMask;
}
