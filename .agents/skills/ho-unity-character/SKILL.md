---
name: ho-unity-character
description: 在 HoUnityTools 中检查角色资产换版、保留演出手调、三方对比、单网格或形态键或材质槽试换与回退。也可装配或排查角色 FBX、Humanoid 标记、骨骼集合、服装、HoAux 约束、HoFace 烘焙形态键、眨眼闭合、PMX 材质、FBX 与 VMD 混合编舞、全身动作拼接、上身分层、修前与修后差值、换角走位和 VMD 重定向。适用于判断 Blender 导出、Unity 绑定或最终姿态哪一环产生差异。
---

# 角色与动作

先从 [功能手册](../../../Documentation~/index.md) 选择输入。记录实际包的日期与提交，以及对象是模型资产、场景实例还是已烘焙副本。只读排障优先使用现有预览、报告和引用，不重导模型或生成演出配置。

## 按数据定位

- [角色资产换版](references/revision.md)　用户想把 Blender 新版带进现有工程、只换一个表情或保留演出材质时，先比旧源版、新源版和当前演出。缺少共同旧版只列差异。核对场景覆盖与开播后的实值。在独立工程一次只换一项，验证复开、同镜和回退。
- [角色分版回读](references/handoff.md)　收到 HoTools 的 `ho-character-handoff` 输出时，核对完整文件哈希，隔离导入骨架与衣物，复开预制体并用合成信号或指定 RGBMoCap 片段检查形态键。键值正确但闭不上眼时，测[两眼的实际遮挡](references/blink.md)。头发、袖子、裙摆和绑带的运动问题另用可选的 `ho-magica-cloth`。
- [HoFBX](../../../Documentation~/hofbx.md)　列出模型旁的清单与实际四类 JSON。核对骨架根、Avatar、源 ID、注册表摘要、最终绑定和导出时是否固化。局部 copyR 要查 HoAux 计划和真实父级静置参考，不能单凭名称判定可执行。需要查实现时从 [计划器](../../../Editor/HoFbxImport/ConstraintIR/HoConstraintIrPlanner.cs) 的拒绝原因回溯。
- [服装修型](../../../Documentation~/rig.md)　分别查衣服与本体的骨名和父级、蒙皮根、MCH 绑定、JSON 的 GUID、目标网格与键。对比中立姿态和一个能触发规则的关节姿态。拆件后抬臂开缝时，检查[闭环接缝的实际分离](references/seams.md)。记录最后写入骨骼和键值的组件。区分合并后的副本与原始服装层级。
- [PMX](../../../Documentation~/materials.md)　先区分静态场景、姿态 Prefab 与 VMD 尺寸参考。对照源槽、外部材质关联、实际安装的材质包和最终 Alpha。外部材质保留手调值，重导不会自动替换它。
- [VMD](../../../Documentation~/motion.md)　对比参考腿和角色同一帧的膝向、Pole、足部及根位移。单独采样轨道可隔离适配问题。生成序列会停用旧相机和部分角色组件，复现时使用独立演出场景。

- [编舞与换人](../../../Documentation~/choreography.md)　先按演员槽、源骨架和时间关联动作，检查首帧走位和帧率。Humanoid 片段按源 Avatar 采集 XZ，VMD 与参考 PMX 配对。外部工具生成的动画另存后重新采集。逐槽替换，核对其他演员不变，整组换台再检查头、手、髋、脚与真实地面。交给导演前做乱序定位、切镜和停止恢复。角色姿态、穿插与实拍构图分别判断。
- [VMD 多人演出](../../../Documentation~/playback.md)　保留一份主序列。每名新增演员用独立 Animator、动作播放器、适配和 IK，编辑器脚本通过 `HoVmdSequenceBuilder.CreateActor` 与 `ConfigureActor` 生成。比较不同帧率下同一秒的姿态和表情，核对重建后相机、音乐及其他角色不变。静帧检查要在可丢弃副本上处理自动服装装配。

## 用脚本编排动作

1. 先区分修改单条素材与组合已完成的动作。修手、补帧或制作关键姿态由动作工具输出新片段。剪辑用[脚本示例](../../../Documentation~/motion-tracks.md)，独立安装技能时在 HoUnityTools 包的 `Documentation~/motion-tracks.md` 查同一份示例。按任务临时生成 C#，保留输入，避免引入长期的舞台脚本或人工编辑器。
2. 复制编舞，按槽取 `part`。已有主轨时检查 `part.sequence`，别误改备用的 `motion`。全身用 `Cut`，局部用 `Layer` 和 `Add`。同轨按时间递增，相交会淡化。将含末帧的标注换为 `[首帧 / fps, (末帧 + 1) / fps)`。区分原片秒数和演出秒数。已有走位不要逐人归零。校准 VMD 保留单独槽，避免直接参加原生剪辑。
3. 想要换成成品姿势时用覆盖。要把修改量带到另一段舞上时用 `HoMotionBlend.Additive` 加 `Add(B, at).RelativeTo(A)`，A、B 都是绝对片段，参考时钟对齐。已有进出权重就不另加淡化。Humanoid 选部位和单关节权重，Generic 明确填写同骨架相对路径。不要把手腕自动扩展到手指。
4. 检查编舞和播放器的 `Validate()`。在副本上静音、恢复和乱序重采，记录接点、选中关节、髋脚、其他演员和窗口外的差异。结束时在 `finally` 中 `Stop()` 并恢复现场，需保存时使用独立文件名。无实际回读时写清尚未验证的环节。

## 结果

给出源资产与目标对象、第一处不一致、能推翻当前判断的最小检查，以及已验证的阶段。模型导入器、运行时姿态、装配副本各自验证。修改契约时同步对应手册与 [研发记录](../../../docs/README.md)。
