using System;
using System.Collections.Generic;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.SceneFlow;
using Game.UI;
using Game.UI.Localization;
using C2VM.TrafficLightsEnhancement.Components;
using Colossal.Entities;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using C2VM.TrafficLightsEnhancement.Systems;
using C2VM.TrafficLightsEnhancement.Extensions;
using TrafficLightsEnhancement.Logic.Compatibility;

namespace C2VM.TrafficLightsEnhancement.Systems.Serialization
{
    public partial class TLEDataMigrationSystem : GameSystemBase, IDefaultSerializable, ISerializable
    {
        private EntityQuery _customTrafficLightsQuery;
        private EntityQuery _trafficGroupQuery;
        private EntityQuery _trafficGroupMemberQuery;
        private EntityQuery _extraLaneSignalQuery;
        private EntityQuery _edgeGroupMaskQuery;
        private EntityQuery _subLaneGroupMaskQuery;
        private EntityQuery _customPhaseDataQuery;
        private EntityQuery _transitSignalPrioritySettingsQuery;
        private int _version;
        private bool _loaded = false;
        private Systems.UI.UISystem _uiSystem;
        protected override void OnCreate()
        {
            base.OnCreate();

            _customTrafficLightsQuery = SystemAPI.QueryBuilder()
                .WithAll<CustomTrafficLights>()
                .Build();

            _trafficGroupQuery = SystemAPI.QueryBuilder()
                .WithAll<TrafficGroup>()
                .Build();

            _trafficGroupMemberQuery = SystemAPI.QueryBuilder()
                .WithAll<TrafficGroupMember>()
                .Build();

            _extraLaneSignalQuery = SystemAPI.QueryBuilder()
                .WithAll<ExtraLaneSignal>()
                .Build();

            _edgeGroupMaskQuery = SystemAPI.QueryBuilder()
                .WithAll<EdgeGroupMask>()
                .Build();

            _subLaneGroupMaskQuery = SystemAPI.QueryBuilder()
                .WithAll<SubLaneGroupMask>()
                .Build();

            _customPhaseDataQuery = SystemAPI.QueryBuilder()
                .WithAll<CustomPhaseData>()
                .Build();

            _transitSignalPrioritySettingsQuery = SystemAPI.QueryBuilder()
                .WithAll<TransitSignalPrioritySettings>()
                .Build();

            _uiSystem = World.GetOrCreateSystemManaged<Systems.UI.UISystem>();
        }

