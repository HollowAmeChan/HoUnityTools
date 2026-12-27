---
name: ho-unity-delivery
description: 配置或排查 HoUnityTools 快速渲染、相机录制和 Warudo FastBuild 交付，区分取景错误、写帧错误、组件漏打包与宿主输入问题。
---

# 交付检查

## 画面交付

查[采集手册](../../../Documentation~/capture.md)及[驱动代码](../../../Runtime/QuickCapture/HoQuickCaptureDriver.cs)。记录来源、相机、帧率、预热、实际输出尺寸、格式和帧数。透明背景选指定相机与带 Alpha 的图像。要合成完整 UI 则核对 Game 视图。采集前确认播放倍率与写入相机的组件。

判断录制问题时用少量帧区分相机输出、读回和编码。按图像实际 Alpha、帧计数和容器尺寸验收。VMD 序列中的 BGM 播放与视频编码分开，当前 MP4 只写画面。

[切镜与时间表](../../../Documentation~/playback.md)按最终输出相机检查。核对预热、逐角色动作与表情、灯光、导演覆盖和切镜重置次数。用两处短曝光变化对照解码帧，确认首尾和硬切帧没有偏移。按[录制时钟](../../../Documentation~/capture.md#外部逐帧驱动)接管和释放调速，交付时说明面板手动解锁与恢复方法。

## Warudo 交付

按[构建手册](../../../Documentation~/warudo.md)区分角色 Prefab 和其他 Mod 目录。诊断现有产物先读当前构建日志、工作区路径与 `last-verification.txt`。需要核对判定逻辑时参照[复核器](../../../Editor/FastBuildWarudoMod/HoFastBuildWarudoArtifactVerifier.cs)。

- 没有程序集先对照脚本进入的 `.csproj`、UMod `Build.log` 和编译结果。程序集存在但挂载缺失时比较临时角色副本与预期组件。
- 角色无响应时检查装配后的骨架引用、Value / IR、目标网格、目录落点与外部输入蓝图。排除只供编辑器接收的原始输入组件。
- 构建会写入输出目录并临时调整工作区。执行前核对当前任务的目标 Profile 与已有产物。异常中断保留状态记录，检查 `modAssetPath` 是否恢复。

将“文件生成”“组件复核”“宿主运行”分别报告。对读不到的记录保留待确认状态。
