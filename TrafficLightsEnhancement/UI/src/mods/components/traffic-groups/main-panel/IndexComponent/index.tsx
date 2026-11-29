import React, { CSSProperties, useState, useRef, useEffect, useCallback } from "react";
import Button from 'mods/components/common/button';
import Checkbox from 'mods/components/common/checkbox';
import { TextInput } from 'mods/components/common/TextInput';
import classNames from "classnames";
import { ReactNode } from "react";
import { trigger, useValue } from "cs2/api";
import { Dropdown, DropdownItem, DropdownToggle, PanelFoldout, Tooltip } from "cs2/ui";
import { useLocalization } from "cs2/l10n";
import Divider from "mods/components/main-panel/items/divider"
import { MainPanelItemTrafficGroup, GroupMemberInfo, MemberPhaseData, EdgeInfo, EdgeGroupMask, CustomPhaseSignalState, CustomPhaseLaneType, CustomPhaseLaneDirection, PatternInfo } from 'mods/general';
import { 
	callCreateTrafficGroup, 
	callDeleteTrafficGroup, 
	callEnterAddMemberMode,
	callEnterSelectMemberMode,
	callExitSelectMemberMode,
	callRemoveJunctionFromGroup, 
	callSelectJunction, 
	callSetTrafficGroupName,
	callSetCoordinated,
	callSetGreenWaveEnabled,
	callSetGreenWaveSpeed,
	callSetGreenWaveOffset,
	
	setPanelState,
	callMatchPhaseDurationsToLeader,
	callUpdateMemberPattern,
	edgeInfo
} from '../../../../../bindings';
import MainPanelRange from 'mods/components/main-panel/items/range';
import Scrollable, { ScrollableRef } from 'mods/components/common/scrollable';
import Row from '../../../main-panel/items/row';
import styles from './index.module.scss';
import GroupItem from "../GroupItemComponent/group-item";
import { MainPanelItemButton, MainPanelItemTitle } from "mods/general";
import Title from "mods/components/main-panel/items/title";
import TitleDim from "mods/components/main-panel/items/title-dim";
import { Entity } from "cs2/bindings";
import { FocusDisabled } from "cs2/input";
import Bicycle from "mods/components/common/icons/bike";

enum MainPanelState {
	Hidden = 0,
	Empty = 1,
	Main = 2,
	CustomPhase = 3,
	TrafficGroups = 4,
}

const ItemContainerStyle: CSSProperties = {
	display: "flex",
	flexDirection: "column",
	flex: 1,
};
const focusEntity = (e: Entity) => {
  trigger('C2VM.TrafficLightsEnhancement', 'GoTo', e);
};
const ItemTitle = (props: {title: string, secondaryText?: string, tooltip?: React.ReactNode, dim?: boolean}) => {
	const item:  MainPanelItemTitle = {
		itemType: "title",
		... props
	};
	return (
		<Row data={item}>
			{props.dim && <TitleDim {... item} />}
			{! props.dim && <Title {...item} />}
		</Row>
	);
};

const CreateGroupButton = () => {
	const { translate } = useLocalization();
	const clickHandler = () => {
		callCreateTrafficGroup(JSON.stringify({ name: translate("UI.LABEL[C2VM.TrafficLightsEnhancement.NewGroup]") ?? "New group" }));
	};
	return (
		<Row hoverEffect={true}>
			<Button label="CreateGroup" onClick={clickHandler} />
		</Row>
	);
};

const RemoveFromGroupButton = () => {
	const { translate } = useLocalization();
	const clickHandler = () => {
		callRemoveJunctionFromGroup("{}");
	};
	return (
		
			<Row hoverEffect={true}>				
					<Button label="RemoveFromGroup" onClick={clickHandler} tooltip={translate("Tooltip.LABEL[C2VM.TrafficLightsEnhancement.RemoveFromGroup]") ?? "To remove a member from a group, click a member from a group, then click this button."} />
			</Row>
	);
};

