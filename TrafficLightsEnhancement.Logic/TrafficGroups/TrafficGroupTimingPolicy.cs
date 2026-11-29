using System;

namespace TrafficLightsEnhancement.Logic.TrafficGroups;

public static class TrafficGroupTimingPolicy
{
    public static int WrapOneBasedPhase(int phase, int phaseCount)
    {
        if (phaseCount <= 0 || phase <= 0)
        {
            return 1;
        }

        int wrapped = ((phase - 1) % phaseCount) + 1;
        return wrapped <= 0 ? wrapped + phaseCount : wrapped;
    }

    public static int WrapZeroBasedPhase(int phase, int phaseCount)
    {
        if (phaseCount <= 0)
        {
            return 0;
        }

        int wrapped = phase % phaseCount;
        return wrapped < 0 ? wrapped + phaseCount : wrapped;
    }

    public static float WrapCyclePosition(float cycleTimer, float offset, float cycleLength)
    {
        if (cycleLength <= 0f || float.IsNaN(cycleLength))
        {
            return 0f;
        }

        float position = (cycleTimer - offset) % cycleLength;
        return position < 0f ? position + cycleLength : position;
    }

    public static int CalculateZeroBasedPhaseOffset(float arrivalTime, float cycleLength, int phaseCount)
    {
        if (cycleLength <= 0f || phaseCount <= 0)
        {
            return 0;
        }

        float position = WrapCyclePosition(arrivalTime, 0f, cycleLength);
        int phase = Math.Min((int)(position / cycleLength * phaseCount), phaseCount - 1);
        return SignedOffset(arrivalTime, phase, phaseCount);
    }

    public static int CalculateZeroBasedPhaseOffset(float arrivalTime, float[] leaderPhaseEnds, int memberPhaseCount)
    {
        if (leaderPhaseEnds.Length == 0 || memberPhaseCount <= 1)
        {
            return 0;
        }

        float cycleLength = leaderPhaseEnds[leaderPhaseEnds.Length - 1];
        if (cycleLength <= 0f)
        {
            return 0;
        }

        float position = WrapCyclePosition(arrivalTime, 0f, cycleLength);
        for (int i = 0; i < leaderPhaseEnds.Length; i++)
        {
            if (position < leaderPhaseEnds[i])
            {
                return SignedOffset(arrivalTime, i % memberPhaseCount, memberPhaseCount);
            }
        }
        return 0;
    }

    private static int SignedOffset(float arrivalTime, int phase, int phaseCount) =>
        arrivalTime < 0f && phase != 0 ? phase - phaseCount : phase;

    public static int DetermineOneBasedPhaseFromEvenCycle(float cyclePosition, float cycleLength, int signalGroupCount)
    {
        if (signalGroupCount <= 0)
        {
            return 1;
        }

        float phaseLength = cycleLength / signalGroupCount;
        int phase = (int)(cyclePosition / Math.Max(1f, phaseLength)) + 1;
        return Clamp(phase, 1, signalGroupCount);
    }

    private static int Clamp(int value, int minimum, int maximum)
    {
        if (value < minimum)
        {
            return minimum;
        }

        return value > maximum ? maximum : value;
    }
}
