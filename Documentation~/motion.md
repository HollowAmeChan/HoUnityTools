# 动作、重定向与镜头

[功能手册](index.md) · [HoFBX](hofbx.md) · [PMX](materials.md) · [离线出片](capture.md) · [混合动作与换人](choreography.md)

## 输入选择

| 来源 | Unity 对象与职责 |
| --- | --- |
| [HoBody 或既有 Action](https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/4-动作与相机.md) | Blender 端完成动捕重定向和采样。动画 FBX 在 Unity 复用角色主 Avatar。骨架命名、T-Pose 与形态键路径决定能否复用。接收端不直接读取 HoBody 录制 JSONL。 |
| `.hocamera` | 自动导入为 `HoCameraAsset`，附带一个 AnimationClip。HoCamera 组件可应用首帧快照、指定帧或按资产帧率播放。 |
| 动作 `.vmd` | 导入为 `HoVmdAnimation`，在 Motion Player 上绑定骨骼、表情与 IK 开关。 |
| 相机 `.vmd` | 用 Camera Player 读取 MMD 镜头轨道。可以与角色播放器独立配置。 |
| 参考 PMX + 动作 VMD | VMD Sequence Player 用参考骨架的尺寸与静置姿态为 Humanoid 创建适配，可同时驱动表情、镜头和音乐。 |

HoCamera 快照和逐帧应用覆盖位置、旋转、透视视场或正交尺寸、裁剪范围等参数。存在镜头偏移时会使用物理相机。场景相机、VMD 运镜、AnimationClip 与 [Scene 同步](editor.md) 同时改写一台相机会导致最后一次写入覆盖前一项。

## VMD 序列

**入口**　`Add Component → HoUnityTools → MMD → VMD Sequence Player`。最小输入是主 Humanoid Animator、参考 PMX、动作 VMD。需要角色能正确显示、骨架有有效的 Avatar。PMX 只提供参考数据，画面中可以继续使用 HoFBX 角色。

| 操作 | 会改变什么 |
| --- | --- |
| 生成角色适配与播放配置 | 在编辑态创建参考骨架、动作与表情播放器、目标重定向、脚部控制、主相机和 BGM。能从相邻的 HoFBX 清单查找主骨架的 HoAux 约束。 |
| 查找动作同目录的表情 / 镜头 / 音乐 | 查找 `facial.vmd` 与 `camera.vmd`。音乐为空时查找可加载的 WAV、MP3 或 OGG。多首音轨建议明确指定。 |
| 更新动作 / 表情 / 镜头 / 音乐（保留适配） | 对同一角色换曲，沿用骨骼参考和脚部适配。更换目标骨架或参考尺寸时重新生成适配。 |
| 添加同场角色 | 新建 [VMD Actor](playback.md)，给另一套骨架单独配置动作与表情。只有主序列管理镜头、BGM、暂停、循环和输出时间。 |

**场景改动**　首次生成主相机时会停用原场景相机及其监听器和相关镜头同步。适配会停用目标角色上的旧动作播放器、面捕和骨骼显示组件。已有主骨架 HoAux 约束可以继续使用，缺少时会检查源清单。重新适配会保留已有相机和音源，单独添加演员不会重建它们。使用独立演出场景或场景副本。单独检查片段可使用 Motion Player 和 Camera Player。

## 轨道与 IK

- `HoUnityTools → MMD → VMD 轨道与表情检查` 可以核对实际使用的表情、精确命中、规范化候选、缺失与冲突。自动匹配无法判定时，手动指定目标网格和键名。看见可用映射后仍需核对初始姿态和轴向。
- 参考骨架先求解足与脚趾 IK。Humanoid 适配再传递身体和脚的运动。参考腿的弯曲方向有效且目标满足双节和 Pole 等条件时，重定向求解保留参考扭转。退化姿态会使用通用求解。
- 膝盖翻面时先查参考腿的弯曲平面、Pole 和骨轴。脚底滑动则比较腿长、中心位移、足部 IK 开关和角色上其他 IK 组件。`Ho IK Constraint` 可设置轴掩码、局部限位和迭代。
- 序列默认按 30 fps 解释 VMD，可按作者的帧率调整。首帧过渡与预热给服装和物理留出稳定时间。音乐可设置时间偏移，播放倍率超出音高支持范围时会暂停音频。**序列同步播放 BGM，快速渲染输出无音轨。**

[序列生成器](../Editor/MmdMotion/HoVmdSequenceBuilder.cs) · [序列播放器](../Runtime/MmdMotion/HoVmdSequencePlayer.cs) · [Ho IK](../Runtime/RigConstraints/HoIK/HoIkConstraint.cs) · [相机导入器](../Editor/HoCamera/HoCameraImporter.cs)
