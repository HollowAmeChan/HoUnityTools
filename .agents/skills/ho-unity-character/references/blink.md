# 眨眼能否真正盖住虹膜

先完成[角色导入和形态键回读](handoff.md)。再使用 [HoBlinkProbe.cs.txt](../scripts/HoBlinkProbe.cs.txt) 复开该试验的预制件。只接收隔离工程里的诊断配对，不接管实时设备、生产资产或场景。需要 Humanoid 的头和双眼、站直的静态姿势、分离的虹膜或瞳孔网格以及名为 `eyeBlinkLeft`、`eyeBlinkRight` 的已烘焙键。共用眼部图集、靠材质裁剪闭眼或单一整脸网格，改用正式材质的同机位出图。

## 选择实际网格

在私有目录写一份 JSON。`runs` 是成功回读的试验名，各版需能用相同的分组。`skin` 放遮挡虹膜的脸和眼睑，`lashes` 放睫毛等遮挡物，不需要时提供空数组。`iris` 只选要统计的独立眼部几何，不能带上眼白、发光片、泪花等无关表面。一件物体只进一组。`leftRaw` 和 `rightRaw` 来自该版本 `routes.json` 的原始输入标识。左右按演员自身判断。

```json
{
  "runs": ["Baseline", "Candidate"],
  "skin": ["Head"],
  "lashes": ["UpperLash", "LowerLash"],
  "iris": ["Iris"],
  "leftRaw": "eyeBlinkLeft",
  "rightRaw": "eyeBlinkRight"
}
```

## 从技能目录运行

沿用角色导入时的 `$Project`、`$Work`、`$Unity`。确认无其他 Unity 正在占用该项目。设置 `$config` 为上述 JSON 的绝对路径。

```powershell
$id = 'Blink01'
$target = Join-Path $Project 'Assets/Editor/HoBlinkProbe.cs'
if (!(Test-Path -LiteralPath $target)) {
    Copy-Item -LiteralPath scripts/HoBlinkProbe.cs.txt -Destination $target
} elseif ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath scripts/HoBlinkProbe.cs.txt).Hash) {
    throw '已有不同测试脚本，使用独立试验工程'
}
$log = Join-Path $Work ($id+'.log')
if (Test-Path -LiteralPath $log) { throw '换一个试验名' }
$cmd = "-batchmode -nographics -quit -projectPath `"$Project`" -logFile `"$log`" -executeMethod HoBlinkProbe.Run -hoBlink `"$config`" -hoBlinkId $id"
$job = Start-Process -FilePath $Unity -ArgumentList $cmd -WindowStyle Hidden -Wait -PassThru
if ($job.ExitCode -ne 0) { throw "检查 $log" }
Get-Content -LiteralPath (Join-Path $Project "Library/HoBlink-$id/report.json") -Encoding UTF8 -Raw
```

- 每组输出 7 张正面几何分色图，依次为中性、左半、左满、右半、右满、双满、复位。按眼距固定构图，演员左眼在画面右侧。蓝色为虹膜组，深色为睫毛组。逐个检查最初两眼是否可见、闭合时是否露出、对侧是否被带动。双眼全闭另看第 6 张。
- `leftVisibleFractionAtFull` 和 `rightVisibleFractionAtFull` 是单眼满幅相对中性的可见像素比例。`oppositeEyeMaxPixelChange` 为四个单眼姿态下另一侧可见像素数量的最大绝对变化。`noReopening` 只检查这三档可见面积是否单调。`restored` 检查释放后的权重，复位后的分色图也须与初始一致。检查程序运行成功只表示取到了报告。不要为所有造型套用统一比例阈值。
- 一个实测反例中，两版 blink 最大位移同为 35.62 mm。只搬入同拓扑的八个部件时，主脸没有同步，左眼从中性 12,871 像素变为半幅 8,650、满幅 10,443。完整十一网格版本的左眼为 12,871、5,485、0，右眼保持 12,846。两眼满幅均为零。优先找主脸缺失、相对基型、材质遮挡，再判断是否调高增益。
- 这是 768 × 288 正交投影，双面、按深度保留最近的三角形。测量只涉及列明的网格。透明、瞳孔贴图、镜片、前发、遮罩、渲染队列和相机透视均需在真实画面单独复核。回退直接选择原诊断分版，不用把本次权重写回。
