using C2VM. TrafficLightsEnhancement. Components;
using Game.Net;
using TrafficLightsEnhancement.Logic.TrafficGroups;
using TrafficLightsEnhancement.Logic.Tsp;
using Unity.Collections;
using Unity. Entities;
using Unity.Mathematics;

namespace C2VM.TrafficLightsEnhancement.Systems. TrafficLightSystems. Simulation
{
    public struct CustomStateMachine
    {
        public static bool UpdateTrafficLightState(ref TrafficLights trafficLights, ref CustomTrafficLights customTrafficLights, DynamicBuffer<CustomPhaseData> customPhaseDataBuffer)
        {
            TspPedestrianFairnessState pedestrianFairnessState = TspPedestrianFairnessState.None;
            TspVehicleFairnessState vehicleFairnessState = TspVehicleFairnessState.None;
            return UpdateTrafficLightState(ref trafficLights, ref customTrafficLights, customPhaseDataBuffer, customPhaseDataBuffer, default, false, default, ref pedestrianFairnessState, ref vehicleFairnessState, out _);
        }

        public static bool UpdateTrafficLightState(ref TrafficLights trafficLights, ref CustomTrafficLights customTrafficLights, DynamicBuffer<CustomPhaseData> customPhaseDataBuffer, DynamicBuffer<CustomPhaseData> settingsPhaseDataBuffer)
        {
            TspPedestrianFairnessState pedestrianFairnessState = TspPedestrianFairnessState.None;
            TspVehicleFairnessState vehicleFairnessState = TspVehicleFairnessState.None;
            return UpdateTrafficLightState(ref trafficLights, ref customTrafficLights, customPhaseDataBuffer, settingsPhaseDataBuffer, default, false, default, ref pedestrianFairnessState, ref vehicleFairnessState, out _);
        }

        public static bool UpdateTrafficLightState(
            ref TrafficLights trafficLights,
            ref CustomTrafficLights customTrafficLights,
            DynamicBuffer<CustomPhaseData> customPhaseDataBuffer,
            DynamicBuffer<CustomPhaseData> settingsPhaseDataBuffer,
            C2VM.TrafficLightsEnhancement.Components.TransitSignalPrioritySettings tspSettings,
            bool hasTspRequest,
            TransitSignalPriorityRequest tspRequest,
            out TspOverrideSelection tspSelection)
        {
            TspPedestrianFairnessState pedestrianFairnessState = TspPedestrianFairnessState.None;
            TspVehicleFairnessState vehicleFairnessState = TspVehicleFairnessState.None;
            return UpdateTrafficLightState(
                ref trafficLights,
                ref customTrafficLights,
                customPhaseDataBuffer,
                settingsPhaseDataBuffer,
                tspSettings,
                hasTspRequest,
                tspRequest,
                ref pedestrianFairnessState,
                ref vehicleFairnessState,
                out tspSelection);
        }

        public static bool UpdateTrafficLightState(
            ref TrafficLights trafficLights,
            ref CustomTrafficLights customTrafficLights,
            DynamicBuffer<CustomPhaseData> customPhaseDataBuffer,
            DynamicBuffer<CustomPhaseData> settingsPhaseDataBuffer,
            C2VM.TrafficLightsEnhancement.Components.TransitSignalPrioritySettings tspSettings,
            bool hasTspRequest,
            TransitSignalPriorityRequest tspRequest,
            ref TspPedestrianFairnessState pedestrianFairnessState,
            ref TspVehicleFairnessState vehicleFairnessState,
            out TspOverrideSelection tspSelection)
        {
            tspSelection = default;

            if (trafficLights.m_State == TrafficLightState. None || trafficLights.m_State == TrafficLightState. Extending || trafficLights.m_State == TrafficLightState.Extended)
            {
                trafficLights.m_State = TrafficLightState.Beginning;
                trafficLights.m_CurrentSignalGroup = 0;
                trafficLights.m_NextSignalGroup = GetNextSignalGroup(
                    trafficLights.m_CurrentSignalGroup,
                    settingsPhaseDataBuffer,
                    customTrafficLights,
                    out _,
                    out tspSelection,
                    hasTspRequest,
                    tspRequest,
                    ref pedestrianFairnessState,
                    ref vehicleFairnessState);
                trafficLights.m_Timer = 0;
                customTrafficLights.m_Timer = 0;
                return true;
            }
            else if (trafficLights.m_State == TrafficLightState. Beginning)
            {
                if (trafficLights.m_NextSignalGroup <= 0)
                {
                    trafficLights.m_State = TrafficLightState. None; 
                    return true;
                }
                trafficLights.m_State = TrafficLightState. Ongoing;
                trafficLights. m_CurrentSignalGroup = trafficLights.m_NextSignalGroup;
                trafficLights.m_NextSignalGroup = 0;
                trafficLights.m_Timer = 0;
                customTrafficLights. m_Timer = 0;
                for (int i = 0; i < customPhaseDataBuffer.Length; i++)
                {
                    CustomPhaseData phase = customPhaseDataBuffer[i];
                    if (trafficLights.m_CurrentSignalGroup == i + 1)
                    {
                        phase.m_TurnsSinceLastRun = 0;
                        phase.m_LowFlowTimer = 0;
                        phase.m_LowPriorityTimer = 0;
                    }
                    else
                    {
                        phase. m_TurnsSinceLastRun++;
                    }
                    phase.m_Options &= ~CustomPhaseData.Options.EndPhasePrematurely;
                    customPhaseDataBuffer[i] = phase;
                }
                return true;
            }
            else if (trafficLights.m_State == TrafficLightState.Ongoing)
            {
                int currentSignalIndex = trafficLights.m_CurrentSignalGroup - 1;
                if (currentSignalIndex < 0 || currentSignalIndex >= customPhaseDataBuffer.Length)
                {
                    trafficLights.m_State = TrafficLightState.None; 
                    return true;
                }
                customTrafficLights.m_Timer++;
                CustomPhaseData phase = customPhaseDataBuffer[currentSignalIndex];
                
                CustomPhaseData settingsPhase = currentSignalIndex < settingsPhaseDataBuffer.Length 
                    ? settingsPhaseDataBuffer[currentSignalIndex] 
                    : phase;
                
                bool stepDone = ShouldChangeStepWithSettings(
                    ref phase,
                    settingsPhase,
                    customPhaseDataBuffer,
                    currentSignalIndex,
                    customTrafficLights.m_Timer,
                    customTrafficLights,
                    out float flow,
                    out float wait
                );
                
                phase.m_CurrentFlow = flow;
                phase.m_CurrentWait = wait;
                
                bool hasManualSignalGroupChange = customTrafficLights.m_ManualSignalGroup > 0
                    && customTrafficLights.m_ManualSignalGroup != trafficLights.m_CurrentSignalGroup;
                if (hasManualSignalGroupChange)
                {
                    stepDone = true;
                }
                
                if ((phase.m_Options & CustomPhaseData.Options.EndPhasePrematurely) != 0)
                {
                    stepDone = true;
                }
                
                customPhaseDataBuffer[currentSignalIndex] = phase;
                if (stepDone
                    && !hasManualSignalGroupChange
                    && TryApplyTspCurrentGroupHold(
                        trafficLights,
                        hasTspRequest,
                        tspRequest,
                        customTrafficLights.m_Timer,
                        tspSettings.m_MaxGreenExtensionTicks,
                        customTrafficLights,
                        pedestrianFairnessState,
                        out tspSelection))
                {
                    return false;
                }

                if (stepDone)
                {
                    byte nextGroup = GetNextSignalGroup(
                        trafficLights.m_CurrentSignalGroup,
                        settingsPhaseDataBuffer,
                        customTrafficLights,
                        out var linked,
                        out tspSelection,
                        hasTspRequest,
                        tspRequest,
                        ref pedestrianFairnessState,
                        ref vehicleFairnessState,
                        protectActivePedestrianPhase: IsActiveExclusivePedestrianPhase(trafficLights, customTrafficLights));
                    if (nextGroup != trafficLights.m_CurrentSignalGroup)
                    {
                        trafficLights.m_State = TrafficLightState.Ending;
                        trafficLights.m_NextSignalGroup = nextGroup;
                        if (linked)
                        {
                            for (int i = trafficLights.m_CurrentSignalGroup; i < trafficLights.m_NextSignalGroup - 1; i++)
                            {
                                CustomPhaseData nextPhase = customPhaseDataBuffer[i];
                                if (nextPhase.m_Priority <= 0)
                                {
                                    nextPhase.m_TurnsSinceLastRun = 0;
                                    customPhaseDataBuffer[i] = nextPhase;
                                }
                            }
                        }
                        return true;
                    }
                }
                return false;
            }
            else if (trafficLights.m_State == TrafficLightState.Ending)
            {
                trafficLights.m_State = TrafficLightState. Changing;
                return true;
            }
            else if (trafficLights.m_State == TrafficLightState.Changing)
            {
                trafficLights.m_State = TrafficLightState. Beginning;
                return true;
            }
            return false;
        }

