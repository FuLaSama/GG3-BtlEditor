# BTL 字段命名对照

关卡数据共有 59 种结构、281 个字段。表内按 FlatBuffers 字段号排序，内联结构按成员顺序排列。可按旧名、新名或中文含义搜索。

同一个旧名在不同结构中可能表示不同含义。部队的 `unit_uid` 指向本关的一支部队，`unit_type_id` 指向兵种配置，`faction_slot` 指向本关的势力槽。文件字段以 [battle.fbs](../schema/battle.fbs) 为准。

旧版编辑器曾把部队等级与编制、朝向与移动力分别合成两个 16 位数。具名 JSON 现在分别写出四项。对照表中的部队结构按拆开的字节排列。

## BTL 根表 · BattleData

原结构名 `Root`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `version` | `format_version` | BTL 格式版本号，已核原图填 1。 |
| 1 | `map_terrain` | `terrain` | 地图尺寸、地块属性、分层贴图与全图视野开关。 |
| 2 | `stage_metadata` | `mission` | 胜利目标、目标期限和全局回合上限。 |
| 3 | `battle_info` | `deployment` | 战斗部署配置，含增援与布阵点列表。 |
| 4 | `faction_info` | `faction_roster` | 本关势力列表及各自状态。 |
| 5 | `trigger_info` | `map_state` | 建筑、工事、地图格与战略区域状态 |
| 6 | `ai_info` | `unit_roster` | 部队、UID 分组、自动分配 UID 的起点和战略驻军。 |
| 7 | `region_info` | `script_state` | 关卡剧情的触发组、事件和待执行动作。 |
| 8 | `stage_config` | `reinforcement_state` | 部队增援、空中支援、预约卡、可购买增援和军需，战役及战略模式共用。 |
| 9 | `decal_info` | `weather_schedule` | 天气计划，包含类型、开始回合和持续回合数。 |
| 10 | `rle_metadata` | `behavior_tree_library` | 国家、部队与建筑共用的行为树定义库，以 FlexBuffers 列表保存，按 btid 引用。 |
| 11 | `view_boundary` | `player_general_roster` | 本局玩家将领名单的存档。 |

## 战役规则 · MissionRules

原结构名 `StageMetadata`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `targets` | `objectives` | 有序关卡目标列表，首项为主目标，后续为附加目标。 |
| 1 | `round_limit` | `turn_limit` | 全局回合上限，0 表示不设此上限。 |

## 单项任务目标 · MissionObjective

原结构名 `StageTarget`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `target_type` | `objective_type` | 关卡目标类型编号，0 至 12 的含义见表前注释。 |
| 1 | `target_value` | `objective_value` | 目标参数。按目标类型存地图格号、数量或指定将领编号。战中将领目标存其部队 UID。 |
| 2 | `param1` | `deadline_turn` | 单项目标的回合期限。 |
| 3 | `param2` | `name_text_id` | 目标名称的文本编号，对应将领名或城市名。 |
| 4 | `unk` | `completion_status` | 目标完成状态，0 待判、1 失败、2 逾期完成、3 达标。 |

## 天气计划 · WeatherSchedule

原结构名 `DecalInfo`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `decals` | `periods` | 按顺序登记的天气计划列表。 |

## 天气时段 · WeatherPeriod

原结构名 `Decal`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `decal_type` | `weather_type` | 天气类型，0 晴、1 雨、2 雷雨、3 雪。 |
| 1 | `x` | `start_turn` | 天气开始生效的绝对回合。 |
| 2 | `y` | `duration_turns` | 天气持续的回合数。 |

## 地图地形 · MapTerrain

原结构名 `MapTerrain`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `size` | `bounds` | 地图尺寸 |
| 1 | `val1` | `default_ground_type` | 全图底层的默认地质编号。 |
| 2 | `tiles` | `cell_terrain_bits` | 每格的底图地质、地质交界样式及地块标志，包含海陆、可玩性、图层和区域锁定。 |
| 3 | `attributes` | `terrain_layers` | 按格号排列的图层记录，依次对应该格具备的下层装饰、主地形和上层装饰。 |
| 4 | `val2` | `full_visibility` | 全图可见开关，false 使用局部视野。 |

## 地图与可玩范围 · MapBounds

原结构名 `Size`。

| 成员序号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `width` | `width` | 地图总宽度 |
| 1 | `height` | `height` | 地图总高度 |
| 2 | `left_margin` | `playable_left` | 可玩矩形左边界 x，包含该列 |
| 3 | `top_margin` | `playable_top` | 可玩矩形上边界 y，包含该行 |
| 4 | `playable_width` | `playable_width` | 可玩区域宽度 |
| 5 | `playable_height` | `playable_height` | 可玩区域高度 |

