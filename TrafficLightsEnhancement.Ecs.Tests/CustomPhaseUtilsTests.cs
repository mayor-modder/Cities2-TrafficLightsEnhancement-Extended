using C2VM.TrafficLightsEnhancement.Components;
using C2VM.TrafficLightsEnhancement.Utils;
using Xunit;

namespace TrafficLightsEnhancement.Ecs.Tests;

public sealed class CustomPhaseUtilsTests
{
    [Fact]
    public void Edge_movement_comparison_detects_reassigned_phase_but_ignores_delay()
    {
        var initial = new EdgeGroupMask();
        initial.m_PublicCar.m_Left.m_GoGroupMask = 1;
        var edited = initial;
        edited.m_PublicCar.m_Left.m_OpenDelay = 2;
        edited.m_CloseDelay = 3;
        Assert.True(initial.HasSameMovements(edited));

        edited.m_PublicCar.m_Left.m_GoGroupMask = 2;
        Assert.False(initial.HasSameMovements(edited));
    }

    [Fact]
    public void Sublane_movement_comparison_detects_yield_phase_changes()
    {
        var initial = new SubLaneGroupMask();
        initial.m_Track.m_Straight.m_GoGroupMask = 1;
        var edited = initial;
        Assert.True(initial.HasSameMovements(edited));

        edited.m_Track.m_Straight.m_YieldGroupMask = 2;
        Assert.False(initial.HasSameMovements(edited));
    }

    [Fact]
    public void SwapBit_moves_edge_bicycle_go_and_yield_phase_bits()
    {
        var phase = new EdgeGroupMask
        {
            m_Bicycle =
            {
                m_GoGroupMask = 0b_0000_1000,
                m_YieldGroupMask = 0b_0000_0010
            }
        };

        CustomPhaseUtils.SwapBit(ref phase, 3, 1);

        Assert.Equal((ushort)0b_0000_0010, phase.m_Bicycle.m_GoGroupMask);
        Assert.Equal((ushort)0b_0000_1000, phase.m_Bicycle.m_YieldGroupMask);
    }
}
