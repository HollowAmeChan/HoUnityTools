# HoUnityTools 功能手册

[安装与配套](packages.md) · [常见故障](diagnostics.md) · [版本变化](changes.md) · [HoTools 跨端手册](https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/index.md)

这份手册随 Unity 包分发。按**输入资产、目标组件或交付格式**定位功能。菜单位于 `HoUnityTools`，组件位于 `Add Component → HoUnityTools`。包内链接可离线阅读。源码工作流与桌面工具另有仓库入口。

<p>
  <picture>
    <source media="(max-width: 1080px)" srcset="images/unity-pipeline-compact.svg">
    <img width="100%" src="images/unity-pipeline.svg" alt="HoFBX 装配角色，参考 PMX 与 VMD 驱动演出，HoFace 驱动头眼和表情。Unity 输出画面或 Warudo 角色。">
  </picture>
</p>

## 功能索引

| 入口 | 支持的任务 |
| --- | --- |
| [角色装配](hofbx.md) | 角色 FBX 与四类 JSON → Avatar、约束 IR v4、骨骼集合、BS 修型 v5。查局部 copyR、轴修正、预览与重导。 |
| [服装与约束](rig.md) | 合并独立服装骨架、保留层级跟随、切换身体遮挡键。按运动来源选择外置 Transform、IK、弹簧、摆锤和注视。 |
| [PMX 与材质](materials.md) | PMX 2.0 / 2.1、Ray 材质映射、专用材质槽和姿态 Prefab。查 FBX 描边顶点色与阴影响应曲线。 |
| [动作与镜头](motion.md) | HoBody 动画 FBX、`.hocamera`、动作与相机 VMD、参考 PMX、Humanoid 重定向、足部 IK 与 BGM。 |
| [编舞、选角与换台](choreography.md) | 同组播放 FBX、独立动画和 VMD。按槽换角色，保留多人走位，整组换舞台。 |
| [脚本剪辑与局部动作](motion-tracks.md) | 全身拼接与变速、交叉淡化、局部替换、参考姿势、逐关节强度和同帧对照。 |
| [多人演出与切镜](playback.md) | 从现有单人演出添加角色，共用镜头与 BGM。按相机同步切镜、后处理与角色受光。 |
| [面捕与表情](hoface.md) | ARKit 52 预设、Value v1、IR v2、VTS 输入、Blender 权重预览、Unity 原始转发和角色运行组件。 |
| [编辑器调试](editor.md) | 动画开关与预览、播放倍率、骨骼显示、Scene 相机同步、PhysBone 回写与 VRChat 构建清理。 |
| [离线出片](capture.md) | 从游戏视图或指定相机输出静帧、透明背景、PNG 序列或 H.264 MP4。 |
| [Warudo 构建](warudo.md) | Prefab 与目录两种输入。查组件依赖、UMod、工作区、产物挂载与运行时输入。 |

## 数据由谁维护

- **模型**　Avatar 的映射与参考姿态属于 FBX 导入设置。约束、骨骼分组和修型由场景或 Prefab 中的组件持有。更换动作时可以复用同一副角色骨架。
- **演出**　动作、表情、镜头和 BGM 可以整组替换。实时面捕与录好的表情可能同时写相同的键，先确定哪一套在当前场景生效。
- **渲染**　Unity 工具负责导入、装配与输出。材质选择、表面数据、光照和体积效果由 [HoShader](https://github.com/HollowAmeChan/HoShader/blob/main/Documentation~/index.md) 与 [HoURP](https://github.com/HollowAmeChan/HoUrp17.3.0/blob/main/Documentation~/index.md) 提供。
- **版本**　运行时以已安装包内的 `version_info.json` 为准。源码仓库的主分支可以领先于本地包，排错时先对照日期号和提交。

[仓库首页](../README.md) · [AI 技能](https://github.com/HollowAmeChan/HoUnityTools/blob/master/AGENTS.md) · [研发记录](https://github.com/HollowAmeChan/HoUnityTools/blob/master/docs/README.md)
