# 编舞、选角与换台

[功能手册](index.md) · [VMD 适配](motion.md) · [相机与后处理](playback.md) · [外部逐帧录制](capture.md#外部逐帧驱动)

一份编舞可以在多座舞台上用不同演员排练。一个演员和多人用同一个播放器。播放器只负责动作、演员和时间，安装条件见[包与依赖](packages.md)。不要求 HoLive、HoUrpExtension 或 Unity Timeline。

## 从 FBX 开始

1. 在 Project 里多选 FBX 的动画片段、独立 `.anim` 或已建的动作素材。FBX 只有一段动画时也能直接选模型。选择 **HoUnityTools → 动作 → 从所选动画新建编舞**，在 Assets 里指定新文件名。
2. 打开编舞，核对每个演员槽对应的动作。槽名是这支舞自己的标识。两人交换位置时槽名仍然不变，列表顺序和模型名称不参与绑定。初次命名后尽量保持稳定。
3. 点 **在场景中新建编舞组**。在选角区分别拖入根节点有 Animator 的 FBX 或角色预制体，点 **绑定**。如果要复用同一个角色，给每个槽绑定同一预制体即可，它们会生成独立实例。
4. 在 **舞台原点** 拖入地面中心的 Transform，点 **整组移到舞台原点**。现场有意调整某个舞者时，改播放器下对应槽位的局部位置或朝向。进入 Play 后可以暂停、拖动时间及停止还原。
5. 退出 Play 后，在某个槽拖入另一个模型并点 **替换**。会重建该槽生成的模型和适配，保留槽位偏移。操作可撤销。请把需要长期保留的服装、物理与约束配置存进源预制体。手动绑定的现有对象不由此按钮删除。

也可以在 Project 的 **Create → HoUnityTools → Motion** 下分别创建「动作素材」和「编舞」。在场景新建专用空物体，添加 **HoUnityTools → Motion → 编舞播放器**，指定编舞，点 **同步演员槽**。手动选角可在「场景绑定」里指向组内已存在的 Animator。先给每个 Animator 留一个单独的父节点，以便手调位置。

需要把多段动作拼给同一位演员，或只叠一段手势时，见[脚本剪辑与局部动作](motion-tracks.md)。编舞 Inspector 只显示脚本编排的主轨段数与局部层数。已经有主轨片段时，「动作」栏保存的单段备用素材不参与播放。

## 同一个列表混放不同来源

| 来源 | 动作素材填写方式 | 换人时检查 |
| --- | --- | --- |
| Humanoid FBX | 选择的动画片段关联可用 Avatar 时，新建编舞会从源骨架采集水平走位 | 确认起始偏移、方向、髋部与地面 |
| 修过的 Humanoid `.anim` | 选新片段，拖入原始 FBX 到「参考模型」，点「从源模型采集走位」 | 用导出时的骨架。复查变化窗口内外和另一名演员 |
| Generic 或普通属性曲线 | 非 Legacy 片段，按原有层级和路径采样 | 目标层级需匹配，无通用跨骨架重定向 |
| VMD | 每份素材填写动作 VMD、配套参考 PMX、实际帧率，可选表情 VMD | 绑定模型时生成独立适配。换 PMX 时要重新适配 |

同一份动作素材只选一种来源。已生成的 VMD 适配可在同一参考 PMX 下更换动作。独立 VMD 适配使用 `HoVmdActor`，不能同时交给旧序列。原有 `HoVmdSequencePlayer` 场景可以保持原样。

### 走位和身体比例

- 所有人共用编舞空间。单位为米，Y 向上，水平走位为髋骨 X、Z，**保留每个人的首帧坐标**。一段动作已包含绝对走位时，不要再给槽位加一次起点。原地舞步可以在各自槽上排开。
- 模型按自身比例求出姿态，随后只对齐髋部水平坐标。身高、跳跃和上下起伏留给角色。VMD 直接取参考骨架的解算结果。采集原生走位时只复制骨架和 Avatar，不运行源角色上的脚本。
- 替换引用后需要重新采集或清除旧走位。同一 FBX 在外部改写后请手动重采。没有参考轨的原生动画沿用片段自身位移，换身高可能改变队形。
- 多人共用舞台的平移、朝向和统一缩放。缩放整个编舞组会连人一起缩放。只想移动单个舞者时请调整槽位。鞋底接触、抬脚、相互碰撞、道具握持和服装模拟都需要另行检查。
- 确保每个角色只有一个动作写入者。不要让另一个 Timeline、序列、控制器或自动 IK 同时改同一副骨骼。原片若已烘焙脚步，请勿重复求解。角色根需要留在组内，独立槽位不能互为父子。

## 脚本控制

运行时程序集为 `HoUnityTools.Runtime`。在编辑器里组装模型的接口另需 `HoUnityTools.Editor`。以下方法只更新姿态，不打开相机、改灯或播放音乐。

```csharp
using Hollow.HoUnityTools.Choreography;
using UnityEngine;

public static class Rehearsal
{
    // 现有模型必须是组内独立实例。槽名由编舞提供。
    public static void Prepare(HoMotionPlayer group, Transform stage,
        Animator solo, Animator partner)
    {
        group.externallyDriven = true;
        group.Mount(stage);
        group.Bind("主唱", solo);
        group.Bind("搭档", partner);
        group.Validate();
        group.Seek(0);
    }

    public static Transform Sample(HoMotionPlayer group, long outputFrame)
    {
        group.SetExternalFrame(outputFrame, 60000, 1001);
        return group.Bone("主唱", HumanBodyBones.Head);
    }
}
```

| 目的 | 调用与边界 |
| --- | --- |
| 通过编辑器工具生成 | `HoMotionBuilder.SyncSlots(player)` 后按槽调用 `HoMotionBuilder.Cast(player, slot, prefab)`。命名空间为 `Hollow.HoUnityTools.Editor.Choreography` |
| 由动作工具提供走位 | 调用 `HoMotionBuilder.CapturePath(motion, sourceAnimator)`，或向 `motion.SetPath(samples, fps)` 传入包含起点和末帧的等间隔 XZ 米制坐标 |
| 运行时改绑 | `Bind(slot, actor, vmd)` 只换一个演员。VMD 需传已配置好的独立适配。新演员采样成功后再释放旧对象。模型的创建、显隐和销毁由调用方负责 |
| 实时排练 | 自动播放或 `Play()`，按游戏时间推进。`Pause()` 保留姿态，`Stop()` 归还绑定并还原开始时记录的局部姿态和形态键 |
| 导演、录制或手动取样 | 选择外部时钟，通过 `Evaluate(seconds)`、`Evaluate(HoPlaybackTime)` 或 `SetExternalFrame` 同步采样。倒跳、开始新一轮或明确定位使用 `Seek(seconds)`。第 0 帧是正片起点 |
| 演员完成后读取 | `Sampled` 每次求值完成后触发一次。可读 `SampledTime`、`Find(slot).actor` 和 `Bone(slot, bone)`。缺少可选骨骼时返回空，不能默认借用另一名演员 |
| 结束与清理 | 编辑器批处理在 `finally` 调用 `Stop()`。切换整份编舞、调整素材或更换来源格式前先停止。外部时钟继续拥有音乐、切镜及物理预热策略 |

组时长以最长动作为准，按源帧率包含最后一个采样点。短轨抵达末姿后保持，即使素材勾选了 Loop Time 也由整组统一循环。角色位置确定后再取跟随目标、调整最终机位、采样灯光。需要画面联动时由相机宿主在最终机位确定后执行一次 [HoCameraPlayback.Submit](playback.md#脚本接入)。
