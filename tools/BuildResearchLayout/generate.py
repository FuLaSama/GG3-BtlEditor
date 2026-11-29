"""Build tracked labels/schema overlay from the research FBS. Run from repository root.
python tools/BuildResearchLayout/generate.py
The input is read only; UI names below are deliberately concise.
"""
import hashlib,json,re
from pathlib import Path

labels={
    'BattleData': ('BTL 根表', '格式版本 地图地形 战役目标与回合 部署点配置 势力名册 地图格与区域状态 部队名册 剧情触发状态 增援与支援状态 天气计划 共用行为树定义库 玩家将领名册'),
    'MissionRules': ('战役规则', '有序任务目标 全关回合上限'),
    'MissionObjective': ('单项任务目标', '目标类型 目标参数 目标期限回合 名称文本编号 完成状态'),
    'WeatherSchedule': ('天气计划', '天气时段列表'),
    'WeatherPeriod': ('天气时段', '天气类型 开始回合 持续回合数'),
    'MapTerrain': ('地图地形', '地图与可玩范围 默认地质 逐格地形编码 地形图层记录 全图可见'),
    'MapBounds': ('地图与可玩范围', '地图总宽 地图总高 可玩区左界 可玩区上界 可玩区宽度 可玩区高度'),
    'TerrainLayer': ('单条地形图层记录', '地形配置编号 贴图变种 水平偏移 垂直偏移'),
    'MapState': ('地图格与区域状态', '特殊地块记录 撤离格与显隐编码 各格所属省份锚点 集团军名牌格 依次开放的矩形 启用战略省份 战略省份记录 已开放的最高矩形序号'),
    'CellState': ('特殊地块记录', '地图格号 城市名称文本编号 任务标记 建筑 工事 火焰状态 地面奖励编号'),
    'ByteTriplet': ('共用三字节内联结构', '地块火焰标志 地块火焰递减顺位 地块火焰剩余计数'),
    'MapUnlockRect': ('地图开放矩形', '左界 上界 右界（含） 下界（含）'),
    'StrategicProvince': ('战略省份', '省份锚点格 所属势力槽 参与邻接和选点 间谍封锁剩余战略回合 情报误导剩余战略回合'),
    'Building': ('建筑', '建筑基本资料 一次性占领奖励 出兵行为模板 生效中的建筑效果 建筑附加设置 建筑行为树 出兵朝向 附属设施编号'),
    'BuildingInfo': ('建筑基本资料', '所属势力槽 建筑配置编号 贴图模式 贴图变种 水平偏移 垂直偏移'),
    'CaptureReward': ('一次性占领奖励', '奖励编码 奖励数量'),
    'SpawnedUnitAiTemplate': ('建筑出兵行为模板', '部队AI风格 评分偏置 目标格 移动限制 警戒半径 模板目标部队UID 模板守卫中心格'),
    'BuildingBuff': ('建筑持续效果', '效果配置编号 剩余计数 递减轮转槽'),
    'BuildingExtraSettings': ('建筑附加设置', '用途待证 建筑AI评分偏置 用途待证'),
    'BuildingBehaviorTree': ('建筑行为树绑定', '行为树编号 行为树任务进度'),
    'Fortification': ('工事', '工事类型编号 建造倒计时轮转槽 剩余建造回合 贴图朝向'),
    'UnitRoster': ('部队名册', '全部部队 剧情部队组 下一自动分配部队UID 各省驻军'),
    'Unit': ('部队记录', '部队基本资料 覆盖使用的国家编号 任务标记 部队AI行为 增援登记回合 基础士气 士气崩溃恢复剩余回合 部队状态位 部队战中状态 用途待证的三字节块 挂载特种团 随队将领 部队行为树 势力内部队序号 击败掉落奖励编号'),
    'UnitInfo': ('部队基本资料', '部署格号 所属势力槽 本关部队UID 兵种配置编号 兵种等级 编制层数配置编号 模型朝向 移动力 当前生命 最大生命 基础生命容量百分比 累计升级经验'),
    'UnitAiBehavior': ('部队AI行为', '部队AI风格 评分偏置 目标格 移动限制 警戒半径 目标部队UID 守卫中心格'),
    'UnitRuntimeState': ('部队战中状态', '本次移动路径格数 升级次数 生效中的部队效果 本回合再动次数 航母剩余出击点 本回合已派航空兵种位图 战中操作状态位 重新部署原位置'),
    'UnitBuff': ('部队持续效果', '效果配置编号 剩余计数 递减轮转槽'),
    'AttachedSpecialUnit': ('挂载特种团', '特种团配置编号 特种团等级 当前生命 最大生命 基础生命容量百分比 晋升属性位图'),
    'GeneralState': ('将领状态', '将领配置编号 任命状态 晋升等级编号 佩戴徽章的物品编号'),
    'UnitBehaviorTree': ('部队行为树绑定', '行为树编号 行为树任务进度'),
    'ScriptUnitGroup': ('剧情部队组', '剧情组号 成员部队UID'),
    'ProvinceGarrison': ('省份驻军', '省份锚点格 有序驻军UID'),
    'PlayerGeneralRoster': ('本局玩家将领名册', '将领记录'),
    'FactionRoster': ('势力名册', '本关势力列表'),
    'Faction': ('势力记录', '势力基本资料 五类兵种科技等级 特种团解锁与等级 谋略卡冷却 战中状态 对其他势力的敌意权重 国家行为树 集团军科研等级 国家策略组编号 战略AI风格'),
    'FactionProfile': ('势力身份与资源', '本关势力槽 国家配置编号 当前阵营 电脑控制 势力存活条件 行动顺序跳过标志 金钱余额 工业余额 金钱收入倍率 工业收入倍率 部队生命容量倍率 势力底色 未知值（偏移32） 关联格号加一'),
    'FactionSpecialUnit': ('势力特种团记录', '特种团配置编号 本势力持有等级 再次指派前的等待状态'),
    'CardCooldown': ('谋略卡冷却', '卡牌编号 剩余冷却回合'),
    'FactionHostility': ('对指定势力的敌意', '目标势力槽 敌意权重'),
    'DefeatedUnitCountByMarker': ('分类击败统计', '被击败部队的任务标记 已击败数量'),
    'FactionBuff': ('势力持续效果', '效果配置编号 剩余计数 递减轮转槽'),
    'FactionBehaviorTree': ('国家行为树绑定', '行为树编号 行为树任务进度'),
    'FactionRuntimeState': ('势力战中状态', '本势力将领名单 本战略回合常规用卡数 国家策略覆盖编号 已撤离部队数 累计击败部队数 按任务标记的击败统计 势力行为状态位 集团军外交分组 用途待证 用途待证 参战提示的预定战略回合 用途待证 判败或出局通知已取出 正在行动 战术判败 战略出局 生效中的势力效果 用途待证 用途待证 已用限额特种团招募名额 集团军科研进度余量 战线将领名单对应席位 已用战地补给包次数 强行军剩余冷却回合 将领卸任剩余冷却回合'),
    'DeploymentSettings': ('地图部署配置', '用途待证 增援与布阵点'),
    'DeploymentPoint': ('增援与布阵点', '投放中心格 投放朝向 强制仅限海军 允许的兵种大类'),
    'ReinforcementState': ('增援与支援状态', '按格分组的部队增援 按势力分组的部队增援 按势力分组的预约卡牌 可购买增援条目 军需余额 按机场格分组的空中支援 按势力分组的空中支援 已用增援折扣奖章编号'),
    'CellReinforcementQueue': ('按投放格分组的增援队列', '此队列的固定投放格 待执行的部队增援'),
    'CellReinforcementOrder': ('按格预约的增援', '登记时的目标格 已有部队UID 预定执行回合'),
    'FactionReinforcementQueue': ('按势力分组的增援队列', '接收增援的势力槽 待执行的部队增援'),
    'FactionReinforcementOrder': ('按势力预约的增援', '登记时的目标格 已有部队UID 预定执行回合'),
    'FactionCardQueue': ('势力谋略卡预约队列', '预约势力槽 待使用卡牌'),
    'ScheduledCardUse': ('预约使用谋略卡', '卡牌配置编号 用途待证的附带值 预定使用回合'),
    'PurchasableReinforcement': ('可购买增援', '增援配置条目编号 剩余可投放次数 军需已支付'),
    'AirfieldSupportQueue': ('按机场格分组的支援队列', '此队列的起飞机场格 待执行空中支援'),
    'AirfieldSupportOrder': ('按机场登记的空中支援', '支援航空兵种 起飞格 发起势力槽 预定回合'),
    'FactionAirSupportQueue': ('按势力分组的空中支援队列', '发起势力槽 待执行空中支援'),
    'FactionAirSupportOrder': ('按势力登记的空中支援', '支援航空兵种 起飞格 发起势力槽 预定回合'),
    'ScriptTriggerState': ('剧情触发状态', '剧情脚本逻辑路径 触发组 已登记的剧情事件 待执行的剧情动作'),
    'ScriptTriggerGroup': ('单个剧情触发组', '触发组编号 Lua回调函数名 仍可触发'),
}
source=Path('schema/battle.fbs').read_text('utf-8-sig')
types={}; declarations=[]
for kind,name,body in re.findall(r'\b(table|struct)\s+(\w+)\s*\{(.*?)\}',source,re.S):
    if name.startswith('_'):continue
    title,names=labels[name];names=names.split(); fields=[]; entries={}
    for line in body.splitlines():
        match=re.match(r'\s*(\w+)\s*:\s*([^;]+);\s*(?://\s*(.*))?',line)
        if not match:continue
        field,definition,note=match[1],match[2],match[3] or ''
        label=names[len(fields)]; assert len(label)<=12,label
        tip=note.strip()

        entries[field]={'label':label,'tip':tip,'uncertain':field.startswith('unknown_') or (name,field)==('Unit','faction_unit_ordinal')}
        fields.append(f'  {field}:{definition};')
    assert len(fields)==len(names),(name,len(fields),len(names))
    types[name]={'label':title,'fields':entries}
    if name=='UnitInfo':
        # Existing object API uses two packed ushort members for four bytes.
        # Byte layout is identical to the annotated FBS; keep member indexes stable.
        declarations.append('struct UnitInfo { cell_index:short; faction_slot:ushort; unit_uid:ushort; unit_type_id:ushort; level_and_formation:ushort; facing_and_move_points:ushort; hp:ushort; max_hp:ushort; base_hp_percent:ushort; upgrade_experience:ushort; }')
    else:declarations.append(f'{kind} {name} {{\n'+ '\n'.join(fields)+'\n}')
types['UnitInfo']['fields'].update({
    'level_and_formation': {'label':'等级与编制','tip':'低字节为兵种等级，高字节为编制层数配置编号。','uncertain':False},
    'facing_and_move_points': {'label':'朝向与移动力','tip':'低字节为朝向，高字节为移动力。','uncertain':False},
})
result={'version':1,'revision':'semantic-names.2026-11-29','source_sha256':hashlib.sha256(source.encode()).hexdigest(),'types':types}
Path('EditorLayout/fields/research-labels.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n','utf-8')
Path('EditorLayout/scripts/common/研究结构.lua').write_text('-- 按人工命名版研究修订物理类型；UnitInfo 保留等宽位段表示，兼容既有对象成员下标。\neditor.format.schema {\n  id="builtin.research.20261015",\n  definition=[[\n'+ '\n\n'.join(declarations)+'\n]],\n}\n','utf-8')
print('Generated',len(types),'types,',sum(len(t['fields']) for t in types.values()),'field labels.')
