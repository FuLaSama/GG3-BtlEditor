/*
 * BtlSchema.cs
 * 
 * 本文件是 BtlVerifier 中用于解析 FlatBuffers 模式定义映射的类：
 * - 提供静态内置和动态外部两种 FBS 架构加载方式。
 * - 动态载入 (LoadFromFbs): 解析 FlatBuffers 结构声明，生成与 BtlToolchain 一致的 `UniqueToFieldName`/`FieldToUniqueName` 动态类型双向映射字典，用于在对 BTL 二进制反编译之后做字段可读化名称翻译。
 */
using System;
using System.Collections.Generic;

namespace BtlVerifier
{
    // 定义 FlatBuffers 中的模式定义映射，帮助底层反序列化程序查找字段名与类型
    public static class BtlSchema
    {
        private static readonly Dictionary<string, string> _displayTypeMap = new Dictionary<string, string>
        {
            {"uint8", "ubyte"}, {"int8", "byte"}, {"uint16", "ushort"}, {"int16", "short"},
            {"uint32", "uint"}, {"int32", "int"}, {"uint64", "ulong"}, {"int64", "long"},
            {"float", "float"}, {"double", "double"}, {"bool", "bool"}, {"string", "string"}
        };

        private static string MapToDisplayType(string fbsType)
        {
            if (_displayTypeMap.TryGetValue(fbsType, out var mapped)) return mapped;
            if (fbsType.StartsWith("vector_")) return "vector";
            return "table";
        }

        public static Dictionary<string, Dictionary<string, string>> FieldToUniqueName { get; private set; }
        public static Dictionary<string, Dictionary<string, string>> UniqueToFieldName { get; private set; }
        public static Dictionary<string, string> GlobalUniqueToField { get; private set; }
        public static Dictionary<string, string> GlobalFieldToUnique { get; private set; }

        static BtlSchema()
        {
            FieldToUniqueName = new Dictionary<string, Dictionary<string, string>>();
            UniqueToFieldName = new Dictionary<string, Dictionary<string, string>>();
            GlobalUniqueToField = new Dictionary<string, string>();
            GlobalFieldToUnique = new Dictionary<string, string>();

            WorkspacePath = FindWorkspaceRoot();
            DefaultFbsPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "battle.fbs");

            BuildUniqueNameMappings();
        }

        public static void BuildUniqueNameMappings()
        {
            FieldToUniqueName.Clear();
            UniqueToFieldName.Clear();
            GlobalUniqueToField.Clear();
            GlobalFieldToUnique.Clear();

            var allSchemas = UseDynamic ? DynamicSchema : Schema;
            var globalTableCounters = new Dictionary<string, int>();

            // Sort keys to guarantee deterministic order
            foreach (var tableName in System.Linq.Enumerable.OrderBy(allSchemas.Keys, k => k))
            {
                if (tableName.StartsWith("_")) continue;
                var fields = allSchemas[tableName];

                var fieldMap = new Dictionary<string, string>();
                var uniqueMap = new Dictionary<string, string>();

                var activeCounters = IsStructType(tableName) ? new Dictionary<string, int>() : globalTableCounters;

                var sortedIds = System.Linq.Enumerable.ToList(fields.Keys);
                sortedIds.Sort();

                foreach (int fid in sortedIds)
                {
                    var fi = fields[fid];
                    string displayType = MapToDisplayType(fi.Type);

                    if (!activeCounters.ContainsKey(displayType))
                        activeCounters[displayType] = 0;

                    string uniqueName = $"{displayType}_{activeCounters[displayType]}";
                    activeCounters[displayType]++;

                    fieldMap[fi.Name] = uniqueName;
                    uniqueMap[uniqueName] = fi.Name;

                    GlobalUniqueToField[uniqueName] = fi.Name;
                    GlobalFieldToUnique[fi.Name] = uniqueName;
                }

                FieldToUniqueName[tableName] = fieldMap;
                UniqueToFieldName[tableName] = uniqueMap;
            }
        }

        public struct FieldInfo
        {
            public string Name;
            public string Type;
            public string Comment;
            public string EnumName;

            public FieldInfo(string name, string type, string comment = "", string enumName = "")
            {
                Name = name;
                Type = type;
                Comment = comment ?? "";
                EnumName = enumName ?? "";
            }
        }