## 单条地形图层记录 · TerrainLayer

原结构名 `TileAttr`。

| 成员序号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `byte0` | `terrain_id` | 地形图层的配置编号，对应 def_mapterrain.xml 的 terrain 属性，0 表示空层。 |
| 1 | `byte1` | `sprite_variant` | 该地形图层的贴图变种序号，从 0 起，255 表示跳过绘制。 |
| 2 | `byte2` | `offset_x` | 该图层在格内的水平绘制偏移，可为负。 |
| 3 | `byte3` | `offset_y` | 该图层在格内的垂直绘制偏移，可为负。 |

## 地图格与区域状态 · MapState

原结构名 `TriggerInfo`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `events` | `cell_states` | 有特殊状态的地图格：建筑、工事、城市名称、目标标记、着火和地面奖励。 |
| 1 | `conditions` | `encoded_evacuation_cells` | 撤离格列表。非负值是显示标记的格号，负值将格号存为 -格号-1 并隐藏标记。 |
| 2 | `var_values` | `province_anchor_by_cell` | 每个地图格所属战略省份的锚点格号，负值表示不属任何省份。 |
| 3 | `var_ids` | `legion_label_cells` | 集团军名牌在地图上的格号列表。 |
| 4 | `actions` | `unlock_rects` | 依次开放的地图矩形范围，包含边界。 |
| 5 | `enabled` | `provinces_enabled` | 是否启用战略区域，影响省份状态和驻军的读取与保存。 |
| 6 | `triggers` | `provinces` | 战略省份列表，记录锚点、归属、有效标志和剩余状态回合。 |
| 7 | `tag` | `last_unlocked_rect_index` | 已经开放的最高矩形序号，缺省 -1。 |

## 特殊地块记录 · CellState

原结构名 `TriggerEvent`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `tile_index` | `cell_index` | 这条记录所在的全图格号。 |
| 1 | `field_1` | `city_name_text_id` | 地图格上的城市名称文本编号，0 表示无标签。 |
| 2 | `field_2` | `objective_marker` | 地图格的目标标记，0 普通、1 主目标、2 附加目标、3 两者兼有、4 隐藏目标、5 到达目标。 |
| 3 | `detail_bldg` | `building` | 这格的建筑，如城市、工厂、港口或机场。 |
| 4 | `detail_fort` | `fortification` | 这格的工事，可以与同格建筑共存。 |
| 5 | `field_5` | `fire_state` | 地图格的火焰状态、扣减顺位及剩余持续次数。 |
| 6 | `field_6` | `ground_reward_id` | 格上的地面奖励编号，对应 UnitedBlessingSettings.Id，0 表示无。 |

## 共用三字节内联结构 · ByteTriplet

原结构名 `Inline3`。

| 成员序号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `b0` | `byte_0` | 地图格的着火标志。 |
| 1 | `b1` | `byte_1` | 地图格火焰的倒计时轮转槽号。 |
| 2 | `b2` | `byte_2` | 地图格火焰的剩余持续计数。 |

## 地图开放矩形 · MapUnlockRect

原结构名 `TriggerAction`。

| 成员序号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `action_type` | `min_x` | x_min：最小横坐标 |
| 1 | `param1` | `min_y` | y_min：最小纵坐标 |
| 2 | `x` | `max_x` | x_max：最大横坐标，包含边界 |
| 3 | `y` | `max_y` | y_max：最大纵坐标，包含边界 |

## 战略省份 · StrategicProvince

原结构名 `TriggerNode`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `field_0` | `anchor_cell_index` | 战略省份的标识格号，即省份锚点。 |
| 1 | `field_1` | `owner_faction_slot` | 战略省份所有者的本关势力槽号。 |
| 2 | `field_2` | `is_active` | 战略省份参与邻接关系与目标选择的有效标志。 |
| 3 | `field_3` | `spy_block_turns_remaining` | 集团军间谍封锁剩余的战略回合数。 |
| 4 | `field_4` | `misdirection_turns_remaining` | 集团军情报误导剩余的战略回合数。 |

## 建筑 · Building

原结构名 `TriggerEventBldg`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `building_data` | `info` | 建筑归属、种类、贴图模式、变体及绘图位置微调。 |
| 1 | `field_1` | `capture_reward` | 一次性占领奖励的编码和数量，见 BuildingExtraData。 |
| 2 | `field_2` | `spawned_unit_ai` | 本建筑提供给部队的 AI 行为模板。 |
| 3 | `field_3` | `active_buffs` | 施加在建筑上的持续效果列表。 |
| 4 | `field_4` | `extra_settings` | 建筑附加设置，包含 AI 评分偏置和两项用途待证的值。 |
| 5 | `field_5` | `behavior_tree` | 建筑自己的行为树及任务进度。 |
| 6 | `field_6` | `spawn_facing` | 建筑模板给部队的初始朝向，缺省为 1，0 水平翻转。 |
| 7 | `field_7` | `facility_id` | 附属设施编号，对应 FacilitySettings.Id。0 无、1 科研中心、2 空军基地、3 重型工厂、4 航母基地。 |

