# HoUnityTools 研发资料

[当前功能手册](../Documentation~/index.md) · [AI 任务入口](../AGENTS.md) · [主线仓库目录约定](repository-layout.md)

这里保留设计依据、实现细节、验证记录和历史契约。查当前菜单、版本依赖、输入与交付格式，请从随包手册进入。工作记录中的旧组件名、候选方案和测量值对应各页注明的实现与样本。

## 按证据查找

| 需要核对 | 记录 |
| --- | --- |
| 动作素材、剪辑、多人选角、换台与舞台分工 | [长期计划、进度和验收](MotionPlan.md) · [选角](../Documentation~/choreography.md) · [脚本剪辑](../Documentation~/motion-tracks.md) |
| 组件职责、序列化、导入选项和 Inspector 实现 | [专题记录](guides/README.md) · [编辑器 UI 约定](guides/EDITOR_UI_SYSTEM.md) |
| HoFace 制作端、运行端及旧规格的变迁 | [面捕研发索引](face-tracking/README.md) · [Value 与 IR 架构](face-tracking/HOFACE_VALUE_IR_ARCHITECTURE.md) · [VTS 角色组件](face-tracking/VTS_COMPONENT_ARCHITECTURE.md) |
| 已复现的 Unity 时序、资产引用与构建问题 | [排错记录](pitfalls/README.md) · [VRC 组件白名单](pitfalls/VRC_BUILD_COMPONENT_WHITELIST.md) · [播放调参回写](pitfalls/PLAYMODE_VALUE_ROUNDTRIP.md) |
| 方案比较、源码调查和尚未确认的假设 | [调查记录](research/README.md) · [测量资料](measurements/README.md) |
| 旧阶段决策、进度、验收快照和迁移来源 | [历史索引](archive/README.md) · [决策原文](DECISIONS.md) · [旧控制器](VTS_HQ_CONTROLLER.md) · [2026-10-24 入口快照](archive/DOCS_INDEX_BEFORE_2026-10-24.md) |

面捕旧规格及机器可读词表保留固定路径，见[规范与工具](face-tracking/README.md#规范与工具)。对外能力以[当前面捕手册](../Documentation~/hoface.md)为准。

## 维护与验证

- 设计与验收分别写清前提、样本、版本和未验证项。实现落地后同步修改对应手册、入口和技能引用。
- 迁移带 Unity 引用的资料时保留原 `.meta` 与 GUID。可复用的协议和调用示例跟随对应的 [Skill](../AGENTS.md)，工作目录只记录设计与验证。
- `docs/**/*.md` 使用带 BOM 的 UTF-8，详见[编码约定](pitfalls/DOCS_ENCODING.md)。提交前从仓库根运行[本地链接检查](../Tools~/Documentation/README.md)与[发布检查](../.github/RELEASING.md)。

```sh
python Tools~/Documentation/check-links.py
python -m unittest discover -s .github/tests -v
```
