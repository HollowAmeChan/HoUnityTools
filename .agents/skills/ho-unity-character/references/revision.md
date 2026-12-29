# 把角色新版带回现有演出

用户说“把这版嘴型换上，舞台里调过的眼睛和挂件都留着”时，先查演出实际使用的角色。记录工程、场景、演员槽、角色根、实际预制体和要动的那一个部位。换演员或动作片段走[编舞](../../../../Documentation~/choreography.md)。源端导出和导入诊断走[分版回读](handoff.md)。

| 用户说法 | 先取证 | 副本操作 |
| --- | --- | --- |
| 只换这一个嘴型 | 网格路径、准确键名、旧版与当前的增量、脸部驱动 | `--key jawOpen`。复制当前网格，只取新键的所有帧 |
| 整张脸换新版，发型和挂件留着 | 明确脸包含哪些网格。逐个比较蒙皮、键序和本地修改 | `--mesh` 一次只绑定一个完整网格，保留现有骨骼和材质槽 |
| 同名材质只改瞳孔，眉毛别变 | 目标渲染器路径、从 0 起的槽号、其他引用者、运行时改写 | `--slot 0` 只换该槽的引用，不改共享材质的参数 |
| 查重导会影响哪里 | 找源版、当前工程、场景实例和运行时证据 | 做只读比较，交代未知项。没有换版指令就到此为止 |

使用 Python 3.10 以上标准库。在技能目录执行下列 PowerShell 示例。变量传绝对路径，资产使用工程内的 `Assets/...` 路径。报告、模型、镜头和来源记录留在本地私有工作目录。每次用新文件名和新试验编号。

## 先查已有工程

`$Current` 是演出工程，`$Incoming` 是提供新版的角色库，`$Work` 是已存在的外部目录。`$Actor`、`$Donor` 和 `$Scene` 是各自工程内的路径。可先用 `list` 寻找预制体，它只列文件。检查场景实际绑定及开播时生成的对象，避免按名字猜。

```powershell
function Invoke-CharacterAudit {
    python -B -X utf8 scripts/character_revision.py @args
    if ($LASTEXITCODE -ne 0) { throw '角色核对失败，检查上一条输出' }
}
Invoke-CharacterAudit list $Current --scope Assets --out "$Work/prefabs.json"
Invoke-CharacterAudit scan $Current --prefab $Actor --scene $Scene --out "$Work/current.json"
Invoke-CharacterAudit scan $Incoming --prefab $Donor --out "$Work/incoming.json"
Invoke-CharacterAudit compare --incoming "$Work/incoming.json" --current "$Work/current.json" --out "$Work/diff.json"
```

- [只读脚本](../scripts/character_revision.py)检查预制体所在目录及其子目录。可重复 `--search Assets/额外目录` 扩大 GUID 检索，也可重复 `--scene`。记录 FBX、导入设置、相关 HoFBX 文件、脚本与控制器引用、材质、贴图引用和能解析的实例覆盖。脚本引用是排查线索，不能证明谁最后写入。扫描结束会复查已记录的文件。遇到写入中的版本先停止，等导出或保存完成再采样。文件哈希不等价于语义差异。
- 两工程中的预制体需有相同 GUID。直接槽按预制体、组件本地编号和槽号匹配。嵌套覆盖再看源对象标识。源模型内容或导入器变化时复核对象身份。材质同名不代表同一份资产。同一 GUID 的材质或贴图也可能已改内容。检查 `explicitSlots`、`differences` 和 `issues`。单边缺少显式覆盖可能是继承，不能据此删除。
- `scenes` 仅统计指定文本场景内直接引用的实例。`byInstance` 按实例编号和字段列出覆盖。若同一场景的文件摘要变化，单独比较对应实例的 `documentSha256`，再回到原始记录核对变化。二进制场景记为 `binaryRequiresUnity`。未直接引用、嵌套、动态生成或解析不完整时到工程副本确认。二进制预制体直接用后面的 `inspect`。
- 有可追溯的共同旧版时，从对应提交或存档另做一份 `scan`，在 `compare` 里增加 `--base "$Work/base.json"`。保留提交号、导出清单与各自原始 SHA-256。不同 GUID 需在 Unity 核对映射，不能靠手改 GUID 配对。新交付只有 FBX 时直接走下节，无须先给源模型做预制体。