        protected override void OnUpdate()
        {
            if (!_loaded)
            {
                return;
            }

            Mod.log.Info($"{nameof(TLEDataMigrationSystem)} migrating data version {_version}...");
            _loaded = false;

            IReadOnlyList<TleMigrationStep> migrationSteps = TleMigrationPlan.GetSteps(_version);
            bool regularValidationOnly = migrationSteps.Count == 0;
            int totalEntities = CountTotalEntities();

            foreach (TleMigrationStep step in migrationSteps)
            {
                RunMigrationStep(step);
            }
            

            
            int orphanedCount = DetectOrphanedData(_uiSystem);
            if (orphanedCount > 0)
            {
                Mod.log.Warn($"{nameof(TLEDataMigrationSystem)} detected {orphanedCount} intersections with orphaned data (deserialization failure)");
            }

            var (affectedCount, subLaneGroupMaskCount, customTrafficLightsCount) = ValidateLoadedData(_uiSystem);

            int count = _uiSystem.AffectedIntersections.Count;
            Mod.log.Info($"Affected entities: {count}");

            if (count > 0)
            {
                string message;
                if (orphanedCount > 0)
                {
                    message = string.Format(
                        LocaleHelper.Translate(
                            "UI.LABEL[C2VM.TrafficLightsEnhancement.DataMigrationOrphanedMessage]",
                            "Traffic Lights Enhancement mod detected {0} intersection(s) with corrupted data.\n\nThis is likely due to a component version mismatch. The affected intersections have been reset to vanilla signals.\n\nClick on an intersection in the list to navigate to it and reconfigure."),
                        orphanedCount);
                }
                else
                {
                    message = string.Format(
                        LocaleHelper.Translate(
                            "UI.LABEL[C2VM.TrafficLightsEnhancement.DataMigrationLoadFailedMessage]",
                            "Data from {0} of {1} intersections could not be loaded.\n\nTo protect your save file, these intersections have been reset to defaults.\nThe Data migration issues panel will list any affected intersections."),
                        count, totalEntities);
                }
                var messageDialog = new MessageDialog(
                    LocaleHelper.Translate(
                        "UI.LABEL[C2VM.TrafficLightsEnhancement.DataMigrationDialogTitle]",
                        "Traffic Lights Enhancement - Data migration"),
                    message,
                    LocalizedString.Id("Common.OK"));
                GameManager.instance.userInterface.appBindings.ShowMessageDialog(messageDialog, null);
            }

            CleanupEmptyGroups();
            CheckGroupsWithMissingPhases();

            /*if (affectedCount > 0)
            {
                Mod.log.Warn($"{nameof(TLEDataMigrationSystem)} found {affectedCount} affected entities of {totalEntities} total");
                
                var messageDialog = new MessageDialog(
                    "Traffic Lights Enhancement - Data migration",
                    $"Traffic Lights Enhancement mod detected data from an older version.\n\n" +
                    $"Found {affectedCount} of {totalEntities} entities that needed migration.\n\n" +
                    "Some traffic light configurations may need to be reconfigured.",
                    LocalizedString.Id("Common.OK"));
                GameManager.instance.userInterface.appBindings.ShowMessageDialog(messageDialog, null);
            }

            if (customTrafficLightsCount > 0)
            {
                Mod.log.Warn($"{nameof(TLEDataMigrationSystem)} found {customTrafficLightsCount} CustomTrafficLights entities with invalid node references");
                
                var messageDialog = new MessageDialog(
                    "Traffic Lights Enhancement - CustomTrafficLights migration",
                    $"Traffic Lights Enhancement mod detected {customTrafficLightsCount} traffic light(s) with invalid node references.\n\n" +
                    "These configurations have been removed.",
                    LocalizedString.Id("Common.OK"));
                GameManager.instance.userInterface.appBindings.ShowMessageDialog(messageDialog, null);
            }

            if (subLaneGroupMaskCount > 0)
            {
                Mod.log.Warn($"{nameof(TLEDataMigrationSystem)} found {subLaneGroupMaskCount} SubLaneGroupMask entities with invalid sublane references");
                
                var messageDialog = new MessageDialog(
                    "Traffic Lights Enhancement - SubLane migration",
                    $"Traffic Lights Enhancement mod detected {subLaneGroupMaskCount} traffic light(s) with invalid sublane references.\n\n" +
                    "These references have been removed. Some lane signal configurations may need to be reconfigured.",
                    LocalizedString.Id("Common.OK"));
                GameManager.instance.userInterface.appBindings.ShowMessageDialog(messageDialog, null);
            }*/

            Mod.log.Info($"{nameof(TLEDataMigrationSystem)} {(regularValidationOnly ? "validating" : "migrating")} data version {_version} done. Found {affectedCount} affected entities, {customTrafficLightsCount} CustomTrafficLights, {subLaneGroupMaskCount} SubLaneGroupMask entities of {totalEntities} total");
        }

        private int CountTotalEntities()
        {
            int total = 0;
            if (!_extraLaneSignalQuery.IsEmptyIgnoreFilter)
                total += _extraLaneSignalQuery.CalculateEntityCount();
            if (!_customTrafficLightsQuery.IsEmptyIgnoreFilter)
                total += _customTrafficLightsQuery.CalculateEntityCount();
            if (!_trafficGroupQuery.IsEmptyIgnoreFilter)
                total += _trafficGroupQuery.CalculateEntityCount();
            if (!_trafficGroupMemberQuery.IsEmptyIgnoreFilter)
                total += _trafficGroupMemberQuery.CalculateEntityCount();
            if (!_edgeGroupMaskQuery.IsEmptyIgnoreFilter)
                total += _edgeGroupMaskQuery.CalculateEntityCount();
            if (!_subLaneGroupMaskQuery.IsEmptyIgnoreFilter)
                total += _subLaneGroupMaskQuery.CalculateEntityCount();
            if (!_customPhaseDataQuery.IsEmptyIgnoreFilter)
                total += _customPhaseDataQuery.CalculateEntityCount();
            if (!_transitSignalPrioritySettingsQuery.IsEmptyIgnoreFilter)
                total += _transitSignalPrioritySettingsQuery.CalculateEntityCount();
            return total;
        }