const CustomPhaseEditorButton = () => {
	const clickHandler = () => {
		setPanelState(MainPanelState.CustomPhase);
	};
	return (
		<Row hoverEffect={true}>
			<Button label="CustomPhaseEditor" onClick={clickHandler} />
		</Row>
	);
};

const BackButton = ({ previousState }: { previousState?: number }) => {
	const targetState = previousState !== undefined ? previousState : MainPanelState.Empty;
	return (
		<Row hoverEffect={true}>
			<Button label="Back" onClick={() => setPanelState(targetState)} />
		</Row>
	);
};


export type TrafficGroupViewport = {
	displayName: ReactNode;
	icon?:  string;
	tooltip?: string;
	level: number;
	selectable?:  boolean;
	selected?: boolean;
	expandable?: boolean;
	expanded?:  boolean;
	memberIndex:  number;
	memberVersion: number;
	isLeader?: boolean;
	currentPattern?: number;
	availablePatterns?: PatternInfo[];
	hasTrainTrack?: boolean;
};

type PropsTrafficGroupMenu = {
	viewport: TrafficGroupViewport[];
	onSelect?:  (viewportIndex: number, selected: boolean) => any;
	onSetExpanded?:  (viewportIndex: number, expanded: boolean) => any;
	currentTreeOnlyMode?: boolean;
};


const CUSTOM_PHASE_PATTERN = 5;


const MemberPatternSelector = ({
	memberIndex,
	memberVersion
}: {
	memberIndex: number;
	memberVersion: number;
}) => {
	const openCustomPhaseEditor = () => {
		callUpdateMemberPattern(JSON.stringify({
			junctionIndex: memberIndex,
			junctionVersion: memberVersion,
			patternValue: CUSTOM_PHASE_PATTERN,
			navigateToCustomPhase: true
		}));
	};

	return (
		<>
			<Row hoverEffect={true}>
				<Button label="CustomPhaseEditor" onClick={openCustomPhaseEditor} />
			</Row>
		</>
	);
};


const MemberFoldout = ({
	member,
	onMemberClick,
	currentGroup,
	isLockstep
}: {
	member: GroupMemberInfo;
	onMemberClick: (member: GroupMemberInfo) => void;
	currentGroup?: MainPanelItemTrafficGroup | undefined;
	isLockstep?: boolean;
}) => {
	const { translate } = useLocalization();
	const isFollowerInLockstep = isLockstep && !member.isLeader;
	const needsPhaseSetup = isFollowerInLockstep && !member.phaseSetupComplete;

	const headerContent = (
		<div 
			className={styles.memberHeader}
			onClick={(e) => { e.stopPropagation(); onMemberClick(member); }}
			style={{ cursor: 'pointer' }}
		>
			{member.isLeader && <span className={styles.leaderBadge}>({translate("UI.LABEL[C2VM.TrafficLightsEnhancement.Leader]") ?? "leader"}) </span>}
			{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.Intersection]") ?? "Intersection"} {member.index}
			{member.isCurrentJunction && <span className={styles.youBadge}> ({translate("UI.LABEL[C2VM.TrafficLightsEnhancement.You]") ?? "you"})</span>}
			{isFollowerInLockstep && (
				<span style={{ color: 'var(--textColorDim)', fontStyle: 'italic', marginLeft: '4rem' }}>
					{" - "}
					{needsPhaseSetup
						? (translate("UI.LABEL[C2VM.TrafficLightsEnhancement.NeedsPhaseSetup]") ?? "needs phase setup")
						: (translate("UI.LABEL[C2VM.TrafficLightsEnhancement.Synced]") ?? "synced")}
				</span>
			)}
		</div>
	);

	return (
		<PanelFoldout 
			header={headerContent}
			initialExpanded={false}
			disableFocus={true}
		>
			<div className={styles.sectionTitle}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.TrafficSignal]") ?? "Traffic signal"}</div>
			{isFollowerInLockstep && (
				<div className={styles.infoText} style={{ fontStyle: 'italic', padding: '0.5em' }}>
					{needsPhaseSetup
						? (translate("UI.LABEL[C2VM.TrafficLightsEnhancement.ConfigureMemberPhases]") ?? "Configure this member's permitted movements in the custom phase editor before lockstep synchronization can control it.")
						: (translate("UI.LABEL[C2VM.TrafficLightsEnhancement.ControlledByLeader]") ?? "Controlled by leader: phases are synced in lockstep.")}
				</div>
			)}
			<MemberPatternSelector
				memberIndex={member.index}
				memberVersion={member.version}
			/>
		</PanelFoldout>
	);
};