| 标记 | 动作 |
| --- | --- |
| `source` | 当前所选项仍与旧版一致，只有源端改了。继续看选择和绑定 |
| `local`、`conflict` | 保留当前项。列出手调内容或双方冲突，不强推 |
| `equal`、`converged` | 两边相同或已合入，跳过 |
| `unknown`、`incomplete`、`checkIdentity` | 缺少共同版、引用未解析或对象身份待核对。补证前只报告差异 |

## 在隔离副本试一项

`$Lab` 是可丢弃的独立工程，`$Unity` 是匹配的编辑器。已实测 Unity 6000.3.15f1。脚本不依赖 HoLive，但工程必须具备角色实际用到的包。保留当前角色和全部必要依赖。旧版和新版分别导入独立目录，确认导入器、骨架、辅助数据和材质重映射。禁止在同一工程复制相同 GUID 的两套资产。不要把两个角色库的目录互相覆盖。

[试换脚本](../scripts/revision_trial.py) 会往副本的 `Assets/Editor` 添加 [观察](../scripts/HoRevisionProbe.cs.txt)、[网格](../scripts/HoRevisionMesh.cs.txt)和[试换](../scripts/HoRevisionTrial.cs.txt)脚本，已有不同内容就停止。使用关闭的副本，先保留原始快照。Unity 导入和角色自身的编辑器回调也会执行。不要在正式工程运行。

```powershell
function Invoke-CharacterTrial {
    python -B -X utf8 scripts/revision_trial.py @args --sandbox $Lab --unity $Unity
    if ($LASTEXITCODE -ne 0) { throw '先看计划与 Unity 日志，勿复用失败试验编号' }
}
Invoke-CharacterTrial inspect --actor $LivePrefab --id Inspect01 --out "$Work/inspect01"
```

从 `inventory.json` 取相对角色根的精确 `path`，根为 `.`。确认渲染器是 `SkinnedMeshRenderer`，键名、槽号和目标唯一。

要把文件里的槽号定位到角色部位，给上面的 `compare` 增加 `--incoming-inventory 新版清单路径` 或 `--current-inventory 演出清单路径`，也可两项一起传。每份清单来自对应版本的 `inspect`。保留该版预制体和来源资源的原文件、GUID 及 meta。两个工程共用 GUID 时分别用各自的副本检查。不要把重新分配了 GUID 的试验副本冒充原始清单。

- `locations` 列出组件来源对应的角色路径、槽号、是否显式指定以及实际读到的材质。无唯一匹配时查 `unresolved`。只有一边提供清单时只能为那一边定位。
- `observedSlots` 对比双方清单能配对的有效引用，范围是至少一边显式记录的槽。它与 `explicitSlots` 可能不同。默认继承的材质也可能参与渲染，需另看运行时脚本。

`$Old`、`$New` 是副本内的两份 FBX 或预制体，`$LivePrefab` 是副本内保留演出修改的预制体。

```powershell
$Job = "$Work/change01.json"
Invoke-CharacterAudit request $Lab --id Change01 --base $Old --incoming $New --current $LivePrefab --renderer $PathInActor --key jawOpen --watch _BaseColor --out $Job
Invoke-CharacterTrial plan --request $Job --out "$Work/plan01"
Get-Content -LiteralPath "$Work/plan01/plan.json" -Raw -Encoding utf8
```

**在此核对计划。** 按请求再看一遍三条路径和目标。核对 `basis`、`incoming`、`current` 的文件、依赖、焦点和网格。`ready` 仅表示这一个选项满足技术条件。真实换版要有共同旧版的依据。不得为了让计划通过临时把当前版填成旧版。若专为对照试验从当前版分支，明确说明 `currentAsBase` 以及结论不能外推的范围。