        private (int affectedCount, int subLaneGroupMaskCount, int customTrafficLightsCount) ValidateLoadedData(Systems.UI.UISystem uiSystem)
        {
            Mod.log.Info($"{nameof(TLEDataMigrationSystem)} preparing validation job, data version: {_version}");

            var invalidEntities = new NativeQueue<Entity>(Allocator.TempJob);
            var invalidSubLaneGroupMaskEntities = new NativeQueue<Entity>(Allocator.TempJob);
            var invalidCustomTrafficLightsEntities = new NativeQueue<Entity>(Allocator.TempJob);
            var commandBuffer = new EntityCommandBuffer(Allocator.TempJob);
            var entityStorageInfoLookup = GetEntityStorageInfoLookup();

            JobHandle jobHandle = default;

            if (!_extraLaneSignalQuery.IsEmptyIgnoreFilter)
            {
                var extraLaneSignalJob = new ValidateExtraLaneSignalJob
                {
                    entityTypeHandle = GetEntityTypeHandle(),
                    extraLaneSignalTypeHandle = GetComponentTypeHandle<ExtraLaneSignal>(),
                    subLaneData = GetBufferLookup<Game.Net.SubLane>(true),
                    entityInfoLookup = entityStorageInfoLookup,
                    invalidEntities = invalidEntities.AsParallelWriter(),
                    commandBuffer = commandBuffer.AsParallelWriter()
                };
                jobHandle = extraLaneSignalJob.ScheduleParallel(_extraLaneSignalQuery, jobHandle);
            }

            if (!_customTrafficLightsQuery.IsEmptyIgnoreFilter)
            {
                var customTrafficLightsJob = new ValidateCustomTrafficLightsJob
                {
                    entityTypeHandle = GetEntityTypeHandle(),
                    customTrafficLightsTypeHandle = GetComponentTypeHandle<CustomTrafficLights>(),
                    nodeData = GetComponentLookup<Node>(true),
                    entityInfoLookup = entityStorageInfoLookup,
                    invalidEntities = invalidCustomTrafficLightsEntities.AsParallelWriter(),
                    commandBuffer = commandBuffer.AsParallelWriter()
                };
                jobHandle = customTrafficLightsJob.ScheduleParallel(_customTrafficLightsQuery, jobHandle);
            }

            if (!_trafficGroupQuery.IsEmptyIgnoreFilter)
            {
                var trafficGroupJob = new ValidateTrafficGroupJob
                {
                    entityTypeHandle = GetEntityTypeHandle(),
                    trafficGroupTypeHandle = GetComponentTypeHandle<TrafficGroup>(),
                    invalidEntities = invalidEntities.AsParallelWriter()
                };
                jobHandle = trafficGroupJob.ScheduleParallel(_trafficGroupQuery, jobHandle);
            }

            if (!_trafficGroupMemberQuery.IsEmptyIgnoreFilter)
            {
                var trafficGroupMemberJob = new ValidateTrafficGroupMemberJob
                {
                    entityTypeHandle = GetEntityTypeHandle(),
                    trafficGroupMemberTypeHandle = GetComponentTypeHandle<TrafficGroupMember>(),
                    trafficGroupData = GetComponentLookup<TrafficGroup>(true),
                    entityInfoLookup = entityStorageInfoLookup,
                    invalidEntities = invalidEntities.AsParallelWriter(),
                    commandBuffer = commandBuffer.AsParallelWriter()
                };
                jobHandle = trafficGroupMemberJob.ScheduleParallel(_trafficGroupMemberQuery, jobHandle);
            }

            if (!_edgeGroupMaskQuery.IsEmptyIgnoreFilter)
            {
                var edgeGroupMaskJob = new ValidateEdgeGroupMaskJob
                {
                    entityTypeHandle = GetEntityTypeHandle(),
                    edgeGroupMaskTypeHandle = GetBufferTypeHandle<EdgeGroupMask>(),
                    edgeData = GetComponentLookup<Edge>(true),
                    entityInfoLookup = entityStorageInfoLookup,
                    invalidEntities = invalidEntities.AsParallelWriter(),
                    commandBuffer = commandBuffer.AsParallelWriter()
                };
                jobHandle = edgeGroupMaskJob.ScheduleParallel(_edgeGroupMaskQuery, jobHandle);
            }

            if (!_subLaneGroupMaskQuery.IsEmptyIgnoreFilter)
            {
                var subLaneGroupMaskJob = new ValidateSubLaneGroupMaskJob
                {
                    entityTypeHandle = GetEntityTypeHandle(),
                    subLaneGroupMaskTypeHandle = GetBufferTypeHandle<SubLaneGroupMask>(),
                    entityInfoLookup = entityStorageInfoLookup,
                    invalidEntities = invalidSubLaneGroupMaskEntities.AsParallelWriter()
                };
                jobHandle = subLaneGroupMaskJob.ScheduleParallel(_subLaneGroupMaskQuery, jobHandle);
            }

            if (!_customPhaseDataQuery.IsEmptyIgnoreFilter)
            {
                var customPhaseDataJob = new ValidateCustomPhaseDataJob
                {
                    entityTypeHandle = GetEntityTypeHandle(),
                    customPhaseDataTypeHandle = GetBufferTypeHandle<CustomPhaseData>(),
                    invalidEntities = invalidEntities.AsParallelWriter()
                };
                jobHandle = customPhaseDataJob.ScheduleParallel(_customPhaseDataQuery, jobHandle);
            }

            jobHandle.Complete();
            commandBuffer.Playback(EntityManager);
            commandBuffer.Dispose();

            int affectedCount = invalidEntities.Count;
            int subLaneGroupMaskCount = invalidSubLaneGroupMaskEntities.Count;
            int customTrafficLightsCount = invalidCustomTrafficLightsEntities.Count;

            // Populate UISystem with affected entities (like Traffic mod)
            while (invalidEntities.TryDequeue(out Entity entity))
            {
                uiSystem.AddToAffectedIntersections(entity);
            }

            while (invalidCustomTrafficLightsEntities.TryDequeue(out Entity entity))
            {
                uiSystem.AddToAffectedIntersections(entity);
            }

            while (invalidSubLaneGroupMaskEntities.TryDequeue(out Entity entity))
            {
                uiSystem.AddToAffectedIntersections(entity);
            }

            invalidEntities.Dispose();
            invalidSubLaneGroupMaskEntities.Dispose();
            invalidCustomTrafficLightsEntities.Dispose();

            return (affectedCount, subLaneGroupMaskCount, customTrafficLightsCount);
        }