const AddMemberButton = ({ currentGroup }: { currentGroup: MainPanelItemTrafficGroup | undefined }) => {
	const clickHandler = () => {
		if (currentGroup) {
			callEnterAddMemberMode(JSON.stringify({
				groupIndex: currentGroup.groupIndex,
				groupVersion: currentGroup.groupVersion
			}));
		}
	};
	
	return (
		<Row hoverEffect={true}>
			<Button label="AddMember" onClick={clickHandler} />
		</Row>
	);
};

const SelectMemberInWorldButton = ({ currentGroup }: { currentGroup: MainPanelItemTrafficGroup | undefined }) => {
	const { translate } = useLocalization();
	const clickHandler = () => {
		if (currentGroup) {
			callEnterSelectMemberMode(JSON.stringify({
				groupIndex: currentGroup.groupIndex,
				groupVersion: currentGroup.groupVersion
			}));
		}
	};
	
	return (
		<Row hoverEffect={true}>
			<Tooltip tooltip={translate("Tooltip.LABEL[C2VM.TrafficLightsEnhancement.SelectMemberInWorld]") ?? "Click to select a group member in the world. Only existing members can be selected (orange highlight)."} direction="up">
				<Button label="SelectMemberInWorld" onClick={clickHandler} />
			</Tooltip>
		</Row>
	);
};

const MatchPhaseTimingsButton = ({
	displayedGroup
}: {
	displayedGroup: MainPanelItemTrafficGroup;
}) => {
	const matchPhaseTimings = () => {
		callMatchPhaseDurationsToLeader(JSON.stringify({
			groupIndex: displayedGroup.groupIndex,
			groupVersion: displayedGroup.groupVersion
		}));
	};
	
	return (
		<Row hoverEffect={true}>
			<Button label="MatchPhaseTimingsToLeader" onClick={matchPhaseTimings} />
		</Row>
	);
};





function SetBit(input: number, index: number, value: number): number {
	return ((input & (~(1 << index))) | (value << index));
}

function getSignalState(goMask: number, yieldMask: number, phaseIndex: number): CustomPhaseSignalState {
	const isGo = (goMask & (1 << phaseIndex)) !== 0;
	const isYield = (yieldMask & (1 << phaseIndex)) !== 0;
	if (isYield) return "yield";
	if (isGo) return "go";
	return "stop";
}

const signalColorMap: Record<CustomPhaseSignalState, string> = {
	"stop": "#d32f2f",
	"go": "#388e3c",
	"yield": "#f9a825",
	"none": "#666"
};

const directionSymbols: Record<string, string> = {
	"left": "←",
	"straight": "↑",
	"right": "→",
	"uTurn": "↶",
	"all": "●"
};

const signalLabelKeys: Partial<Record<CustomPhaseSignalState, string>> = {
	"stop": "Tooltip.LABEL[C2VM.TrafficLightsEnhancement.TrafficSignStop]",
	"go": "Tooltip.LABEL[C2VM.TrafficLightsEnhancement.TrafficSignGo]",
	"yield": "Tooltip.LABEL[C2VM.TrafficLightsEnhancement.TrafficSignYield]"
};

const SignalButton = ({ 
	state, 
	direction, 
	onClick 
}: { 
	state: CustomPhaseSignalState; 
	direction: string;
	onClick: () => void;
}) => {
	const { translate } = useLocalization();
	if (state === "none") return null;

	const signalTitleKey = signalLabelKeys[state];
	const signalTitle = signalTitleKey ? (translate(signalTitleKey) ?? state) : state;
	
	return (
		<div 
			className={styles.signalButton}
			style={{ backgroundColor: signalColorMap[state] ?? signalColorMap.none }}
			onClick={onClick}
			title={signalTitle}
		>
			{directionSymbols[direction] || "●"}
		</div>
	);
};

