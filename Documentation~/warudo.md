# Warudo FastBuild

[功能手册](index.md) · [角色装配](rig.md) · [面捕与运行组件](hoface.md) · [故障定位](diagnostics.md)

**入口**　`HoUnityTools → FastBuildWarudoMod`，或对 Prefab 使用 `Assets → HoUnityTools → FastBuildWarudoMod`。需要 Warudo SDK、UMod ExportSettings 与可编译的 Unity 工程。角色必须先完成 Warudo 的角色配置。FastBuild 不生成输入蓝图或代替 Setup Character。

## 两种构建来源

| 类型 | 构建对象与输出 |
| --- | --- |
| 角色 | 复制源 Prefab 到临时工作区，执行服装骨架装配，整理脚本依赖并重新绑定，再交给 UMod。产物由 `Characters` 加载。 |
| 其他 Mod | 从指定资产目录构建，道具、粒子、环境、角色动画和插件分别对应 `Props`、`Particles`、`Environments`、`CharacterAnimations` 和 `Plugins`。先排除与交付无关的脚本、素材和测试数据。 |

工作区对应 UMod Export Profile，决定 Mod 的名称、资产目录和导出目标。文件扩展名都为 `.warudo`，实际加载器还取决于放置目录。不要仅凭文件名判断 Mod 类型。

## 脚本与角色

- **脚本是否参与构建**　UMod 依赖 Unity 生成的 `.csproj`。确认工作区脚本被工程收录且不存在编译错误。域重载后若导出目录未恢复，保留状态文件和临时目录，先检查 ExportSettings 的 `modAssetPath`。
- **骨架是否已装配**　检查生成副本中的 SkinnedMeshRenderer 骨骼引用、HoAux 的绑定与目标层级。直接合并后，只有服装显示开关并不意味着物理骨链也会停用。
- **表情是否能运行**　角色接收器、IR 控制器、规则文本和目标网格必须一起到达角色。`HoFaceStudioRawInput` 只在 Unity 编辑器生效。Warudo 中另查蓝图的输入、标定和姿态节点。

## 产物复核

对角色任务，FastBuild 会把提交给 UMod 的临时角色与产物内的程序集、组件挂载对照。完整报告写到 `Library/HoFastBuildWarudoMod/last-verification.txt`。用同一次构建的 UMod `Build.log` 核对进入编译的脚本。

| 现象 | 下一项证据 |
| --- | --- |
| 缺少程序集 | 检查脚本收集、工程收录和 UMod 编译日志。 |
| 有程序集但组件缺失 | 比较临时角色上的类型、序列化引用、挂载节点和产物对应项。 |
| 复核不完整或待确认 | 读取容器、程序集或共享资产的证据不足。保留报告并在 Warudo 中实际载入。 |
| 组件挂载已确认但角色无响应 | 检查落点目录、角色初始化、蓝图参数和目标资产。产物结构检查不能证明宿主中的运行效果。 |

[角色构建](../Editor/FastBuildWarudoMod/HoFastBuildWarudoModWindow.cs) · [目录构建](../Editor/FastBuildWarudoMod/HoFastBuildWarudoModWindow.OtherMod.cs) · [产物检查](../Editor/FastBuildWarudoMod/HoFastBuildWarudoArtifactVerifier.cs)
