# HoFace 制作、联调与角色驱动

[功能手册](index.md) · [Blender 表情与面捕](https://github.com/HollowAmeChan/HoTools/blob/main/Documentation~/13-工作流/3-HoFace表情与面捕.md) · [HoFaceStudio 源码](https://github.com/HollowAmeChan/HoUnityTools/tree/master/Tools~/HoFaceStudio) · [Warudo](warudo.md)

Blender 提供形态键和命名。Studio 与 Unity 共用 Value / IR 求值核心。两份规则独立于模型 FBX，角色改名或换网格后需要重新核对目标键。

## 规则和组件

| 文件 | 内容与绑定 |
| --- | --- |
| `.hoface.value.json` | `ho-face-value` v1。将原始线名和数值转换为规则参数，支持表达式、曲线和有序修饰符。绑定 `HoVtsParameterReceiver`。 |
| `.hoface.ir.json` | `ho-face-ir` v2。以参数驱动 pose、direct 与 1D / 2D 混合，输出目标键权重。绑定 `HoVtsIrController`。 |

**Unity 入口**　`HoUnityTools → 面捕 → 为选中角色创建 VTS 组件` 创建接收器、IR 控制器和默认关闭的头眼姿态组件，预填带 BlendShape 的 SkinnedMeshRenderer。指定两份规则，检查实际参与输出的网格清单。IR 目标按名称查找，Unity 权重倍率默认 100。

**附加驱动**　LookAt 读取头眼参数。果冻眼可分别处理瞳孔、高光等层的移动、缩放与挤压。若姿态交给外部节点，关闭角色上写同一组骨骼的组件。

## Studio 与内置预设

Windows 桌面程序位于仓库 `Tools~/HoFaceStudio/`。使用 .NET 10 SDK，通过 `Start-HoFaceStudio.cmd` 构建并启动。Unity 的安装包只分发引擎侧组件。打开 Value 时可匹配同名 IR，实时输入、录样回放与临时覆盖可使用同一套观察面板。

| 预设 | 52 个目标如何处理 |
| --- | --- |
| ARKit 52 · 直出 | 将 52 路原值逐一送到对应的标准形态键，不附加眨眼幅度修正。 |
| ARKit 52 · Fixed | `eyeSquintLeft/Right` 和 `noseSneerLeft/Right` 四个输入恒为 0，其余 48 路直通。仍输出全部目标，以便清除旧值。 |

内置预设在 `%LOCALAPPDATA%/HoFaceStudio/Presets` 下生成可编辑的 Value 与 IR 文件对。未修改的文件对可以复用，已编辑或缺失一半的副本会保留，重新选择会使用新的编号。预设不会替模型创建缺失的形态键。

## 数据通道

| 方向 | 默认通道与行为 |
| --- | --- |
| VTS iPhone → Studio | 手机端口 `21412`，本地接收端口 `21413`。用实时监看或录样确认原始线名和数值范围。 |
| Studio → Blender | `hoface.preview` v2，UDP `21414`。Studio 计算最终权重，Blender 负责显示。 |
| Studio → Unity 编辑器 | `hoface.raw` v1，默认本机 UDP `21415`。Play 模式下的 `HoFaceStudioRawInput` 将原始参数送给角色接收器。 |
| Warudo → 角色 | 蓝图负责输入和标定，角色运行组件持有规则并求值。编辑器的原始转发桥不随 Mod 运行。 |

Studio 的权重预览与原始转发互斥。排查跨端差异时，固定同一段录样，依次比较原始字段、Value 输出、IR 最终权重、Unity 网格实际键名和倍率。Blender 端对标准键的大小写兼容及滑块限制也可能造成差异。

[接收器](../Runtime/FaceTracking/HoVtsParameterReceiver.cs) · [IR 控制器](../Runtime/FaceTracking/HoVtsIrController.cs) · [编辑器原始输入](../Runtime/FaceTracking/HoFaceStudioRawInput.cs) · [AI 联调接口](https://github.com/HollowAmeChan/HoUnityTools/blob/master/.agents/skills/hoface-studio/SKILL.md)