const MemberSignalEditor = ({ 
	member,
	memberEdges,
	phaseIndex,
	onSignalUpdate
}: { 
	member: GroupMemberInfo;
	memberEdges: EdgeInfo[];
	phaseIndex: number;
	onSignalUpdate: (junctionIndex: number, junctionVersion: number, edgeGroupMask: EdgeGroupMask) => void;
}) => {
	const { translate } = useLocalization();
	if (memberEdges.length === 0) {
		return <div className={styles.infoText} style={{marginLeft: "2rem", fontSize: "0.9em"}}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.NoEdgeDataAvailable]") ?? "No edge data available."}</div>;
	}

	const handleSignalClick = (edge: EdgeInfo, laneType: string, direction: string) => {
		const newGroupMask: EdgeGroupMask = JSON.parse(JSON.stringify(edge.m_EdgeGroupMask));
		
		const getNextState = (current: CustomPhaseSignalState, allowYield: boolean): CustomPhaseSignalState => {
			if (allowYield) {
				return current === "stop" ? "go" : (current === "go" ? "yield" : "stop");
			}
			return current === "stop" ? "go" : "stop";
		};

		const updateTurnMask = (turn: any, dir: string, allowYield: boolean) => {
			const dirMap: Record<string, string> = { left: "m_Left", straight: "m_Straight", right: "m_Right", uTurn: "m_UTurn" };
			const key = dirMap[dir];
			if (!key || !turn[key]) return;
			
			const current = getSignalState(turn[key].m_GoGroupMask, turn[key].m_YieldGroupMask, phaseIndex);
			const next = getNextState(current, allowYield);
			
			turn[key].m_GoGroupMask = SetBit(turn[key].m_GoGroupMask, phaseIndex, next !== "stop" ? 1 : 0);
			turn[key].m_YieldGroupMask = SetBit(turn[key].m_YieldGroupMask, phaseIndex, next === "yield" ? 1 : 0);
		};

		if (laneType === "car") {
			updateTurnMask(newGroupMask.m_Car, direction, true);
		} else if (laneType === "publicCar") {
			updateTurnMask(newGroupMask.m_PublicCar, direction, true);
		} else if (laneType === "track") {
			updateTurnMask(newGroupMask.m_Track, direction, false);
		} else if (laneType === "pedestrian") {
			const current = getSignalState(newGroupMask.m_Pedestrian.m_GoGroupMask, 0, phaseIndex);
			const next = current === "stop" ? "go" : "stop";
			newGroupMask.m_Pedestrian.m_GoGroupMask = SetBit(newGroupMask.m_Pedestrian.m_GoGroupMask, phaseIndex, next === "go" ? 1 : 0);
		} else if (laneType === "bicycle") {
			const current = getSignalState(newGroupMask.m_Bicycle.m_GoGroupMask, 0, phaseIndex);
			const next = current === "stop" ? "go" : "stop";
			newGroupMask.m_Bicycle.m_GoGroupMask = SetBit(newGroupMask.m_Bicycle.m_GoGroupMask, phaseIndex, next === "go" ? 1 : 0);
		}

		onSignalUpdate(member.index, member.version, newGroupMask);
	};

	const renderEdgeSignals = (edge: EdgeInfo, edgeIdx: number) => {
		const hasCarLanes = edge.m_CarLaneLeftCount + edge.m_CarLaneStraightCount + edge.m_CarLaneRightCount + edge.m_CarLaneUTurnCount > 0;
		const hasPublicCarLanes = edge.m_PublicCarLaneLeftCount + edge.m_PublicCarLaneStraightCount + edge.m_PublicCarLaneRightCount + edge.m_PublicCarLaneUTurnCount > 0;
		const hasTrackLanes = edge.m_TrackLaneLeftCount + edge.m_TrackLaneStraightCount + edge.m_TrackLaneRightCount > 0;
		const hasPedestrianLanes = edge.m_PedestrianLaneStopLineCount + edge.m_PedestrianLaneNonStopLineCount > 0;
		const hasBicycleLanes = (edge.m_BicycleLaneCount ?? 0) > 0;

		if (!hasCarLanes && !hasPublicCarLanes && !hasTrackLanes && !hasPedestrianLanes && !hasBicycleLanes) {
			return null;
		}

		return (
			<div key={edgeIdx} className={styles.edgeSignalRow}>
				<div className={styles.edgeLabel}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.Edge]") ?? "Edge"} {edgeIdx + 1}</div>
				<div className={styles.signalGroup}>
					{hasCarLanes && (
						<div className={styles.laneTypeGroup}>
							<span className={styles.laneTypeLabel}>🚗</span>
							{edge.m_CarLaneLeftCount > 0 && (
								<SignalButton 
									state={getSignalState(edge.m_EdgeGroupMask.m_Car.m_Left.m_GoGroupMask, edge.m_EdgeGroupMask.m_Car.m_Left.m_YieldGroupMask, phaseIndex)}
									direction="left"
									onClick={() => handleSignalClick(edge, "car", "left")}
								/>
							)}
							{edge.m_CarLaneStraightCount > 0 && (
								<SignalButton 
									state={getSignalState(edge.m_EdgeGroupMask.m_Car.m_Straight.m_GoGroupMask, edge.m_EdgeGroupMask.m_Car.m_Straight.m_YieldGroupMask, phaseIndex)}
									direction="straight"
									onClick={() => handleSignalClick(edge, "car", "straight")}
								/>
							)}
							{edge.m_CarLaneRightCount > 0 && (
								<SignalButton 
									state={getSignalState(edge.m_EdgeGroupMask.m_Car.m_Right.m_GoGroupMask, edge.m_EdgeGroupMask.m_Car.m_Right.m_YieldGroupMask, phaseIndex)}
									direction="right"
									onClick={() => handleSignalClick(edge, "car", "right")}
								/>
							)}
							{edge.m_CarLaneUTurnCount > 0 && (
								<SignalButton 
									state={getSignalState(edge.m_EdgeGroupMask.m_Car.m_UTurn.m_GoGroupMask, edge.m_EdgeGroupMask.m_Car.m_UTurn.m_YieldGroupMask, phaseIndex)}
									direction="uTurn"
									onClick={() => handleSignalClick(edge, "car", "uTurn")}
								/>
							)}
						</div>
					)}
					{hasPedestrianLanes && (
						<div className={styles.laneTypeGroup}>
							<span className={styles.laneTypeLabel}>🚶</span>
							<SignalButton
								state={getSignalState(edge.m_EdgeGroupMask.m_Pedestrian.m_GoGroupMask, 0, phaseIndex)}
								direction="all"
								onClick={() => handleSignalClick(edge, "pedestrian", "all")}
							/>
						</div>
					)}
					{hasBicycleLanes && (
						<div className={styles.laneTypeGroup}>
							<span className={styles.laneTypeLabel}><Bicycle /></span>
							<SignalButton
								state={getSignalState(edge.m_EdgeGroupMask.m_Bicycle.m_GoGroupMask, 0, phaseIndex)}
								direction="all"
								onClick={() => handleSignalClick(edge, "bicycle", "all")}
							/>
						</div>
					)}
				</div>
			</div>
		);
	};

	return (
		<div className={styles.memberSignalEditor}>
			<div className={styles.signalEditorHeader}>
				<span>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.Phase]") ?? "Phase"} {phaseIndex + 1} {translate("UI.LABEL[C2VM.TrafficLightsEnhancement.Signals]") ?? "signals"}</span>
				<span className={styles.signalLegend}>
					<span style={{color: "#388e3c"}}>●{translate("Tooltip.LABEL[C2VM.TrafficLightsEnhancement.TrafficSignGo]") ?? "Go"}</span>
					<span style={{color: "#f9a825"}}>●{translate("Tooltip.LABEL[C2VM.TrafficLightsEnhancement.TrafficSignYield]") ?? "Yield"}</span>
					<span style={{color: "#d32f2f"}}>●{translate("Tooltip.LABEL[C2VM.TrafficLightsEnhancement.TrafficSignStop]") ?? "Stop"}</span>
				</span>
			</div>
			{memberEdges.map((edge, idx) => renderEdgeSignals(edge, idx))}
		</div>
	);
};

