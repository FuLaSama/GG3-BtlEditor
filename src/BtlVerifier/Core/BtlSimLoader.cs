/* 按当前字段解释核对关卡数据并生成静态诊断。 */
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace BtlVerifier
{
    /// <summary>
    /// BTL 模拟加载与崩溃检测环境 (Simulator & Validator)
    /// </summary>
    public static class BtlSimLoader
    {
        public class LogItem
        {
            public string Type { get; set; } // "INFO", "WARN", "ERROR", "FATAL"
            public string Component { get; set; } // "MapTerrain", "UnitRoster", "MapState", etc.
            public string Message { get; set; }
        }

        public static List<LogItem> Simulate(BattleDataModel stage, out bool hasCrash)
        {
            var logs = new List<LogItem>();
            bool isCrash = false;

            void LogInfo(string comp, string msg) => logs.Add(new LogItem { Type = "INFO", Component = comp, Message = msg });
            void LogWarn(string comp, string msg) => logs.Add(new LogItem { Type = "WARN", Component = comp, Message = msg });
            void LogError(string comp, string msg) { logs.Add(new LogItem { Type = "ERROR", Component = comp, Message = msg }); isCrash = true; }
            void LogFatal(string comp, string msg) { logs.Add(new LogItem { Type = "FATAL", Component = comp, Message = msg }); isCrash = true; }

            if (stage == null)
            {
                LogFatal("BattleData", "StageModel 为空，反编译解析失败");
                hasCrash = isCrash;
                return logs;
            }

            LogInfo("BattleData", $"开始模拟加载关卡 BTL: {stage.File ?? "未指定路径"}, 引擎版本: {stage.FormatVersion}");

            // 1. 版本检查
            if (stage.FormatVersion != 1)
            {
                LogError("BattleData", $"不支持的 BTL 版本: {stage.FormatVersion} (游戏引擎仅支持 version = 1)");
            }

            // 2. 基础配置与元数据检查
            if (stage.Mission == null)
            {
                LogError("MissionRules", "未找到 mission 节点");
            }
            else
            {
                LogInfo("MissionRules", "mission 节点加载成功");
            }

            if (stage.Deployment == null)
            {
                LogError("DeploymentSettings", "未找到 deployment 节点");
            }
            else
            {
                LogInfo("DeploymentSettings", "deployment 节点加载成功");
            }

            // 3. 地图与地形配置 (MapTerrain)
            int width = 0, height = 0, totalCells = 0;
            if (stage.Terrain == null)
            {
                LogFatal("MapTerrain", "未找到 terrain 节点，地形加载中断");
                hasCrash = isCrash;
                return logs;
            }

            MapBoundsModel size = stage.Terrain.Bounds;
            if (size == null)
            {
                LogFatal("MapTerrain", "未找到 terrain.bounds 节点，地图大小未定义");
                hasCrash = isCrash;
                return logs;
            }

            width = size.Width;
            height = size.Height;
            totalCells = width * height;
            LogInfo("MapTerrain", $"地图物理大小: {width} x {height} = {totalCells} 格");

            // 区域合理性
            if (size.PlayableWidth > width || size.PlayableHeight > height)
            {
                LogError("MapTerrain", $"可玩区域大小 ({size.PlayableWidth}x{size.PlayableHeight}) 超出地图物理大小 ({width}x{height})");
            }
            if (size.PlayableLeft + size.PlayableWidth > width)
            {
                LogError("MapTerrain", $"左侧留白 LeftMargin ({size.PlayableLeft}) + PlayableWidth ({size.PlayableWidth}) 超出地图总宽度 ({width})");
            }
            if (size.PlayableTop + size.PlayableHeight > height)
            {
                LogError("MapTerrain", $"顶部留白 TopMargin ({size.PlayableTop}) + PlayableHeight ({size.PlayableHeight}) 超出地图总高度 ({height})");
            }

            // 地形 Tiles 长度检查
            if (stage.Terrain.CellTerrainBits == null)
            {
                LogFatal("MapTerrain", "地形地表数据 tiles 数组为空");
            }
            else if (stage.Terrain.CellTerrainBits.Count != totalCells)
            {
                LogFatal("MapTerrain", $"地表数据 tiles 数组长度 ({stage.Terrain.CellTerrainBits.Count}) 与地图计算面积 ({totalCells}) 不匹配！游戏加载必闪退");
            }
            else
            {
                LogInfo("MapTerrain", $"地表 tiles 数组验证成功 (长度: {stage.Terrain.CellTerrainBits.Count})");
            }

            // 地形 Attributes 长度检查
            if (stage.Terrain.TerrainLayers == null)
            {
                LogError("MapTerrain", "地表属性数据 attributes 数组为空");
            }
            else
            {
                // 计算 tiles 中所有地块激活的槽位总数 (A1, A2, A3)
                int requiredAttrCount = 0;
                if (stage.Terrain.CellTerrainBits != null)
                {
                    foreach (var tile in stage.Terrain.CellTerrainBits)
                    {
                        byte high = (byte)(tile >> 8);
                        if ((high & 4) != 0) requiredAttrCount++;
                        if ((high & 8) != 0) requiredAttrCount++;
                        if ((high & 0x10) != 0) requiredAttrCount++;
                    }
                }

                if (stage.Terrain.TerrainLayers.Count < requiredAttrCount)
                {
                    LogFatal("MapTerrain", $"地表属性 attributes 数组长度 ({stage.Terrain.TerrainLayers.Count}) 小于地块激活的槽位总数 ({requiredAttrCount})！游戏读取越界必闪退");
                }
                else
                {
                    LogInfo("MapTerrain", $"地表 attributes 数组验证成功 (长度: {stage.Terrain.TerrainLayers.Count}, 地块激活槽位: {requiredAttrCount})");
                }
            }

            // 4. 势力配置 (FactionInfo)
            var activeFactions = new HashSet<ushort>();
            if (stage.FactionRoster == null || stage.FactionRoster.Factions == null)
            {
                LogError("FactionRoster", "未找到 faction_roster 节点或势力列表为空");
            }
            else
            {
                LogInfo("FactionRoster", $"共加载 {stage.FactionRoster.Factions.Count} 个阵营势力");
                for (int i = 0; i < stage.FactionRoster.Factions.Count; i++)
                {
                    var f = stage.FactionRoster.Factions[i];
                    if (f.Info == null)
                    {
                        LogError("FactionRoster", $"阵营 #{i} 的 Info 数据为空");
                        continue;
                    }
                    ushort fid = f.Info.FactionSlot;
                    if (activeFactions.Contains(fid))
                    {
                        LogError("FactionRoster", $"发现重复的 FactionId: {fid}");
                    }
                    activeFactions.Add(fid);

                    LogInfo("FactionRoster", $"阵营 #{i} -> ID: {fid}, 国家ID: {f.Info.CountryId}, AI控制: {f.Info.IsAi == 1}, 初始金币: {f.Info.GoldBalance}");
                }
            }

            // 4.5 战斗初始化与增员部署点检查 (DeploymentSettings.ReinforcePoints)
            if (stage.Deployment == null || stage.Deployment.DeploymentPoints == null)
            {
                LogWarn("DeploymentSettings", "未找到 deployment.deployment_points 节点或增员列表为空");
            }
            else
            {
                LogInfo("DeploymentSettings", $"共加载 {stage.Deployment.DeploymentPoints.Count} 个增员部署点");
                for (int i = 0; i < stage.Deployment.DeploymentPoints.Count; i++)
                {
                    DeploymentPointModel pt = stage.Deployment.DeploymentPoints[i];
                    if (pt == null)
                    {
                        LogError("DeploymentSettings", $"增员部署点 #{i} 为空");
                        continue;
                    }

                    if (pt.CellIndex >= totalCells)
                    {
                        LogFatal("DeploymentSettings", $"增员部署点 #{i} 的 cell_index ({pt.CellIndex}) 超出地图边界 ({totalCells - 1})！游戏加载必闪退");
                    }
                }
            }

            // 5. 部队与 AI 部署 (AIInfo)
            if (stage.UnitRoster == null)
            {
                LogWarn("UnitRoster", "未找到 unit_roster 节点，关卡无 AI/玩家部队部署数据");
            }
            else
            {
                if (stage.UnitRoster.Units == null)
                {
                    LogInfo("UnitRoster", "AIAgents 部队列表为空");
                }
                else
                {
                    LogInfo("UnitRoster", $"共加载 {stage.UnitRoster.Units.Count} 支部队");
                    var agentIds = new HashSet<ushort>();
                    for (int i = 0; i < stage.UnitRoster.Units.Count; i++)
                    {
                        UnitModel agent = stage.UnitRoster.Units[i];
                        if (agent.Info == null)
                        {
                            LogError("UnitRoster", $"部队 #{i} 的 info 结构体为空");
                            continue;
                        }

                        UnitInfoModel info = agent.Info;
                        // 校验坐标索引范围 (65535 代表非部署状态/预备队)
                        if (info.CellIndex != 65535 && info.CellIndex >= totalCells)
                        {
                            LogFatal("UnitRoster", $"部队 #{i} (unit_uid: {info.UnitUid}) 的 cell_index ({info.CellIndex}) 超出地图边界 ({totalCells - 1})！游戏加载必闪退");
                        }

                        // 校验 部队 UID 唯一性与合理性
                        if (agentIds.Contains(info.UnitUid))
                        {
                            LogError("UnitRoster", $"部队 #{i} 发现重复 of unit_uid: {info.UnitUid}，会导致行为控制状态覆盖！");
                        }
                        agentIds.Add(info.UnitUid);

                        // 警告偏大的部队 UID (可能引起部分引擎数组溢出)
                        if (info.UnitUid > 300)
                        {
                            LogWarn("UnitRoster", $"部队 #{i} 分配的部队 UID ({info.UnitUid}) 偏大。某些旧版本游戏会对此建立固定大小数组，请尽量控制在 255 以内");
                        }
                        // 血量校验
                        if (info.MaxHp == 0)
                        {
                            LogFatal("UnitRoster", $"部队 #{i} (unit_uid: {info.UnitUid}) 的最大生命值 MaxHP 不能为 0！游戏除法计算会溢出闪退");
                        }
                        if (info.Hp > info.MaxHp)
                        {
                            LogWarn("UnitRoster", $"部队 #{i} (unit_uid: {info.UnitUid}) 当前生命值 HP ({info.Hp}) 大于最大生命值 MaxHP ({info.MaxHp})");
                        }
                        if (info.Hp == 0)
                        {
                            LogWarn("UnitRoster", $"部队 #{i} (unit_uid: {info.UnitUid}) 当前生命值为 0 (进游戏会直接判定死亡)");
                        }
                    }
                }
            }

            // 6. 触发器事件 (MapState.cell_states)
            if (stage.TriggerEvents == null || stage.TriggerEvents.Count == 0)
            {
                LogInfo("MapState", "未找到触发器事件 (TriggerEvents)");
            }
            else
            {
                LogInfo("MapState", $"共加载 {stage.TriggerEvents.Count} 个触发地块事件 (建筑/工事)");
                for (int i = 0; i < stage.TriggerEvents.Count; i++)
                {
                    CellStateModel evt = stage.TriggerEvents[i];
                    // 格子索引越界校验
                    if (evt.TileIndex >= totalCells)
                    {
                        LogFatal("MapState", $"触发事件 #{i} 的格子索引 TileIndex ({evt.TileIndex}) 超出地图边界 ({totalCells - 1})！游戏加载必闪退");
                    }

                    if (evt.EventType == 4) // 建筑
                    {
                        LogInfo("MapState", $"地块 #{evt.TileIndex} 建筑 -> ID: {evt.BuildingId}, 所有者阵营: {evt.Owner}, 偏移量: ({evt.Dx}, {evt.Dy})");
                    }
                    else if (evt.EventType == 0) // 工事
                    {
                        LogInfo("MapState", $"地块 #{evt.TileIndex} 工事 -> ID: {evt.FortId}");
                    }
                }
            }

            if (isCrash)
            {
                LogFatal("BattleData", "❌ 发现严重的配置缺陷！如果直接导入游戏，游戏将会 100% 出现读取闪退！请在编辑器中修正后重新导出");
            }
            else
            {
                LogInfo("BattleData", "✅ 模拟加载验证通过！未检测到任何会导致游戏崩溃的结构性异常");
            }

            hasCrash = isCrash;
            return logs;
        }
    }
}