## 建筑基本资料 · BuildingInfo

原结构名 `BuildingData`。

| 成员序号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `val1` | `owner_faction_slot` | 建筑所有者的本关势力槽号。 |
| 1 | `building_id` | `building_type_id` | 建筑类型的配置编号，对应 BuildingSettings.Id。 |
| 2 | `val2` | `sprite_mode` | 建筑贴图模式，2 表示优先使用积雪贴图。 |
| 3 | `owner` | `sprite_variant` | 同一建筑类型的贴图变种编号。 |
| 4 | `dx` | `offset_x` | 建筑贴图的横向偏移。 |
| 5 | `dy` | `offset_y` | 建筑贴图的纵向偏移。 |

## 一次性占领奖励 · CaptureReward

原结构名 `BuildingExtraData`。

| 成员序号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `param0` | `reward_code` | 一次性占领奖励编码，0 无，1 金钱，0x1000 至 0x1FFF 的低 12 位为物品编号。 |
| 1 | `param1` | `amount` | 一次性占领奖励的数量。 |

## 建筑出兵行为模板 · SpawnedUnitAiTemplate

原结构名 `TriggerEventSub2`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `field_0` | `ai_style` | 出兵 AI 类型，决定从这里出兵时采用哪种部队 AI 风格。取值见 UnitAiBehavior.ai_style。 |
| 1 | `field_1` | `score_bias` | 模板的部队 AI 评分偏置，范围为 -100 至 100。 |
| 2 | `field_2` | `target_cell_index` | 模板指定的目标地图格，负值表示沿用部队目标。 |
| 3 | `field_3` | `movement_restriction` | 出兵模板的移动限制，0 无限制、1 不登陆、2 不下海。 |
| 4 | `field_4` | `guard_radius` | 出兵警戒范围，即这座建筑给部队设定的警戒半径。 |
| 5 | `field_5` | `target_unit_uid` | 模板中的目标部队 UID。已核建筑模板不传递此项。 |
| 6 | `field_6` | `guard_cell_index` | 模板中的守卫中心格。已核建筑模板不传递此项，缺省为 -1。 |

## 建筑持续效果 · BuildingBuff

原结构名 `TriggerEventSub3`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `config_id` | `buff_id` | 建筑效果配置编号，对应 BuffSettings.Id。 |
| 1 | `param_1` | `remaining_ticks` | 建筑效果剩余持续计数。 |
| 2 | `param_2` | `decrement_turn_slot` | 扣减建筑效果计数的行动轮转槽号。 |

## 建筑附加设置 · BuildingExtraSettings

原结构名 `TriggerEventSub4`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `field_0` | `unknown_0` | 用途待证。原图见 0、1、2，图卜鲁格的一座建筑填 1。 |
| 1 | `field_1` | `ai_score_bias` | 建筑 AI 评分偏置，范围为 -100 至 100。 |
| 2 | `field_2` | `unknown_2` | 用途待证。原图见 0、2，stage30502 的瑟堡填 2。 |

## 建筑行为树绑定 · BuildingBehaviorTree

原结构名 `TriggerEventSub5`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `agent_type` | `behavior_tree_id` | 建筑行为树编号，引用本关共用行为树中适用于建筑的条目。 |
| 1 | `packed_data` | `task_state` | 建筑行为树的任务进度，存为 FlexBuffers Map。 |

## 工事 · Fortification

原结构名 `TriggerEventFort`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `fort_id` | `fort_type_id` | 工事类型编号，1 雷达、2 战壕、3 地堡、4 要塞炮、5 海岸炮。 |
| 1 | `field_1` | `construction_turn_slot` | 工事在哪个行动顺位扣减建造倒计时。 |
| 2 | `field_2` | `construction_turns_remaining` | 工事剩余建造回合，0 表示完工。 |
| 3 | `field_3` | `sprite_facing` | 工事贴图的朝向。0 水平翻转，非零保持原向。 |

## 部队名册 · UnitRoster

原结构名 `AIInfo`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `agents` | `units` | 本关部队及其状态列表，含已部署和未部署部队。 |
| 1 | `behaviors` | `script_unit_groups` | 按组号登记的部队 UID 名单。 |
| 2 | `faction_id` | `next_unit_uid` | 下一支自动创建部队的全局 UID。 |
| 3 | `routes` | `province_garrisons` | 集团军各省份的驻军名单。 |