        public static void CalculateFlow(PatchedTrafficLightSystem.UpdateTrafficLightsJob job, int unfilteredChunkIndex, DynamicBuffer<SubLane> subLaneBuffer, TrafficLights trafficLights, DynamicBuffer<CustomPhaseData> customPhaseDataBuffer)
        {
            float4 timeFactors = job.m_ExtraData.m_TimeFactors * 0.125f;
            for (int i = 0; i < customPhaseDataBuffer. Length; i++)
            {
                CustomPhaseData customPhaseData = customPhaseDataBuffer[i];
                customPhaseData.m_CarFlow. z = customPhaseData.m_CarFlow.y;
                customPhaseData.m_CarFlow.y = customPhaseData. m_CarFlow.x;
                customPhaseData.m_CarFlow.x = 0f;
                customPhaseDataBuffer[i] = customPhaseData;
            }
            foreach (var subLane in subLaneBuffer)
            {
                Entity subLaneEntity = subLane.m_SubLane;
                float4 newDistance = 0f;
                float4 newDuration = 0f;
                float4 oldDistance = 0f;
                float4 oldDuration = 0f;
                float4 diffDistance = 0f;
                float4 diffDuration = 0f;
                uint newFrame = job.m_ExtraData.m_Frame;
                uint oldFrame = 0;
                uint diffFrame = 0;

                if (!job.m_LaneSignalData.TryGetComponent(subLaneEntity, out var laneSignal))
                {
                    continue;
                }
                if (! job.m_ExtraTypeHandle.m_LaneFlow.TryGetComponent(subLaneEntity, out var laneFlow))
                {
                    continue;
                }
                if ((laneSignal.m_GroupMask & (1 << trafficLights.m_CurrentSignalGroup - 1)) == 0)
                {
                    continue;
                }

                newDistance = math.lerp(laneFlow.m_Distance, laneFlow.m_Next.y, timeFactors);
                newDuration = math. lerp(laneFlow.m_Duration, laneFlow.m_Next.x, timeFactors);

                LaneFlowHistory laneFlowHistory = new LaneFlowHistory();
                if (job.m_ExtraTypeHandle. m_LaneFlowHistory.TryGetComponent(subLaneEntity, out laneFlowHistory))
                {
                    oldDistance = laneFlowHistory. m_Distance;
                    oldDuration = laneFlowHistory.m_Duration;
                    oldFrame = laneFlowHistory.m_Frame;
                }
                else
                {
                    job.m_CommandBuffer.AddComponent(unfilteredChunkIndex, subLaneEntity, laneFlowHistory);
                }

                diffDistance = newDistance - oldDistance;
                diffDuration = newDuration - oldDuration;
                diffFrame = newFrame - oldFrame;

                laneFlowHistory.m_Distance = newDistance;
                laneFlowHistory.m_Duration = newDuration;
                laneFlowHistory.m_Frame = newFrame;

                job.m_CommandBuffer.SetComponent(unfilteredChunkIndex, subLaneEntity, laneFlowHistory);

                int group = trafficLights.m_CurrentSignalGroup - 1;
                if (group < customPhaseDataBuffer.Length && diffFrame > 0)
                {
                    CustomPhaseData customPhaseData = customPhaseDataBuffer[group];
                    float totalDiff = math.abs(Max(diffDistance)) + math.abs(Max(diffDuration));
                    customPhaseData.m_CarFlow.x += totalDiff * (64f / (float)diffFrame); 
                    customPhaseDataBuffer[group] = customPhaseData;
                }
            }
        }

