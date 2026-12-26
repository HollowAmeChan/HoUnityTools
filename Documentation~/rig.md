# 服装装配与角色约束

[功能手册](index.md) · [HoFBX](hofbx.md) · [面捕](hoface.md) · [构建](warudo.md)

## 两副骨架如何共用动作

`Ho CombineArmature` 挂在衣服骨架根，目标指向本体骨架。按对应父级下的骨名匹配。让两者同处角色根下，换装开关放在服装网格的父级。独立程序集无需 MA、NDMF 或 VRC SDK。

| 模式 | 结果与限制 |
| --- | --- |
| 直接合并 | 重映射 SkinnedMeshRenderer 的 bones 与 rootBone，迁移独有骨链和范围内的序列化引用。保留原网格、bindposes、权重与表情。HoAuxRig 同步处理求值空间和绑定数据。 |
| 保留层级 | 使用原生约束驱动匹配骨的位移与旋转。缩放不会一起传递，适合需要独立层级的服装。 |

- **处理时机**　Play 入口处理场景副本，Warudo FastBuild 处理临时副本。导出独立 Prefab 可使用「生成已装配的角色副本」。运行中临时实例化的衣服不会自动重组。
- **阻断条件**　先用「检查骨骼匹配与引用」定位歧义重名、不可逆缩放和角色外引用。已绑定的动画轨道若依赖待合并的衣服层级，先调整路径或保留层级。Timeline 与自定义字符串路径不在自动重映射范围。
- **显隐**　专用骨和物理组件移入本体后，隐藏服装网格不会同步暂停骨链。要切换身体遮挡，可在换装节点挂 `Ho Blend Shape Overwrite`。禁用时默认恢复指定值，也可按网格记住启用前的值。仅关闭 Renderer 不触发组件释放。

## 外置 Transform

`HoUnityTools → Transform Constraints` 允许把组件集中放在一个控制物体上。Target 指向被驱动物体，Sources 逐项设置来源、权重与偏移。编辑态完成绑定，Play 模式或播放器中才写 Transform。

| 组件 | 写入 |
| --- | --- |
| Position | 对来源偏移点加权。局部偏移会随来源旋转和缩放。 |
| Rotation | 对来源旋转与各自的偏移进行四元数混合。三个及以上来源按列表顺序递进插值。 |
| Scale | 来源缩放乘各自比例。 |
| Parent | 同时驱动位置和旋转，保留逐来源偏移。目标缩放保持独立。 |
| Aim | 朝向加权目标点。可选有符号的 Aim / Up 轴及独立 Up Object。 |

先区分「保留偏移并启用」与「贴合来源并启用」。调度器检查依赖与冲突，两个同序组件同时写同一目标的同类通道会产生歧义。循环依赖要调整目标或来源，单纯增大权重无法解决。

## 动态响应

| 需要的结果 | 组件与调试点 |
| --- | --- |
| 跟随、悬浮 | Follow 处理目标跟随，Floating 叠加周期或噪声运动。先确认世界或局部空间与更新时机。 |
| 液面倾斜 | Pendulum 从锚点运动求倾角、竖直分量和倒置信号。绑定到材质属性、Shader 全局、UnityEvent 或另一个 Transform。 |
| 弹性形变 | Spring 将正向挤压和反向回弹分配给不同 BlendShape。要看到超调，给权重上限留出余量。 |
| 眨眼与视线 | Blink、Look At 适合程序驱动。VTS 角色另有头眼姿态与果冻眼，避免两套系统写同一目标。 |
| 手脚与方向 | Ho IK 支持双节铰链、CCD、Pole、轴掩码与局部欧拉角限位。[VMD](motion.md) 还可从参考腿传递弯曲方向。 |

[装配处理器](../Editor/CombineArmature/HoCombineArmatureProcessor.cs) · [约束调度](../Runtime/TransformConstraints/HoTransformConstraintScheduler.cs) · [换装覆写](../Runtime/Constraints/HoBlendShapeOverwrite.cs)
