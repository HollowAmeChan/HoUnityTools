# HoUnityTools

**[下载 .tgz][download]** · [功能索引][docs] · [跨端工作流][flows] · [更新][history]

HoUnityTools 是一套 **Unity 角色制作与演出工具**。它接收 [HoTools][blender] 从 Blender 导出的骨架、约束、姿态修型和镜头，也能直接处理 PMX 场景与 VMD 动作。装配好的角色可以在 Unity 中接入面捕、录制画面，或打包成 Warudo Mod。

<p>
<a href="Documentation~/index.md">
  <picture>
    <source media="(max-width: 1080px)" srcset="Documentation~/images/unity-pipeline-compact.svg">
    <img width="100%" src="Documentation~/images/unity-pipeline.svg" alt="Unity 角色工作流。HoFBX 装配 Avatar、约束与修型，VMD 驱动人型动作和镜头，HoFace 处理 VTS 表情。快速渲染输出 MP4 或 PNG 序列，FastBuild 将角色 Prefab 构建为 Warudo Mod。">
  </picture>
</a>
</p>

**换曲时可以保留角色适配。** [VMD Sequence Player][sequence] 在参考 PMX 骨架上解算足部 IK，再把动作重定向到 Humanoid 角色。动作、表情、镜头和 BGM 可整组替换。对于已装配修型的 HoFBX 角色，`HoBsCorrective` 仍按肘关节的最终姿态驱动衣袖修型。

## 近期更新