        public static void CalculatePriority(PatchedTrafficLightSystem. UpdateTrafficLightsJob job, DynamicBuffer<SubLane> subLaneBuffer, DynamicBuffer<CustomPhaseData> customPhaseDataBuffer)
        {
            for (int i = 0; i < customPhaseDataBuffer.Length; i++)
            {
                CustomPhaseData customPhaseData = customPhaseDataBuffer[i];
                customPhaseData.m_CarLaneOccupied = 0;
                customPhaseData.m_PublicCarLaneOccupied = 0;
                customPhaseData.m_TrackLaneOccupied = 0;
                customPhaseData.m_PedestrianLaneOccupied = 0;
                customPhaseData.m_BicycleLaneOccupied = 0; 
                customPhaseData. m_Priority = 0;
                customPhaseDataBuffer[i] = customPhaseData;
            }
            foreach (var subLane in subLaneBuffer)
            {
                Entity subLaneEntity = subLane.m_SubLane;

                if (!job.m_LaneSignalData.TryGetComponent(subLaneEntity, out var laneSignal))
                {
                    continue;
                }

                Entity lanePetitioner = laneSignal.m_Petitioner;
                int lanePriority = laneSignal.m_Priority;

                laneSignal.m_Petitioner = Entity.Null;
                laneSignal.m_Priority = laneSignal.m_Default;
                job.m_LaneSignalData[subLaneEntity] = laneSignal;

                if (job.m_ExtraTypeHandle. m_MasterLane.HasComponent(subLaneEntity))
                {
                    continue;
                }
                if (lanePetitioner == Entity.Null)
                {
                    continue;
                }

                for (int i = 0; i < customPhaseDataBuffer.Length; i++)
                {
                    if ((laneSignal.m_GroupMask & (1 << i)) == 0)
                    {
                        continue;
                    }

                    CustomPhaseData customPhaseData = customPhaseDataBuffer[i];

                    if (job.m_ExtraTypeHandle. m_CarLane.HasComponent(subLaneEntity))
                    {
                        customPhaseData.m_CarLaneOccupied++;
                        if (job.m_ExtraTypeHandle.m_ExtraLaneSignal.TryGetComponent(subLaneEntity, out var extraLaneSignal))
                        {
                            if (extraLaneSignal.m_SourceSubLane != Entity.Null && job.m_ExtraTypeHandle.m_CarLane.TryGetComponent(extraLaneSignal.m_SourceSubLane, out var sourceCarLane))
                            {
                                if ((sourceCarLane.m_Flags & CarLaneFlags.PublicOnly) != 0)
                                {
                                    customPhaseData.m_PublicCarLaneOccupied++;
                                }
                            }
                        }
                    }
                    if (job.m_ExtraTypeHandle.m_TrackLane.HasComponent(subLaneEntity))
                    {
                        customPhaseData.m_TrackLaneOccupied++;
                    }
                    if (job.m_ExtraTypeHandle.m_PedestrianLane.TryGetComponent(subLaneEntity, out var pedestrianLane))
                    {
                        if ((pedestrianLane.m_Flags & PedestrianLaneFlags. Crosswalk) != 0)
                        {
                            customPhaseData.m_PedestrianLaneOccupied++;
                        }
                    }
                    
                    if (job. m_ExtraTypeHandle.m_SecondaryLane.HasComponent(subLaneEntity))
                    {
                        customPhaseData.m_BicycleLaneOccupied++;
                    }
                    
                    customPhaseData.m_Priority = math.max(customPhaseData. m_Priority, lanePriority);
                    customPhaseDataBuffer[i] = customPhaseData;
                }
            }
            
            for (int i = 0; i < customPhaseDataBuffer.Length; i++)
            {
                CustomPhaseData phase = customPhaseDataBuffer[i];
                float weightedWaiting = phase.CalculateSmoothedWeightedWaiting(customPhaseDataBuffer.Length);
                phase.m_WeightedWaiting = weightedWaiting;
                float flow = phase.AverageCarFlow();
                float wait = phase.WeightedLaneOccupied();
                phase.UpdateFlowWaitRatios(flow, wait);
                phase.m_CurrentFlow = flow;
                phase.m_CurrentWait = wait * phase.m_WaitFlowBalance;
                customPhaseDataBuffer[i] = phase;
            }
        }

        private static bool TryApplyTspCurrentGroupHold(
            TrafficLights trafficLights,
            bool hasTspRequest,
            TransitSignalPriorityRequest tspRequest,
            uint elapsedTicks,
            ushort maxGreenExtensionTicks,
            CustomTrafficLights customTrafficLights,
            TspPedestrianFairnessState pedestrianFairnessState,
            out TspOverrideSelection tspSelection)
        {
            tspSelection = default;
            if (!hasTspRequest || !TransitSignalPriorityRuntime.ShouldHoldCurrentGroup(
                    trafficLights,
                    tspRequest,
                    elapsedTicks,
                    maxGreenExtensionTicks))
            {
                return false;
            }

            if (TspPedestrianFairnessPolicy.ShouldSuppressCurrentGroupHold(
                    pedestrianFairnessState,
                    IsExclusivePedestrianEnabled(customTrafficLights),
                    customTrafficLights.m_PedestrianPhaseGroupMask,
                    trafficLights.m_CurrentSignalGroup))
            {
                return false;
            }

            int currentSignalIndex = trafficLights.m_CurrentSignalGroup > 0
                ? trafficLights.m_CurrentSignalGroup - 1
                : -1;
            tspSelection = new TspOverrideSelection(
                currentSignalIndex,
                currentSignalIndex,
                canExtendCurrent: true,
                TspSelectionReason.ExtendedCurrentPhase);
            return true;
        }

