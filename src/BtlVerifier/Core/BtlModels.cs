/*
 * BtlModels.cs
 * 
 * 本文件定义了 BtlVerifier 使用的强类型关卡配置数据模型：
 * - 包含了与 C# 对象相互绑定的 JSON 节点序列化结构（如 StageModel、MapTerrainModel、BattleInfoModel、AIInfoModel、FactionInfoModel 等）。
 * - 声明了大量的 `[JsonIgnore]` 分析属性（如 Offset、Cells、CitiesStatus、TilesOffset 等），用于记录和跟踪字段在 BTL 原始二进制字节数组中的绝对内存物理地址，从而为编辑器和可视网格提供像素/字节对应的高亮定位支持。
 */
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BtlVerifier
{
    // 关卡整本配置强类型模型，记录关键的物理文件偏移位置
    public class BattleDataModel
    {
        [JsonPropertyName("format_version")]
        public ushort FormatVersion { get; set; }

        [JsonPropertyName("terrain")]
        public MapTerrainModel Terrain { get; set; }

        [JsonPropertyName("mission")]
        public MissionRulesModel Mission { get; set; }

        [JsonPropertyName("deployment")]
        public DeploymentSettingsModel Deployment { get; set; }

        [JsonPropertyName("faction_roster")]
        public FactionRosterModel FactionRoster { get; set; }

        [JsonPropertyName("map_state")]
        public JsonElement? MapState { get; set; }

        [JsonPropertyName("unit_roster")]
        public UnitRosterModel UnitRoster { get; set; }

        [JsonPropertyName("script_state")]
        public JsonElement? ScriptState { get; set; }

        [JsonPropertyName("reinforcement_state")]
        public JsonElement? ReinforcementState { get; set; }

        [JsonPropertyName("weather_schedule")]
        public JsonElement? WeatherSchedule { get; set; }

        [JsonPropertyName("behavior_tree_library")]
        public List<byte> BehaviorTreeLibrary { get; set; }

        [JsonPropertyName("player_general_roster")]
        public JsonElement? PlayerGeneralRoster { get; set; }

        // --- 验证器附加的物理文件偏移量跟踪信息 ---
        [JsonIgnore]
        public string File { get; set; }

        [JsonIgnore]
        public int TilesOffset { get; set; }

        [JsonIgnore]
        public int AttributesOffset { get; set; }

        [JsonIgnore]
        public int ReinforcePointsOffset { get; set; }

        [JsonIgnore]
        public Dictionary<string, AirfieldSupportOrderModel> CitiesStatus { get; set; } = new Dictionary<string, AirfieldSupportOrderModel>();

        [JsonIgnore]
        public Dictionary<string, AirfieldSupportOrderModel> HarborsStatus { get; set; } = new Dictionary<string, AirfieldSupportOrderModel>();

        [JsonIgnore]
        public List<CellStateModel> TriggerEvents { get; set; } = new List<CellStateModel>();

        [JsonIgnore]
        public List<CellModel> Cells { get; set; }

        [JsonIgnore]
        public JsonElement? RawRoot { get; set; }
    }

    public class AirfieldSupportOrderModel
    {
        public ushort X { get; set; }
        public ushort Y { get; set; }
        public ushort Owner { get; set; }
        public ushort Level { get; set; }
    }

    public class MapTerrainModel
    {
        [JsonPropertyName("bounds")]
        public MapBoundsModel Bounds { get; set; }

        [JsonPropertyName("default_ground_type")]
        public byte? DefaultGroundType { get; set; }

        [JsonPropertyName("cell_terrain_bits")]
        public List<ushort> CellTerrainBits { get; set; }

        [JsonPropertyName("terrain_layers")]
        public List<List<byte>> TerrainLayers { get; set; }

        [JsonPropertyName("full_visibility")]
        public bool? FullVisibility { get; set; }
    }

    public class MapBoundsModel
    {
        [JsonPropertyName("width")]
        public ushort Width { get; set; }

        [JsonPropertyName("height")]
        public ushort Height { get; set; }

        [JsonPropertyName("playable_left")]
        public ushort PlayableLeft { get; set; }

        [JsonPropertyName("playable_top")]
        public ushort PlayableTop { get; set; }

        [JsonPropertyName("playable_width")]
        public ushort PlayableWidth { get; set; }

        [JsonPropertyName("playable_height")]
        public ushort PlayableHeight { get; set; }
    }

    public class MissionRulesModel
    {
        [JsonPropertyName("objectives")]
        public List<MissionObjectiveModel> Objectives { get; set; }

        [JsonPropertyName("turn_limit")]
        public ushort TurnLimit { get; set; }
    }

    public class MissionObjectiveModel
    {
        [JsonPropertyName("objective_type")]
        public ushort ObjectiveType { get; set; }

        [JsonPropertyName("objective_value")]
        public short ObjectiveValue { get; set; }

        [JsonPropertyName("deadline_turn")]
        public ushort DeadlineTurn { get; set; }

        [JsonPropertyName("name_text_id")]
        public ushort NameTextId { get; set; }

        [JsonPropertyName("completion_status")]
        public byte CompletionStatus { get; set; }

        [JsonPropertyName("_pos")]
        public string PosStr { get; set; }

        [JsonIgnore]
        public int Offset { get; set; }
    }

    public class DeploymentSettingsModel
    {
        [JsonPropertyName("deployment_points")]
        public List<DeploymentPointModel> DeploymentPoints { get; set; }
    }

    public class DeploymentPointModel
    {
        [JsonPropertyName("cell_index")]
        public int CellIndex { get; set; }

        [JsonPropertyName("spawn_facing")]
        public byte SpawnFacing { get; set; }

        [JsonPropertyName("force_navy_only")]
        public bool ForceNavyOnly { get; set; }

        [JsonPropertyName("allowed_unit_branch")]
        public byte AllowedUnitBranch { get; set; }

        [JsonIgnore]
        public byte State { get; set; } // Keep State as ignored property so other structures compile successfully

        [JsonPropertyName("_pos")]
        public string PosStr { get; set; }

        // --- 验证器附加的物理文件偏移量 ---
        [JsonIgnore]
        public int Offset { get; set; }
    }

    public class CellUnitView
    {
        [JsonPropertyName("cell_idx")]
        public int CellIndex { get; set; }

        [JsonPropertyName("faction_id")]
        public byte FactionSlot { get; set; }

        [JsonPropertyName("is_key_unit")]
        public bool IsKeyUnit { get; set; }

        [JsonPropertyName("flag")]
        public byte Flag { get; set; }

        [JsonIgnore]
        public byte State { get; set; } // Keep State as ignored property so other structures compile successfully

        [JsonPropertyName("_pos")]
        public string PosStr { get; set; }

        // --- 验证器附加的物理文件偏移量 ---
        [JsonIgnore]
        public int Offset { get; set; }

        [JsonIgnore]
        public ushort UnitTypeId { get; set; } // Keep UnitId for map tile rendering/lookup

        [JsonIgnore]
        public ushort GeneralId { get; set; }

        [JsonIgnore]
        public ushort FormationSizeId { get; set; }

        [JsonIgnore]
        public ushort HP { get; set; }

        [JsonIgnore]
        public ushort MaxHP { get; set; }

        [JsonIgnore]
        public int AgentIndex { get; set; }

        [JsonIgnore]
        public int DisplayIndex { get; set; }
    }

    public class FactionRosterModel
    {
        [JsonPropertyName("factions")]
        public List<FactionModel> Factions { get; set; }

        [JsonPropertyName("faction_cards")]
        public List<FactionCardsRelationModel> FactionCards { get; set; }

        [JsonPropertyName("version")]
        public ushort Version { get; set; }

        [JsonPropertyName("faction_limits")]
        public List<FactionLimitsRelationModel> FactionLimits { get; set; }
    }

    public class FactionCardsRelationModel
    {
        [JsonPropertyName("faction_id")]
        public ushort FactionId { get; set; }

        [JsonPropertyName("cards")]
        public List<ushort> Cards { get; set; }
    }

    public class FactionLimitsRelationModel
    {
        [JsonPropertyName("faction_id")]
        public ushort FactionId { get; set; }

        [JsonPropertyName("limits")]
        public List<ushort> Limits { get; set; }
    }

    public class FactionModel
    {
        [JsonPropertyName("info")]
        public FactionProfileModel Info { get; set; }

        [JsonPropertyName("branch_tech_levels")]
        public List<byte> BranchTechLevels { get; set; }

        [JsonPropertyName("special_units")]
        public JsonElement? SpecialUnits { get; set; }

        [JsonPropertyName("card_cooldowns")]
        public JsonElement? CardCooldowns { get; set; }

        [JsonPropertyName("runtime_state")]
        public JsonElement? RuntimeState { get; set; }

        [JsonPropertyName("hostility_weights")]
        public JsonElement? HostilityWeights { get; set; }

        [JsonPropertyName("behavior_tree")]
        public JsonElement? BehaviorTree { get; set; }

        [JsonPropertyName("legion_research_level")]
        public byte LegionResearchLevel { get; set; }

        [JsonPropertyName("strategy_group_id")]
        public ushort StrategyGroupId { get; set; }

        [JsonPropertyName("strategic_ai_style")]
        public byte StrategicAiStyle { get; set; }

        [JsonPropertyName("_pos")]
        public string PosStr { get; set; }

        [JsonIgnore]
        public List<byte> Alliances { get; set; }

        [JsonIgnore]
        public List<CardModel> Cards { get; set; }
    }

    public class CardModel
    {
    }

    public class FactionProfileModel
    {
        [JsonPropertyName("faction_slot")]
        public ushort FactionSlot { get; set; }

        [JsonPropertyName("country_id")]
        public ushort CountryId { get; set; }

        [JsonPropertyName("camp_id")]
        public byte CampId { get; set; }

        [JsonPropertyName("is_ai")]
        public byte IsAi { get; set; }

        [JsonPropertyName("survival_rule")]
        public byte SurvivalRule { get; set; }

        [JsonPropertyName("skip_in_turn_order")]
        public byte SkipInTurnOrder { get; set; }

        [JsonPropertyName("gold_balance")]
        public uint GoldBalance { get; set; }

        [JsonPropertyName("industry_balance")]
        public uint IndustryBalance { get; set; }

        [JsonPropertyName("gold_income_multiplier")]
        public float GoldIncomeMultiplier { get; set; }

        [JsonPropertyName("industry_income_multiplier")]
        public float IndustryIncomeMultiplier { get; set; }

        [JsonPropertyName("unit_hp_multiplier")]
        public float UnitHpMultiplier { get; set; }

        [JsonPropertyName("map_color_abgr")]
        public uint MapColorAbgr { get; set; }

        [JsonPropertyName("unknown_at_32")]
        public ushort UnknownAt32 { get; set; }

        [JsonPropertyName("linked_cell_index_plus_one")]
        public int LinkedCellIndexPlusOne { get; set; }
    }

    // FactionLimitsModel 和 FactionCardsModel 保留 (StageConfig 仍在使用)
    public class FactionLimitsModel
    {
        [JsonPropertyName("field_0")]
        public ushort Field0 { get; set; }

        [JsonPropertyName("field_1")]
        public ushort Field1 { get; set; }

        [JsonPropertyName("field_5")]
        public ushort Field5 { get; set; }
    }

    public class FactionCardsModel
    {
        [JsonPropertyName("field_0")]
        public ushort Field0 { get; set; }

        [JsonPropertyName("field_1")]
        public bool Field1 { get; set; }

        [JsonPropertyName("field_2")]
        public ushort Field2 { get; set; }

        [JsonPropertyName("field_3")]
        public ushort Field3 { get; set; }
    }

    public class CellModel
    {
        public int Index { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public ushort Terrain { get; set; }
        public List<byte> Attr { get; set; } = new List<byte>();    // A1 属性
        public List<byte> AttrA2 { get; set; }                       // A2 属性 (可选)
        public List<byte> AttrA3 { get; set; }                       // A3 属性 (可选)
        public CellUnitView Unit { get; set; }                          // 若无部署，则为 null

        // --- 16进制与地址定位的核心偏移参数 ---
        public int TileFileOffset { get; set; }
        public int AttrA1FileOffset { get; set; }
        public int AttrA2FileOffset { get; set; }
        public int AttrA3FileOffset { get; set; }
        public int UnitTableFileOffset { get; set; }

        // 关联的触发器事件 (建筑/工事)，在 BtlBridge 加载时从 TriggerEvents 中填充
        public CellStateModel TriggerBuilding { get; set; }
        public CellStateModel TriggerFort { get; set; }
    }

    // 用于表示 IDA 反汇编伪代码的一行映射数据
    public class DisasmItem
    {
        public int Offset { get; set; }
        public int Length { get; set; }
        public string HexBytes { get; set; }
        public string Description { get; set; }
        public string Section { get; set; }
        public int? TargetOffset { get; set; }
        public int SequenceNo { get; set; }
        public string XrefText { get; set; }
    }

    // 触发器事件解析结果模型
    public class CellStateModel
    {
        public int TileIndex { get; set; }     // 格子一维索引
        public int TileX { get; set; }         // 计算出的X坐标
        public int TileY { get; set; }         // 计算出的Y坐标
        public int EventType { get; set; }     // 事件类型 (0=工事, 4=建筑, 16/20/24=特殊)
        public int FileOffset { get; set; }    // 事件在文件中的偏移

        // Type=4 建筑数据
        public ushort BuildingId { get; set; }  // 建筑配置ID (对应BuildingSettings.json)
        public byte Owner { get; set; }         // 初始归属势力ID
        public sbyte Dx { get; set; }           // 渲染偏移X
        public sbyte Dy { get; set; }           // 渲染偏移Y

        // Type=0 工事数据
        public ushort FortId { get; set; }      // 工事ID (1=雷达,2=战壕,3=地堡,4=要塞炮,5=海岸炮)
    }

    public class UnitRosterModel
    {
        [JsonPropertyName("units")]
        public List<UnitModel> Units { get; set; }
    }

    public class UnitModel
    {
        [JsonPropertyName("info")]
        public UnitInfoModel Info { get; set; }

        [JsonPropertyName("base_morale")]
        public ushort BaseMorale { get; set; }

        [JsonPropertyName("unit_flags")]
        public byte UnitFlags { get; set; }

        [JsonPropertyName("_pos")]
        public string PosStr { get; set; }

        [JsonPropertyName("general")]
        public GeneralStateModel General { get; set; }

        [JsonIgnore]
        public int Offset { get; set; }
    }

    public class GeneralStateModel
    {
        [JsonPropertyName("general_id")]
        public ushort GeneralId { get; set; }
    }

    public class UnitInfoModel
    {
        [JsonPropertyName("unit_uid")]
        public ushort UnitUid { get; set; }

        [JsonPropertyName("faction_slot")]
        public ushort FactionSlot { get; set; }

        [JsonPropertyName("cell_index")]
        public int CellIndex { get; set; }

        [JsonPropertyName("unit_type_id")]
        public ushort UnitTypeId { get; set; }

        [JsonPropertyName("unit_level")]
        public byte UnitLevel { get; set; }

        [JsonPropertyName("formation_size_id")]
        public byte FormationSizeId { get; set; }

        [JsonPropertyName("facing")]
        public byte Facing { get; set; }

        [JsonPropertyName("move_points")]
        public byte MovePoints { get; set; }

        [JsonPropertyName("hp")]
        public ushort Hp { get; set; }

        [JsonPropertyName("max_hp")]
        public ushort MaxHp { get; set; }

        [JsonPropertyName("base_hp_percent")]
        public ushort BaseHpPercent { get; set; }

        [JsonPropertyName("upgrade_experience")]
        public ushort UpgradeExperience { get; set; }
    }
}