## 部队记录 · Unit

原结构名 `AIAgent`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `agent_info` | `info` | 部队的身份、归属、部署、兵种及基础数值。 |
| 1 | `field_1` | `country_override_id` | 部队覆盖使用的国家配置编号，0 表示沿用所属国家。 |
| 2 | `field_2` | `objective_marker` | 部队的关卡目标标记。 |
| 3 | `field_3` | `ai_behavior` | 部队的 AI 行为设置。 |
| 4 | `field_4` | `reinforcement_registration_turn` | 部队自动登记增援的绝对游戏回合，0 表示未设自动登记回合。 |
| 5 | `field_5` | `base_morale` | 部队的基础士气值。 |
| 6 | `field_6` | `morale_recovery_turns_remaining` | 部队从士气崩溃中恢复的剩余回合数。 |
| 7 | `faction_id_extra` | `unit_flags` | 部队状态位。已识别 0x01 已行动、0x02 无可攻击目标的缓存标志、0x40 指定判败规则下未部署部队不计为存活、0x80 撤离资格。0x08 用途待证。 |
| 8 | `extra_table_8` | `runtime_state` | 部队的战中动态状态，含移动、升级、临时效果和回合内操作记录。 |
| 9 | `field_9` | `unknown_9` | 用途待证的部队三字节记录。已核原图和存档均省略此项，部队加载时也跳过它。 |
| 10 | `extra_table_10` | `special_unit` | 部队挂载的特种团。 |
| 11 | `extra_table_11` | `general` | 随队将领的编号、任命状态、晋升等级和徽章。 |
| 12 | `extra_table_12` | `behavior_tree` | 部队行为树绑定与可选运行状态 |
| 13 | `field_13` | `faction_unit_ordinal` | 势力内的部队序号，仅见于 Windows 随包测试图，各势力从 1 起编。已核读档跳过它，制图用途待证。 |
| 14 | `field_14` | `defeat_drop_reward_id` | 部队被击败时掉落的地面奖励编号，对应 UnitedBlessingSettings.Id。 |

## 部队基本资料 · UnitInfo

原结构名 `AgentInfo`。

| 成员序号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `cell_idx` | `cell_index` | 部队部署的战术地图格号，负值表示未指定。 |
| 1 | `faction_id` | `faction_slot` | 所属势力槽，对应 FactionProfile.faction_slot。 |
| 2 | `agent_id` | `unit_uid` | 本关全局部队 UID。剧情、驻军名单和联合阵线名册都用它指向具体部队。 |
| 3 | `unit_id` | `unit_type_id` | 兵种配置编号，对应 ArmySettings.Id。 |
| 4 | `stack_count` | `unit_level` | 兵种等级索引，查 ArmyLevelSettings。 |
| 5 | `unit_level` | `formation_size_id` | 编制层数配置编号，查 ArmyNumberSettings。 |
| 6 | `val5` | `facing` | 部队模型在地图上的朝向。 |
| 7 | `move_points` | `move_points` | 部队移动力。关卡记录初始值，存档记录剩余值。 |
| 8 | `hp` | `hp` | 当前生命值 |
| 9 | `max_hp` | `max_hp` | 最大生命值 |
| 10 | `val8` | `base_hp_percent` | 部队基础生命容量百分比，100 为基准。 |
| 11 | `val9` | `upgrade_experience` | 部队当前累积的升级经验。 |

## 部队AI行为 · UnitAiBehavior

原结构名 `AIAgentBehavior`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `field_0` | `ai_style` | 部队 AI 类型，0 普通、1 激进、2 保守、3 防守、4 躲避。11 和 12 分别是集团军战术攻方和守方。 |
| 1 | `field_1` | `score_bias` | 部队 AI 评分偏置。 |
| 2 | `field_2` | `target_cell_index` | 部队当前的目标地图格号，缺省为 -1。 |
| 3 | `field_3` | `movement_restriction` | 部队移动限制，0 无限制、1 不登陆、2 不下海。 |
| 4 | `field_4` | `guard_radius` | 部队的警戒半径。 |
| 5 | `field_5` | `target_unit_uid` | 目标部队的全局 UID，对应 UnitInfo.unit_uid，0 表示无。 |
| 6 | `field_6` | `guard_cell_index` | 固定守卫地点的地图格号，正数表示已指定。 |

## 部队战中状态 · UnitRuntimeState

