-- 按人工命名版研究修订物理类型；UnitInfo 保留等宽位段表示，兼容既有对象成员下标。
editor.format.schema {
  id="builtin.research.20261015",
  definition=[[
struct MapBounds {
  width:ushort;
  height:ushort;
  playable_left:ushort;
  playable_top:ushort;
  playable_width:ushort;
  playable_height:ushort;
}

struct TerrainLayer {
  terrain_id:ubyte;
  sprite_variant:ubyte;
  offset_x:byte;
  offset_y:byte;
}

struct ByteTriplet {
  byte_0:ubyte;
  byte_1:ubyte;
  byte_2:ubyte;
}

struct MapUnlockRect {
  min_x:ushort;
  min_y:ushort;
  max_x:ushort;
  max_y:ushort;
}

struct UnitInfo { cell_index:short; faction_slot:ushort; unit_uid:ushort; unit_type_id:ushort; level_and_formation:ushort; facing_and_move_points:ushort; hp:ushort; max_hp:ushort; base_hp_percent:ushort; upgrade_experience:ushort; }

struct FactionProfile {
  faction_slot:ushort;
  country_id:ushort;
  camp_id:ubyte;
  is_ai:ubyte;
  survival_rule:ubyte;
  skip_in_turn_order:ubyte;
  gold_balance:uint;
  industry_balance:uint;
  gold_income_multiplier:float;
  industry_income_multiplier:float;
  unit_hp_multiplier:float;
  map_color_abgr:uint;
  unknown_at_32:ushort;
  linked_cell_index_plus_one:short;
}

table MapTerrain {
  bounds:MapBounds (id: 0);
  default_ground_type:ubyte (id: 1);
  cell_terrain_bits:[ushort] (id: 2);
  terrain_layers:[TerrainLayer] (id: 3);
  full_visibility:bool (id: 4);
}

table MissionObjective {
  objective_type:ushort (id: 0);
  objective_value:short (id: 1);
  deadline_turn:ushort (id: 2);
  name_text_id:ushort (id: 3);
  completion_status:ubyte (id: 4);
}

table MissionRules {
  objectives:[MissionObjective] (id: 0);
  turn_limit:ushort (id: 1);
}

table DeploymentPoint {
  cell_index:short (id: 0);
  spawn_facing:ubyte (id: 1);
  force_navy_only:bool (id: 2);
  allowed_unit_branch:ubyte (id: 3);
}

table DeploymentSettings {
  unknown_0:ubyte (id: 0);
  deployment_points:[DeploymentPoint] (id: 1);
}

table FactionSpecialUnit {
  special_unit_id:ushort (id: 0);
  level:ubyte (id: 1);
  assignment_wait:ubyte (id: 2);
}

table CardCooldown {
  card_id:ushort (id: 0);
  cooldown_turns_remaining:ushort (id: 1);
}

table FactionHostility {
  target_faction_slot:ushort (id: 0);
  hostility_weight:short (id: 1);
}

table DefeatedUnitCountByMarker {
  objective_marker:ubyte (id: 0);
  defeated_count:ushort (id: 1);
}

table FactionBuff {
  buff_id:ushort (id: 0);
  remaining_ticks:ushort (id: 1);
  decrement_turn_slot:ushort (id: 2);
}

table FactionBehaviorTree {
  behavior_tree_id:ushort (id: 0);
  task_state:[ubyte] (id: 1);
}

table FactionRuntimeState {
  general_ids:[ushort] (id: 0);
  cards_played_this_strategic_turn:ushort (id: 1);
  strategy_override_ids:[ushort] (id: 2);
  evacuated_unit_count:ushort (id: 3);
  defeated_unit_count:ushort (id: 4);
  defeated_counts_by_marker:[DefeatedUnitCountByMarker] (id: 5);
  action_flags:ushort (id: 6);
  diplomacy_group_id:ushort (id: 7);
  unknown_8:ushort (id: 8);
  unknown_9:ushort (id: 9);
  war_entry_notice_turn:ushort (id: 10);
  unknown_11:ushort (id: 11);
  defeat_notice_consumed:bool (id: 12);
  is_taking_turn:bool (id: 13);
  is_defeated:bool (id: 14);
  is_eliminated_from_strategy:bool (id: 15);
  active_buffs:[FactionBuff] (id: 16);
  unknown_17:ushort (id: 17);
  unknown_18:ubyte (id: 18);
  limited_recruits_used:ushort (id: 19);
  legion_research_progress:ushort (id: 20);
  front_general_slots:[byte] (id: 21);
  supply_packs_used:ubyte (id: 22);
  forced_march_cooldown_turns:ubyte (id: 23);
  general_dismissal_cooldown_turns:ubyte (id: 24);
}

table Faction {
  info:FactionProfile (id: 0);
  branch_tech_levels:[ubyte] (id: 1);
  special_units:[FactionSpecialUnit] (id: 2);
  card_cooldowns:[CardCooldown] (id: 3);
  runtime_state:FactionRuntimeState (id: 4);
  hostility_weights:[FactionHostility] (id: 5);
  behavior_tree:FactionBehaviorTree (id: 6);
  legion_research_level:ubyte (id: 7);
  strategy_group_id:ushort (id: 8);
  strategic_ai_style:ubyte (id: 9);
}

table FactionRoster {
  factions:[Faction] (id: 0);
}

struct CaptureReward {
  reward_code:ushort;
  amount:ushort;
}

struct BuildingInfo {
  owner_faction_slot:ushort;
  building_type_id:ushort;
  sprite_mode:ubyte;
  sprite_variant:ubyte;
  offset_x:byte;
  offset_y:byte;
}

table SpawnedUnitAiTemplate {
  ai_style:ubyte (id: 0);
  score_bias:short (id: 1);
  target_cell_index:short = -1 (id: 2);
  movement_restriction:ubyte (id: 3);
  guard_radius:ubyte (id: 4);
  target_unit_uid:ushort (id: 5);
  guard_cell_index:short (id: 6);
}

table BuildingBuff {
  buff_id:ushort (id: 0);
  remaining_ticks:ushort (id: 1);
  decrement_turn_slot:ushort (id: 2);
}

table BuildingExtraSettings {
  unknown_0:ubyte (id: 0);
  ai_score_bias:short (id: 1);
  unknown_2:ubyte (id: 2);
}

table BuildingBehaviorTree {
  behavior_tree_id:ushort (id: 0);
  task_state:[ubyte] (id: 1);
}

table Building {
  info:BuildingInfo (id: 0);
  capture_reward:CaptureReward (id: 1);
  spawned_unit_ai:SpawnedUnitAiTemplate (id: 2);
  active_buffs:[BuildingBuff] (id: 3);
  extra_settings:BuildingExtraSettings (id: 4);
  behavior_tree:BuildingBehaviorTree (id: 5);
  spawn_facing:ubyte = 1 (id: 6);
  facility_id:ubyte (id: 7);
}

table Fortification {
  fort_type_id:ubyte (id: 0);
  construction_turn_slot:ubyte (id: 1);
  construction_turns_remaining:ubyte (id: 2);
  sprite_facing:ubyte (id: 3);
}

table CellState {
  cell_index:ushort (id: 0);
  city_name_text_id:ushort (id: 1);
  objective_marker:ubyte (id: 2);
  building:Building (id: 3);
  fortification:Fortification (id: 4);
  fire_state:ByteTriplet (id: 5);
  ground_reward_id:ubyte (id: 6);
}

table StrategicProvince {
  anchor_cell_index:short (id: 0);
  owner_faction_slot:ushort (id: 1);
  is_active:bool = true (id: 2);
  spy_block_turns_remaining:ubyte (id: 3);
  misdirection_turns_remaining:ubyte (id: 4);
}

table MapState {
  cell_states:[CellState] (id: 0);
  encoded_evacuation_cells:[short] (id: 1);
  province_anchor_by_cell:[short] (id: 2);
  legion_label_cells:[short] (id: 3);
  unlock_rects:[MapUnlockRect] (id: 4);
  provinces_enabled:bool (id: 5);
  provinces:[StrategicProvince] (id: 6);
  last_unlocked_rect_index:short (id: 7);
}

table UnitAiBehavior {
  ai_style:ubyte (id: 0);
  score_bias:short (id: 1);
  target_cell_index:short (id: 2);
  movement_restriction:ubyte (id: 3);
  guard_radius:ubyte (id: 4);
  target_unit_uid:ushort (id: 5);
  guard_cell_index:short (id: 6);
}

table UnitBuff {
  buff_id:ushort (id: 0);
  remaining_ticks:ushort (id: 1);
  decrement_turn_slot:ushort (id: 2);
}

table UnitRuntimeState {
  move_path_cell_count:ubyte (id: 0);
  upgrade_count:ubyte (id: 1);
  active_buffs:[UnitBuff] (id: 2);
  extra_actions_this_turn:ubyte (id: 3);
  carrier_sortie_points:ubyte (id: 4);
  aircraft_types_used_mask:int (id: 5);
  action_flags:ubyte (id: 6);
  redeploy_origin_cell_index:short = -1 (id: 7);
}

table AttachedSpecialUnit {
  special_unit_id:ushort (id: 0);
  level:ubyte (id: 1);
  hp:ushort (id: 2);
  max_hp:ushort (id: 3);
  base_hp_percent:ushort (id: 4);
  promotion_flags:ushort (id: 5);
}

table GeneralState {
  general_id:ushort (id: 0);
  is_appointed:bool (id: 1);
  promotion_level_id:ubyte (id: 2);
  badge_item_id:ushort (id: 3);
}

table UnitBehaviorTree {
  behavior_tree_id:ushort (id: 0);
  task_state:[ubyte] (id: 1);
}

table Unit {
  info:UnitInfo (id: 0);
  country_override_id:ushort (id: 1);
  objective_marker:ubyte (id: 2);
  ai_behavior:UnitAiBehavior (id: 3);
  reinforcement_registration_turn:ushort (id: 4);
  base_morale:byte (id: 5);
  morale_recovery_turns_remaining:byte (id: 6);
  unit_flags:ubyte (id: 7);
  runtime_state:UnitRuntimeState (id: 8);
  unknown_9:ByteTriplet (id: 9);
  special_unit:AttachedSpecialUnit (id: 10);
  general:GeneralState (id: 11);
  behavior_tree:UnitBehaviorTree (id: 12);
  faction_unit_ordinal:ushort (id: 13);
  defeat_drop_reward_id:ubyte (id: 14);
}

table ScriptUnitGroup {
  group_id:ushort (id: 0);
  member_unit_uids:[ushort] (id: 1);
}

table ProvinceGarrison {
  province_anchor_cell_index:short (id: 0);
  member_unit_uids:[ushort] (id: 1);
}

table UnitRoster {
  units:[Unit] (id: 0);
  script_unit_groups:[ScriptUnitGroup] (id: 1);
  next_unit_uid:ushort (id: 2);
  province_garrisons:[ProvinceGarrison] (id: 3);
}

table ScriptTriggerGroup {
  group_id:ushort (id: 0);
  callback_name:string (id: 1);
  is_armed:bool (id: 2);
}

table ScriptTriggerState {
  script_path:string (id: 0);
  trigger_groups:[ScriptTriggerGroup] (id: 1);
  registered_events:[ubyte] (id: 2);
  pending_actions:[ubyte] (id: 3);
}

table CellReinforcementOrder {
  requested_cell_index:short (id: 0);
  unit_uid:ushort (id: 1);
  scheduled_turn:ushort (id: 2);
}

table CellReinforcementQueue {
  deployment_cell_index:short (id: 0);
  orders:[CellReinforcementOrder] (id: 1);
}

table FactionReinforcementOrder {
  requested_cell_index:short (id: 0);
  unit_uid:ushort (id: 1);
  scheduled_turn:ushort (id: 2);
}

table FactionReinforcementQueue {
  faction_slot:ushort (id: 0);
  orders:[FactionReinforcementOrder] (id: 1);
}

table ScheduledCardUse {
  card_id:ushort (id: 0);
  unknown_1:ushort (id: 1);
  scheduled_turn:ushort (id: 2);
}

table FactionCardQueue {
  faction_slot:ushort (id: 0);
  orders:[ScheduledCardUse] (id: 1);
}

table PurchasableReinforcement {
  reinforcement_id:ushort (id: 0);
  deployments_remaining:ubyte (id: 1);
  is_paid:bool (id: 2);
}

table AirfieldSupportOrder {
  aircraft_type:ushort (id: 0);
  airfield_cell_index:short (id: 1);
  faction_slot:ushort (id: 2);
  scheduled_turn:ushort (id: 3);
}

table AirfieldSupportQueue {
  airfield_cell_index:short (id: 0);
  orders:[AirfieldSupportOrder] (id: 1);
}

table FactionAirSupportOrder {
  aircraft_type:ushort (id: 0);
  airfield_cell_index:short (id: 1);
  faction_slot:ushort (id: 2);
  scheduled_turn:ushort (id: 3);
}

table FactionAirSupportQueue {
  faction_slot:ushort (id: 0);
  orders:[FactionAirSupportOrder] (id: 1);
}

table ReinforcementState {
  unit_orders_by_cell:[CellReinforcementQueue] (id: 0);
  unit_orders_by_faction:[FactionReinforcementQueue] (id: 1);
  card_orders_by_faction:[FactionCardQueue] (id: 2);
  purchasable_reinforcements:[PurchasableReinforcement] (id: 3);
  supply_balance:ushort (id: 4);
  air_orders_by_airfield:[AirfieldSupportQueue] (id: 5);
  air_orders_by_faction:[FactionAirSupportQueue] (id: 6);
  used_discount_medal_ids:[ushort] (id: 7);
}

table WeatherPeriod {
  weather_type:ubyte (id: 0);
  start_turn:ushort (id: 1);
  duration_turns:ushort (id: 2);
}

table WeatherSchedule {
  periods:[WeatherPeriod] (id: 0);
}

table PlayerGeneralRoster {
  generals:[GeneralState] (id: 0);
}

table BattleData {
  format_version:ushort (id: 0);
  terrain:MapTerrain (id: 1);
  mission:MissionRules (id: 2);
  deployment:DeploymentSettings (id: 3);
  faction_roster:FactionRoster (id: 4);
  map_state:MapState (id: 5);
  unit_roster:UnitRoster (id: 6);
  script_state:ScriptTriggerState (id: 7);
  reinforcement_state:ReinforcementState (id: 8);
  weather_schedule:WeatherSchedule (id: 9);
  behavior_tree_library:[ubyte] (id: 10);
  player_general_roster:PlayerGeneralRoster (id: 11);
}
]],
}
