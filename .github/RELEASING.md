# 日期版本与安装包发布

本仓库沿用 HoTools 的简单日期发布号：`YYYYMMDD-HHMMSS`（UTC），例如
`20261121-120000`。Git 标签为 `v20261121-120000`，Release 标题为
`仓库名-20261121-120000`。同一个 Release 中的模块使用同一日期号。

## 自动与手动发布

- 推送默认分支 `master` 自动运行 `.github/workflows/release.yml`。
- 也可以在 GitHub Actions 的 **Auto Release Unity Installers > Run workflow** 手动运行。
- 手动运行时可留空 `version` 使用当前 UTC，或填同一个 `YYYYMMDD-HHMMSS` 为多个仓库标注一次配布批次。
- 只需仓库自带的 `GITHUB_TOKEN`，不需要 Unity license 或个人访问令牌。工作流使用 `contents: write`。
- 相同日期标签不得覆盖；重复发布请使用新的时间。只在默认分支发布。

## 给使用者的安装方式

从本仓库 GitHub **Releases** 下载上传的 `.tgz` 安装包，在 Unity 的 Package Manager
选择 **Install package from tarball**（旧版 **Add package from tarball**）。不要将
GitHub 自动附带的 Source code 压缩包当作安装包。

主线项目先准备 SRP Core 17.3.0，显式安装 HoUrpConfig17.0.3 和 HoUrp17.3.0，再按需安装
HoShader 的材质、扩展与 HoLive。HoUnityTools 的 PMX 导入按实际材质槽选择模块。
同一个包在项目中保留一个来源，配套关系见[当前手册](../Documentation~/index.md)。

## AI 技能下载

在同一发布页找到 **AI 技能** 下的下载链接，或从附件选择 `仓库名-Skills-v日期号.zip`。解压后查看 `README.md`，按任务将需要的技能文件夹复制到项目根的 `.agents/skills/`，保留文件夹里的 `SKILL.md`、脚本和参考资料。重新打开项目或启动新会话即可使用。Unity 安装包仍然独立下载。

脚本从 Git 索引读取 `.agents/skills/` 下的文件。即便用 `--worktree` 试制 Unity 包，技能 ZIP 也只取已加入索引的版本。新增技能按[仓库入口](../AGENTS.md)登记并检查随附文件，无需逐项改发布清单。构建会排除隐藏项和常见缓存，拒绝符号链接、缺失的技能资源和 LFS 指针。仅提交适合公开分发的脚本与示例。

ZIP 的 `manifest.json` 列出技能、源提交与标签。单个技能内的链接保持相对路径，跨技能和仓库内其他文档的链接固定到本次源提交。整份 ZIP 的大小与 SHA-256 记录在 `release-manifest.json` 的 `skills` 字段，摘要也列入 `SHA256SUMS.txt`。UPM 包的版本、内容摘要和依赖独立计算。

## 查看和对齐版本

每个包根目录的 `version_info.json` 记录日期发布号、Git 标签、源提交、仓库与原始包版本。
工作区文件标记为 `dev`；打包时只在安装包内写入正式号，不改写工作区或提交回仓库。

安装 HoUnityTools 后，打开 **HoUnityTools > Ho 渲版本信息**，查看并复制当前项目的版本清单。
配布时保存该清单，使用者逐项核对仓库、日期号和 commit；`dev` 表示该包不是正式安装包。
Git URL 安装请锁定 Release 标签（`#v日期号`，保留原本的 `?path=`）；Git 源码里的
JSON 仍为 `dev`，版本窗口会另列 Git 修订值，请以锁定标签和 commit 核对。

日期号是独立的 Ho 发布版本。`package.json.version` 保留 各模块的原始 SemVer，
依赖版本也不修改；它不是 Ho 日期发布号。同日号只能标识发布批次，不自动保证模块间兼容。

Release 同时提供 `release-manifest.json`（源提交、所有模块及依赖、文件 SHA-256）和
`SHA256SUMS.txt`。安装包只收集 Git 已跟踪的包文件，排除开发脚本、测试、缓存与本地未跟踪文件；
未下载的 Git LFS 指针会直接导致打包失败。

## 本地验证

Python 3.10+ 与 Git 即可，不需要第三方 Python 依赖。在仓库根目录执行：

```sh
python -m unittest discover -s .github/tests -v
python .github/scripts/build_release.py --version 20261121-120000
```

默认输出 `_dist/`；输出目录必须为空，可用 `--output` 指定其他目录。请从干净且已提交的
工作区构建；本地脚本读取已跟踪文件的当前内容，缺失的已跟踪文件会报错，工作区修改不会自动提交。
GitHub Actions 从触发提交的干净 checkout 构建。包目录清单在 `.github/release-config.json`。
共享脚本和合约测试在相关仓库内各保存一份，以便独立发布，不依赖另一个仓库的未锁定分支。

每个包还记录内容 `content_sha256`，可区分同一基准提交上的本地修改。

## 文档交付检查

[现行手册](../Documentation~/index.md)与[研发资料](../docs/README.md)分开维护。
[技能入口](../AGENTS.md)和 `.agents/skills/` 随 Git 仓库维护。每个安装模块的 `Documentation~/index.md` 和其本地引用随安装包交付。
`.github/tests/test_documentation.py` 随发布测试执行，核对可发现的技能、手册和安装包过滤后的链接。
试打包后应再对照 `SHA256SUMS.txt`、`release-manifest.json` 和包内的 `version_info.json` 检查文件与来源。