原结构名 `AIAgentTable8`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `field_0` | `move_path_cell_count` | 本次移动路径的格数，含起点。 |
| 1 | `field_1` | `upgrade_count` | 本支部队累计升级的次数。 |
| 2 | `binds` | `active_buffs` | 部队当前生效的临时效果列表。 |
| 3 | `field_3` | `extra_actions_this_turn` | 本回合已触发的再动次数。 |
| 4 | `field_4` | `carrier_sortie_points` | 航母当前剩余的航空出击点数。 |
| 5 | `field_5` | `aircraft_types_used_mask` | 航母本回合已经派出的航空兵种位图，按兵种编号占位。 |
| 6 | `field_6` | `action_flags` | 部队动态状态位，包括已补编、已付费补血、已空降或空运、已建工事、联合阵线特种团及跳过一次战略回血。 |
| 7 | `field_7` | `redeploy_origin_cell_index` | 重新部署时使用的原位置格号。 |

## 部队持续效果 · UnitBuff

原结构名 `Table8Entry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `config_id` | `buff_id` | 施加在部队上的效果配置编号，对应 BuffSettings.Id。 |
| 1 | `param_1` | `remaining_ticks` | 部队效果的剩余持续计数。 |
| 2 | `param_2` | `decrement_turn_slot` | 扣减部队效果计数的行动轮转槽号。 |

## 挂载特种团 · AttachedSpecialUnit

原结构名 `AIAgentTable10`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `field_0` | `special_unit_id` | 挂载的特种团配置编号，对应 ExArmySettings.Id。 |
| 1 | `field_1` | `level` | 挂载特种团的等级索引。 |
| 2 | `field_2` | `hp` | 挂载特种团的当前生命值。 |
| 3 | `field_3` | `max_hp` | 挂载特种团的最大生命值。 |
| 4 | `field_4` | `base_hp_percent` | 挂载特种团的基础生命容量百分比。 |
| 5 | `field_5` | `promotion_flags` | 特种团晋升属性位图，依次表示生命、攻击、防御、机动和视野。 |

## 将领状态 · GeneralState

原结构名 `AIAgentTable11`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `general_id` | `general_id` | 将领配置编号，对应 GeneralSettings.Id。 |
| 1 | `param1` | `is_appointed` | 部队上将领的任命状态标志。用于玩家将领名单时不读取此标志。 |
| 2 | `param2` | `promotion_level_id` | 将领当前的晋升等级配置编号，对应 GeneralLevelSettings.Id，0 表示无等级加成。 |
| 3 | `field_3` | `badge_item_id` | 将领佩戴的徽章编号，对应 ItemSettings.Id，0 表示未佩戴。 |

## 部队行为树绑定 · UnitBehaviorTree

原结构名 `AIAgentTable12`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `field_0` | `behavior_tree_id` | 部队行为树编号，引用本关共用行为树库。 |
| 1 | `cells` | `task_state` | 部队行为树的任务进度，存为 FlexBuffers Map。 |

## 剧情部队组 · ScriptUnitGroup

原结构名 `AIBehavior`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `flag` | `group_id` | 剧情使用的部队组号。 |
| 1 | `params` | `member_unit_uids` | 该组各支部队的全局 UID。 |

## 省份驻军 · ProvinceGarrison

原结构名 `AIRoute`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `flag` | `province_anchor_cell_index` | 集团军驻军所在省份的锚点格号。 |
| 1 | `cells` | `member_unit_uids` | 该省驻军部队的全局 UID 有序列表。 |

## 本局玩家将领名册 · PlayerGeneralRoster

原结构名 `ViewBoundary`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `entries` | `generals` | 本局玩家将领名单，含将领编号、晋升等级和徽章。 |

## 势力名册 · FactionRoster

原结构名 `FactionInfo`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `factions` | `factions` | 本关势力列表，以各项 info.faction_id 为势力槽号。 |

## 势力记录 · Faction

原结构名 `Faction`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `info` | `info` | 势力身份、阵营、判败规则、资源、收入与生命倍率、底色及指定格。 |
| 1 | `tiles` | `branch_tech_levels` | 依次存放步兵、装甲、火炮、海军和空军的基础科技等级。 |
| 2 | `forces` | `special_units` | 本势力各型号特种团的解锁、升级及招募等待状态。 |
| 3 | `assignments` | `card_cooldowns` | 本势力各谋略卡的剩余冷却。 |
| 4 | `detail_config` | `runtime_state` | 本势力的战中进度与状态。 |
| 5 | `targets` | `hostility_weights` | 本势力对其他势力的敌意权重列表。 |
| 6 | `stage_num` | `behavior_tree` | 国家行为树的编号及可选任务进度。 |
| 7 | `val1` | `legion_research_level` | 集团军本局科研等级。 |
| 8 | `val2` | `strategy_group_id` | 本势力使用的国家策略组，对应 def_strategy.xml 的 group。 |
| 9 | `general_flag` | `strategic_ai_style` | 集团军战略 AI 风格，0 无个性倍率、1 普通、2 激进、3 保守。 |

## 势力身份与资源 · FactionProfile

原结构名 `FactionMetadata`。

| 成员序号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `faction_id` | `faction_slot` | 本关势力槽号。一个国家可有多个势力槽。 |
| 1 | `country_id` | `country_id` | 国家配置编号，查 CountrySettings.Id。 |
| 2 | `camp` | `camp_id` | 本势力当前所属阵营编号。 |
| 3 | `is_ai` | `is_ai` | 控制者标志，0 为玩家，非零为 AI。 |
| 4 | `general_limit` | `survival_rule` | 本势力的存活条件类型，例如保有建筑、城市或部队。 |
| 5 | `align_1` | `skip_in_turn_order` | 行动顺序的跳过标志。非零表示跳过本势力，已核版本保存该状态，读档时不从此处恢复。 |
| 6 | `initial_gold` | `gold_balance` | 局内金钱余额。新关卡填开局资金，存档记录当前资金。 |
| 7 | `initial_tech` | `industry_balance` | 本势力的局内工业余额。 |
| 8 | `income_modifier` | `gold_income_multiplier` | 势力的金钱收入倍率。 |
| 9 | `damage_modifier` | `industry_income_multiplier` | 集团军模式的工业收入倍率。 |
| 10 | `hp_modifier` | `unit_hp_multiplier` | 势力所属部队的生命容量倍率。 |
| 11 | `color` | `map_color_abgr` | 战略地图上的势力底色，编码为 0xAABBGGRR。 |
| 12 | `align_2` | `unknown_at_32` | 原制图用途待证。部分原图有值。已核版本（含 Android 1.7.10）读入势力时跳过此项，保存写 0。 |
| 13 | `config_id` | `linked_cell_index_plus_one` | 势力指定的地图格，存格号加 1，0 表示未指定。 |

## 势力特种团记录 · FactionSpecialUnit

原结构名 `FactionForceEntry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `country_id` | `special_unit_id` | 特种团配置编号，对应 ExArmySettings.Id。 |
| 1 | `strength` | `level` | 本势力该型号特种团的升级等级。 |
| 2 | `flag` | `assignment_wait` | 本势力再次指派该型号特种团前的等待状态。 |

