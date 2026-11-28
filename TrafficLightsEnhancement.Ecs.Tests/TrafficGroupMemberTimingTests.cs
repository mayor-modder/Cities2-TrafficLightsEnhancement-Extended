using C2VM.TrafficLightsEnhancement.Components;
using C2VM.TrafficLightsEnhancement.Systems.TrafficLightSystems.Simulation;
using Game.Net;
using Unity.Entities;
using Patterns = C2VM.TrafficLightsEnhancement.Components.CustomTrafficLights.Patterns;
using Xunit;

namespace TrafficLightsEnhancement.Ecs.Tests;

public sealed class TrafficGroupMemberTimingTests
{
    [Fact]
    public void Lane_rebuild_comparison_ignores_live_signal_state_and_detects_reassigned_movements()
    {
        var lane = new Entity { Index = 1, Version = 1 };
        var signal = new LaneSignal { m_GroupMask = 1 };
        var saved = new GreenWaveLeaderLaneAssignment(lane, default, signal, default);
        signal.m_Signal = LaneSignalType.Go;
        Assert.True(saved.Matches(new GreenWaveLeaderLaneAssignment(lane, default, signal, default)));
        Assert.False(saved.Matches(new GreenWaveLeaderLaneAssignment(
            new Entity { Index = 1, Version = 2 }, default, signal, default)));
        Assert.False(saved.Matches(new GreenWaveLeaderLaneAssignment(
            lane, default, signal, new ExtraLaneSignal { m_YieldGroupMask = 1 })));

        signal.m_GroupMask = 2;
        Assert.False(saved.Matches(new GreenWaveLeaderLaneAssignment(lane, default, signal, default)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(0, 2)]
    public void Changing_only_the_pending_group_during_green_preserves_the_active_movement(byte previousNext, byte next)
    {
        var lights = new TrafficLights { m_State = TrafficLightState.Ongoing, m_CurrentSignalGroup = 1, m_NextSignalGroup = previousNext };
        var custom = new CustomTrafficLights();
        var master = new TrafficGroupMasterSignalState(TrafficLightState.Ongoing, 1, next, 2, 8, 2);
        CustomStateMachine.ApplyMappedSignalState(ref lights, ref custom, master, 1, next, 0, customLeader: true);
        Assert.Equal(TrafficLightState.Ongoing, lights.m_State);
        Assert.Equal(1, lights.m_CurrentSignalGroup);
        Assert.Equal(next, lights.m_NextSignalGroup);
        Assert.Equal(8u, custom.m_Timer);
    }

    [Fact]
    public void Advance_period_follows_recurring_movements_after_an_optional_movement_loses_demand()
    {
        using var samples = new TestBuffer<GreenWaveSignalSample>(new GreenWaveSignalSample[16]);
        GreenWavePhaseStarts starts = default;
        var leader = new Entity { Index = 1, Version = 1 };
        const uint stride = GreenWaveSignalSample.UpdateInterval * GreenWaveSignalSample.ShardCount;
        for (uint tick = 0; tick <= 22; tick++)
        {
            byte phase = tick < 3 ? (byte)1 : (byte)(2 + ((tick - 3) / 5) % 2);
            uint timer = tick < 3 ? tick : (tick - 3) % 5;
            var state = new TrafficGroupMasterSignalState(TrafficLightState.Ongoing, phase, 0, 0, timer, 3);
            GreenWaveSignalSample.Record(samples.Buffer, leader, tick * stride, state, ref starts);
        }
        Assert.Equal(10, GreenWaveSignalSample.ObservedPeriod(samples.Buffer, leader, 22 * stride));
        Assert.True(GreenWaveSignalSample.TryRead(samples.Buffer, leader, 22 * stride, -1, out var advance));
        Assert.Equal(2, advance.CurrentSignalGroup);
        Assert.Equal(0u, advance.CustomTimer);
    }

    [Fact]
    public void One_tick_advance_matches_the_next_actual_fixed_controller_update()
    {
        var leader = new Entity { Index = 1, Version = 1 };
        var custom = new CustomTrafficLights(Patterns.CustomPhase, CustomTrafficLights.TrafficMode.FixedTimed);
        var phase = new CustomPhaseData { m_MinimumDuration = 10, m_MaximumDuration = 10 };
        using var phases = new TestBuffer<CustomPhaseData>(phase, phase);
        using var samples = new TestBuffer<GreenWaveSignalSample>(new GreenWaveSignalSample[64]);
        GreenWavePhaseStarts starts = default;
        var member = new TrafficGroupMember { m_SignalDelay = -1 };
        member.RefreshGreenWaveTiming(GroupClock(0, 20), [10, 20], 2, Patterns.CustomPhase);
        var lights = new TrafficLights { m_SignalGroupCount = 2, m_State = TrafficLightState.Ongoing, m_CurrentSignalGroup = 1 };
        const uint stride = GreenWaveSignalSample.UpdateInterval * GreenWaveSignalSample.ShardCount;
        for (uint tick = 0; tick < 80; tick++)
        {
            GreenWaveSignalSample.Record(samples.Buffer, leader, tick * stride,
                new TrafficGroupMasterSignalState(lights.m_State, lights.m_CurrentSignalGroup, lights.m_NextSignalGroup,
                    lights.m_Timer, custom.m_Timer, lights.m_SignalGroupCount), ref starts);
            CustomStateMachine.UpdateTrafficLightState(ref lights, ref custom, phases.Buffer);
            if (tick < 52) continue;
            Assert.True(GreenWaveSignalSample.TryRead(samples.Buffer, leader, tick * stride, member.GreenWaveHistoryDelay, out var advance));
            Assert.Equal(lights.m_State, advance.State);
            Assert.Equal(lights.m_CurrentSignalGroup, advance.CurrentSignalGroup);
            Assert.Equal(lights.m_NextSignalGroup, advance.NextSignalGroup);
            Assert.Equal(custom.m_Timer, advance.CustomTimer);
        }
    }

    private static TrafficGroup GroupClock(float timer, float length) =>
        new TrafficGroup { m_CycleTimer = timer, m_CycleLength = length };

    [Theory]
    [InlineData(20, 20)]
    [InlineData(21, 21)]
    [InlineData(-1, -1)]
    public void Replay_preserves_the_signed_request_until_sampling(int delay, int expected)
    {
        var member = new TrafficGroupMember { m_SignalDelay = delay };
        member.RefreshGreenWaveTiming(GroupClock(0, 20), [10, 20], 2, Patterns.CustomPhase);
        Assert.Equal(expected, member.GreenWaveHistoryDelay);
    }

    [Fact]
    public void History_grows_as_samples_arrive_and_extra_local_phases_do_not_change_shared_intervals()
    {
        using var samples = new TestBuffer<GreenWaveSignalSample>(new GreenWaveSignalSample[4]);
        var history = samples.Buffer;
        var leader = new Entity { Index = 1, Version = 1 };
        Assert.Equal(4, GreenWaveSignalSample.NextLength(history, 100_000, 0));
        GreenWavePhaseStarts starts = default;
        GreenWaveSignalSample.Record(history, leader, 0, default, ref starts);
        uint twoTicks = 2 * GreenWaveSignalSample.UpdateInterval * GreenWaveSignalSample.ShardCount;
        Assert.Equal(8, GreenWaveSignalSample.NextLength(history, 100_000, twoTicks));
        var member = new TrafficGroupMember { m_SignalDelay = 8 };
        var group = GroupClock(0, 20);
        group.m_MasterSignalGroupCount = 2;
        member.RefreshGreenWaveTiming(group, [20], 3, Patterns.Vanilla);
        Assert.Equal(0, member.m_PhaseOffset);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void Switching_replay_timelines_clears_the_old_green_before_opening_the_new_one(byte oldPhase, byte newPhase)
    {
        var lights = new TrafficLights { m_State = TrafficLightState.Ongoing, m_CurrentSignalGroup = oldPhase };
        var custom = new CustomTrafficLights();
        var target = new TrafficGroupMasterSignalState(TrafficLightState.Ongoing, newPhase, 0, 3, 12, 2);
        foreach (var state in new[] { TrafficLightState.Ending, TrafficLightState.Changing, TrafficLightState.Beginning, TrafficLightState.Ongoing })
        {
            var disposition = CustomStateMachine.ApplyMappedSignalState(ref lights, ref custom, target, newPhase, 0, 0, customLeader: true);
            Assert.Equal(state == TrafficLightState.Ongoing
                ? global::TrafficLightsEnhancement.Logic.TrafficGroups.TrafficGroupLockstepSyncDisposition.Applied
                : global::TrafficLightsEnhancement.Logic.TrafficGroups.TrafficGroupLockstepSyncDisposition.Clearing, disposition);
            Assert.Equal(state, lights.m_State);
            if (state == TrafficLightState.Ending || state == TrafficLightState.Changing)
            {
                Assert.Equal(oldPhase, lights.m_CurrentSignalGroup);
                Assert.Equal(0, lights.m_NextSignalGroup);
            }
        }
        Assert.Equal(newPhase, lights.m_CurrentSignalGroup);
        Assert.Equal(12u, custom.m_Timer);
    }

    [Fact]
    public void Continuous_custom_replay_copies_the_leaders_clearance_sequence_without_extra_ticks()
    {
        var lights = new TrafficLights { m_State = TrafficLightState.Ongoing, m_CurrentSignalGroup = 2 };
        var custom = new CustomTrafficLights();
        foreach (var state in new[] { TrafficLightState.Ending, TrafficLightState.Changing, TrafficLightState.Beginning, TrafficLightState.Ongoing })
        {
            byte current = state == TrafficLightState.Ongoing ? (byte)1 : (byte)2;
            byte next = state == TrafficLightState.Ongoing ? (byte)0 : (byte)1;
            var target = new TrafficGroupMasterSignalState(state, current, next, 3, 8, 2);
            CustomStateMachine.ApplyMappedSignalState(ref lights, ref custom, target, current, next, 0, customLeader: true);
            Assert.Equal(state, lights.m_State);
            Assert.Equal(current, lights.m_CurrentSignalGroup);
            Assert.Equal(next, lights.m_NextSignalGroup);
            Assert.Equal(8u, custom.m_Timer);
        }
    }

    [Fact]
    public void Custom_green_wave_delays_the_leaders_actual_phase_and_clearance_state()
    {
        var leader = new Entity { Index = 1, Version = 1 };
        var member = new TrafficGroupMember { m_LeaderEntity = leader, m_SignalDelay = 20 };
        member.RefreshGreenWaveTiming(GroupClock(30, 35), [30, 35], 2, Patterns.CustomPhase);
        using var samples = new TestBuffer<GreenWaveSignalSample>(new GreenWaveSignalSample[32]);
        GreenWavePhaseStarts starts = default;
        var history = samples.Buffer;
        const uint stride = GreenWaveSignalSample.UpdateInterval * GreenWaveSignalSample.ShardCount;
        for (uint tick = 0; tick <= 51; tick++)
        {
            bool second = tick % 35 >= 30;
            bool ending = tick % 35 == 29;
            var actual = new TrafficGroupMasterSignalState(ending ? TrafficLightState.Ending : TrafficLightState.Ongoing,
                second ? (byte)2 : (byte)1, ending ? (byte)2 : (byte)0, 3, tick, 2);
            GreenWaveSignalSample.Record(history, leader, tick * stride + 8, actual, ref starts);
            if (tick == 30 || tick == 49 || tick == 50)
            {
                Assert.True(GreenWaveSignalSample.TryRead(history, leader, tick * stride + 8, member.GreenWaveHistoryDelay, out var delayed));
                Assert.Equal(tick - 20, delayed.CustomTimer);
                Assert.Equal(tick == 50 ? 2 : 1, delayed.CurrentSignalGroup);
                Assert.Equal(tick == 49 ? 2 : 0, delayed.NextSignalGroup);
                Assert.Equal(tick == 49 ? TrafficLightState.Ending : TrafficLightState.Ongoing, delayed.State);
                Assert.True(GreenWaveSignalSample.TryRead(history, leader, tick * stride + 4, member.GreenWaveHistoryDelay, out var earlierShard));
                Assert.Equal(tick - 21, earlierShard.CustomTimer);
            }
        }
    }

    [Fact]
    public void Live_timing_inputs_invalidate_the_offset_after_road_edits_or_pattern_changes()
    {
        var group = GroupClock(5, 35);
        float[] ends = [30, 35];
        var member = new TrafficGroupMember { m_SignalDelay = 20 };
        member.RefreshGreenWaveTiming(group, ends, 2, Patterns.Vanilla);
        Assert.Equal(1, member.m_PhaseOffset);
        Assert.False(member.NeedsGreenWaveRefresh(2, Patterns.Vanilla, group.m_MasterSignalGroupCount));
        Assert.True(member.NeedsGreenWaveRefresh(3, Patterns.Vanilla, group.m_MasterSignalGroupCount));
        Assert.True(member.NeedsGreenWaveRefresh(2, Patterns.CustomPhase, group.m_MasterSignalGroupCount));
        Assert.True(member.NeedsGreenWaveRefresh(2, Patterns.Vanilla, 2));
        member.RefreshGreenWaveTiming(group, ends, 2, Patterns.CustomPhase);
        Assert.Equal(0, member.m_PhaseOffset);
    }

    [Fact]
    public void Merged_group_clock_wraps_the_follower_timer_at_the_group_length()
    {
        var group = new TrafficGroup { m_CycleLength = 30, m_CycleTimer = 25 };
        var member = new TrafficGroupMember { m_SignalDelay = 1 };
        member.RefreshGreenWaveTiming(group, [10, 20], 2, Patterns.CustomPhase);
        Assert.Equal(24f, member.m_MemberCycleTimer);
        group.m_CycleTimer++;
        member.RefreshGreenWaveTiming(group, [10, 20], 2, Patterns.CustomPhase);
        Assert.Equal(25f, member.m_MemberCycleTimer);
    }

    [Fact]
    public void Follower_recovers_its_third_phase_offset_when_its_phase_count_catches_up()
    {
        var member = new TrafficGroupMember { m_SignalDelay = 25 };
        var group = GroupClock(5, 30);
        float[] ends = [10, 20, 30];
        member.RefreshGreenWaveTiming(group, ends, 2, Patterns.CustomPhase);
        Assert.Equal(0, member.m_PhaseOffset);
        member.RefreshGreenWaveTiming(group, ends, 3, Patterns.CustomPhase);
        Assert.Equal(2, member.m_PhaseOffset);
        Assert.Equal(25, member.m_SignalDelay);
        Assert.Equal(10f, member.m_MemberCycleTimer);
    }

    [Theory]
    [InlineData(Patterns.Vanilla, 1)]
    [InlineData(Patterns.SplitPhasing, 1)]
    [InlineData(Patterns.CustomPhase, 0)]
    public void Placeholder_buffer_defines_phase_boundaries_only_for_a_custom_leader(Patterns leaderPattern, int expectedOffset)
    {
        var placeholder = new CustomPhaseData();
        var member = new TrafficGroupMember { m_SignalDelay = 12 };

        member.RefreshGreenWaveTiming(GroupClock(5, 20), [placeholder.m_MaximumDuration], 2, leaderPattern);

        Assert.Equal(expectedOffset, member.m_PhaseOffset);
        Assert.Equal(13f, member.m_MemberCycleTimer);
        Assert.Equal(12, member.m_SignalDelay);
    }

    [Fact]
    public void Swapping_unequal_leader_phases_changes_the_offset_at_the_same_delay()
    {
        var member = new TrafficGroupMember { m_SignalDelay = 20 };
        member.RefreshGreenWaveTiming(GroupClock(0, 35), [30, 35], 2, Patterns.CustomPhase);
        Assert.Equal(0, member.m_PhaseOffset);
        member.RefreshGreenWaveTiming(GroupClock(0, 35), [5, 35], 2, Patterns.CustomPhase);
        Assert.Equal(1, member.m_PhaseOffset);
        Assert.Equal(20, member.m_SignalDelay);
    }

    [Fact]
    public void Shortening_the_cycle_wraps_the_group_clock_and_preserves_the_follower_delay_on_the_next_tick()
    {
        var group = new TrafficGroup { m_CycleLength = 60f, m_CycleTimer = 50f };
        var member = new TrafficGroupMember { m_SignalDelay = 5 };
        group.SetCycleLength(30f);
        Assert.Equal(20f, group.m_CycleTimer);
        Assert.Equal(30f, group.m_CycleLength);
        member.RefreshGreenWaveTiming(group, [15, 30], 2, Patterns.CustomPhase);
        Assert.Equal(15f, member.m_MemberCycleTimer);
        group.m_CycleTimer++;
        member.RefreshGreenWaveTiming(group, [15, 30], 2, Patterns.CustomPhase);
        Assert.Equal(16f, member.m_MemberCycleTimer);
    }

    [Fact]
    public void Shortening_the_cycle_moves_a_delayed_follower_to_the_next_phase()
    {
        var member = new TrafficGroupMember { m_SignalDelay = 20 };

        member.RefreshGreenWaveTiming(GroupClock(5, 60), leaderPhaseEnds: [30, 60], phaseCount: 2, leaderPattern: Patterns.CustomPhase);
        Assert.Equal(0, member.m_PhaseOffset);
        Assert.Equal(45f, member.m_MemberCycleTimer);

        member.RefreshGreenWaveTiming(GroupClock(5, 30), leaderPhaseEnds: [15, 30], phaseCount: 2, leaderPattern: Patterns.CustomPhase);
        Assert.Equal(1, member.m_PhaseOffset);
        Assert.Equal(15f, member.m_MemberCycleTimer);
        Assert.Equal(20, member.m_SignalDelay);
    }

    [Fact]
    public void Arrival_twenty_ticks_into_a_thirty_five_tick_cycle_is_still_in_the_long_first_phase()
    {
        var member = new TrafficGroupMember { m_SignalDelay = 20 };
        member.RefreshGreenWaveTiming(GroupClock(5, 35), leaderPhaseEnds: [30, 35], phaseCount: 2, leaderPattern: Patterns.CustomPhase);
        Assert.Equal(0, member.m_PhaseOffset);
        Assert.Equal(20f, member.m_MemberCycleTimer);
        Assert.Equal(20, member.m_SignalDelay);
    }

    [Fact]
    public void Main_phase_start_shifts_arrival_without_changing_the_signed_signal_delay()
    {
        var member = new TrafficGroupMember { m_SignalDelay = -5 };
        member.RefreshGreenWaveTiming(GroupClock(28, 30), leaderPhaseEnds: [15, 30], phaseCount: 2, leaderPattern: Patterns.CustomPhase, mainPhaseStartTime: 20);

        Assert.Equal(1, member.m_PhaseOffset);
        Assert.Equal(3f, member.m_MemberCycleTimer);
        Assert.Equal(-5, member.m_SignalDelay);
    }
}