        public static readonly Dictionary<string, Dictionary<int, FieldInfo>> Schema = new Dictionary<string, Dictionary<int, FieldInfo>>
        {
            { "BattleData", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("format_version", "uint16") },
                { 1, new FieldInfo("terrain", "MapTerrain") },
                { 2, new FieldInfo("mission", "MissionRules") },
                { 3, new FieldInfo("deployment", "DeploymentSettings") },
                { 4, new FieldInfo("faction_roster", "FactionRoster") },
                { 5, new FieldInfo("map_state", "MapState") },
                { 6, new FieldInfo("unit_roster", "UnitRoster") },
                { 7, new FieldInfo("script_state", "ScriptTriggerState") },
                { 8, new FieldInfo("reinforcement_state", "ReinforcementState") },
                { 9, new FieldInfo("weather_schedule", "WeatherSchedule") },
                { 10, new FieldInfo("behavior_tree_library", "vector_uint8") },
                { 11, new FieldInfo("player_general_roster", "PlayerGeneralRoster") }
            }},
            { "MapTerrain", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("bounds", "MapBounds") },
                { 1, new FieldInfo("default_ground_type", "uint8") },
                { 2, new FieldInfo("cell_terrain_bits", "vector_uint16") },
                { 3, new FieldInfo("terrain_layers", "vector_TerrainLayer") },
                { 4, new FieldInfo("full_visibility", "bool") }
            }},
            { "MapBounds", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("width", "uint16") },
                { 1, new FieldInfo("height", "uint16") },
                { 2, new FieldInfo("playable_left", "uint16") },
                { 3, new FieldInfo("playable_top", "uint16") },
                { 4, new FieldInfo("playable_width", "uint16") },
                { 5, new FieldInfo("playable_height", "uint16") }
            }},
            { "MissionRules", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("objectives", "vector_MissionObjective") },
                { 1, new FieldInfo("turn_limit", "uint16") }
            }},
            { "MissionObjective", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("objective_type", "uint16") },
                { 1, new FieldInfo("objective_value", "int16") },
                { 2, new FieldInfo("deadline_turn", "uint16") },
                { 3, new FieldInfo("name_text_id", "uint16") },
                { 4, new FieldInfo("completion_status", "uint8") }
            }},
            { "DeploymentSettings", new Dictionary<int, FieldInfo> {
                { 1, new FieldInfo("deployment_points", "vector_DeploymentPoint") }
            }},
            { "DeploymentPoint", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("cell_index", "uint16") },
                { 1, new FieldInfo("spawn_facing", "uint8") },
                { 2, new FieldInfo("force_navy_only", "bool") },
                { 3, new FieldInfo("allowed_unit_branch", "uint8") }
            }},
            { "FactionRoster", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("factions", "vector_Faction") },
                { 1, new FieldInfo("faction_cards", "vector_FactionCardsRelation") },
                { 2, new FieldInfo("version", "uint16") },
                { 3, new FieldInfo("faction_limits", "vector_FactionLimitsRelation") }
            }},
            { "Faction", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("info", "FactionProfile") },
                { 1, new FieldInfo("branch_tech_levels", "vector_uint8") },
                { 2, new FieldInfo("special_units", "vector_FactionSpecialUnit") },
                { 3, new FieldInfo("card_cooldowns", "vector_CardCooldown") },
                { 4, new FieldInfo("runtime_state", "FactionRuntimeState") },
                { 5, new FieldInfo("hostility_weights", "vector_FactionHostility") },
                { 6, new FieldInfo("behavior_tree", "FactionBehaviorTree") },
                { 7, new FieldInfo("legion_research_level", "uint8") },
                { 8, new FieldInfo("strategy_group_id", "uint16") },
                { 9, new FieldInfo("strategic_ai_style", "uint8") }
            }},
            { "FactionProfile", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("faction_slot", "uint16") },
                { 1, new FieldInfo("country_id", "uint16") },
                { 2, new FieldInfo("camp_id", "uint8") },
                { 3, new FieldInfo("is_ai", "uint8") },
                { 4, new FieldInfo("survival_rule", "uint8") },
                { 5, new FieldInfo("skip_in_turn_order", "uint8") },
                { 6, new FieldInfo("gold_balance", "uint32") },
                { 7, new FieldInfo("industry_balance", "uint32") },
                { 8, new FieldInfo("gold_income_multiplier", "float") },
                { 9, new FieldInfo("industry_income_multiplier", "float") },
                { 10, new FieldInfo("unit_hp_multiplier", "float") },
                { 11, new FieldInfo("map_color_abgr", "uint32") },
                { 12, new FieldInfo("unknown_at_32", "uint16") },
                { 13, new FieldInfo("linked_cell_index_plus_one", "uint16") }
            }},
            { "FactionCardsRelation", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("faction_id", "uint16") },
                { 1, new FieldInfo("cards", "vector_uint16") }
            }},
            { "FactionLimitsRelation", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("faction_id", "uint16") },
                { 1, new FieldInfo("limits", "vector_uint16") }
            }},
            { "FactionSpecialUnit", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("special_unit_id", "uint16") },
                { 1, new FieldInfo("level", "uint8") },
                { 2, new FieldInfo("assignment_wait", "uint8") }
            }},
            { "CardCooldown", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("card_id", "uint16") },
                { 1, new FieldInfo("cooldown_turns_remaining", "uint16") }
            }},
            { "FactionHostility", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("target_faction_slot", "uint16") },
                { 1, new FieldInfo("hostility_weight", "int16") }
            }},
            { "DefeatedUnitCountByMarker", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("objective_marker", "uint8") },
                { 1, new FieldInfo("defeated_count", "uint16") }
            }},
            { "FactionBuff", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("buff_id", "uint16") },
                { 1, new FieldInfo("remaining_ticks", "uint16") },
                { 2, new FieldInfo("decrement_turn_slot", "uint16") }
            }},
            { "FactionBehaviorTree", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("behavior_tree_id", "uint16") },
                { 1, new FieldInfo("task_state", "vector_uint8") }
            }},
            { "FactionRuntimeState", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("general_ids", "vector_uint8") },
                { 1, new FieldInfo("cards_played_this_strategic_turn", "uint16") },
                { 2, new FieldInfo("strategy_override_ids", "vector_uint16") },
                { 3, new FieldInfo("evacuated_unit_count", "uint16") },
                { 4, new FieldInfo("defeated_unit_count", "uint16") },
                { 5, new FieldInfo("defeated_counts_by_marker", "vector_DefeatedUnitCountByMarker") },
                { 6, new FieldInfo("action_flags", "uint16") },
                { 7, new FieldInfo("diplomacy_group_id", "uint16") },
                { 10, new FieldInfo("war_entry_notice_turn", "uint16") },
                { 12, new FieldInfo("defeat_notice_consumed", "bool") },
                { 13, new FieldInfo("is_taking_turn", "bool") },
                { 14, new FieldInfo("is_defeated", "bool") },
                { 15, new FieldInfo("is_eliminated_from_strategy", "bool") },
                { 16, new FieldInfo("active_buffs", "vector_FactionBuff") },
                { 19, new FieldInfo("limited_recruits_used", "uint16") },
                { 20, new FieldInfo("legion_research_progress", "uint16") },
                { 21, new FieldInfo("front_general_slots", "vector_uint8") },
                { 22, new FieldInfo("supply_packs_used", "uint8") },
                { 23, new FieldInfo("forced_march_cooldown_turns", "uint8") },
                { 24, new FieldInfo("general_dismissal_cooldown_turns", "uint8") }
            }},
            { "FactionLimits", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("field_0", "uint16") },
                { 1, new FieldInfo("field_1", "uint16") },
                { 5, new FieldInfo("field_5", "uint16") }
            }},
            { "FactionCards", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("field_0", "uint16") },
                { 1, new FieldInfo("field_1", "bool") },
                { 2, new FieldInfo("field_2", "uint16") },
                { 3, new FieldInfo("field_3", "uint16") }
            }},
            { "Card", new Dictionary<int, FieldInfo>() },
            { "MapState", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("cell_states", "vector_CellState") },
                { 1, new FieldInfo("encoded_evacuation_cells", "vector_int16") },
                { 2, new FieldInfo("province_anchor_by_cell", "vector_int16") },
                { 3, new FieldInfo("legion_label_cells", "vector_int16") },
                { 4, new FieldInfo("unlock_rects", "vector_MapUnlockRect") },
                { 5, new FieldInfo("provinces_enabled", "bool") },
                { 6, new FieldInfo("provinces", "vector_StrategicProvince") },
                { 7, new FieldInfo("last_unlocked_rect_index", "int16") }
            }},
            { "CellState", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("cell_index", "uint16", "格子一维索引") },
                { 1, new FieldInfo("city_name_text_id", "uint16") },
                { 2, new FieldInfo("objective_marker", "bool") },
                { 3, new FieldInfo("building", "Building", "建筑初始化子表 (Type=4时存在)") },
                { 4, new FieldInfo("fortification", "Fortification", "工事/特殊区域子表 (Type=0/16/20/24时存在)") }
            }},
            { "Building", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("info", "BuildingInfo", "8字节建筑数据结构体") },
                { 1, new FieldInfo("capture_reward", "TriggerEventSub1", "子表1") },
                { 2, new FieldInfo("spawned_unit_ai", "SpawnedUnitAiTemplate", "子表2") },
                { 3, new FieldInfo("active_buffs", "BuildingBuff", "子表3") },
                { 4, new FieldInfo("extra_settings", "BuildingExtraSettings", "子表4") },
                { 5, new FieldInfo("behavior_tree", "BuildingBehaviorTree", "子表5") },
                { 6, new FieldInfo("spawn_facing", "uint8", "标志位/扩展参数") }
            }},
            { "Fortification", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("fort_type_id", "uint16", "工事ID (1=雷达,2=战壕,3=地堡,4=要塞炮,5=海岸炮)") },
                { 1, new FieldInfo("construction_turn_slot", "TriggerEventSub1", "子表1") },
                { 2, new FieldInfo("construction_turns_remaining", "SpawnedUnitAiTemplate", "子表2") },
                { 3, new FieldInfo("sprite_facing", "uint8", "标志位/扩展参数") }
            }},
            { "TriggerEventSub1", new Dictionary<int, FieldInfo>() },
            { "SpawnedUnitAiTemplate", new Dictionary<int, FieldInfo>() },
            { "BuildingBuff", new Dictionary<int, FieldInfo>() },
            { "BuildingExtraSettings", new Dictionary<int, FieldInfo>() },
            { "BuildingBehaviorTree", new Dictionary<int, FieldInfo>() },
            { "BuildingInfo", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("owner_faction_slot", "uint16", "状态/激活标志位 (恒为1)") },
                { 1, new FieldInfo("building_type_id", "uint16", "建筑配置ID (BuildingSettings.json)") },
                { 2, new FieldInfo("sprite_mode", "uint8", "附加标志 (恒为1)") },
                { 3, new FieldInfo("sprite_variant", "uint8", "初始归属势力ID") },
                { 4, new FieldInfo("offset_x", "int8", "渲染偏移X") },
                { 5, new FieldInfo("offset_y", "int8", "渲染偏移Y") }
            }},
            { "StrategicProvince", new Dictionary<int, FieldInfo>() },
            { "MapUnlockRect", new Dictionary<int, FieldInfo>() },
            { "UnitRoster", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("units", "vector_Unit") },
                { 1, new FieldInfo("script_unit_groups", "vector_ScriptUnitGroup") },
                { 2, new FieldInfo("next_unit_uid", "uint16") },
                { 3, new FieldInfo("province_garrisons", "vector_ProvinceGarrison") }
            }},
            { "Unit", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("info", "UnitInfo") },
                { 2, new FieldInfo("objective_marker", "uint8") },
                { 3, new FieldInfo("ai_behavior", "UnitAiBehavior") },
                { 4, new FieldInfo("reinforcement_registration_turn", "uint16") },
                { 5, new FieldInfo("base_morale", "uint8") },
                { 6, new FieldInfo("morale_recovery_turns_remaining", "uint8") },
                { 7, new FieldInfo("unit_flags", "uint8") },
                { 8, new FieldInfo("runtime_state", "UnitRuntimeState") },
                { 10, new FieldInfo("special_unit", "AttachedSpecialUnit") },
                { 11, new FieldInfo("general", "GeneralState") },
                { 12, new FieldInfo("behavior_tree", "UnitBehaviorTree") },
                { 14, new FieldInfo("defeat_drop_reward_id", "uint8") }
            }},
            { "UnitAiBehavior", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("ai_style", "uint8") },
                { 1, new FieldInfo("score_bias", "uint16") },
                { 2, new FieldInfo("target_cell_index", "int16") },
                { 3, new FieldInfo("movement_restriction", "uint8") },
                { 4, new FieldInfo("guard_radius", "uint8") },
                { 5, new FieldInfo("target_unit_uid", "uint16") },
                { 6, new FieldInfo("guard_cell_index", "int16") }
            }},
            { "UnitRuntimeState", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("move_path_cell_count", "uint8") },
                { 1, new FieldInfo("upgrade_count", "uint8") },
                { 2, new FieldInfo("active_buffs", "vector_UnitBuff") },
                { 3, new FieldInfo("extra_actions_this_turn", "uint8") },
                { 4, new FieldInfo("carrier_sortie_points", "uint8") },
                { 5, new FieldInfo("aircraft_types_used_mask", "int32") },
                { 6, new FieldInfo("action_flags", "uint8") },
                { 7, new FieldInfo("redeploy_origin_cell_index", "int16") }
            }},
            { "UnitBuff", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("buff_id", "uint16") },
                { 1, new FieldInfo("remaining_ticks", "uint16") },
                { 2, new FieldInfo("decrement_turn_slot", "uint16") }
            }},
            { "AttachedSpecialUnit", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("special_unit_id", "uint16") },
                { 1, new FieldInfo("level", "uint8") },
                { 2, new FieldInfo("hp", "uint16") },
                { 3, new FieldInfo("max_hp", "uint16") },
                { 4, new FieldInfo("base_hp_percent", "uint16") },
                { 5, new FieldInfo("promotion_flags", "uint16") }
            }},
            { "GeneralState", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("general_id", "uint16") },
                { 1, new FieldInfo("is_appointed", "bool") },
                { 2, new FieldInfo("promotion_level_id", "uint8") }
            }},
            { "UnitBehaviorTree", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("behavior_tree_id", "uint16") },
                { 1, new FieldInfo("task_state", "vector_uint8") }
            }},
            { "ScriptUnitGroup", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("group_id", "uint16") },
                { 1, new FieldInfo("member_unit_uids", "vector_uint16") }
            }},
            { "ProvinceGarrison", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("province_anchor_cell_index", "uint16") },
                { 1, new FieldInfo("member_unit_uids", "vector_uint16") }
            }},
            { "ScriptTriggerState", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("script_path", "string") },
                { 1, new FieldInfo("trigger_groups", "vector_ScriptTriggerGroup") },
                { 2, new FieldInfo("registered_events", "vector_uint8") },
                { 3, new FieldInfo("pending_actions", "vector_uint8") }
            }},
            { "ScriptTriggerGroup", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("group_id", "uint16") },
                { 1, new FieldInfo("callback_name", "string") },
                { 2, new FieldInfo("is_armed", "bool") }
            }},
            { "ReinforcementState", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("unit_orders_by_cell", "vector_FactionCards") },
                { 1, new FieldInfo("unit_orders_by_faction", "vector_FactionLimits") },
                { 2, new FieldInfo("card_orders_by_faction", "vector_TechUpgrade") },
                { 3, new FieldInfo("purchasable_reinforcements", "vector_Diplomacy") },
                { 5, new FieldInfo("air_orders_by_airfield", "vector_AirfieldSupportOrder") },
                { 6, new FieldInfo("air_orders_by_faction", "vector_FactionAirSupportOrder") },
                { 7, new FieldInfo("used_discount_medal_ids", "vector_uint16") }
            }},
            { "TechUpgrade", new Dictionary<int, FieldInfo>() },
            { "Diplomacy", new Dictionary<int, FieldInfo>() },
            { "AirfieldSupportOrder", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("aircraft_type", "uint16") },
                { 1, new FieldInfo("airfield_cell_index", "uint16") },
                { 2, new FieldInfo("faction_slot", "uint16") },
                { 3, new FieldInfo("scheduled_turn", "uint16") }
            }},
            { "FactionAirSupportOrder", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("aircraft_type", "uint16") },
                { 1, new FieldInfo("airfield_cell_index", "uint16") },
                { 2, new FieldInfo("faction_slot", "uint16") },
                { 3, new FieldInfo("scheduled_turn", "uint16") }
            }},
            { "WeatherSchedule", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("periods", "vector_WeatherPeriod") }
            }},
            { "WeatherPeriod", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("weather_type", "uint8") },
                { 1, new FieldInfo("start_turn", "uint16") },
                { 2, new FieldInfo("duration_turns", "uint16") }
            }},
            { "PlayerGeneralRoster", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("generals", "uint16") }
            }},
            { "UnitInfo", new Dictionary<int, FieldInfo> {
                { 0, new FieldInfo("cell_index", "uint16") },
                { 1, new FieldInfo("faction_slot", "uint16") },
                { 2, new FieldInfo("unit_uid", "uint16") },
                { 3, new FieldInfo("unit_type_id", "uint16") },
                { 4, new FieldInfo("level_and_formation", "uint16") },
                { 5, new FieldInfo("facing_and_move_points", "uint16") },
                { 6, new FieldInfo("hp", "uint16") },
                { 7, new FieldInfo("max_hp", "uint16") },
                { 8, new FieldInfo("base_hp_percent", "uint16") },
                { 9, new FieldInfo("upgrade_experience", "uint16") }
            }}
        };

        private static readonly HashSet<string> TableTypes = new HashSet<string>
        {
            "BattleData", "MapTerrain", "MissionRules", "DeploymentSettings", "DeploymentPoint", "FactionRoster",
            "MapState", "CellState", "Building", "Fortification", "StrategicProvince", "MapUnlockRect", "UnitRoster", "Unit", "ScriptUnitGroup",
            "ProvinceGarrison", "ScriptTriggerState", "ScriptTriggerGroup", "ReinforcementState", "WeatherSchedule", "PlayerGeneralRoster",
            "MissionObjective", "Faction", "Card", "FactionCards", "FactionLimits",
            "TechUpgrade", "Diplomacy", "AirfieldSupportOrder", "FactionAirSupportOrder", "WeatherPeriod",
            "TriggerEventSub1", "SpawnedUnitAiTemplate", "BuildingBuff", "BuildingExtraSettings", "BuildingBehaviorTree",
            "FactionCardsRelation", "FactionLimitsRelation",
            "FactionSpecialUnit", "CardCooldown", "FactionHostility",
            "DefeatedUnitCountByMarker", "FactionBuff", "FactionBehaviorTree", "FactionRuntimeState",
            "UnitAiBehavior", "UnitRuntimeState", "UnitBuff", "AttachedSpecialUnit", "GeneralState", "UnitBehaviorTree"
        };
        
        public static bool UseDynamic = true;
        public static readonly Dictionary<string, Dictionary<int, FieldInfo>> DynamicSchema = new Dictionary<string, Dictionary<int, FieldInfo>>();
        public static readonly HashSet<string> DynamicTableTypes = new HashSet<string>();
        public static readonly HashSet<string> DynamicStructTypes = new HashSet<string>();

        public static readonly string WorkspacePath;
        public static readonly string DefaultFbsPath;

        static string FindWorkspaceRoot()
        {
            foreach (var start in new[] { AppDomain.CurrentDomain.BaseDirectory, System.IO.Directory.GetCurrentDirectory() })
            {
                if (string.IsNullOrEmpty(start)) continue;
                string dir = start;
                while (!string.IsNullOrEmpty(dir))
                {
                    if (System.IO.File.Exists(System.IO.Path.Combine(dir, "schema", "battle.fbs"))
                        || System.IO.File.Exists(System.IO.Path.Combine(dir, "BtldMapEditor.sln"))
                        || System.IO.File.Exists(System.IO.Path.Combine(dir, "btl相关代码", "battle.fbs")))
                        return dir;
                    string parent = System.IO.Path.GetDirectoryName(dir);
                    if (parent == dir) break;
                    dir = parent;
                }
            }
            return System.IO.Directory.GetCurrentDirectory();
        }

        /// <summary>
        /// 自动加载默认 FBS Schema 文件，若文件不存在则静默回退到硬编码模式。
        /// </summary>
        public static void AutoLoadDefaultFbs()
        {
            string fbsPath = DefaultFbsPath;

            if (System.IO.File.Exists(fbsPath))
            {
                try
                {
                    LoadFromFbs(fbsPath);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[FBS Error] Failed to load dynamic schema: {ex}");
                    // FBS 解析失败，回退到硬编码
                    UseDynamic = false;
                }
            }
            else
            {
                UseDynamic = false;
            }
        }

        public static void LoadFromFbs(string fbsFilePath)
        {
            string text = System.IO.File.ReadAllText(fbsFilePath);
            
            // Inline includes dynamically (e.g. include "structs.sym";)
            var includeRegex = new System.Text.RegularExpressions.Regex(@"include\s+""([^""]+)"";");
            while (true)
            {
                var match = includeRegex.Match(text);
                if (!match.Success) break;
                string incFile = match.Groups[1].Value;
                string incPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(fbsFilePath), incFile);
                string incText = System.IO.File.Exists(incPath) ? System.IO.File.ReadAllText(incPath) : "";
                // Replace include statement with actual file contents
                text = text.Replace(match.Value, incText);
            }

            // Remove block comments (but preserve single-line // comments for field-level extraction)
            text = System.Text.RegularExpressions.Regex.Replace(text, @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline);

            DynamicSchema.Clear();
            DynamicTableTypes.Clear();
            DynamicStructTypes.Clear();

            var blockRegex = new System.Text.RegularExpressions.Regex(@"(table|struct)\s+(\w+)\s*\{([^}]*)\}", System.Text.RegularExpressions.RegexOptions.Singleline);
            var matches = blockRegex.Matches(text);

            foreach (System.Text.RegularExpressions.Match match in matches)
            {
                string blockType = match.Groups[1].Value;
                string name = match.Groups[2].Value;
                string body = match.Groups[3].Value;

                if (blockType == "table")
                {
                    DynamicTableTypes.Add(name);
                }
                else if (blockType == "struct")
                {
                    // 以 _ 开头的伪结构体 (_Meta, _Enum_* 等) 仅用于文档，不作为真实 struct 注册
                    if (!name.StartsWith("_"))
                        DynamicStructTypes.Add(name);
                }

                var fields = new Dictionary<int, FieldInfo>();
                // 逐行解析字段：先分离注释，再匹配字段定义，避免注释中的分号干扰
                var fieldDefRegex = new System.Text.RegularExpressions.Regex(@"(\w+)\s*:\s*([^;]+);");
                string[] bodyLines = body.Split('\n');
                var fieldMatchList = new System.Collections.Generic.List<(System.Text.RegularExpressions.Match m, string comment)>();
                foreach (string rawLine in bodyLines)
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith("//")) continue;
                    // 分离行内注释：找到不在引号/括号内的 // 
                    string codePart = line;
                    string commentPart = "";
                    int commentIdx = line.IndexOf("//");
                    if (commentIdx >= 0)
                    {
                        codePart = line.Substring(0, commentIdx);
                        commentPart = line.Substring(commentIdx + 2).Trim();
                    }
                    var fm = fieldDefRegex.Match(codePart);
                    if (fm.Success)
                        fieldMatchList.Add((fm, commentPart));
                }

                int nextId = 0;
                foreach (var (fMatch, rawComment) in fieldMatchList)
                {
                    string fName = fMatch.Groups[1].Value;
                    string fTypeRaw = fMatch.Groups[2].Value.Trim();
                    string fComment = rawComment;

                    // 从注释中提取 @enum(NAME) 标签
                    string enumName = "";
                    var enumMatch = System.Text.RegularExpressions.Regex.Match(fComment, @"@enum\((\w+)\)");
                    if (enumMatch.Success)
                    {
                        enumName = enumMatch.Groups[1].Value;
                        // 从注释中移除 @enum(...) 标签，保留其余注释文本
                        fComment = System.Text.RegularExpressions.Regex.Replace(fComment, @"\s*@enum\(\w+\)", "").Trim();
                    }

                    string fType = fTypeRaw;
                    int id = nextId;

                    var idMatch = System.Text.RegularExpressions.Regex.Match(fTypeRaw, @"\(id:\s*(\d+)\)");
                    if (idMatch.Success)
                    {
                        id = int.Parse(idMatch.Groups[1].Value);
                        fType = System.Text.RegularExpressions.Regex.Replace(fType, @"\s*\(.*?\)", "").Trim();
                    }

                    fType = MapFbsType(fType);
                    fields[id] = new FieldInfo(fName, fType, fComment, enumName);
                    nextId = id + 1;
                }

                DynamicSchema[name] = fields;
            }
            UseDynamic = true;
            BuildUniqueNameMappings();
        }

        private static string MapFbsType(string type)
        {
            if (type.StartsWith("[") && type.EndsWith("]"))
            {
                string elem = type.Substring(1, type.Length - 2).Trim();
                if (elem == "ushort" || elem == "uint16") return "vector_uint16";
                if (elem == "short" || elem == "int16") return "vector_int16";
                if (elem == "uint" || elem == "uint32") return "vector_uint32";
                if (elem == "int" || elem == "int32") return "vector_int32";
                if (elem == "ubyte" || elem == "uint8") return "vector_uint8";
                if (elem == "byte") return "vector_int8";
                if (elem == "float" || elem == "float32") return "vector_float";
                if (elem == "double" || elem == "float64") return "vector_double";
                return "vector_" + elem;
            }

            if (type == "ushort" || type == "uint16") return "uint16";
            if (type == "short" || type == "int16") return "int16";
            if (type == "uint" || type == "uint32") return "uint32";
            if (type == "int" || type == "int32") return "int32";
            if (type == "ubyte" || type == "uint8") return "uint8";
            if (type == "byte") return "int8";  // FlatBuffers 的 byte 是有符号 8 位
            if (type == "float" || type == "float32") return "float";
            if (type == "double" || type == "float64") return "double";
            return type;
        }

        public static Dictionary<int, FieldInfo> GetSchema(string tableType)
        {
            if (UseDynamic)
            {
                if (DynamicSchema.ContainsKey(tableType))
                    return DynamicSchema[tableType];
                return new Dictionary<int, FieldInfo>();
            }

            if (Schema.ContainsKey(tableType))
                return Schema[tableType];
            return new Dictionary<int, FieldInfo>();
        }

        public static bool IsTableType(string type)
        {
            if (UseDynamic)
            {
                return DynamicTableTypes.Contains(type) || type.StartsWith("Table_Field_");
            }
            return TableTypes.Contains(type) || type.StartsWith("Table_Field_");
        }

        /// <summary>
        /// 判断给定类型名是否为结构体 (struct)。
        /// 动态模式下基于 DynamicStructTypes 判定；
        /// 静态模式下保持对 Size/AgentInfo/FactionMetadata 等的兼容。
        /// </summary>
        public static bool IsStructType(string type)
        {
            if (UseDynamic)
            {
                return DynamicStructTypes.Contains(type);
            }
            // 静态回退：兼容旧硬编码
            return type == "MapBounds" || type == "UnitInfo" || type == "FactionProfile" || type == "TerrainLayer" || type == "MapUnlockRect" || type == "BuildingInfo";
        }

        /// <summary>
        /// 计算给定结构体类型的内联字节大小。
        /// 根据其动态 Schema 中定义的所有字段类型，按自然对齐规则顺序累加。
        /// </summary>
        public static int GetStructSize(string structType)
        {
            var schema = GetSchema(structType);
            if (schema == null || schema.Count == 0)
                return 0;

            int currentOffset = 0;
            var sortedIds = new List<int>(schema.Keys);
            sortedIds.Sort();

            foreach (int fid in sortedIds)
            {
                string fieldType = schema[fid].Type;
                int size = GetTypeSize(fieldType);
                // 自然对齐
                currentOffset = ((currentOffset + size - 1) / size) * size;
                currentOffset += size;
            }
            return currentOffset;
        }

        /// <summary>
        /// 获取标量类型的字节大小。
        /// </summary>
        public static int GetTypeSize(string type)
        {
            if (type == "uint8" || type == "int8" || type == "bool" || type == "ubyte" || type == "byte")
                return 1;
            if (type == "uint16" || type == "int16" || type == "ushort" || type == "short")
                return 2;
            if (type == "uint32" || type == "int32" || type == "uint" || type == "int" || type == "float")
                return 4;
            if (type == "uint64" || type == "int64" || type == "double")
                return 8;
            return 1;
        }

        /// <summary>
        /// 获取指定表/结构体中某个字段的注释。
        /// 如果 Schema 中存在该字段且注释不为空，返回 "; 注释内容"；否则返回 defaultComment。
        /// </summary>
        public static string GetFieldComment(string tableType, int fieldId, string defaultComment = "")
        {
            var schema = GetSchema(tableType);
            if (schema != null && schema.ContainsKey(fieldId))
            {
                string comment = schema[fieldId].Comment;
                if (!string.IsNullOrEmpty(comment))
                    return "; " + comment;
            }
            return defaultComment;
        }

        /// <summary>
        /// 从 _Enum_XXX 伪结构体中查找枚举值描述。
        /// 例如 GetEnumDescription("_Enum_ObjectiveMarker", 2, "未知") 会查找 type_2 字段的注释。
        /// </summary>
        public static string GetEnumDescription(string enumStructName, int value, string defaultDesc = "")
        {
            var schema = GetSchema(enumStructName);
            if (schema != null)
            {
                // 遍历所有字段，查找名为 type_N 的条目
                foreach (var kvp in schema)
                {
                    if (kvp.Value.Name == $"type_{value}")
                    {
                        if (!string.IsNullOrEmpty(kvp.Value.Comment))
                            return kvp.Value.Comment;
                    }
                }
            }
            return string.IsNullOrEmpty(defaultDesc) ? $"未知类型 {value}" : defaultDesc;
        }
    }
}
