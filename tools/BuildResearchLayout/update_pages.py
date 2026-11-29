"""One-time migration of existing short labels and XML details sections. Idempotent."""
from pathlib import Path
import xml.etree.ElementTree as E

def save(path,root):
    E.indent(root,space='  ')
    path.write_text('<?xml version="1.0" encoding="utf-8"?>\n'+E.tostring(root,encoding='unicode')+'\n','utf-8')
def details(root,id,title,bind,model,omit='',**extra):
    if root.find(f"section[@id='{id}']") is None:
        E.SubElement(root,'section',dict(id=id,title=title,kind='details',bind=bind,model=model,omit=omit,labels='../fields/research-labels.json',collapsible='true',collapsed='true',**extra))
for filename in ['unit','site','faction','stage','terrain','country']:
    path=Path(f'EditorLayout/pages/{filename}.xml'); root=E.fromstring(path.read_text('utf-8-sig'))
    if any(section.get('kind')=='details' for section in root.findall('section')):
        continue
    for i,g in enumerate(root.iter('group')):
        g.set('id',g.get('id',filename+'_group_'+str(i)))
        g.set('collapsible','true');g.set('collapsed','false' if i==0 or g.get('id')=='offmap_0' else 'true')
    for s in root.findall('section'):
        if s.get('kind')=='details':s.set('collapsible','true')
        if s.get('kind')=='list':s.set('collapsible','true');s.set('collapsed','false')
    if filename=='unit_type_id':
        mapping={('unit_type_id',):'兵种ID',('faction_slot','unit_uid'):'所属势力 / 单位UID',('hp','max_hp'):'当前 / 最大生命',
          ('formation_size_id','unit_level'):'编制层数配置编号 / 兵种等级',('objective_marker','base_morale'):'关键目标 / 初始士气',('morale_recovery_turns_remaining','move_points'):'士气恢复 / 移动力',
          ('facing','base_hp_percent'):'朝向 / 血率',('upgrade_experience',):'升级进度',('ai_behavior_ai_style',):'AI类型',('ai_behavior_score_bias',):'积极程度',
          ('ai_behavior_target_cell_index',):'目标地图格',('ai_behavior_movement_restriction',):'移动限制',('ai_behavior_guard_radius',):'警戒半径',('ai_behavior_target_unit_uid',):'目标单位UID',
          ('ai_behavior_guard_cell_index',):'警戒地图格',('general_id',):'将领ID',('promotion_level_id',):'晋升等级',('special_unit_special_unit_id',):'特种部队ID',
          ('special_unit_hp','special_unit_max_hp'):'当前 / 最大生命',('special_unit_level','special_unit_base_hp_percent'):'等级 / 血率',('special_unit_promotion_flags',):'升级标记'}
        for row in root.iter('row'):
            ids=tuple(f.get('id') for f in row.findall('field'))
            if ids in mapping:row.set('label',mapping[ids])
        for f in root.iter('field'):
            if f.get('id')=='is_appointed':f.set('label','激活状态 *')
        group=next(g for g in root.iter('group') if g.get('title')=='将领配置')
        if group.find("row/field[@id='badge_item_id']") is None:
            row=E.SubElement(group,'row',label='勋章ID')
            E.SubElement(row,'field',id='badge_item_id',field='unit.general.badge_item_id',when='general')
        medal=group.find("row/field[@id='badge_item_id']")
        medal.attrib.pop('bind',None);medal.attrib.pop('type',None);medal.set('field','unit.general.badge_item_id')
        details(root,'unit_details','部队详细配置','/6/0','Unit','0,2,3,5,6,10,11',resolve='unit_type_id')
        root.find("section[@id='unit_details']").set('selection','/6/0')
        root.find("section[@id='unit_details']").set('omit','2,3,5,6,10,11')
        outside=root.find("section[@filter='offmap']")
        old=outside.find('fields')
        if old is not None:
            # 同一套配置在地图外列表中也分组，避免再次铺开全部字段。
            templates=list(root.find('section').findall('group'))
            for i,template in enumerate(templates):
                group=E.fromstring(E.tostring(template,encoding='unicode'))
                group.set('id','offmap_'+str(i))
                outside.insert(1+i,group)
            outside.remove(old)
        details(root,'unit_groups','部队组与驻军','/6','UnitRoster','0,1')
    if filename=='site':
        names={('owner_faction_slot',):'所属势力',('building_type_id',):'建筑ID',('sprite_mode',):'雪地贴图 *',('sprite_variant',):'贴图变体',('offset_x','offset_y'):'横向 / 纵向偏移',
               ('spawn_facing',):'招募朝向 *',('fort_type_id',):'工事ID',('city_name_text_id',):'城市名称ID',('sprite_facing',):'贴图朝向'}
        for row in root.iter('row'):
            ids=tuple(f.get('id') for f in row.findall('field'))
            if ids in names:row.set('label',names[ids])
        details(root,'event_details','地块与地标详情','/5/0','CellState','0',resolve='event')
        details(root,'province_details','省份与开放区域','/5','MapState','0')
        root.find("section[@id='province_details']").set('omit','')
        root.find("section[@id='province_details']").set('title','全部地标与省份')
    if filename=='faction':
        fields={'faction_slot':'战役ID','country_id':'国家ID','camp_id':'阵营','is_ai':'玩家控制','survival_rule':'战败条件','skip_in_turn_order':'占位1','gold_income_multiplier':'金钱收入倍率',
                'industry_income_multiplier':'科技收入倍率','unit_hp_multiplier':'部队血率','unknown_at_32':'占位2','linked_cell_index_plus_one':'关联地图格','legion_research_level':'集团军科技','strategy_group_id':'国家策略'}
        for f in root.iter('field'):
            if f.get('faction_slot') in fields:f.set('label',fields[f.get('faction_slot')])
            if f.get('faction_slot')=='linked_cell_index_plus_one':f.set('type','i16')
        root.find(".//field[@id='is_ai']").set('tip','非零为电脑控制，0 为玩家控制。')
        route=root.find("section[@bind='/6/1']");route.set('title','部队组')
        for c,label in zip(route.findall('columns/column'),['组ID','成员UID']):c.set('header',label)
        route.find("fields/field[@id='group_id']").set('label','组ID')
        route.find("fields/field[@id='member_unit_uids']").set('label','成员UID')
        route.find("actions/action[@id='add']").set('label','添加部队组')
        route.find("actions/action[@id='update']").set('label','保存部队组')
        route.find("actions/action[@id='delete']").set('label','删除部队组')
        route.find("actions/action[@id='delete']").set('confirm','确定删除选中的部队组吗？')
        details(root,'faction_details','势力详细配置','/4/0','Faction','0,7,8',selection='/4/0')
    if filename=='stage':
        target=root.find("section[@bind='/2/0']")
        for c,label in zip(target.findall('columns/column'),['类型','目标值','回合','目标ID','完成情况']):c.set('header',label)
        for f,label in zip(target.findall('fields/field'),['目标类型','目标值','回合','目标ID','完成情况']):f.set('label',label)
        point=root.find("section[@bind='/3/1']");point.set('title','增援点')
        for c,label in zip(point.findall('columns/column'),['地图格','朝向','仅限海军','兵种限制']):c.set('header',label)
        for f,label in zip(point.findall('fields/field'),['地图格','朝向','仅限海军','兵种限制']):f.set('label',label)
        point.find("fields/field[@id='cell_index']").set('objective_type','i16')
        point.find("actions/action[@id='add']").set('label','添加增援点')
        point.find("actions/action[@id='delete']").set('label','删除增援点')
        point.find("actions/action[@id='delete']").set('confirm','确定删除选中的增援点吗？')
        details(root,'stage_details','脚本、增援与存档','/','BattleData','1,2,3,4,5,6,9,10')
        details(root,'reinforce_details','增援点附加项','/3','DeploymentSettings','1')
    if filename=='terrain':details(root,'terrain_details','地形详细配置','/1','MapTerrain','0,2,3,4')
    save(path,root)
