# 安装、版本与主线配套

[功能手册](index.md) · [安装包](https://github.com/HollowAmeChan/HoUnityTools/releases/latest) · [主线变化](changes.md)

通过 **Package Manager → Install package from tarball** 安装 `com.hollow.hounitytools-日期号.tgz`。旧版菜单写作 Add package from tarball。Unity 中显示的包名是 **Ho Unity Tools**。顶栏 `HoUnityTools → Ho 渲版本信息` 可复制已安装的版本清单。

## 环境与依赖

[package.json](../package.json) 的声明基线是 Unity 2021.3.18f1，声明的内置模块包括动画、音频、JSON 和截屏。当前 [Editor 程序集](../Editor/HoUnityTools.Editor.asmdef) 另有 URP 引用，VMD 序列生成使用 URP 相机 API。只装工具包不会自动补齐渲染依赖。主线 Ho 渲工程按 **Unity 6000.3** 配套，不能仅凭工具包的最低版本字段判断整套渲染环境。

| 使用范围 | 依赖与边界 |
| --- | --- |
| [HoURP 管线](https://github.com/HollowAmeChan/HoUrp17.3.0/blob/main/Documentation~/index.md) | 准备 SRP Core 与 Shader Graph 17.3.0。显式安装 [Config 17.0.3](https://github.com/HollowAmeChan/HoUrpConfig17.0.3/blob/main/Documentation~/index.md)，再安装 HoURP 17.3.0。核对项目的默认与 Quality 管线。 |
| [HoShader](https://github.com/HollowAmeChan/HoShader/blob/main/Documentation~/index.md) | [PMX 材质槽](materials.md)按需安装对应 Shader 包。材质面板使用同批 LWGUI。HoUrpExtension 随 HoShader 分发。 |
| [编舞与换台](choreography.md) | 使用 HoUnityTools 的基础程序集和 Unity 动画模块。播放与选角不需要 HoLive、HoUrpExtension 或 Timeline。 |
| [演出同步](playback.md) | 单人和多人使用同一序列。相机同步是可选程序集，按 `com.hoshader.urp-extension` 的 UPM 版本从 `0.1.1` 开始编译。旧版扩展和未安装扩展时仍可播放 VMD。 |
| [HoLive](https://github.com/HollowAmeChan/HoShader/blob/main/HoLive/Documentation~/index.md) | 舞台器材与 JSON 编排需要 HoUrpExtension、Effect URP 和 Environment URP。 |
| 角色组件 | 服装装配与外置 Transform 的独立程序集仅需 Unity。VRC 约束需要相应 SDK，构建清理需要 NDMF。Warudo FastBuild 需要 Warudo SDK 和 UMod。 |
| 桌面制作 | HoFaceStudio 在 Windows 单独构建。[工程和启动脚本](https://github.com/HollowAmeChan/HoUnityTools/tree/master/Tools~/HoFaceStudio)在 Git 仓库，需 .NET 10 SDK。 |

## 识别安装来源

- 安装包 [version_info.json](../version_info.json) 标出日期号、标签和提交。`package.json` 保留模块 SemVer，不同批次可以同为 `0.2.0`。
- 本地源码和 Git URL 安装可能显示 `dev`，此时核对项目实际锁定的提交、路径与包名。避免同一包同时从本地目录、Git 与安装包引入。
- 团队配布保留每仓的 `release-manifest.json` 与 `SHA256SUMS.txt`。先校验下载文件，再对照安装后的版本清单。不同仓库独立发布，记录各自标签，不要求日期号相同。
- [手册](index.md)和配图随包保存。设计、实验记录与 [AI 技能](https://github.com/HollowAmeChan/HoUnityTools/blob/master/AGENTS.md) 在源码仓库长期维护。