- 三份网格需有相同的索引、子网格、顶点布局、UV、顶点色、绑定和骨权重。网格与键要求形态键名称和顺序一致。键还要求中性顶点、法线和切线相同，单键各帧不能超出原网格边界。多键组合和动画中的可见性需另测。
- 材质槽要求相同基础表面、槽布局及已解析的同一 Shader。按资产身份和依赖判定整槽，同槽内双方各自改参数也会停下。不要按参数名直接合并，也不要改共享材质。
- `blocked` 有原因时保留计划和日志。改范围、输入、渲染器或观察字段后重做新计划。出错后可能留下不完整候选，缺少复开记录就不交付。

核对无误后把**已审计划**输出的 `planSha256` 放入 `$ReviewedSha`。这里固定的是本次选择、输入和依赖。不要拿新生成的摘要替换旧摘要继续跑。

```powershell
Invoke-CharacterTrial test --request $Job --plan-sha256 $ReviewedSha --out "$Work/test01"
Get-Content -LiteralPath "$Work/test01/receipt.json" -Raw -Encoding utf8
```

脚本启动两个独立 Unity 进程。先创建 `Assets/HoRevisionChecks/<id>/` 下的新预制体变体，核对实际覆盖、挂件层级、组件布局、未选槽与权重，在预览实例上试换后恢复引用。再复开工程从磁盘读回并比对。保存态相互比较，实例态相互比较。`instantiationChanges` 提醒实例化时有额外变化。比对范围见 `watch`。单键生成独立 `Delta.asset`，整网格和材质槽依赖新版资产，三种都依赖当前父预制体。

保留原请求、已审计划、日志、复开记录和 `receipt.json`。可用 `Invoke-CharacterAudit receipt $Lab --request $Job --plan-sha256 $ReviewedSha --out "$Work/recheck01.json"` 再查主要文件及其 meta。完整依赖由 Unity 在复开时核对。清空 Library 后需重跑。`restore` 指向原预制体，正式场景没有被本工具切换。副本试镜结束后恢复原实例、槽位和组件状态，不能把变体 Apply 回父对象。

## 到实际演出验证

1. 记录场景、角色实例和时钟。在工程副本的编辑器脚本里按需调用 `HoRevisionProbe.Capture(actor, "before-lighting", "_BaseColor", "_EnvironmentDiffuse", "_MainLightStrength")`，将返回的 JSON 保存到外部新文件。对同一实例在装配后、灯光或表情脚本执行后、指定帧和回跳后采样。对照不换版的同一流程。跳过不存在的 Shader 字段，禁止把没观察到的值当零。
2. 用 `Invoke-CharacterAudit runtime "$Work/before.json" "$Work/after.json" --out "$Work/runtime01.json"` 对比同一角色、相同观察字段和网格。分开看材质实例、渲染器级与槽级属性块、渲染层、显隐和实际形态键权重。检查新增实例材质、脚本执行顺序与控制器。不能单凭前后数值给某个脚本定责。换网格时分别对两版跑同一段。已核对复开记录后可加 `--mesh-at $PathInActor`，只允许这一处网格引用变化，并把它列入结果。顶点数、键序或其他网格引用不匹配仍然停止。另对照实际驱动和蒙皮。
3. 用中性、半幅、满幅、混合表情及恢复驱动目标，检查实际顶点、未动表情、其余网格和修型。眼部可再做[闭眼遮挡](blink.md)。同镜拍当前版、重复基准、候选和恢复版，固定动作时刻、机位、灯光、预热与历史状态，查看目标区域以及脸外、挂件和其他演员。先确认 Shader 正常、目标可见并有足够的运动信号。同一帧原地更换蒙皮网格时，曾出现顶点已变、图像完全不变的情况。遇到这种矛盾要从磁盘加载独立实例，重新驱动两版并分别渲染，再和蒙皮结果核对。记录重复误差、未测镜头和可能的时间依赖。测试图不能替代正式出片核验。
4. 交付时说明哪一处改变、哪些现场手调保留、冲突和未测项、候选依赖、恢复对象及证据。正式回写另行决定。