export default function TrafficGroupsMainPanel(props: { groups: MainPanelItemTrafficGroup[] }) {
	const { translate } = useLocalization();
	const groups = props.groups;
	const currentGroup = groups.find(g => g.isCurrentJunctionInGroup);
	
	
	const edgeInfoList = useValue(edgeInfo.binding);
	
	
	const [viewingGroupId, setViewingGroupId] = useState<{index: number, version: number} | null>(null);
	
	
	const [expandedMembers, setExpandedMembers] = useState<Set<string>>(new Set());
	
	
	const [editingPhaseIndex, setEditingPhaseIndex] = useState<Record<string, number>>({});
	
	
	const viewingGroup = viewingGroupId 
		? groups.find(g => g.groupIndex === viewingGroupId.index && g.groupVersion === viewingGroupId.version)
		: null;
	const displayedGroup = viewingGroup || currentGroup;
	const groupTarget = displayedGroup && {
		groupIndex: displayedGroup.groupIndex,
		groupVersion: displayedGroup.groupVersion
	};
	
	const previousState = groups.length > 0 ? groups[0].previousState : undefined;

	const rightPanelScrollRef = useRef<ScrollableRef>(null);
	const savedScrollPosition = useRef<number>(0);

	useEffect(() => {
		if (rightPanelScrollRef.current && savedScrollPosition.current >= 0) {
			const timer = setTimeout(() => {
				if (rightPanelScrollRef.current) {
					rightPanelScrollRef.current.setScrollPosition(savedScrollPosition.current);
					savedScrollPosition.current = -1; 
				}
			}, 50);
			
			return () => clearTimeout(timer);
		}
	}, [displayedGroup]);

	
	useEffect(() => {
		if (displayedGroup && 
			displayedGroup.members && 
			displayedGroup.members.length === 1 && 
			displayedGroup.members[0].isCurrentJunction &&
			!viewingGroupId) {
			
			const firstMember = displayedGroup.members[0];
			
			
			const entity: Entity = { index: firstMember.index, version: firstMember.version };
			focusEntity(entity);
			
			const jsonData = JSON.stringify({
				index: firstMember.index,
				version: firstMember.version,
				stayOnTrafficGroups: true
			});
			callSelectJunction(jsonData);
			
			
			setViewingGroupId({
				index: displayedGroup.groupIndex,
				version: displayedGroup.groupVersion
			});
		}
	}, [displayedGroup?.members?.length, displayedGroup?.groupIndex, displayedGroup?.groupVersion, viewingGroupId]);

	const handleViewGroup = (groupIndex: number, groupVersion: number) => {
		
		if (viewingGroupId?.index === groupIndex && viewingGroupId?.version === groupVersion) {
			setViewingGroupId(null);
		} else {
			setViewingGroupId({ index: groupIndex, version: groupVersion });
		}
	};

	const handleNameChange = (name: string) => {
		if (displayedGroup) {
			callSetTrafficGroupName(JSON.stringify({
				groupIndex: displayedGroup.groupIndex,
				groupVersion: displayedGroup.groupVersion,
				name: name
			}));
		}
	};

	const handleMemberClick = (member: GroupMemberInfo) => {
		if (rightPanelScrollRef.current) {
			const currentScroll = rightPanelScrollRef.current.getScrollPosition();
			savedScrollPosition.current = currentScroll;
		}
		
		
		const entity: Entity = { index: member.index, version: member.version };
		focusEntity(entity);
		
		const jsonData = JSON.stringify({
			index: member.index,
			version: member.version,
			stayOnTrafficGroups: true  
		});
		callSelectJunction(jsonData);
	};

	return (
		<div className={styles.container}>
			<div className={styles.leftPanelContainer}>
				<Scrollable style={{ flex: 1 }} contentStyle={ItemContainerStyle}>
					{groups.map(group => (
						<GroupItem 
							key={`${group.groupIndex}-${group.groupVersion}`} 
							data={group}
							isViewing={viewingGroupId?.index === group.groupIndex && viewingGroupId?.version === group.groupVersion}
							onView={handleViewGroup}
						/>
					))}
				</Scrollable>
				<Divider />
				<CreateGroupButton />
				<BackButton previousState={previousState} />
			</div>
			<div className={styles.rightPanelContainer}>
				<Scrollable ref={rightPanelScrollRef} style={{ flex: 1 }} contentStyle={{ flex: 1 }} trackStyle={{ marginLeft: "0.25em" }}>
					{displayedGroup ? (
						<>
							<div className={styles.sectionTitle}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.GroupInfo]") ?? "Group info"}</div>
							<div className={styles.statRow}>
								<div className={styles.statLabel}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.Name]") ?? "Name"}</div>
								<div className={styles.nameInputContainer}>
									<TextInput
										value={displayedGroup.name}
										onChange={handleNameChange}
										placeholder={translate("UI.LABEL[C2VM.TrafficLightsEnhancement.GroupName]") ?? "Group name"}
									/>
								</div>
							</div>
							<div className={styles.statRow}>
								<div className={styles.statLabel}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.Members]") ?? "Members"}</div>
								<div className={styles.statValue}>{displayedGroup.memberCount}</div>
							</div>
							
						
							<Divider />
							<div className={styles.sectionTitle}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.GroupMembers]") ?? "Group members"}</div>
							
							{displayedGroup.members && displayedGroup.members.length > 0 ? (
								<>
									
									{displayedGroup.members.map((member) => (
								<FocusDisabled>
									<Tooltip tooltip={translate("Tooltip.LABEL[C2VM.TrafficLightsEnhancement.GroupMemberFoldout]") ?? "Click a member name to select the junction, and click the foldout to show its options."} direction="right">
										<MemberFoldout
											key={`${member.index}-${member.version}`}
											member={member}
											onMemberClick={handleMemberClick}
											currentGroup={displayedGroup}
											isLockstep={displayedGroup.isCoordinated && !displayedGroup.greenWaveEnabled}
										/>
									</Tooltip>
								</FocusDisabled>
								
							))}
								</>
							) : (
								<div className={styles.infoText}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.NoMembersInGroup]") ?? "No members in this group."}</div>
							)}

							{displayedGroup.isCoordinated && !displayedGroup.greenWaveEnabled && (
								<div className={styles.infoText} style={{ fontStyle: 'italic', color: 'var(--accentColorNormal)' }}>
									{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.LockstepModeLeaderControls]") ?? "Lockstep mode: leader controls all phases."}
								</div>
							)}
							<AddMemberButton currentGroup={displayedGroup} />
							<SelectMemberInWorldButton currentGroup={displayedGroup} />
							{displayedGroup.isCurrentJunctionInGroup && <RemoveFromGroupButton />}
							{displayedGroup.members && displayedGroup.members.length > 1 && (
								<MatchPhaseTimingsButton displayedGroup={displayedGroup} />
							)}
							<Divider />
							<div className={styles.sectionTitle}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.GroupSettings]") ?? "Group settings"}</div>
							
							<Row hoverEffect={true} className={styles.hover} onClick={() =>
								callSetCoordinated(JSON.stringify({ ...groupTarget, coordinated: !displayedGroup.isCoordinated }))}>
								<Checkbox isChecked={displayedGroup.isCoordinated} />
								<div className={styles.dimLabel}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.EnableCoordination]") ?? "Enable coordination"}</div>
							</Row>
							<Row hoverEffect={true} className={styles.hover} onClick={() =>
								callSetGreenWaveEnabled(JSON.stringify({ ...groupTarget, enabled: !displayedGroup.greenWaveEnabled }))}>
								<Checkbox isChecked={displayedGroup.greenWaveEnabled} />
								<div className={styles.dimLabel}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.EnableGreenWave]") ?? "Enable green wave"}</div>
							</Row>

							{displayedGroup.greenWaveEnabled && (
								<>
									<MainPanelRange data={{
										itemType: "range",
										key: "GreenWaveSpeed",
										label: "Speed",
										value: displayedGroup.greenWaveSpeed,
										valuePrefix: "",
										valueSuffix: " u/s",
										min: 10,
										max: 100,
										step: 5,
										defaultValue: 50,
										enableTextField: true,
										textFieldRegExp: "^\\d{0,3}$",
										tooltip: translate("Tooltip.LABEL[C2VM.TrafficLightsEnhancement.GreenWaveSpeed]") ?? "Sets the target speed for the green wave coordination. Higher speeds mean traffic lights will change earlier to accommodate faster-moving vehicles."
									}} onChangeOverride={(speed) => callSetGreenWaveSpeed(JSON.stringify({ ...groupTarget, speed }))} />

									<MainPanelRange data={{
										itemType: "range",
										key: "GreenWaveOffset",
										label: "Offset",
										value: displayedGroup.greenWaveOffset,
										valuePrefix: "",
										valueSuffix: "s",
										min: -30,
										max: 30,
										step: 1,
										defaultValue: 0,
										enableTextField: true,
										textFieldRegExp: "^-?\\d{0,2}$",
										tooltip: translate("Tooltip.LABEL[C2VM.TrafficLightsEnhancement.GreenWaveOffset]") ?? "Adjusts the timing offset for the green wave. Positive values delay the wave, negative values advance it. Use this to fine-tune coordination."
									}} onChangeOverride={(offset) => callSetGreenWaveOffset(JSON.stringify({ ...groupTarget, offset }))} />
								</>
							)}
							
							<Divider />
						
							<div className={styles.sectionTitle}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.Statistics]") ?? "Statistics"}</div>
							<ItemTitle title="GroupId" secondaryText={`${displayedGroup.groupIndex}:${displayedGroup.groupVersion}`} dim={true} />
							<ItemTitle title="Coordinated" secondaryText={displayedGroup.isCoordinated ? "Yes" : "No"} dim={true} />
							<ItemTitle title="GreenWave" secondaryText={displayedGroup.greenWaveEnabled ? "Enabled" : "Disabled"} dim={true} />
							{displayedGroup.greenWaveEnabled && (
								<>
									<ItemTitle title="Speed" secondaryText={`${displayedGroup.greenWaveSpeed} u/s`} dim={true} />
									<ItemTitle title="Offset" secondaryText={`${displayedGroup.greenWaveOffset}s`} dim={true} />
								</>
							)}
							{displayedGroup.isCoordinated && (
								<ItemTitle title="SyncMode" secondaryText={displayedGroup.greenWaveEnabled ? "GreenWave" : "Lockstep"} dim={true} />
							)}
							{displayedGroup.isCurrentJunctionInGroup && (
								<>
									<ItemTitle title="JunctionRole" secondaryText={displayedGroup.isCurrentJunctionLeader ? "Leader" : "Follower"} dim={true} />
									{!displayedGroup.isCurrentJunctionLeader && displayedGroup.distanceToLeader !== undefined && (
										<ItemTitle title="DistanceToLeader" secondaryText={`${displayedGroup.distanceToLeader.toFixed(1)}m`} dim={true} />
									)}
									{displayedGroup.greenWaveEnabled && !displayedGroup.isCurrentJunctionLeader && displayedGroup.signalDelay !== undefined && displayedGroup.signalDelay !== 0 && (
										<ItemTitle title="SignalDelay" secondaryText={`${displayedGroup.signalDelay}s`} dim={true} />
									)}
								</>
							)}
						</>
					) : (
						<div className={styles.infoText}>{translate("UI.LABEL[C2VM.TrafficLightsEnhancement.SelectGroupToAddJunction]") ?? "Select a group to add this junction, or create a new group."}</div>
					)}
				</Scrollable>
			</div>
		</div>
	);
}