        public static byte GetNextSignalGroup(byte currentGroup, DynamicBuffer<CustomPhaseData> customPhaseDataBuffer, CustomTrafficLights customTrafficLights, out bool linked)
        {
            TspPedestrianFairnessState pedestrianFairnessState = TspPedestrianFairnessState.None;
            TspVehicleFairnessState vehicleFairnessState = TspVehicleFairnessState.None;
            return GetNextSignalGroup(currentGroup, customPhaseDataBuffer, customTrafficLights, out linked, out _, false, default, ref pedestrianFairnessState, ref vehicleFairnessState);
        }

        public static byte GetNextSignalGroup(
            byte currentGroup,
            DynamicBuffer<CustomPhaseData> customPhaseDataBuffer,
            CustomTrafficLights customTrafficLights,
            out bool linked,
            out TspOverrideSelection tspSelection,
            bool hasTspRequest = false,
            TransitSignalPriorityRequest tspRequest = default,
            bool protectActivePedestrianPhase = false)
        {
            TspPedestrianFairnessState pedestrianFairnessState = TspPedestrianFairnessState.None;
            TspVehicleFairnessState vehicleFairnessState = TspVehicleFairnessState.None;
            return GetNextSignalGroup(
                currentGroup,
                customPhaseDataBuffer,
                customTrafficLights,
                out linked,
                out tspSelection,
                hasTspRequest,
                tspRequest,
                ref pedestrianFairnessState,
                ref vehicleFairnessState,
                protectActivePedestrianPhase);
        }

        public static byte GetNextSignalGroup(
            byte currentGroup,
            DynamicBuffer<CustomPhaseData> customPhaseDataBuffer,
            CustomTrafficLights customTrafficLights,
            out bool linked,
            out TspOverrideSelection tspSelection,
            bool hasTspRequest,
            TransitSignalPriorityRequest tspRequest,
            ref TspPedestrianFairnessState pedestrianFairnessState,
            ref TspVehicleFairnessState vehicleFairnessState,
            bool protectActivePedestrianPhase = false)
        {
            tspSelection = default;
            linked = false;
            if (customTrafficLights.m_ManualSignalGroup > 0 && customTrafficLights.m_ManualSignalGroup - 1 < customPhaseDataBuffer.Length)
            {
                return customTrafficLights.m_ManualSignalGroup;
            }
            if (customPhaseDataBuffer.Length == 0)
            {
                return 0;
            }
            int currentStep = currentGroup - 1;
            if (currentStep < 0) currentStep = 0;

            if (customTrafficLights.GetMode() == CustomTrafficLights.TrafficMode.FixedTimed)
            {
                bool useSmartSelection = (customTrafficLights.GetOptions() & CustomTrafficLights.TrafficOptions.SmartPhaseSelection) != 0;
                byte nextGroup;

                if (useSmartSelection)
                {
                    int bestStep = CalculateBestNextStep(customPhaseDataBuffer, currentStep, out bool shouldRestart);
                    nextGroup = shouldRestart ? currentGroup : (byte)(bestStep + 1);
                }
                else
                {
                    int nextStep = (currentStep + 1) % customPhaseDataBuffer.Length;
                    nextGroup = (byte)(nextStep + 1);
                }

                nextGroup = ApplyLinkedPhaseAdjustment(currentGroup, customPhaseDataBuffer, nextGroup, out linked);
                byte selectedGroup = ApplyTspOverride(
                    currentGroup,
                    customPhaseDataBuffer.Length,
                    nextGroup,
                    customTrafficLights,
                    hasTspRequest,
                    tspRequest,
                    ref pedestrianFairnessState,
                    ref vehicleFairnessState,
                    protectActivePedestrianPhase,
                    out tspSelection);
                if (tspSelection.Applied && selectedGroup != nextGroup)
                {
                    linked = false;
                }

                return selectedGroup;
            }
            // Dynamic mode: cycle sequentially, skip phases with min=0 and no demand
            byte dynamicNextGroup = 0;
            for (int attempt = 0; attempt < customPhaseDataBuffer.Length; attempt++)
            {
                int candidateStep = (currentStep + 1 + attempt) % customPhaseDataBuffer.Length;
                CustomPhaseData candidatePhase = customPhaseDataBuffer[candidateStep];

                // Always run phases with minimum > 0
                if (candidatePhase.m_MinimumDuration > 0)
                {
                    dynamicNextGroup = (byte)(candidateStep + 1);
                    break;
                }

                // Min=0: run only if there's demand (vehicles waiting or priority)
                if (candidatePhase.m_Priority > 0 || candidatePhase.WeightedLaneOccupied() > 0)
                {
                    dynamicNextGroup = (byte)(candidateStep + 1);
                    break;
                }
            }

            // All phases skippable with no demand: default to next sequential
            if (dynamicNextGroup == 0)
            {
                int fallbackStep = (currentStep + 1) % customPhaseDataBuffer.Length;
                dynamicNextGroup = (byte)(fallbackStep + 1);
            }

            dynamicNextGroup = ApplyLinkedPhaseAdjustment(currentGroup, customPhaseDataBuffer, dynamicNextGroup, out linked);
            byte dynamicSelectedGroup = ApplyTspOverride(
                currentGroup,
                customPhaseDataBuffer.Length,
                dynamicNextGroup,
                customTrafficLights,
                hasTspRequest,
                tspRequest,
                ref pedestrianFairnessState,
                ref vehicleFairnessState,
                protectActivePedestrianPhase,
                out tspSelection);
            if (tspSelection.Applied && dynamicSelectedGroup != dynamicNextGroup)
            {
                linked = false;
            }

            return dynamicSelectedGroup;
        }