        private int DetectOrphanedData(Systems.UI.UISystem uiSystem)
        {
            int orphanedCount = 0;

            var orphanedEdgeGroupMaskQuery = SystemAPI.QueryBuilder()
                .WithAll<EdgeGroupMask>()
                .WithNone<CustomTrafficLights>()
                .Build();

            var orphanedSubLaneGroupMaskQuery = SystemAPI.QueryBuilder()
                .WithAll<SubLaneGroupMask>()
                .WithNone<CustomTrafficLights>()
                .Build();

            var orphanedCustomPhaseDataQuery = SystemAPI.QueryBuilder()
                .WithAll<CustomPhaseData>()
                .WithNone<CustomTrafficLights>()
                .Build();

            if (!orphanedEdgeGroupMaskQuery.IsEmptyIgnoreFilter)
            {
                using (var entities = orphanedEdgeGroupMaskQuery.ToEntityArray(Allocator.Temp))
                {
                    foreach (var entity in entities)
                    {
                        if (EntityManager.HasComponent<Node>(entity))
                        {
                            uiSystem.AddToAffectedIntersections(entity);
                            orphanedCount++;
                            Mod.log.Warn($"Detected orphaned EdgeGroupMask on node {entity.Index} - CustomTrafficLights component failed to deserialize");
                            EntityManager.AddComponentData(entity, new CustomTrafficLights());
                        }
                    }
                }
            }

            if (!orphanedSubLaneGroupMaskQuery.IsEmptyIgnoreFilter)
            {
                using (var entities = orphanedSubLaneGroupMaskQuery.ToEntityArray(Allocator.Temp))
                {
                    foreach (var entity in entities)
                    {
                        if (EntityManager.HasComponent<Node>(entity) && !uiSystem.AffectedIntersections.Contains(entity))
                        {
                            uiSystem.AddToAffectedIntersections(entity);
                            orphanedCount++;
                            Mod.log.Warn($"Detected orphaned SubLaneGroupMask on node {entity.Index} - CustomTrafficLights component failed to deserialize");
                            EntityManager.AddComponentData(entity, new CustomTrafficLights());
                        }
                    }
                }
            }

            if (!orphanedCustomPhaseDataQuery.IsEmptyIgnoreFilter)
            {
                using (var entities = orphanedCustomPhaseDataQuery.ToEntityArray(Allocator.Temp))
                {
                    foreach (var entity in entities)
                    {
                        if (EntityManager.HasComponent<Node>(entity) && !uiSystem.AffectedIntersections.Contains(entity))
                        {
                            uiSystem.AddToAffectedIntersections(entity);
                            orphanedCount++;
                            Mod.log.Warn($"Detected orphaned CustomPhaseData on node {entity.Index} - CustomTrafficLights component failed to deserialize");
                            EntityManager.AddComponentData(entity, new CustomTrafficLights());
                        }
                    }
                }
            }

            return orphanedCount;
        }

