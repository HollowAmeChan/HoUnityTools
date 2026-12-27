# 主线变化与旧工程

[功能手册](index.md) · [版本识别](packages.md) · [发布记录](https://github.com/HollowAmeChan/HoUnityTools/releases)

## 2026-12-27 源码

现有序列保留主角、动作、表情、摄像机与音乐引用。需要多人时点「添加同场角色」。[相机切镜和画面联动](playback.md)可单独配置，旧工程只需给输出相机添加组件并指定现有序列。不要为了接入时间表重新生成角色适配。配套版本见[安装说明](packages.md)。

## 2026-12-26

[功能批次 v20261226-142534](https://github.com/HollowAmeChan/HoUnityTools/releases/tag/v20261226-142534) 合入下列功能。**该批次的 Unity 包尚未包含这份手册**，完整离线手册从随后包含 `Documentation~/index.md` 的批次开始交付。

| 能力 | 旧工程需要知道什么 |
| --- | --- |
| [HoFBX 预览](hofbx.md) | 约束预览延后计算并复用结果。重新导出后检查目标与相邻 JSON，必要时执行「重新扫描邻接 JSON」。 |
| [局部 Copy Rotation](hofbx.md) | 识别导出器确认的对象轴修正，按可比的世界空间静置参考判定是否保留 HoAux 局部旋转。依然检查作者与最终骨架的真实差异。 |
| [PMX 重导](materials.md) | 修正外部材质重导时的派生贴图保留条件。重点复核皮肤或眼睛遮罩和头发裁切。 |
| [VMD 腿部适配](motion.md) | 可用参考腿的弯曲方向稳定重定向。保留已有适配换曲后，复查脚底与膝向。 |
| [ARKit 52](hoface.md) | Studio 新增直出和 Fixed 两组可编辑预设。桌面端需从更新后的源码构建，Unity 工具包内不附带 Studio 可执行文件。 |

## 已有工程迁移

- **PMX**　初次导入默认 Ho Specialized URP，已有 `.meta` 和外部材质关联继续生效。要切换材质族，先核对目标 Shader 包与槽位关联。
- **角色**　普通约束使用 IR v4，BS 修型使用 v5，版本各自独立。拿到旧文件先确认导出器与目标组件，必要时从 Blender 重新导出。
- **表情**　当前制作路径为 Value v1 与 IR v2。保留旧作品原件，使用可编辑副本比较一段稳定录样，再替换角色上的两份文本引用。