        private static byte ApplyLinkedPhaseAdjustment(
            byte currentGroup,
            DynamicBuffer<CustomPhaseData> customPhaseDataBuffer,
            byte baseNextGroup,
            out bool linked)
        {
            linked = false;
            if (baseNextGroup <= 0 || baseNextGroup > customPhaseDataBuffer.Length)
            {
                return baseNextGroup;
            }

            int currentStep = currentGroup - 1;
            if (currentStep >= 0 && currentStep < customPhaseDataBuffer.Length)
            {
                int chainStep = currentStep;
                while (chainStep < customPhaseDataBuffer.Length - 1 && IsLinkedWithNext(customPhaseDataBuffer[chainStep]))
                {
                    int candidateStep = chainStep + 1;
                    if (HasLinkedPhaseDemand(customPhaseDataBuffer[candidateStep]))
                    {
                        linked = true;
                        return (byte)(candidateStep + 1);
                    }

                    chainStep = candidateStep;
                }
            }

            int baseStep = baseNextGroup - 1;
            int linkedPredecessorStep = -1;
            for (int candidateStep = baseStep - 1;
                 candidateStep >= 0 && IsLinkedWithNext(customPhaseDataBuffer[candidateStep]);
                 candidateStep--)
            {
                if (HasLinkedPhaseDemand(customPhaseDataBuffer[candidateStep]))
                {
                    linkedPredecessorStep = candidateStep;
                }
            }

            if (linkedPredecessorStep >= 0)
            {
                linked = true;
                return (byte)(linkedPredecessorStep + 1);
            }

            return baseNextGroup;
        }

        private static bool IsLinkedWithNext(CustomPhaseData phase)
        {
            return (phase.m_Options & CustomPhaseData.Options.LinkedWithNextPhase) != 0;
        }

        private static bool HasLinkedPhaseDemand(CustomPhaseData phase)
        {
            return phase.m_Priority > 0 || phase.WeightedLaneOccupied() > 0f;
        }

        private static byte ApplyTspOverride(
            byte currentGroup,
            int phaseCount,
            byte nextGroup,
            CustomTrafficLights customTrafficLights,
            bool hasTspRequest,
            TransitSignalPriorityRequest tspRequest,
            ref TspPedestrianFairnessState pedestrianFairnessState,
            ref TspVehicleFairnessState vehicleFairnessState,
            bool protectActivePedestrianPhase,
            out TspOverrideSelection tspSelection)
        {
            tspSelection = default;
            bool exclusivePedestrianEnabled = IsExclusivePedestrianEnabled(customTrafficLights);
            pedestrianFairnessState = TspPedestrianFairnessPolicy.Refresh(
                pedestrianFairnessState,
                exclusivePedestrianEnabled,
                customTrafficLights.m_PedestrianPhaseGroupMask,
                currentGroup);

            if (pedestrianFairnessState.HasPendingPedestrianPhase)
            {
                byte pendingPedestrianGroup = pedestrianFairnessState.PendingPedestrianSignalGroup;
                if (hasTspRequest && tspRequest.m_TargetSignalGroup != pendingPedestrianGroup)
                {
                    tspSelection = new TspOverrideSelection(
                        basePhaseIndex: nextGroup > 0 ? nextGroup - 1 : -1,
                        selectedPhaseIndex: pendingPedestrianGroup - 1,
                        canExtendCurrent: false,
                        TspSelectionReason.DeferredForPedestrianFairness);
                }

                return pendingPedestrianGroup;
            }

            vehicleFairnessState = TspVehicleFairnessPolicy.Refresh(
                vehicleFairnessState,
                phaseCount,
                currentGroup);
            if (vehicleFairnessState.HasPendingVehiclePhase
                && TspVehicleFairnessPolicy.ShouldDeferToPendingVehiclePhase(
                    vehicleFairnessState,
                    phaseCount,
                    currentGroup,
                    nextGroup,
                    hasTspRequest ? tspRequest.m_TargetSignalGroup : (byte)0))
            {
                byte pendingVehicleGroup = vehicleFairnessState.PendingVehicleSignalGroup;
                if (hasTspRequest && tspRequest.m_TargetSignalGroup != pendingVehicleGroup)
                {
                    tspSelection = new TspOverrideSelection(
                        basePhaseIndex: nextGroup > 0 ? nextGroup - 1 : -1,
                        selectedPhaseIndex: pendingVehicleGroup - 1,
                        canExtendCurrent: false,
                        TspSelectionReason.DeferredForVehicleFairness);
                }

                return pendingVehicleGroup;
            }

            if (!hasTspRequest)
            {
                return nextGroup;
            }

            if (tspRequest.m_TargetSignalGroup == currentGroup)
            {
                return nextGroup;
            }

            tspSelection = TspOverrideEngine.ApplyRequestOverride(
                basePhaseIndex: nextGroup > 0 ? nextGroup - 1 : -1,
                currentPhaseIndex: currentGroup > 0 ? currentGroup - 1 : -1,
                phaseCount: phaseCount,
                targetPhaseIndex: tspRequest.m_TargetSignalGroup > 0 ? tspRequest.m_TargetSignalGroup - 1 : -1,
                new TspRequest(
                    (TspSource)tspRequest.m_SourceType,
                    tspRequest.m_Strength,
                    tspRequest.m_ExtendCurrentPhase),
                protectActivePedestrianPhase);

            if (tspSelection.Applied && tspSelection.SelectedPhaseIndex >= 0)
            {
                byte selectedSignalGroup = (byte)(tspSelection.SelectedPhaseIndex + 1);
                pedestrianFairnessState = TspPedestrianFairnessPolicy.UpdateAfterSelection(
                    pedestrianFairnessState,
                    exclusivePedestrianEnabled,
                    customTrafficLights.m_PedestrianPhaseGroupMask,
                    currentGroup,
                    nextGroup,
                    selectedSignalGroup,
                    tspOverrideApplied: tspSelection.ChangedBaseSelection);
                vehicleFairnessState = TspVehicleFairnessPolicy.UpdateAfterSelection(
                    vehicleFairnessState,
                    phaseCount,
                    currentGroup,
                    nextGroup,
                    selectedSignalGroup,
                    tspOverrideApplied: tspSelection.ChangedBaseSelection);
                return selectedSignalGroup;
            }

            return nextGroup;
        }