        private void MigrateToV1()
        {
            Mod.log.Info($"{nameof(TLEDataMigrationSystem)} preparing migration to V1, data version: {_version}");
            MigrateSignalDelayData();
        }

        private void MigrateToV2()
        {
            Mod.log.Info($"{nameof(TLEDataMigrationSystem)} preparing migration to V2, data version: {_version}");
            MigrateTrafficGroupMembers();
        }
        private void MigrateToV5()
        {
            Mod.log.Info($"{nameof(TLEDataMigrationSystem)} preparing migration to V5, data version: {_version}");
            MigrateCustomTrafficLights(_uiSystem);
        }

        private void RunMigrationStep(TleMigrationStep step)
        {
            switch (step)
            {
                case TleMigrationStep.SignalDelayData:
                    MigrateToV1();
                    break;
                case TleMigrationStep.TrafficGroupMembers:
                    MigrateToV2();
                    break;
                case TleMigrationStep.CustomTrafficLights:
                    MigrateToV5();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(step), step, null);
            }
        }

        private void MigrateTrafficGroupMembers()
        {
            Mod.log.Info($"Migrating TrafficGroupMember data to version {TLEDataVersion.V2}");
            
            int migratedCount = 0;
            using (var entities = _trafficGroupMemberQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (var entity in entities)
                {
                    var member = EntityManager.GetComponentData<TrafficGroupMember>(entity);
                    if (member.NormalizeLoadedValues())
                    {
                        EntityManager.SetComponentData(entity, member);
                        migratedCount++;
                    }
                }
            }
            
            Mod.log.Info($"Migrated {migratedCount} TrafficGroupMember entities");
        }

