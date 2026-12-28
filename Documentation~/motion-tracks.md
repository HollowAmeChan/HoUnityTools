# 脚本剪辑与局部动作

[编舞与选角](choreography.md) · [动作来源](motion.md) · [外部逐帧录制](capture.md#外部逐帧驱动)

每名演员有一条全身主轨，可以再叠多条局部旋转轨。片段保留源动画引用。换舞台、换人和跳到任意帧沿用同一个 `HoMotionPlayer`。临时脚本负责选歌、排段和选角，播放器接收已经确定的时间和素材。无需 Timeline、Animator Controller 或 HoLive。

## 在现有编舞上试一个版本

以下脚本复制一份单动作编舞，只改指定演员。主轨在第 17 秒开始用一秒换到第二段。第 6 秒换右手动作，手指全换，手腕保留原动作的 35%。第 16 秒把修过的点头以 70% 强度加到当时正在播放的舞步上。

准备两个 Humanoid 动作素材。第一段至少 18 秒，第二段从源片第 2 秒开始取。两段同时具有采集走位，或同时使用动画自身位移。再准备两秒的手势、同一起点且至少 2.7 秒的点头修前片 A 和修后片 B。局部层可直接用独立 `.anim` 或 FBX 中的 AnimationClip。

```csharp
using Hollow.HoUnityTools.Choreography;
using UnityEngine;

public static class DanceVariant
{
    public static HoChoreography Build(HoChoreography source, string slot,
        HoMotionClip next, AnimationClip gesture, AnimationClip a, AnimationClip b)
    {
        var result = Object.Instantiate(source);
        var part = result.Find(slot);
        var first = part.motion;
        part.Cut(first, at: 0, to: 18);
        part.Cut(next, at: 17, from: 2, speed: 1.25, matchXZ: first.HasPath);

        var hand = part.Layer("右手", HoMotionMask.RightWrist | HoMotionMask.RightFingers);
        hand.SetWeight(HumanBodyBones.RightHand, .65f);
        hand.Add(gesture, at: 6, to: 2, fadeIn: .2, fadeOut: .2);

        var accent = part.Layer("点头", HoMotionMask.Head, HoMotionBlend.Additive);
        accent.Add(b, at: 16, to: 2.7).RelativeTo(a);
        accent.strength = .7f;
        result.Validate();
        return result;
    }
}
```

把副本交给原来的播放器。保留原有槽名和动画类型时可以沿用选角。

```csharp
player.Stop();
player.externallyDriven = true;
player.choreography = variant;
player.Validate();
player.SetExternalFrame(520, 30);
var head = player.Bone(slot, HumanBodyBones.Head);
```

- 同帧比较两版时，改副本的 `part.layers[i].muted` 或层、片段的 `strength`，再采样一次。静音层仍参与验证和总时长计算。改剪辑、素材、遮罩、参考或层顺序前先 `Stop()`。多组播放器共享资产时改动也会共享。
- 一次性取样在 `finally` 里 `Stop()`，再恢复原编舞和时钟。保存副本可用 `AssetDatabase.CreateAsset(variant, AssetDatabase.GenerateUniqueAssetPath("Assets/DanceVariant.asset"))` 和 `AssetDatabase.SaveAssets()`。先把新建的动作素材保存为资产。别覆盖输入片段。
- 从零组装时用 `ScriptableObject.CreateInstance<HoChoreography>()` 和 `dance.Add(slot)`。只播一段也可直接 `dance.Add(slot, motion)`。全身素材是 `HoMotionClip`，给它的 `clip` 指定原生片段，需要跨角色保留队形时再[采集走位](choreography.md#走位和身体比例)。

## 时间与走位

| 参数 | 约定 |
| --- | --- |
| `Cut(take, at, from, to, speed, matchXZ)` | 添加全身片段。第一段加入后，主轨优先于原 `motion`。清空 `sequence` 可恢复原单动作 |
| `Layer(name, mask, blend).Add(clip, at, from, to, speed, fadeIn, fadeOut)` | 新增局部轨和片段。继续向同一条轨加片段请保留 `Layer` 返回值。层名仅作备注 |
| `at`、`from`、`to` | 单位均为秒。演出从 `at` 开始读源片 `[from, to)`。原记录 30 fps 的第 439 至 589 帧含两端，放置点为 `439d / 30`。从完整源片取 `[439d / 30, 590d / 30)`，从已截好的片段取 `[0, 151d / 30)` |
| `speed`、`End` | 速度为正，结束时间为 `at + (SourceEnd - from) / speed`。省略 `to` 时计入最后一帧的展示时间。最后一个源采样点保持到段尾。整组时长取所有槽与层的最晚结束时间 |
| 接点与空档 | 同轨按开始与结束时间递增添加。相接时直接切，重叠时在交集内平滑过渡。嵌套和三段同时重叠会报错。主轨首段前保持首姿，空档与末尾保持前段末姿。局部层在窗口外无影响 |
| 走位 | 默认保留共用舞台坐标。两段都有采集走位时，`matchXZ: true` 在添加时按前段在接点的髋部 XZ 计算后段的常量平移，保存到 `offsetXZ`。改入点后重新算。未采集走位时直接混合动画自身位移。接朝向、支撑脚和手部接触留给素材制作或场次校正 |

## 局部层

按添加顺序从下往上算。上一层的结果是下一层的输入。重叠片段在本层内先按平滑权重交叉混合，再结合淡入淡出、片段强度、层强度和关节权重。强度范围为 0 至 1。淡入淡出按演出秒数计，两段淡化时长之和不能超过本片段时长。原片已经做好修补的进出权重时，沿用默认零淡化。

| 需求 | 写法 |
| --- | --- |
| 换成已有手势 | 默认 `HoMotionBlend.Override`，指定骨骼向目标片段的局部旋转混合 |
| 只取修前与修后的变化 | `HoMotionBlend.Additive`，`layer.Add(b, at).RelativeTo(a)`。A 与 B 在相同的源秒数取样，裁剪与变速同时生效。将 `Inverse(A) * B` 右乘到下层局部旋转。底片已经是 B 时不要再加一次 |
| 相对静姿叠加 | `layer.Add(clip, at).RelativeTo(0)` 以本片首姿为参考，或 `.RelativeTo(.5, other)` 固定取另一片第 0.5 秒。参考时间同样使用源秒数 |
| Humanoid | `Torso` 取脊柱和胸，`Head` 取颈和头，`LeftArm`、`RightArm` 取肩到前臂。手腕和手指分开，另有双侧组合与 `UpperBody`。可用 `SetWeight(HumanBodyBones.RightHand, .5f)` 单独加入或改权重，0 可排除。根、髋、腿、眼球、下颌不在局部范围内 |
| Generic | 同一槽使用相同路径与静置轴的 Generic 片段，`part.Layer("腕")` 后用 `SetWeight("Rig/Arm/Hand", 1)` 指定相对 Animator 的精确路径，每条只影响该关节。使用匹配的 Generic 骨架，自行排除骨盆和腿。直接把骨骼曲线交给 Humanoid Avatar 可能无法驱动人形骨骼 |

同一个槽内的主轨、局部轨和参考片段需要同类原生动画。不同槽仍能分别播放校准 VMD 和原生编排。VMD 快速预览沿用[原流程](motion.md)，先离线转成可用的原生动画再参与剪辑。

## 交付前检查

1. 核对 `result.Validate()` 和 `player.Validate()`。前者检查区间、来源和引用，后者还检查演员、Avatar、具体关节和路径。可选人形骨骼按实际映射取，显式指定的正权重骨骼缺失时报错。
2. 顺播并记录入点前一帧、首帧、重叠中点、末帧与下一帧，打乱顺序再取一遍。比较关节局部旋转、髋部和脚的世界位置、其他演员。修改肩部会带动末端，不能把末端位置变化直接当作越界写入。
3. 静音局部层对照原舞，换人后检查接触与朝向。动作完成后通过 `Sampled` 让相机、灯光和录制读取最终姿态。音乐与物理预热继续由外部时钟管理。
