# HoTools 角色交接与实测

收到 HoTools 技能 `ho-character-handoff` 生成的完整 `model/` 后使用。其他来源的 FBX 按[常规导入](../../../../Documentation~/hofbx.md)处理。这里只测静态绑定和烘焙形态键。无须安装 HoLive，也不改 HoUnityTools 运行时。

## 准备

使用独立的可丢弃工程，核对实际 Unity、HoUnityTools 版本及依赖。示例试验环境是 Unity 6000.3.15f1、HoUnityTools 7623c18 发行版和配套 HoURP。既有项目先查实际包清单。不要把脚本放进生产工程，不要在同一工程开两个编辑器。工程路径、Unity 可执行文件和交接目录使用绝对路径。

- `handoff.json` 清点 FBX、Humanoid、集合、约束、可选衣物修型。检查 `missingFiles`、`omittedByIndex`、`omittedExternalControls` 和 `diagnostics`。HoFBX 自己的清单有时未收录 Humanoid。保留源工程一侧的 `plan.json`、`export-only.json`、复开清单、原始资源和 SHA-256。
- 没有脸部通道就不传 `-hoFace`。有烘焙键时用 [face_pair.py](../scripts/face_pair.py) 生成一组仅用于检查的 Value v1 / IR v2。默认每个键使用同名原始信号。需要其他名称时传 `--map raw.json`，文件是全部计划键到唯一输入名的映射，例如仅检查嘴时可用 `{"jawOpen":"JawOpen"}`。只允许简单标识符。禁止同一网格同一键再由修型覆盖。
- 这个诊断对使用独立的 0 到 1 线性输入，输出乘 100。多个键可同时非零。实时设备需另在 `hoface-studio` 校准中性、灵敏度、组合表情和丢脸恢复。不要把预览产生的最终权重当设备原始值再过同一组曲线。

## 在隔离工程运行

在技能目录执行。`$Project` 为独立工程，`$Model` 指向源端 `model` 目录。`$Work` 为本机私有工作目录，`$Unity` 为编辑器。示例是含脸部通道的装配。