        private static bool IsActiveExclusivePedestrianPhase(TrafficLights trafficLights, CustomTrafficLights customTrafficLights)
        {
            return TspPreemptionPolicy.ShouldProtectActivePedestrianPhase(
                exclusivePedestrianEnabled: IsExclusivePedestrianEnabled(customTrafficLights),
                trafficLights.m_CurrentSignalGroup,
                customTrafficLights.m_PedestrianPhaseGroupMask,
                isOngoing: trafficLights.m_State == TrafficLightState.Ongoing);
        }

        private static bool IsExclusivePedestrianEnabled(CustomTrafficLights customTrafficLights)
        {
            return ((uint)customTrafficLights.GetPattern() & (uint)CustomTrafficLights.Patterns.ExclusivePedestrian) != 0;
        }

        private static int MaxPriority(DynamicBuffer<CustomPhaseData> customPhaseDataBuffer)
        {
            int max = int.MinValue;
            foreach (var phase in customPhaseDataBuffer)
            {
                max = math.max(max, phase.m_Priority);
            }
            return max;
        }

        private static float MaxOtherPhasesWaiting(DynamicBuffer<CustomPhaseData> customPhaseDataBuffer, int currentPhaseIndex)
        {
            float max = 0f;
            for (int i = 0; i < customPhaseDataBuffer.Length; i++)
            {
                if (i != currentPhaseIndex)
                {
                    var phase = customPhaseDataBuffer[i];
                    float waiting = phase.m_WeightedWaiting;
                    if (waiting <= 0f && phase.m_TurnsSinceLastRun > 0)
                    {
                        waiting = phase.WeightedLaneOccupied();
                    }
                    max = math.max(max, waiting);
                }
            }
            return max;
        }

        private static bool ShouldChangeStep(
            ref CustomPhaseData phase,
            DynamicBuffer<CustomPhaseData> customPhaseDataBuffer,
            int currentPhaseIndex,
            uint timer,
            CustomTrafficLights customTrafficLights,
            out float flow,
            out float wait)
        {
            return ShouldChangeStepWithSettings(ref phase, phase, customPhaseDataBuffer, currentPhaseIndex, timer, customTrafficLights, out flow, out wait);
        }

        private static bool ShouldChangeStepWithSettings(
            ref CustomPhaseData phase,
            CustomPhaseData settingsPhase,
            DynamicBuffer<CustomPhaseData> customPhaseDataBuffer,
            int currentPhaseIndex,
            uint timer,
            CustomTrafficLights customTrafficLights,
            out float flow,
            out float wait)
        {
            flow = phase.AverageCarFlow();
            
            if (customTrafficLights.GetMode() == CustomTrafficLights.TrafficMode.FixedTimed)
            {
                wait = MaxOtherPhasesWaiting(customPhaseDataBuffer, currentPhaseIndex) * settingsPhase.m_WaitFlowBalance;
                
                if (timer >= settingsPhase.m_MaximumDuration)
                {
                    return true;
                }
                if (timer > settingsPhase.m_MinimumDuration)
                {
                    return ShouldChangeByMetric(settingsPhase.m_ChangeMetric, flow, wait);
                }
                return false;
            }
            else
            {
                wait = MaxOtherPhasesWaiting(customPhaseDataBuffer, currentPhaseIndex) * settingsPhase.m_WaitFlowBalance;
                float targetDuration = 10f * (flow + (float)(phase.m_TrackLaneOccupied * 0.5)) * settingsPhase.m_TargetDurationMultiplier;
                phase.m_TargetDuration = targetDuration;
                
                if (timer <= settingsPhase.m_MinimumDuration)
                {
                    phase.m_LowFlowTimer = 0;
                    phase.m_LowPriorityTimer = 0;
                    return false;
                }
                
                if (timer >= settingsPhase.m_MaximumDuration)
                {
                    return true;
                }
                
                bool metricSaysChange = ShouldChangeByMetric(settingsPhase.m_ChangeMetric, flow, wait);
                
                if (!metricSaysChange)
                {
                    phase.m_LowFlowTimer = 0;
                    phase.m_LowPriorityTimer = 0;
                    return false;
                }
                
                int maxPriority = MaxPriority(customPhaseDataBuffer);
                
                if (phase.m_Priority > 0 && phase.m_Priority >= maxPriority)
                {
                    if (timer <= targetDuration)
                    {
                        phase.m_LowFlowTimer = 0;
                        return false;
                    }
                    else if (phase.m_LowFlowTimer < 3)
                    {
                        phase.m_LowFlowTimer++;
                        return false;
                    }
                    phase.m_LowPriorityTimer = 0;
                    return true;
                }
                else if (phase.m_Priority < maxPriority)
                {
                    if (phase.m_LowPriorityTimer >= 1)
                    {
                        return true;
                    }
                    phase.m_LowPriorityTimer++;
                    return false;
                }
                
                return true;
            }
        }

