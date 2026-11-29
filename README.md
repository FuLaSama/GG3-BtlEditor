# 将荣3 战役地图编辑器

本工具用于编辑《将军的荣耀3》的 `.btl` 格式文件。

## 能做什么

- 打开游戏关卡 `.btl`，或按字段名 / 字段 ID 写的 JSON
- 修改地形、部队、关卡目标等数据
- 导出三种结果：
  - `.btl`（给游戏用）
  - JSON（`battle.fbs` 里的字段名）
  - JSON（原始字段 ID）
- 附带只读分析工具 **BtlVerifier**

需要本机已安装 [.NET 8](https://dotnet.microsoft.com/download/dotnet/8.0)。

```text
dotnet build BtldMapEditor.sln -c Release
```

## 仓库结构

| 路径 | 内容 |
|------|------|
| `src/BtldMapEditor` | 地图编辑器（WinForms） |
| `src/BtlCore` | `.btl` 读写与 JSON 导入导出 |
| [`src/BtlMapRenderer`](src/BtlMapRenderer/README.md) | 可供桌面与手机宿主引用的 SkiaSharp 地图渲染库，含接入示例和验收命令 |
| `src/BtlVerifier` | 独立校验 / 反编译 GUI |
| `schema/battle.fbs` | 关卡字段定义，见 [全部字段的新旧名称与含义](docs/BTL字段命名.md) |
| `EditorLayout/脚本编写.md` | Lua 开发手册：工具、对象、格式扩展、XML、事务与排错 |
| `EditorLayout/对象扩展.md` | 对象工厂、集合、配置辅助方法与模块迁移 |
| `EditorLayout/格式扩展.md` | 字段类型声明、载荷编解码与二进制接口 |
| `EditorLayout/fields/README.md` | 公共字段映射、位段、研究依据与版本记录 |
| `tests/Smoke` | 往返自检 |
| `tools/Dump` | 命令行：`.btl` → 带字段名的 JSON |

更详细的说明见 [`src/BtlCore/README.md`](src/BtlCore/README.md)、[`src/BtldMapEditor/README.md`](src/BtldMapEditor/README.md)。

后续开发请先阅读 [编辑器架构与开发指南](docs/编辑器架构与开发指南.md)，其中整理了三个核心工程的职责、数据流程、扩展入口和验证方法。

编写编辑器工具或扩展页面可查阅 [Lua 脚本开发手册](EditorLayout/脚本编写.md)。