        private void MigrateCustomTrafficLights(Systems.UI.UISystem uiSystem)
        {
            Mod.log.Info($"Migrating CustomTrafficLights data");
            
            int migratedCount = 0;
            int affectedCount = 0;
            
            using (var entities = _customTrafficLightsQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (var entity in entities)
                {
                    if (!EntityManager.HasComponent<Node>(entity))
                    {
                        continue;
                    }
                    
                    var customTrafficLights = EntityManager.GetComponentData<CustomTrafficLights>(entity);
                    bool needsUpdate = false;
                    bool isAffected = false;
                    
                    var pattern = customTrafficLights.GetPatternOnly();
                    if ((uint)pattern > (uint)CustomTrafficLights.Patterns.FixedTimed)
                    {
                        customTrafficLights.SetPatternOnly(CustomTrafficLights.Patterns.Vanilla);
                        needsUpdate = true;
                        isAffected = true;
                    }
                    
                    var mode = customTrafficLights.GetModeOnly();
                    if ((uint)mode > (uint)CustomTrafficLights.TrafficMode.FixedTimed)
                    {
                        customTrafficLights.SetModeOnly(CustomTrafficLights.TrafficMode.Dynamic);
                        needsUpdate = true;
                        isAffected = true;
                    }
                    
                    if (customTrafficLights.m_PedestrianPhaseDurationMultiplier < 0 || 
                        customTrafficLights.m_PedestrianPhaseDurationMultiplier > 10)
                    {
                        customTrafficLights.SetPedestrianPhaseDurationMultiplier(1f);
                        needsUpdate = true;
                        isAffected = true;
                    }
                    
                    if (customTrafficLights.m_ManualSignalGroup > 16)
                    {
                        customTrafficLights = new CustomTrafficLights();
                        needsUpdate = true;
                        isAffected = true;
                    }
                    
                    if (needsUpdate)
                    {
                        EntityManager.SetComponentData(entity, customTrafficLights);
                        migratedCount++;
                    }
                    
                    if (isAffected)
                    {
                        uiSystem.AddToAffectedIntersections(entity);
                        affectedCount++;
                    }
                }
            }
            
            Mod.log.Info($"Migrated {migratedCount} CustomTrafficLights entities, {affectedCount} affected");
        }

        private void MigrateSignalDelayData()
        {
            Mod.log.Info($"Migrating SignalDelayData to version {TLEDataVersion.V2}");
            
            int migratedCount = 0;
            int removedCount = 0;
            
            var signalDelayQuery = SystemAPI.QueryBuilder()
                .WithAll<SignalDelayData>()
                .Build();
            
            using (var entities = signalDelayQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (var entity in entities)
                {
                    if (!EntityManager.HasBuffer<SignalDelayData>(entity))
                        continue;
                        
                    EntityManager.TryGetBuffer<SignalDelayData>(entity, false, out var buffer);
                    
                    for (int i = buffer.Length - 1; i >= 0; i--)
                    {
                        var delayData = buffer[i];
                        
                        
                        if (delayData.m_Edge != Entity.Null && !EntityManager.Exists(delayData.m_Edge))
                        {
                            buffer.RemoveAt(i);
                            removedCount++;
                            continue;
                        }
                        
                        bool needsUpdate = false;
                        
                        
                        if (delayData.m_OpenDelay < 0 || delayData.m_OpenDelay > 300)
                        {
                            delayData.m_OpenDelay = Unity.Mathematics.math.clamp(delayData.m_OpenDelay, 0, 300);
                            needsUpdate = true;
                        }
                        
                        if (delayData.m_CloseDelay < 0 || delayData.m_CloseDelay > 300)
                        {
                            delayData.m_CloseDelay = Unity.Mathematics.math.clamp(delayData.m_CloseDelay, 0, 300);
                            needsUpdate = true;
                        }
                        
                        if (needsUpdate)
                        {
                            buffer[i] = delayData;
                            migratedCount++;
                        }
                    }
                }
            }
            
            Mod.log.Info($"Migrated {migratedCount} SignalDelayData entries, removed {removedCount} invalid entries");
        }

        private void CleanupEmptyGroups()
        {
            var trafficGroupSystem = World.GetOrCreateSystemManaged<TrafficGroupSystem>();
            int destroyedCount = 0;

            using (var groupEntities = _trafficGroupQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (var groupEntity in groupEntities)
                {
                    int memberCount = trafficGroupSystem.GetGroupMemberCount(groupEntity);
                    if (memberCount == 0)
                    {
                        EntityManager.DestroyEntity(groupEntity);
                        destroyedCount++;
                    }
                }
            }

            if (destroyedCount > 0)
            {
                Mod.log.Info($"Cleaned up {destroyedCount} empty traffic group(s)");
            }
        }