        public static int CalculateBestNextStep(DynamicBuffer<CustomPhaseData> customPhaseDataBuffer, int currentStep, out bool shouldRestartCurrent)
        {
            shouldRestartCurrent = false;
            
            if (customPhaseDataBuffer.Length == 0)
            {
                return 0;
            }

            int nextStepIndex = (currentStep + 1) % customPhaseDataBuffer.Length;
            CustomPhaseData nextPhase = customPhaseDataBuffer[nextStepIndex];
            CustomPhaseData currentPhase = customPhaseDataBuffer[currentStep];

            if (nextPhase.m_MinimumDuration > 0 || nextPhase.m_ChangeMetric != currentPhase.m_ChangeMetric)
            {
                return nextStepIndex;
            }

            float maxMetric = currentPhase.GetMetric(currentPhase.m_CurrentFlow, currentPhase.m_CurrentWait);
            if (float.IsNaN(maxMetric))
            {
                maxMetric = float.MinValue;
            }

            int bestStepIndex = currentStep;
            int prevStepIndex = currentStep;
            int checkStep = nextStepIndex;

            while (checkStep != prevStepIndex)
            {
                CustomPhaseData checkPhase = customPhaseDataBuffer[checkStep];
                
                
                float flow = checkPhase.AverageCarFlow();
                float wait = checkPhase.m_WeightedWaiting * checkPhase.m_WaitFlowBalance;
                float metric = checkPhase.GetMetric(flow, wait);

                if (metric > maxMetric)
                {
                    maxMetric = metric;
                    bestStepIndex = checkStep;
                }

                if (checkPhase.m_MinimumDuration > 0)
                {
                    int stepAfterPrev = (prevStepIndex + 1) % customPhaseDataBuffer.Length;
                    if (checkStep == stepAfterPrev)
                    {
                        bestStepIndex = stepAfterPrev;
                    }
                    break;
                }

                checkStep = (checkStep + 1) % customPhaseDataBuffer.Length;

                if (checkPhase.m_ChangeMetric != currentPhase.m_ChangeMetric)
                {
                    break;
                }
            }

            if (bestStepIndex == currentStep)
            {
                shouldRestartCurrent = true;
                return currentStep;
            }

            return bestStepIndex;
        }

        private static float Max(float4 f)
        {
            return math.max(f.w, math.max(f.x, math.max(f.y, f.z)));
        }

        public static bool ShouldFollowLeader(
            PatchedTrafficLightSystem.UpdateTrafficLightsJob job,
            Entity currentEntity,
            out Entity groupEntity)
        {
            groupEntity = Entity.Null;
            
            if (!job.m_ExtraTypeHandle.m_TrafficGroupMember.TryGetComponent(currentEntity, out var member))
            {
                return false;
            }

            if (member.m_GroupEntity == Entity.Null || member.m_IsGroupLeader)
            {
                return false;
            }

            if (!job.m_ExtraTypeHandle.m_TrafficGroup.TryGetComponent(member.m_GroupEntity, out var group))
            {
                return false;
            }

            if (!group.m_IsCoordinated || group.m_MasterSignalGroupCount == 0)
            {
                return false;
            }

            if (!job.m_ExtraTypeHandle.m_TrafficGroupPhaseMapping.TryGetComponent(
                    currentEntity,
                    out var phaseMapping)
                || !phaseMapping.m_Map.IsComplete
                || !phaseMapping.m_Map.TryMapLeaderToMember(group.m_MasterPhase, out _)
                || (group.m_MasterNextPhase != 0
                    && !phaseMapping.m_Map.TryMapLeaderToMember(group.m_MasterNextPhase, out _)))
            {
                return false;
            }

            groupEntity = member.m_GroupEntity;
            return true;
        }

        public static TrafficGroupLockstepSyncDisposition SyncSignalGroupWithLeader(
            PatchedTrafficLightSystem.UpdateTrafficLightsJob job,
            Entity currentEntity,
            Entity groupEntity,
            TrafficGroupMasterSignalState masterState,
            ref TrafficLights trafficLights,
            ref CustomTrafficLights customTrafficLights)
        {
            if (!job.m_ExtraTypeHandle.m_TrafficGroup.TryGetComponent(groupEntity, out var group)
                || !job.m_ExtraTypeHandle.m_TrafficGroupMember.TryGetComponent(currentEntity, out var member)
                || !job.m_ExtraTypeHandle.m_TrafficGroupPhaseMapping.TryGetComponent(currentEntity, out var phaseMapping)
                || !phaseMapping.m_Map.IsComplete)
                return TrafficGroupLockstepSyncDisposition.IncompleteMapping;

            bool stagger = group.m_GreenWaveEnabled && member.m_SignalDelay != 0;
            bool replay = false;
            if (stagger && member.GreenWaveHistoryDelay != 0
                && job.m_ExtraTypeHandle.m_GreenWaveHistory.TryGetBuffer(groupEntity, out var history)
                && GreenWaveSignalSample.TryRead(history, member.m_LeaderEntity, job.m_SimulationFrame,
                    member.GreenWaveHistoryDelay, out var delayed)
                && delayed.SignalGroupCount == masterState.SignalGroupCount
                && phaseMapping.m_Map.TryMapLeaderToMember(delayed.CurrentSignalGroup, out _)
                && (delayed.NextSignalGroup == 0 || phaseMapping.m_Map.TryMapLeaderToMember(delayed.NextSignalGroup, out _)))
            {
                masterState = delayed;
                replay = true;
            }

            int phaseOffset = stagger && !replay ? member.m_PhaseOffset : 0;
            if (!phaseMapping.m_Map.TryMapLeaderToMember(masterState.CurrentSignalGroup, phaseOffset, out int mappedPhase))
                return TrafficGroupLockstepSyncDisposition.UnmappedCurrentPhase;
            int mappedNext = 0;
            if (masterState.NextSignalGroup != 0 && !phaseMapping.m_Map.TryMapLeaderToMember(masterState.NextSignalGroup, phaseOffset, out mappedNext))
                return TrafficGroupLockstepSyncDisposition.UnmappedNextPhase;

            int edgeDelay = stagger ? GetSignalDelayForJunction(job, currentEntity, (byte)mappedPhase) : 0;
            return ApplyMappedSignalState(ref trafficLights, ref customTrafficLights, masterState, (byte)mappedPhase, (byte)mappedNext, edgeDelay,
                job.m_ExtraTypeHandle.m_CustomTrafficLightsLookup.TryGetComponent(member.m_LeaderEntity, out var leaderLights)
                && leaderLights.GetPatternOnly() == CustomTrafficLights.Patterns.CustomPhase
                && job.m_ExtraTypeHandle.m_TrafficLightsLookup.TryGetComponent(member.m_LeaderEntity, out var leaderSignals)
                && (leaderSignals.m_Flags & TrafficLightFlags.MoveableBridge) == 0);
        }