## 谋略卡冷却 · CardCooldown

原结构名 `FactionAssignEntry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `key_id` | `card_id` | 卡牌配置编号，对应 CardSettings.Id。 |
| 1 | `value` | `cooldown_turns_remaining` | 本势力使用这张卡牌的剩余冷却。 |

## 对指定势力的敌意 · FactionHostility

原结构名 `FactionTargetEntry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `key_id` | `target_faction_slot` | 作为敌意目标的本关势力槽号。 |
| 1 | `value` | `hostility_weight` | 对该势力的有符号敌意权重。 |

## 分类击败统计 · DefeatedUnitCountByMarker

原结构名 `FactionArmyLimitEntry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `type_id` | `objective_marker` | 被击败部队的任务标记。 |
| 1 | `limit` | `defeated_count` | 已击败多少支带这种标记的部队。 |

## 势力持续效果 · FactionBuff

原结构名 `FactionTechBindEntry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `tech_id` | `buff_id` | 施加给本势力的效果编号，对应 BuffSettings.Id。 |
| 1 | `param_1` | `remaining_ticks` | 势力效果的剩余持续计数。 |
| 2 | `param_2` | `decrement_turn_slot` | 扣减该效果计数的行动轮转槽号。 |

## 国家行为树绑定 · FactionBehaviorTree

原结构名 `FactionStageNum`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `stage_id` | `behavior_tree_id` | 国家行为树编号，与本关共用行为树中的编号对应。 |
| 1 | `packed_data` | `task_state` | 国家行为树的任务进度，存为 FlexBuffers Map。 |

## 势力战中状态 · FactionRuntimeState

