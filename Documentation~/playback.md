# 一套时间带动多人、相机和画面

[功能手册](index.md) · [VMD 角色适配](motion.md) · [离线出片](capture.md) · [安装条件](packages.md) · [混合动作与换人](choreography.md)

一场演出放一个 **VMD Sequence Player**。第一个角色保存在序列上，其他角色各放一个 **VMD Actor**。角色共用同一秒数、一个镜头和一条音乐，每个人保留自己的模型、动作、表情、帧率、IK 和首帧准备时间。只有一个人时直接用原先的序列即可。

## 先让两个人动起来

1. [按单人流程](motion.md#vmd-序列)给主角生成适配。把第二个角色实例放在同一场景，先调整两个角色各自的站位。
2. 在序列上点「添加同场角色」。新建的子物体已登记到「其他角色」，初始沿用主角的参考 PMX 和帧率。选择第二人的 Humanoid、动作和表情，按需换参考骨架，点「生成角色适配」。
3. 直接进入 Play。换动作时用「更新动作与表情（保留适配）」。重做第二人的适配不会新建相机或接管音乐。单独停用一个 VMD Actor 会停止它的姿态采样，模型显隐和角色灯各自控制。
4. 想拍两人居中的运镜时，可让相机播放器的 `motionOrigin` 指向单独的舞台中心。留意原 VMD 的构图可能只容得下主角。列表排序只影响角色的访问次序。

每人应有独立的 Animator 和播放器，可以复用同一份动作资产。请勿把另一个 Sequence Player 拖进「其他角色」。脚本可用 `AddActor`、`RemoveActor`、`GetActor(0)` 和 `Actors` 管理现有对象。移出列表不会删除角色。编辑器脚本用 `HoVmdSequenceBuilder.CreateActor(sequence, name)` 新建角色行，设置 `TargetAnimator`、`ReferenceRigAsset`、`MotionClip` 和可选 `ExpressionClip` 后调用 `HoVmdSequenceBuilder.ConfigureActor(actor)`。与「添加同场角色」使用同一入口。

首帧准备按所有启用角色中最长的「姿态过渡 + 预热」计算，准备较短的角色延后进入过渡。正片从第 0 秒开始。

手填时长优先，其次取 BGM 时长和正向延迟，未指定 BGM 时取所有启用角色中最长的动作或表情。需要保留更长的运镜或片尾时请指定时长。音乐偏移只作用于音乐。

## 接入切镜和后处理

画面联动需要 `com.hoshader.urp-extension` **0.1.1 或更高**。装有配套扩展时，序列生成的新相机会带 `Ho Camera Playback`。旧场景可通过 `Add Component → HoUnityTools → Ho Camera Playback` 添加，拖入序列即可。普通 MMD 无需 HoLive 或 Unity Timeline。只播放角色、镜头和音乐时，可以不装扩展。要卸下扩展，请先移除引用该组件的脚本和场景组件。

| 希望控制的内容 | 在输出相机上怎样设 |
| --- | --- |
| 只处理切镜 | 指定序列，时间表留空。独立运镜可留空序列，使用同一相机上的 VMD Camera Player 或 HoCamera。 |
| 一处额外硬切 | 在「额外切点（源帧）」里填新镜头的第一帧。序列使用主角的 VMD 帧率，独立 HoCamera 使用原资产的绝对帧号。 |
| 全片调色、景深、发光等 | 给「后处理 Volume」指定实际提供列表的场景 Volume，再拖入「后处理时间表」JSON。优先使用已经实例化的 Profile。 |
| 两位角色分别补光 | 在两人的 Ho Region Mask 所在物体各挂一个 Ho Character Lighting，分别配置灯。在「角色受光时间表」里增加两行，每行拖入对应组件和 JSON。两个人可以使用相同的灯 ID。 |
| 外部导演完全控制 | 勾选「外部脚本提交」，在决定最终机位后调用 `Submit`。需要按帧填写额外切点时设好「脚本源帧率」。 |

**继承场景的启用状态。** 画面联动不会启用 Renderer、Volume、图层或角色灯。后处理需在生效的 Volume 开启对应列表和图层。独立补光还需要正确划分角色范围，启用角色特化及角色受光。临时接管列表的局部 Volume 不继承另一份列表的动画。

[后处理和角色灯的 JSON 示例](https://github.com/HollowAmeChan/HoShader/blob/main/HoUrpExtension/Documentation~/PostTimeline.md)使用稳定的图层 ID 或灯 ID。请从 `HoPostTimeline.Describe(post)` 和 `HoCharacterLightingPlayback.Describe(actor)` 读取当前目标。换表可直接换 TextAsset 引用。同一资产原地编辑后点「重新读取时间表」或调用 `RefreshBindings()`。任何相机同时只能绑定一份后处理表，每个「相机 + 角色」组合同时只能绑定一份灯光表。

## 切镜如何判断

VMD 默认识别相邻帧间突然换镜的候选点。相同姿态和三帧以上连续打键会跳过。关闭相机播放器的 `snapAdjacentFrames` 或取消「自动识别 VMD 切镜」时仍可指定额外切点。逐帧烘焙的镜头、快速推拉和导演接管的机位请核对实际切点。

- 正向跳过若干帧仍会检查上次呈现之后到本次呈现之间的切点。重复显示同一时间、暂停和预热跨过零点都不会反复清空历史。
- 首次显示、换曲、循环、倒跳或主动 `Seek(seconds)` 会通知相机重置历史。普通硬切只影响这台相机的跨帧效果，音乐、动作与物理继续运行。
- 导演暂时接管原来的 VMD 镜头时，在本帧最终选定机位后调用 `OverrideShot(HoShotTransition.Continuous)`，真正切换的那一帧传 `Cut`。该覆盖只管本帧。放回原运镜后恢复自动判断。明确跳转与回绕仍会重置历史。

## 脚本接入

基础程序集 `HoUnityTools.Runtime` 提供时间和动作，配套程序集 `HoUnityTools.Playback.URP` 提供画面联动。使用自定义程序集时只引用需要的部分。

已有序列的录制器在 `Update` 写一次当前输出帧。序列在 `LateUpdate` 先更新所有角色，再应用相机。相机上的组件随后读取相同时间。切换到外部驱动后，序列放开实时调速和音乐控制。自动录制脚本可按[出片手册](capture.md#外部逐帧驱动)接管调速。

```csharp
using Hollow.HoUnityTools.MmdMotion;
using Hollow.HoUnityTools.Playback;

public static class TakeClock
{
    // 输出帧从 0 开始。负数用于预热，画面参数保持第 0 帧。
    public static void RecordFrame(HoVmdSequencePlayer sequence, long frame)
    {
        sequence.ExternallyDriven = true;
        sequence.SetExternalFrame(frame, 60000, 1001);
    }

    // 没有序列、由导演自行摆好机位时使用。每次换曲或主动定位递增 revision。
    public static void Present(HoCameraPlayback output, double seconds, uint revision, bool cut)
    {
        output.Submit(new HoPlaybackTime(seconds, revision),
            cut ? HoShotTransition.Cut : HoShotTransition.Automatic);
    }
}
```

两种调用各自独立。跟随序列的相机无需再次提交。序列执行顺序为 29000，相机同步为 32750。临时导演应在两者之间完成机位选择和 `OverrideShot`。每次渲染前只提交一次。使用脚本主动采样且不等待播放器更新时，可显式调用 `sequence.Evaluate(seconds, solveIk: true)`，再将 `sequence.SampledTime` 提交给外部模式的相机。

编辑器截单帧可以在临时场景里完成装配和姿态采样后调用 `sync.Preview(sequence.SampledTime)`。保留返回值到读取画面结束，成功、取消和异常时都要 `Dispose()`。这只设置相机参数和补光。服装物理、时域累积和停格首帧需要从相应时间开始预热，单个采样点无法复原。

[序列源码](../Runtime/MmdMotion/HoVmdSequencePlayer.cs) · [角色源码](../Runtime/MmdMotion/HoVmdActor.cs) · [时钟](../Runtime/Playback/HoPlaybackTime.cs) · [相机联动](../Runtime/Integrations/HoUrpExtension/HoCameraPlayback.cs)