        public static TrafficGroupLockstepSyncDisposition ApplyMappedSignalState(ref TrafficLights trafficLights, ref CustomTrafficLights customTrafficLights,
            TrafficGroupMasterSignalState masterState, byte mappedPhase, byte mappedNext, int edgeDelay, bool customLeader)
        {
            if (customLeader && !CanFollowCustomTransition(trafficLights, masterState.State, mappedPhase, mappedNext))
            {
                // Clear every outgoing lane before acquiring a different point on the leader's timeline.
                if (trafficLights.m_State == TrafficLightState.Ending && trafficLights.m_NextSignalGroup == 0)
                {
                    trafficLights.m_State = TrafficLightState.Changing;
                }
                else if ((trafficLights.m_State == TrafficLightState.Changing && trafficLights.m_NextSignalGroup == 0)
                    || trafficLights.m_State == TrafficLightState.None)
                {
                    if (masterState.State == TrafficLightState.Ongoing || masterState.State == TrafficLightState.Beginning)
                    {
                        trafficLights.m_State = TrafficLightState.Beginning;
                        trafficLights.m_NextSignalGroup = masterState.State == TrafficLightState.Beginning ? mappedNext : mappedPhase;
                    }
                    else
                    {
                        trafficLights.m_State = TrafficLightState.Changing;
                        trafficLights.m_NextSignalGroup = 0;
                    }
                }
                else
                {
                    trafficLights.m_State = TrafficLightState.Ending;
                    trafficLights.m_NextSignalGroup = 0;
                }
                trafficLights.m_Timer = 0;
                customTrafficLights.m_Timer = 0;
                return TrafficGroupLockstepSyncDisposition.Clearing;
            }
            trafficLights.m_State = masterState.State;
            trafficLights.m_CurrentSignalGroup = mappedPhase;
            trafficLights.m_NextSignalGroup = mappedNext;
            trafficLights.m_Timer = (byte)math.clamp(masterState.Timer - edgeDelay, 0, 255);
            customTrafficLights.m_Timer = edgeDelay == 0 ? masterState.CustomTimer
                : (uint)math.max(0, (int)masterState.CustomTimer - edgeDelay);
            return TrafficGroupLockstepSyncDisposition.Applied;
        }

        private static bool CanFollowCustomTransition(TrafficLights lights, TrafficLightState state, byte current, byte next)
        {
            bool sameCurrent = lights.m_CurrentSignalGroup == current;
            bool sameNext = lights.m_NextSignalGroup == next;
            // The pending movement does not serve any lanes until green ends.
            if (lights.m_State == state && sameCurrent && (state == TrafficLightState.Ongoing || sameNext))
                return true;
            return state switch
            {
                TrafficLightState.Ending => lights.m_State == TrafficLightState.Ongoing && sameCurrent,
                TrafficLightState.Changing => lights.m_State == TrafficLightState.Ending && sameCurrent && sameNext,
                TrafficLightState.Beginning => (lights.m_State == TrafficLightState.Changing || lights.m_State == TrafficLightState.Beginning) && sameNext,
                TrafficLightState.Ongoing => lights.m_State == TrafficLightState.Beginning && lights.m_NextSignalGroup == current,
                _ => false
            };
        }

        public static void SyncSignalGroupWithLeader(
            PatchedTrafficLightSystem.UpdateTrafficLightsJob job, Entity currentEntity, Entity groupEntity,
            ref TrafficLights trafficLights, ref CustomTrafficLights customTrafficLights)
        {
            if (job.m_ExtraTypeHandle.m_TrafficGroup.TryGetComponent(groupEntity, out var group))
            {
                var master = new TrafficGroupMasterSignalState(group.m_MasterState, group.m_MasterPhase, group.m_MasterNextPhase,
                    group.m_MasterTimer, group.m_MasterCustomTimer, group.m_MasterSignalGroupCount);
                SyncSignalGroupWithLeader(job, currentEntity, groupEntity, master, ref trafficLights, ref customTrafficLights);
            }
        }

        private static int GetSignalDelayForJunction(PatchedTrafficLightSystem.UpdateTrafficLightsJob job, Entity junctionEntity, byte currentSignalGroup, bool isClosingDelay = true)
        {
            int signalDelay = 0;
            
            
            if (job.m_ExtraTypeHandle.m_EdgeGroupMaskLookup.TryGetBuffer(junctionEntity, out DynamicBuffer<EdgeGroupMask> edgeGroupMaskBuffer))
            {
                int signalIndex = currentSignalGroup - 1;
                if (signalIndex >= 0 && signalIndex < edgeGroupMaskBuffer.Length)
                {
                    var edgeMask = edgeGroupMaskBuffer[signalIndex];
                    signalDelay += isClosingDelay ? edgeMask.m_CloseDelay : edgeMask.m_OpenDelay;
                }
            }
            
            
            if (job.m_ExtraTypeHandle.m_SignalDelayLookup.TryGetBuffer(junctionEntity, out DynamicBuffer<SignalDelayData> signalDelayBuffer))
            {
                for (int i = 0; i < signalDelayBuffer.Length; i++)
                {
                    var delayData = signalDelayBuffer[i];
                    if (delayData.m_IsEnabled)
                    {
                        signalDelay += isClosingDelay ? delayData.m_CloseDelay : delayData.m_OpenDelay;
                    }
                }
            }
            
            return signalDelay;
        }

        private static bool ShouldChangeByMetric(CustomPhaseData.StepChangeMetric metric, float flow, float wait)
        {
            switch (metric)
            {
                case CustomPhaseData.StepChangeMetric.FirstFlow:
                    return flow > 0;
                case CustomPhaseData.StepChangeMetric.FirstWait:
                    return wait > 0;
                case CustomPhaseData.StepChangeMetric.NoFlow:
                    return flow <= 0;
                case CustomPhaseData.StepChangeMetric.NoWait:
                    return wait <= 0;
                case CustomPhaseData.StepChangeMetric.Default:
                default:
                    return flow < wait;
            }
        }
    }
}
