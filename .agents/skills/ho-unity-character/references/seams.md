# 拆分服装后，袖子和衣身会不会分开

先看[交接与单项对照](handoff.md)。用 `compare_variants.py --register` 验证过只补登记一件衣服，才做本检查。只读复开两件试验预制体。原始角色、生产装配、布料和原动作为独立步骤。需要进入服装物理时再用 `ho-magica-cloth` 重做运动与碰撞对照。

## 能回答什么

对照的是**原本接在一起的两圈开放边界**。一件是新增登记的部件，另一件是原来就响应同名控制姿态的衣物。可附加一个保持不变的观察网格。所有名称来自实际导入清单。两版必须同拓扑、同静止状态、同输入、同源姿态，不能拿两个不同版本的衣服做配准。

例如原工程在拆分袖子时，新衣物保留了驱动，但旧的影响列表只写入衣身和带子。先检查修型，没有相应姿态响应时再看是否缺登记。用户可能希望袖子独立，不能单凭发现未登记就修改原有集合。

## 命令

沿用 [Unity 诊断工程](handoff.md) 的 `$Unity`、`$Project`、`$Work`。`$before` 和 `$after` 为已验证的一对编号，`$diff` 为本次补登记差异 JSON 的绝对路径。示例改为实际名称。Python 需要 NumPy 和 SciPy。

```powershell
$id = 'Seam01'
$before = 'Base01'
$after = 'Candidate01'
$mate = 'Jacket'
$observer = 'Strap'
$diff = Join-Path $Work 'sleeve-diff.json'
$target = Join-Path $Project 'Assets/Editor/HoSeamProbe.cs'
if (!(Test-Path -LiteralPath $target)) {
    Copy-Item -LiteralPath scripts/HoSeamProbe.cs.txt -Destination $target
} elseif ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath scripts/HoSeamProbe.cs.txt).Hash) {
    throw '已有不同测试脚本，使用独立试验工程'
}
$log = Join-Path $Work ($id+'.log')
if (Test-Path -LiteralPath $log) { throw '换一个试验名' }
$flags = "-hoSeamDiff `"$diff`" -hoSeamId $id -hoBefore $before -hoAfter $after -hoSeamMate `"$mate`""
if ($observer) { $flags += " -hoSeamCheck `"$observer`"" }
$cmd = "-batchmode -nographics -quit -projectPath `"$Project`" -logFile `"$log`" -executeMethod HoSeamProbe.Run $flags"
$job = Start-Process -FilePath $Unity -ArgumentList $cmd -WindowStyle Hidden -Wait -PassThru
if ($job.ExitCode -ne 0) { throw "检查 $log" }
$samples = Join-Path $Project ("Library/HoSeam-"+$id)
python -B -X utf8 scripts/seam_metrics.py $samples $diff --out (Join-Path $Work ($id+'.json'))
if ($LASTEXITCODE -ne 0) { throw '检查姿态、网格或边界匹配' }
```

1. [HoSeamProbe.cs.txt](../scripts/HoSeamProbe.cs.txt) 只接收完成的服装对照与同一对试验预制体。以原本已登记的网格为参考，找到对应骨上同名控制点。按参考姿态摆骨，计算辅助骨与修型，采集所有激活键作用下的实际网格。首尾记录复位。核对原预制体文件哈希。
2. [seam_metrics.py](../scripts/seam_metrics.py) 按索引和三角形验证几何。FBX 因 UV 或法线拆开的同坐标点，只有在两版所有姿态下仍同步时才合并。仅在静止姿态按双向唯一邻点配对，默认容差 0.001 mm。两侧都须为边界边，并由匹配边构成闭环。核对 `loopSizes`、`matchedIndices` 与实际接缝位置。报告只包含匹配的闭环，不能证明模型所有开放边都已连接。
3. 记录每个姿态、每个匹配点在三维空间的距离。看 P95、最大值与超过 1 mm 的点次，报告未登记前后差值。`directEffectMm` 是单独关掉该键的峰值。`before` 与 `after` 则比较整套修型后的接缝。原本启用的参考衣物和旁观网格也要逐点相同，误差上限 0.001 mm。目标和邻件都动、姿态不一致、边界含糊或有意留缝时，不要靠放大容差解决。
4. 将差异、Unity 报告、`samples.json`、两个私有网格文件与统计归档到 `Library` 外。动作、换装、另一件的驱动、布料接管时序和碰撞另验，不以静态接缝数值判定成片。

## 一次真实袖子试验

同一人物的两版实际蒙皮，各 30 个单臂姿态。静止时匹配两个 28 点闭环，共 1,680 个点次。接缝距离 P95 从 4.199 mm 降至 0.00012 mm，峰值从 15.287 mm 降至 0.00027 mm。超过 1 mm 的点次从 226 降至 0。另两件衣物的顶点均未变化。原先单测 30 个目标时仅 23 个有大于 0.001 mm 的几何影响。即使某个单键没有直接位移，在它的控制姿态上，相邻键混合仍可显著改变接缝。不能据此删键或自动镜像。