        private void CheckGroupsWithMissingPhases()
        {
            var trafficGroupSystem =
                World.GetOrCreateSystemManaged<TrafficGroupSystem>();
            int affectedGroupCount = 0;
            int affectedFollowerCount = 0;

            using var groupEntities =
                _trafficGroupQuery.ToEntityArray(Allocator.Temp);
            foreach (Entity groupEntity in groupEntities)
            {
                Entity leaderEntity =
                    trafficGroupSystem.GetGroupLeader(groupEntity);
                if (leaderEntity == Entity.Null
                    || !EntityManager.HasComponent<CustomTrafficLights>(
                        leaderEntity)
                    || EntityManager.GetComponentData<CustomTrafficLights>(
                            leaderEntity)
                        .GetPatternOnly()
                        != CustomTrafficLights.Patterns.CustomPhase
                    || !EntityManager.HasBuffer<CustomPhaseData>(leaderEntity)
                    || EntityManager.GetBuffer<CustomPhaseData>(leaderEntity)
                        .Length == 0)
                {
                    continue;
                }

                bool groupAffected = false;
                var members =
                    trafficGroupSystem.GetGroupMembers(groupEntity);
                foreach (Entity memberEntity in members)
                {
                    if (memberEntity == leaderEntity
                        || !EntityManager.HasComponent<CustomTrafficLights>(
                            memberEntity)
                        || EntityManager.GetComponentData<CustomTrafficLights>(
                                memberEntity)
                            .GetPatternOnly()
                            != CustomTrafficLights.Patterns.CustomPhase)
                    {
                        continue;
                    }

                    bool hasPhases =
                        EntityManager.HasBuffer<CustomPhaseData>(memberEntity)
                        && EntityManager.GetBuffer<CustomPhaseData>(memberEntity)
                            .Length > 0;
                    if (hasPhases)
                    {
                        continue;
                    }

                    trafficGroupSystem.EnsureMemberCustomPhaseSetup(groupEntity, memberEntity);
                    affectedFollowerCount++;
                    groupAffected = true;
                    Mod.log.Info(
                        $"Initialized local custom phases for member {memberEntity.Index}");
                }
                members.Dispose();

                if (groupAffected)
                {
                    affectedGroupCount++;
                }
            }

            if (affectedFollowerCount == 0)
            {
                return;
            }

            Mod.log.Warn(
                $"Initialized {affectedFollowerCount} followers with missing custom phases in {affectedGroupCount} groups");
            var messageDialog = new MessageDialog(
                LocaleHelper.Translate(
                    "UI.LABEL[C2VM.TrafficLightsEnhancement.PhaseConfigurationDialogTitle]",
                    "Traffic Lights Enhancement - Phase configuration"),
                string.Format(
                    LocaleHelper.Translate(
                        "UI.LABEL[C2VM.TrafficLightsEnhancement.MissingPhasesMessage]",
                        "Detected {0} group member(s) in {1} group(s) with missing custom phases. Traffic Lights Enhancement restored their phase count and timings without copying movement permissions. Review each affected member in the custom phase editor and select the movements served by every phase."),
                    affectedFollowerCount,
                    affectedGroupCount),
                LocalizedString.Id("Common.OK"));
            GameManager.instance.userInterface.appBindings.ShowMessageDialog(
                messageDialog,
                null);
        }

        protected override void OnGameLoaded(Context serializationContext)
        {
            base.OnGameLoaded(serializationContext);
            _loaded = true;
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(TLEDataVersion.Current);
            Mod.log.Info($"Saving {nameof(TLEDataMigrationSystem)} data version: {TLEDataVersion.Current}");
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out _version);
            Mod.log.Info($"Loaded {nameof(TLEDataMigrationSystem)} data version: {_version}");
        }

        public void SetDefaults(Context context)
        {
            _version = 0;
        }
    }

    public static class TLEDataVersion
    {
        public const int V1 = 1;
        public const int V2 = 2;
        public const int V3 = 3;
        public const int V4 = 4;
        public const int V5 = 5; 
         
        public const int Current = V5;
    }
}