```powershell
$profile = Join-Path $Work 'profile01'
python -B -X utf8 scripts/face_pair.py (Join-Path $Model 'handoff.json') $profile
if ($LASTEXITCODE -ne 0) { throw '诊断输入生成失败' }
$editor = Join-Path $Project 'Assets/Editor'
[System.IO.Directory]::CreateDirectory($editor) | Out-Null
$template = Join-Path $editor 'HoCharacterProbe.cs'
if (!(Test-Path -LiteralPath $template)) {
    Copy-Item -LiteralPath scripts/HoCharacterProbe.cs.txt -Destination $template
} elseif ((Get-FileHash -LiteralPath $template).Hash -ne (Get-FileHash -LiteralPath scripts/HoCharacterProbe.cs.txt).Hash) {
    throw '工程已有不同脚本，请另用干净的试验工程'
}
$run = 'Review01'
$log = Join-Path $Work ($run+'.log')
if (Test-Path -LiteralPath $log) { throw '换一个试验名' }
$cmd = "-batchmode -nographics -quit -projectPath `"$Project`" -logFile `"$log`" -executeMethod HoCharacterProbe.Run -hoRun $run -hoModel `"$Model`" -hoFace `"$profile`""
$job = Start-Process -FilePath $Unity -ArgumentList $cmd -WindowStyle Hidden -Wait -PassThru
if ($job.ExitCode -ne 0) { throw "检查 $log" }
Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $Project "Library/HoCharacter-$run.json")
```

对于不带面部检查的版本，省去 profile 生成与 `-hoFace` 参数。脚本 [HoCharacterProbe.cs.txt](../scripts/HoCharacterProbe.cs.txt) 校验哈希，仅复制列明的文件到新的 `Assets/HoCharacterChecks/<run>/`。不会接受已有目标、用户 .meta 或生产预制体。IR 有诊断会停止。只排查其他环节时可显式传 `-hoSkipAux` 并报告辅助骨未验。模板通过现有内部入口 `ApplyHoAuxFromAutomation` 执行与窗口一致的计划，版本变化导致入口丢失应停止核对。

## 加一段 RGBMoCap 观察数据

若已有 HoShader 技能 `ho-live-motion` 的 `motion_rgb.py face` 输出，在生成诊断对时增加 `--rgb review.json --person "Actor 1" --rows 0 90`。切片使用**去掉参考帧后**的行号，0 起算，左闭右开，单次上限 600 行。保留原始帧号和秒数。默认只回放直接观察到的行；指定 `--use-held` 才回放上游沿用值，缺失行总是跳过。缺失的舌头在本测试保持零输入，不计为有效观测。没有测实机丢包过渡。`routes.json` 含局部信号，应存放在私有目录，不随技能分发。

## 如何验收和回退

眼部可用[眨眼几何对照](blink.md)比较各版本。只要有独立的虹膜网格、双眼骨和诊断眨眼键，就能实测单眼满幅残留、对侧联动以及复位，不需要启动游戏视图。

若 `unlistedDrivers` 大于零，先查 `handoff.json` 的 `unlistedCorrectives`。探针在刚复开的独立实例上逐个摆到已登记的修型控制姿态，实读目标权重，再在相同姿态下暂时将这一键归零，比较两次蒙皮的最大顶点差量并复原。`controls` 记录每个目标，`unlistedAnimated` 记录未登记的键中有多少在这些采样点变化。原始工程的驱动可能在导出前就脱离规则范围，交接时要逐项复核。不要把相同驱动名称当作自动修复许可。

在一次试验里，外衣和带子的 60 个目标均正常，袖子的 30 个控制点在 Blender 有响应，Unity 未收到。仅在受控副本将袖子加入两条上臂规则后，30 个键都收到目标权重，其中 23 个有超过 0.001 mm 的形变。其余 7 个键有数值、没有显著几何作用。该检查在服装物理之前完成，需另据实际换装和布料开关复查。

1. 核对退出码、`completed`、`avatar`、`reloaded` 和 `handoffSha256`，检查每个实际骨骼名、T-Pose 数量、集合归属、装配的组件、辅助骨计划与修型写入目标。源约束条数与导入器合并后的返回值分别记录。不能通过数量推断每种姿态的形变等价。
2. 每个计划网格必须有明确的键名。检查实际原始帧输入、每个键为零、半幅、满幅和其余键未被连带写入，复查 `noMotion`、`maxHalfMm`、`maxFullMm`、`changedMeshes` 和 `weightsRestored`。`noMotion` 表示满幅时所有指定网格最大位移均不超过 0.001 mm。键名完整不代表形态可见。`weightsRestored` 只在有脸部测试时解读。
3. 同一输入跑基线和候选，再比较同一技术条件下的位移和其他键坐标。示例中 11 个网格 × 52 个键，单键缩放后其余 51 个通道的半幅与满幅峰值未变。组合表情、角度、最终衣装、实际动作与灯光需另行检查。不要用诊断预制体直接上台。
4. 回退时恢复之前使用的模型、预制体和设备配置的整组引用。新旧版的侧车文件与 .meta 不互换。失败时保留日志，使用新试验名重跑。

## 只改一个键或一件服装

补登记衣物的比较通过后，如果原本相接的两件衣物有同名控制点，可再测[修型对实际接缝的影响](seams.md)。先在无布料状态核对每个姿态，之后独立试验物理。

使用 [compare_variants.py](../scripts/compare_variants.py) 对照两份从同一原件制作、采用同一版脚本与测试输入的完整归档。`$Base`、`$Candidate` 都指向含 `Character.blend`、`inventory.json`、`plan.json`、`reopened.json`、`export-only.json` 和 `model/` 的目录。`$Before` 和 `$After` 是各自 Unity 复开后的报告。所有参数使用本机实际值。要求新版报告含 `controls`，不要根据旧报告猜测缺失测量。

```powershell
python -B -X utf8 scripts/compare_variants.py $Base $Before $Candidate $After --gain Head jawOpen --out gain-diff.json
```

若试验是补登记某件已有完整驱动的衣服，另取一对基线和候选版本。

```powershell
python -B -X utf8 scripts/compare_variants.py $Base $Before $Candidate $After --register Sleeve --out sleeve-diff.json
```

- 第一种只允许一个网格上的一个键改变增益，复核差量峰值及其他键、骨架、网格、衣物修型和其余通道的实测记录。目标的总峰值也可能由另一个网格决定。第二种只允许同一衣物的既有驱动从未登记变为登记，核对骨名与控制点、已有目标不变和新增目标的逐项顶点位移。
- 两种都要保留源 SHA-256、相同的初始盘点、计划、导出文件和报告。脚本比较记录字段与诊断结果，校验已列文件的哈希，不能代替逐顶点姿态比对、驱动时序、正式材质和演出验收。`pendingDrivers` 要单独报告。返回码非零时先找额外差异，用新试验名分别重做。不能把旧报告混进新目录。
- 每项改动使用各自的基线，先单项验证，再在组合候选中重跑回读。若不采纳就保留原引用，归档本次计划、报告与结论即可，无需回写原工程。
