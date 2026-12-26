# PMX 场景、材质与描边

[功能手册](index.md) · [HoShader 材质选型](https://github.com/HollowAmeChan/HoShader/blob/main/Documentation~/materials.md) · [VMD 动作](motion.md)

## PMX 导入

Project 选中 `.pmx` 使用原生 Inspector。导入器读取 PMX 2.0 / 2.1，保留相对贴图路径、材质槽及导入报告。**主资产是静态三角网格。** 一个舞台只需模型与对应贴图，作为动作尺寸参考时只需读取骨架位置。

### 材质槽

新导入的「生成材质」默认选 `Ho Specialized URP`，已存在的导入设置继续生效。可以显式使用 `Environment URP` 将舞台统一生成环境材质。专用模式按**槽位覆盖 → 材质名中的显式标记 → 名称推断**决定目标。名称含糊时检查报告并逐槽指定，不根据 PMX 文件名猜测。

| 标记 | 所需模块 |
| --- | --- |
| `[ho:Cloth]` | `com.hoshader.cloth-urp` |
| `[ho:Hair]` | `com.hoshader.hair-urp` |
| `[ho:Skin]`、`[ho:Eye]` | `com.hoshader.skin-urp-stylized` |
| `[ho:Environment]` | `com.hoshader.environment-urp` |

- **透明与贴图**　先对照源材质 Alpha 和贴图，再看 Opaque、Cutout 或透明模式。提取后的皮肤与眼睛若使用独立遮罩，重导时仍需保留相应子资产。头发裁切也可能使用合入透明度的派生贴图。
- **Ray**　启用后，在 PMX 同目录与直属子目录查找唯一的 `Material_MME.emd`。多份映射需手动选择。读取已支持的 FX 模板、常量、贴图和通道转换，不执行 MME。对照报告检查未解析的材质。
- **手调与再生成**　「提取材质」将材质保存为独立 `.mat` 并建立槽位关联。再次导入优先复用外部材质。要让某一槽按新规则生成，先清空该槽的外部关联。原始贴图仍保留依赖，迁移资产时一并带走。

### 姿态参考

「提取无物理角色姿态预制体」生成可检查骨架、蒙皮、顶点与组合表情、追加旋转和位移以及 Ho IK 的 Prefab。用于和目标 Humanoid 对照姿态。SDEF / QDEF 采用线性近似，UV、材质与骨骼 morph 以及局部追加规则覆盖有限。刚体、Joint 和 SoftBody 不在该 Prefab 中运行。

## FBX 描边顶点色

[Blender 描边导出](https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/5-描边与贴图.md) 将切线空间方向写入 RGB，宽度修正写入 A。以 Blender 结果为准时保留顶点色、三角划分、UV 和切线。**材质必须实际读取对应通道。**

FBX 原生 Inspector 的「烘焙 lilToon 描边顶点色」默认关闭。打开后导入器重写整组 Float32 RGBA，原顶点色会被覆盖。先检查法线、切线及三角形或四边形拓扑。若网格同时把顶点色用于遮罩，应先规划通道归属。重烘焙不会自动改变材质的描边模式。

## 阴影响应曲线

`Create → HoShader → Shadow Response Curves` 创建曲线资产。四条曲线烘焙到一个线性 `1024 × 1` 的 RGBAHalf 子贴图，采样使用 Bilinear 与 Clamp。材质引用该子贴图，修改曲线在原对象上更新。多份材质可以共用同一组响应。独立烘焙无需 LWGUI，材质联动取决于实际安装的面板版本及材质属性。

[PMX 导入](../Editor/PmxImport/HoPmxImporter.cs) · [专用材质](../Editor/PmxImport/HoPmxSpecializedMaterials.cs) · [顶点色](../Editor/HoFbxImport/HoFbxOutlineVertexColorPostprocessor.cs) · [曲线烘焙](../Editor/ShadowResponse/HoShadowResponseBaker.cs)
