# HoUnityTools 任务入口

[当前手册](Documentation~/index.md) · [研发工作区](docs/README.md) · [四仓目录约定](docs/repository-layout.md)

优先确认改动属于模型导入设置、场景组件、桌面制作工具还是构建副本。Value 与 IR 使用不同的格式版本。角色数据和编辑器临时调试桥在 Warudo 构建时有不同的交付范围。

## 按任务选择技能

| 技能 | 适用范围 |
| --- | --- |
| [角色装配与演出](.agents/skills/ho-unity-character/SKILL.md) | 核对 HoFBX、Humanoid 与辅助骨，实测 HoFace 形态键、眨眼遮挡与衣服修型。角色换版时比较源版与演出手调，隔离试换单项并验证回退。也处理 PMX 材质、混合编舞、动作剪辑、局部覆盖、换人与走位。 |
| [HoFaceStudio 联调](.agents/skills/hoface-studio/SKILL.md) | 用本机命令接口核对 Value 与 IR、录样回放、表情输出和预览状态。 |
| [录制与 Warudo 构建](.agents/skills/ho-unity-delivery/SKILL.md) | 核对相机与录制设置，检查 Warudo 构建依赖和交付产物中的组件。 |

## 维护边界

- `Documentation~/` 保存用户与 AI 共用的现行功能、数据格式、依赖和排错依据。按安装包的 `version_info.json` 确认版本，界面或数据契约变化时同时更新手册。
- `docs/` 保存设计、研究与验证。引用计划时标出当前源码已经实现的范围。
- `.agents/skills/<name>/` 保存任务操作、可复用脚本与协议参考。新技能使用独立名称和 `SKILL.md`，在本页链接，直接引用已有手册。
- 在仓库根目录运行 `python -m unittest discover -s .github/tests -v` 验证发布与文档契约。其他验证见[工作索引](docs/README.md)。
- 新增或迁移技能时，把「验收后清理」写进各自的 `SKILL.md`，确保单独安装也能区分交付、回退依赖和任务独占的临时产物。跨对话借用结束前保留现场。
- 角色物理等尚在试验的技能也按[角色与动作的收尾规则](.agents/skills/ho-unity-character/SKILL.md#验收后清理)执行。保留同步伙伴、复用工程和归档基底，等最后一个借用方释放再清本轮试验副本。