原结构名 `FactionDetailConfig`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `general_pool` | `general_ids` | 本局势力的将领名单，各项引用 GeneralSettings.Id。 |
| 1 | `field_1` | `cards_played_this_strategic_turn` | 本战略回合已常规使用的谋略卡张数。 |
| 2 | `tech_ids` | `strategy_override_ids` | 要启用的国家策略编号列表，对应 def_strategy.xml 中各策略的 id。 |
| 3 | `field_3` | `evacuated_unit_count` | 本势力已成功撤离的部队数。 |
| 4 | `field_4` | `defeated_unit_count` | 本势力累计击败的部队数。 |
| 5 | `army_limits` | `defeated_counts_by_marker` | 按部队任务标记分组的累计击败数。 |
| 6 | `field_6` | `action_flags` | 势力行为状态位。已识别 bit0 为零费用特种团招募，bit1 为用卡结算。其余位待证。 |
| 7 | `field_7` | `diplomacy_group_id` | 集团军外交分组编号。0 中立、1 轴心、2 同盟，3 和 4 为宣战后可出现的分组，65535 表示未设置。 |
| 8 | `field_8` | `unknown_8` | 用途待证。已核程序不从此项恢复状态，存档写 0。 |
| 9 | `field_9` | `unknown_9` | 用途待证。已核程序不从此项恢复状态，存档写 0。 |
| 10 | `field_10` | `war_entry_notice_turn` | 敌对势力参战提示的预定战略回合，0 表示没有待提示项。 |
| 11 | `field_11` | `unknown_11` | 用途待证。已核程序不从此项恢复状态，存档写 0。 |
| 12 | `field_12` | `defeat_notice_consumed` | 势力的判败或出局通知是否已取出。 |
| 13 | `field_13` | `is_taking_turn` | 势力当前是否正在行动。 |
| 14 | `field_14` | `is_defeated` | 势力在当前战术战斗中的判败标志。 |
| 15 | `field_15` | `is_eliminated_from_strategy` | 势力在集团军战略地图上的出局标志。 |
| 16 | `tech_binds` | `active_buffs` | 本势力的持续效果、剩余计数以及递减时的行动顺位。 |
| 17 | `field_17` | `unknown_17` | 用途待证。已核程序不从此项恢复状态，存档写 0。 |
| 18 | `field_18` | `unknown_18` | 用途待证的开关。已核程序不从此项恢复状态，存档写 false。 |
| 19 | `field_19` | `limited_recruits_used` | 已用的限额特种团招募名额数。 |
| 20 | `field_20` | `legion_research_progress` | 集团军本局科研升级的进度余量。 |
| 21 | `general_states` | `front_general_slots` | 与 general_pool 逐项对应的战线将领名单席位，从 0 起，-1 表示未匹配。 |
| 22 | `field_22` | `supply_packs_used` | 本势力已用的战地补给包次数。 |
| 23 | `field_23` | `forced_march_cooldown_turns` | 征服模式的强行军剩余冷却回合。 |
| 24 | `field_24` | `general_dismissal_cooldown_turns` | 征服模式的将领卸任剩余冷却回合。 |

## 地图部署配置 · DeploymentSettings

原结构名 `BattleInfo`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `field_0` | `unknown_0` | 用途待证的单字节。已核程序不读取它，保存写 0。原声明为布尔或普通字节尚未确定。 |
| 1 | `reinforce_points` | `deployment_points` | 增援投放点和挑战模式开局布阵点列表。 |

## 增援与布阵点 · DeploymentPoint

原结构名 `ReinforcePoint`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `cell_idx` | `cell_index` | 增援或布阵的中心地图格号。 |
| 1 | `faction_id` | `spawn_facing` | 使用该点投放部队时的初始朝向，0 水平翻转。 |
| 2 | `val1` | `force_navy_only` | 强制将此点的兵种限制设为海军的标志。 |
| 3 | `val2` | `allowed_unit_branch` | 此点允许的兵种大类，0 不限，1 步兵、2 装甲、3 火炮、4 海军、5 空军。 |

## 增援与支援状态 · ReinforcementState

原结构名 `StageConfig`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `faction_cards` | `unit_orders_by_cell` | 按投放格分组的已有部队增援队列。 |
| 1 | `faction_limits` | `unit_orders_by_faction` | 按势力分组的已有部队自动增援队列。 |
| 2 | `tech_upgrades` | `card_orders_by_faction` | 按势力分组的谋略卡预约队列。 |
| 3 | `generals_diplomacy` | `purchasable_reinforcements` | 本关可购买的增援条目及其状态。 |
| 4 | `field_4` | `supply_balance` | 本局当前的军需余额。 |
| 5 | `cities_status` | `air_orders_by_airfield` | 按起飞机场格分组的空中支援队列。 |
| 6 | `harbors_status` | `air_orders_by_faction` | 按势力分组的空中支援队列。 |
| 7 | `disabled_skills` | `used_discount_medal_ids` | 本局已使用的增援折扣奖章编号集合，对应 ItemSettings.Id。 |

## 按投放格分组的增援队列 · CellReinforcementQueue

原结构名 `FactionCardsConfig`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `faction_id` | `deployment_cell_index` | 固定增援队列的投放地图格号。 |
| 1 | `cards` | `orders` | 该格的部队增援待执行列表 |

## 按格预约的增援 · CellReinforcementOrder

