using C2VM.TrafficLightsEnhancement.Components;
using Xunit;

namespace TrafficLightsEnhancement.Ecs.Tests;

public sealed class TrafficGroupMemberTimingTests
{
    [Fact]
    public void Shortening_the_cycle_moves_a_delayed_follower_to_the_next_phase()
    {
        var member = new TrafficGroupMember { m_SignalDelay = 20 };

        member.RefreshGreenWaveTiming(cycleTimer: 5, leaderPhaseEnds: [30, 60], phaseCount: 2);
        Assert.Equal(0, member.m_PhaseOffset);
        Assert.Equal(45f, member.m_MemberCycleTimer);

        member.RefreshGreenWaveTiming(cycleTimer: 5, leaderPhaseEnds: [15, 30], phaseCount: 2);
        Assert.Equal(1, member.m_PhaseOffset);
        Assert.Equal(15f, member.m_MemberCycleTimer);
        Assert.Equal(20, member.m_SignalDelay);
    }

    [Fact]
    public void Arrival_twenty_ticks_into_a_thirty_five_tick_cycle_is_still_in_the_long_first_phase()
    {
        var member = new TrafficGroupMember { m_SignalDelay = 20 };
        member.RefreshGreenWaveTiming(cycleTimer: 5, leaderPhaseEnds: [30, 35], phaseCount: 2);
        Assert.Equal(0, member.m_PhaseOffset);
        Assert.Equal(20f, member.m_MemberCycleTimer);
        Assert.Equal(20, member.m_SignalDelay);
    }

    [Fact]
    public void Main_phase_start_shifts_arrival_without_changing_the_signed_signal_delay()
    {
        var member = new TrafficGroupMember { m_SignalDelay = -5 };
        member.RefreshGreenWaveTiming(cycleTimer: 28, leaderPhaseEnds: [15, 30], phaseCount: 2, mainPhaseStartTime: 20);

        Assert.Equal(1, member.m_PhaseOffset);
        Assert.Equal(3f, member.m_MemberCycleTimer);
        Assert.Equal(-5, member.m_SignalDelay);
    }
}
