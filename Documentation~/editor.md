# 编辑器工具与回写

[功能手册](index.md) · [动作与镜头](motion.md) · [离线出片](capture.md)

## 动画与时间

| 入口 | 读写范围 |
| --- | --- |
| `HoUnityTools → 开关动画生成器` | 从指定根按 BlendShape、GameObject 激活状态或组件启用状态生成成对的 On / Off 动画。检查绑定路径、输出目录与覆盖选项。 |
| `Ho Animation Clip Previewer` | 用 PlayableGraph 直接驱动目标 Animator，无需控制器。支持 Humanoid、Generic 和 Legacy 片段的播放、定位与单帧检查。Humanoid 需要有效 Avatar。 |
| `HoUnityTools → 播放速度` | Play 模式调节 `Time.timeScale`，支持速度预设和复位。自动化倍率组件与脚本也可能接管速度。录制前检查倍率和面板锁定状态。 |
| `HoAnimationClipProcessor.Process` | 编辑器 API，适用于文本序列化的独立 `.anim`。按曲线块剥离旋转、位置、缩放、对象引用、根运动等数据，保留 `m_FloatCurves`。**直接覆盖文件且没有 Undo**，先在副本上核对绑定差异。 |

预览器会临时接管 Animator，退出时恢复原控制器。对象、骨骼或网格路径变化后重新检查 Clip 绑定。时间条在移动而目标不动时，先确认角色 Animator 可用，再排除另一个播放器或约束对相同通道的写入。

## 视图

- **骨骼**　`Ho Bone Renderer` 可通过骨架根与骨骼集合控制 Scene 显示。集合来自 [HoFBX](hofbx.md)。显示缺失时核对搜索根、集合 JSON 与实际骨名。
- **构图**　`Ho Scene To Game View Sync` 挂在相机上。可手动吸附或启用持续跟随，分别同步位置、旋转、FOV 与裁剪面。持续同步默认关闭，播放运镜前排除重复写入。
- **抗锯齿**　Built-in 的 Scene MSAA 只作用于编辑器 Scene 视图。HoURP 项目使用[管线自带的 Scene View 抗锯齿](https://github.com/HollowAmeChan/HoUrp17.3.0/blob/main/Documentation~/camera-and-post.md)。游戏相机的输出设置独立。

## VRChat 工程

**播放模式回写**　对 VRCPhysBone 或 VRCPhysBoneCollider 使用组件菜单的「HoUnityTools → 保存播放模式改动」，也可在 GameObject 菜单记录选中项。保存的是执行时的值。退出 Play 后按场景路径、类型与同类组件序号定位原组件，写入支持的值字段，保留对象引用。检查控制台写回计数和 Prefab 覆盖后再保存场景。

**构建清理**　安装 NDMF 后，Transforming 阶段会从构建副本移除 `HoBoneRenderer` 和 `HoImportedConstraintMarker`，保留承载 VRC 约束的 GameObject。其他运行组件能否随 Avatar 上传仍按实际 SDK 的支持范围检查。

[开关生成器](../Editor/AnimationTools/HoSwitchAnimationWindow.cs) · [轨道处理](../Editor/AnimationTools/HoAnimationClipProcessor.cs) · [播放回写](../Editor/PhysBonePlayMode/HoPhysBonePlayModeSaver.cs) · [构建清理](../Editor/VrcBuild/HoVrcBuildCleanup.cs)