- **[编舞、换人与换台](Documentation~/choreography.md)**　FBX 动画、独立动画和 VMD 可以同台。按演员槽换模型，保留原来的水平走位。用[脚本剪辑](Documentation~/motion-tracks.md)拼接全身动作，指定关节替换或叠加手势。见[长期规划和实测进度](https://github.com/HollowAmeChan/HoUnityTools/blob/master/docs/MotionPlan.md)。

- **[多人演出与切镜](Documentation~/playback.md)**　单人序列可以继续添加其他角色。每个人独立适配动作与表情，共用镜头和音乐。配合 HoUrpExtension 也可按相机驱动后处理和各角色的补光。
- **[HoFaceStudio · ARKit 52][vts]**　内置直出和 Fixed 两套可编辑预设。Fixed 将双侧 eyeSquint 与 noseSneer 输入归零，保留全部 52 个目标。切换预设时保留已经编辑的副本。
- **[HoFBX 约束][ir]**　预览按需计算并复用结果。导出端修正对象轴后，确认静置参考一致的局部 Copy Rotation 仍可在 HoAux Rig 中执行。
- **[VMD 重定向][vmd]**　参考骨架的弯曲方向可传递到目标腿的 Pole，减少腿部扭转。已有角色适配可继续用于不同曲目。

## 材质与控制

- **[PMX 材质分配][pmx-src]**　新导入默认使用 Ho Specialized URP。按材质名和 `[ho:Hair]` 等标记区分服装、头发、皮肤、眼睛与环境，也可逐槽覆盖。已有模型沿用原配置。
- **[阴影响应曲线][shadow]**　`HoShader → Shadow Response Curves` 把四条曲线烘焙为 `1024 × 1` 的线性 RGBAHalf 查找表。调曲线时原位更新贴图，已引用它的材质无需重新绑定。
- **[外置 Transform 约束][transform]**　Position、Rotation、Scale、Parent、Aim 可集中挂载，支持独立目标与多个加权来源。运行时按依赖顺序求值并检查写入冲突。无需 VRC SDK 或 Animation Rigging。

## HoTools → Unity 角色装配

[HoFBX 模型][assembly]与同级 `HoFBX/` 目录一起交付。**HoUnityTools → HoFBX导入处理** 自动查找配套文件，初始只勾选 Humanoid。约束、集合和修型需要指定场景目标，再分项应用。

| HoFBX 数据 | Unity 写入位置与用途 |
| --- | --- |
| **[人型映射][assembly]**<br>Avatar | `_humanoid.json` 写入 FBX 的 `ModelImporter`，按 T-Pose 标定生成 Avatar，供后续[人型动作 FBX][motion]复用。 |
| **[骨骼约束][ir]**<br>IR v4 | `_constraint.json` 记录辅助骨约束与 copyR。可选 Unity 内置、HoAux Rig 或 VRC 后端。应用前可查近似和跳过项。 |
| **[骨骼集合][bones]**<br>Scene | `_collection.json` 交给 `HoBoneRenderer`，在 Scene 视图按组显示骨骼，便于检查主骨和辅助骨的相对位置。 |
| **[姿态修型][clothes]**<br>BS v5 | `_bs_corrective.json` 配合 FBX 内的 BlendShape，在 HoAux 求值后驱动身体和服装网格。重导只替换同一来源的规则。 |

> **约束边界**　[IR v4][ir] 要求两端的约束注册表一致。Blender 默认的局部空间 copyR 需要 HoAux Rig，已固化的约束不能重复应用。[整臂 HoAux][arm] 的 Source IR 不能当作普通约束导入。

## 从角色到演出与交付

| 工作流 | 输入、处理与产物 |
| --- | --- |
| **[服装装配][combine]**<br>Armature | Ho CombineArmature 按父级与骨名匹配衣服骨架。合并时重绑蒙皮，保留层级时只跟随位移和旋转。[换装覆写][overwrite]可在穿衣时隐藏身体局部，脱下时按设置恢复指定值或原权重。 |
| **[表情制作][facial]**<br>HoFace | Blender 制作表情键。[HoFaceStudio][studio] 用实时 VTS 输入或录样调试曲线与 1D / 2D 混合。可向 Blender 发送最终权重，或向 Unity 编辑器的 Play 模式转发原始参数。 |
| **[面捕驱动][vts]**<br>VTS | 角色用 `.hoface.value.json` 处理输入，按 `.hoface.ir.json` 混合表情。头眼注视和[果冻眼][jelly]可独立配置。Warudo 蓝图负责输入与标定。 |
| **[动捕导入][motion]**<br>HoCamera | [HoBody][body] 在 Blender 重定向动捕，烘焙为 Action 后导出动画 FBX。镜头单独导出 `.hocamera`，Unity 自动生成 `HoCameraAsset` 和 AnimationClip，支持静态机位与逐帧运镜。 |
| **[离线出片][capture]**<br>Capture | Play 模式下从游戏视图截取合成画面，或指定相机渲染透明背景。单帧支持 PNG、JPG、EXR。按帧率步进输出 PNG 序列或无音轨的 H.264 MP4。 |
| **[Mod 构建][warudo]**<br>Warudo | FastBuild 从已配置的角色 Prefab 创建临时副本，处理服装骨架和脚本依赖，调用 UMod 构建并复核 `.warudo` 内的程序集与组件挂载。另可从目录构建道具、粒子、环境、角色动画和插件。 |

**面捕组件**　`HoUnityTools → 面捕 → 为选中角色创建 VTS 组件` 会预填含 BlendShape 的网格。Value v1 绑定到 `HoVtsParameterReceiver`，IR v2 绑定到 `HoVtsIrController`。两份规则独立于模型 FBX，可与 Studio 共用。[原始输入组件][raw]仅用于编辑器联调。

## Unity 工具索引

- **[PMX 场景与姿态][pmx]**　PMX 2.0 / 2.1 原生 Inspector 支持相对贴图、透明分类、Ray 材质读取和 `.mat` 提取。主资产是静态模型。角色可另行提取带蒙皮、表情、追加骨和 IK 的[无物理姿态 Prefab][pmx-rig]。
- **[VMD 轨道与 IK][vmd]**　动作与相机可独立播放。**MMD → VMD 轨道与表情检查** 可定位缺失和冲突的表情映射。[Ho IK][ik] 支持双节铰链、CCD、Pole 和局部限位。[生成序列配置][seq-builder]会停用场景原相机、角色面捕和骨骼显示组件，建议使用独立演出场景。
- **[FBX 描边顶点色][outline]**　沿用 Blender 写入的顶点色，RGB 保存切线空间方向，A 修正宽度。也可在 [FBX Inspector][bake] 重烘焙，需法线和切线，默认关闭，开启后覆盖原顶点色。
- **[动画预览][preview]**　无需 Animator Controller，直接播放、拖帧和单帧步进。开关动画生成器可为 BlendShape、物体和组件批量生成 On / Off 动画。[轨道处理 API][clip-api] 可剥离非 Float 曲线，会直接改写 `.anim` 文件。
- **[动态约束][constraints]**　跟随、漂浮、摆锤、弹簧、眨眼与头眼注视。[摆锤输出][pendulum]可驱动 Transform、材质属性或事件，例如用容器倾角控制液面。
- **[播放与调试][speed]**　播放倍率预设、Scene 与 Game 相机同步、Built-in 管线的 [Scene MSAA][msaa]。可将 Play 模式下的 [PhysBone / Collider 数值][pb]写回原组件并保留对象引用。装有 NDMF 时，[VRChat 构建清理][vrc]会从构建副本移除骨骼显示与约束导入标记。

## 安装与渲染配套

**[下载 AI 技能][download]**　从同一发布页下载 `HoUnityTools-Skills-v*.zip`。解压后按需将角色装配与编舞、录制交付或 HoFaceStudio 对应的技能文件夹复制到项目根目录的 `.agents/skills/`。

从 [GitHub Releases][download] 下载 `com.hollow.hounitytools-*.tgz`，用 **Package Manager → Install package from tarball** 安装。常用面板在 `HoUnityTools` 菜单，组件在 `Add Component → HoUnityTools`。通过 **HoUnityTools → Ho 渲版本信息** 核对[日期版本与源提交][release]。

- **Unity 工程**　[包清单][manifest]声明 Unity 2021.3.18f1。当前[编辑器程序集][editor]直接引用 URP，VMD 序列生成器使用 URP 相机 API。仅安装工具包不会自动安装 URP 或材质包。
- **Ho 渲染体系**　先显式安装 [HoURP Config][urp-config] 和 [HoURP][urp]。[HoShader][hoshader] 提供专用材质与 LWGUI，仓库内的 [HoUrpExtension][extension] 处理光照、阴影、透明和图层后处理。[HoLive][holive] 提供舞台器材和 JSON 编排。
- **独立工具与 SDK**　[HoFaceStudio][studio] 是仓库内的 Windows 桌面工具，使用 .NET 10 SDK 单独构建，`.tgz` 不含桌面程序。FastBuild 需要已配置 Warudo SDK 和 UMod 的 Unity 工程。VRC 约束后端需要 VRChat SDK。

[HoTools · Blender][blender] · [跨端工作流][flows] · [离线手册][guides] · [排错索引][pitfalls] · [研发资料][work] · [AI 技能][agents]

[download]: https://github.com/HollowAmeChan/HoUnityTools/releases/latest
[docs]: Documentation~/index.md
[flows]: https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/index.md
[history]: Documentation~/changes.md
[blender]: https://github.com/HollowAmeChan/HoTools
[sequence]: Documentation~/motion.md
[pmx-src]: Documentation~/materials.md
[shadow]: Documentation~/materials.md
[transform]: Documentation~/rig.md
[assembly]: https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/1-HoFBX角色装配.md
[motion]: https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/4-动作与相机.md
[ir]: Documentation~/hofbx.md
[bones]: Documentation~/hofbx.md
[clothes]: https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/2-服装与修型.md
[arm]: https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/05-骨骼工具/4-HoAux.md
[combine]: Documentation~/rig.md
[overwrite]: Documentation~/rig.md
[facial]: https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/3-HoFace表情与面捕.md
[studio]: https://github.com/HollowAmeChan/HoUnityTools/tree/master/Tools~/HoFaceStudio
[vts]: Documentation~/hoface.md
[jelly]: Documentation~/hoface.md
[body]: https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/08-动画/4-HoBody.md
[capture]: Documentation~/capture.md
[warudo]: Documentation~/warudo.md
[raw]: Documentation~/hoface.md
[pmx]: Documentation~/materials.md
[pmx-rig]: Documentation~/materials.md
[vmd]: Documentation~/motion.md
[ik]: Documentation~/motion.md
[seq-builder]: Documentation~/motion.md
[outline]: https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/5-描边与贴图.md
[bake]: Documentation~/materials.md
[preview]: Documentation~/editor.md
[clip-api]: Editor/AnimationTools/HoAnimationClipProcessor.cs
[constraints]: Documentation~/rig.md
[pendulum]: Documentation~/rig.md
[speed]: Documentation~/editor.md
[msaa]: Documentation~/editor.md
[pb]: Documentation~/editor.md
[vrc]: Documentation~/editor.md
[release]: https://github.com/HollowAmeChan/HoUnityTools/blob/master/.github/RELEASING.md
[manifest]: package.json
[editor]: Editor/HoUnityTools.Editor.asmdef
[urp]: https://github.com/HollowAmeChan/HoUrp17.3.0
[urp-config]: https://github.com/HollowAmeChan/HoUrpConfig17.0.3
[guides]: Documentation~/index.md
[pitfalls]: Documentation~/diagnostics.md
[hoshader]: https://github.com/HollowAmeChan/HoShader/blob/main/Documentation~/index.md
[extension]: https://github.com/HollowAmeChan/HoShader/blob/main/HoUrpExtension/Documentation~/index.md
[holive]: https://github.com/HollowAmeChan/HoShader/blob/main/HoLive/Documentation~/index.md
[work]: https://github.com/HollowAmeChan/HoUnityTools/blob/master/docs/README.md
[agents]: https://github.com/HollowAmeChan/HoUnityTools/blob/master/AGENTS.md
