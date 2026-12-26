# HoFBX 角色装配

[功能手册](index.md) · [Blender 导出与命名](https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/1-HoFBX角色装配.md) · [服装与约束](rig.md) · [动画复用](motion.md)

**入口**　选中模型后打开 `HoUnityTools → HoFBX导入处理`，也可从 Project 的 `Assets → HoUnityTools` 进入。窗口扫描 FBX 同级的 `HoFBX/`，可重新扫描或显式指定 JSON。首次只勾选 Humanoid。

## 模型与场景的写入边界

| 文件后缀 | 应用结果 |
| --- | --- |
| `_humanoid.json` | 将人型骨骼映射和导出时的 T-Pose 写入 FBX 的 ModelImporter，重导后生成 Avatar。支持只处理模型资产。 |
| `_constraint.json` | 约束 IR v4 先生成执行计划。选择场景目标和后端后，在对应骨架上创建或更新约束。 |
| `_collection.json` | `HoBoneRenderer` 读取骨骼分组，控制 Scene 视图的显示与选取。不会改变蒙皮。 |
| `_bs_corrective.json` | `HoBsCorrective` 读取 v5 姿态样本、驱动骨与目标键。按当前骨骼姿态计算各网格的 BlendShape。 |

同目录的 `_unity.json` 是文件清单。交付时保留整个 `HoFBX/`，并核对实际生成的四类文件。**将 FBX 放进 Assets 不会自动改写场景角色。** 约束、集合和修型要有目标骨架并分别勾选。

## 约束后端

| 选择 | 适用范围 |
| --- | --- |
| HoAux Rig | 集中执行支持的 Parent、Twist、Fan、Copy、Armature 和 Aim 组合。Blender 默认局部空间 copyR 走这一后端。 |
| Unity 内置 | 生成原生约束。刚性 Parent 近似、旋转插值和不支持的空间组合见预览。 |
| VRC | 需要相应 SDK。为可表达的源创建 VRC 约束，导入挂点和运行时约束与作者标记分开管理。 |

预览按实际目标、配置和后端生成。先看计划里被跳过、近似或被上游依赖阻断的条目。**整臂 HoAux 的 Source IR** 与这里的普通约束 v4 分属不同导出路径。Blender 已经固化的约束不应再生成一遍。

- v4 校验注册表标识、版本与 SHA-256，还需要最终 FBX 绑定信息。纯作者快照、旧版本或不匹配的注册表会被拒绝。不要手改版本号绕过检查。
- 开启对象变换修正时，导入器会核对导出前后对象矩阵，再比较同一世界空间下的静置参考。确认的轴修正可保留局部 Copy Rotation。父级或静置姿态真正发生变化仍可能被拒绝。
- T-Pose 找不到唯一骨骼时，检查同名节点、骨架根和 `Optimize Game Objects`。已复用 Avatar 的动画资产应引用主模型的 Avatar。

## 修型重导

以屈肘为例，袖子网格必须保留对应的修型键。v5 按局部四元数角距离计算每个样本的衰减，在 HoAux 最终姿态之后求值。驱动可能是主骨，也可能是导出后参与变形的 MCH。换动作后仍使用这组规则。

重导按修型 JSON 资产的 GUID 识别来源。更新同一份文件时保留 `.meta`，以免被识别为另一组规则。删除 Blender 规则后若没有输出新文件，应一并检查旧 JSON 和场景残留。键值被面捕或换装组件接管时，先确认实际写入者。

[导入窗口](../Editor/HoFbxImport/HoFbxImportProcessingWindow.cs) · [IR 计划](../Editor/HoFbxImport/ConstraintIR/HoConstraintIrPlanner.cs) · [修型求值](../Runtime/Constraints/HoBsCorrective.cs)