原结构名 `CardEntry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `card_id` | `requested_cell_index` | 登记时保存的目标格。固定格队列以外层 CellReinforcementQueue.deployment_cell_index 为投放格。 |
| 1 | `count` | `unit_uid` | 已有部队的全局 UID。 |
| 2 | `turn_cooldown` | `scheduled_turn` | 增援计划执行的绝对游戏回合。 |

## 按势力分组的增援队列 · FactionReinforcementQueue

原结构名 `FactionLimitsConfig`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `faction_id` | `faction_slot` | 接收这些部队的本关势力槽号。 |
| 1 | `limits` | `orders` | 本势力待自动投放的部队预约列表。 |

## 按势力预约的增援 · FactionReinforcementOrder

原结构名 `LimitEntry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `unit_id` | `requested_cell_index` | 登记时保存的目标格，自动选点队列通常填 -1。 |
| 1 | `max_limit` | `unit_uid` | 已有部队的全局 UID。 |
| 2 | `current_count` | `scheduled_turn` | 该条增援预约的绝对回合号。 |

## 势力谋略卡预约队列 · FactionCardQueue

原结构名 `TechUpgradeConfig`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `faction_id` | `faction_slot` | 预约这些谋略卡的本关势力槽号。 |
| 1 | `upgrades` | `orders` | 本势力预约使用的谋略卡列表。 |

## 预约使用谋略卡 · ScheduledCardUse

原结构名 `TechUpgradeEntry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `tech_id` | `card_id` | 预约使用的谋略卡编号，对应 CardSettings.Id。 |
| 1 | `level` | `unknown_1` | 原始用途待证。已核版本读档时以本条卡牌编号覆盖该值。 |
| 2 | `turn` | `scheduled_turn` | 预约可以开始执行的绝对回合。 |

## 可购买增援 · PurchasableReinforcement

原结构名 `GeneralDiplomacyEntry`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `general_id` | `reinforcement_id` | 本关可购买增援的条目编号，对应 ReinforcementSettings.Id。 |
| 1 | `status` | `deployments_remaining` | 此项增援剩余的可投放次数。 |
| 2 | `is_active` | `is_paid` | 此项增援是否已支付军需并启用。 |

## 按机场格分组的支援队列 · AirfieldSupportQueue

原结构名 `FactionCityStatus`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `faction_id` | `airfield_cell_index` | 此队列共用的起飞机场格号。 |
| 1 | `status_list` | `orders` | 待执行空中支援记录 |

## 按机场登记的空中支援 · AirfieldSupportOrder

原结构名 `CityStatus`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `x` | `aircraft_type` | 支援航空兵种编号，对应 ArmySettings.Army。 |
| 1 | `owner` | `airfield_cell_index` | 指定机场队列的起飞地图格号。 |
| 2 | `y` | `faction_slot` | 发起空中支援的本关势力槽号。 |
| 3 | `level` | `scheduled_turn` | 空中支援预约的绝对回合号。 |

## 按势力分组的空中支援队列 · FactionAirSupportQueue

原结构名 `FactionHarborStatus`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `faction_id` | `faction_slot` | 发起空中支援的本关势力槽号。 |
| 1 | `status_list` | `orders` | 待执行空中支援记录 |

## 按势力登记的空中支援 · FactionAirSupportOrder

原结构名 `HarborStatus`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `x` | `aircraft_type` | 支援航空兵种编号，对应 ArmySettings.Army。 |
| 1 | `owner` | `airfield_cell_index` | 此项支援的起飞格，-1 表示自动选机场，正数指定机场格。 |
| 2 | `y` | `faction_slot` | 发起空中支援的本关势力槽号。 |
| 3 | `level` | `scheduled_turn` | 空中支援预约的绝对回合号。 |

## 剧情触发状态 · ScriptTriggerState

原结构名 `RegionInfo`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `name` | `script_path` | 关卡剧情脚本的逻辑路径。 |
| 1 | `sub_regions` | `trigger_groups` | Lua 触发组列表。 |
| 2 | `events` | `registered_events` | 已登记的剧情事件。内层为 FlexBuffers 列表，每条含事件类型、触发组编号及参数。 |
| 3 | `properties` | `pending_actions` | 待执行的剧情动作。内层为有序的 FlexBuffers 列表，每条含动作类型及参数。 |

## 单个剧情触发组 · ScriptTriggerGroup

原结构名 `SubRegion`。

| 字段号 | 旧名 | 现名 | 含义 |
|---:|---|---|---|
| 0 | `id` | `group_id` | 触发组编号，剧情事件以这个编号找到所属组。 |
| 1 | `name` | `callback_name` | 触发组对应的 Lua 回调函数名。 |
| 2 | `flag` | `is_armed` | 触发组是否仍可触发，缺省为 true。 |

