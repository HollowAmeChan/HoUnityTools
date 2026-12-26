---
name: hoface-studio
description: 使用 HoFaceStudio 本机命令行与命名管道读取、调试或编辑 Value 和 IR 作品，定位 VTS 输入、Blender 预览、Unity 原始转发与录样回放差异。
---

# HoFaceStudio

[规则与端口](../../../Documentation~/hoface.md) · [命令及请求示例](references/automation.md) · [命令契约源码](../../../Tools~/HoFaceStudio/shared/AutomationContract.cs)

从仓库 `Tools~/HoFaceStudio` 运行 CLI。若已有桌面实例，先核对 `capabilities`、`status` 与 `document` 的协议、已打开的文件对、草稿和会话。未连接实例时 `--help` 可离线查看当前构建支持的命令。Windows 构建依赖 .NET 10 SDK；测试用独立管道和样例副本。

## 诊断

- `monitor` 对照 raw、controls、values 与 weights，`diagnostics` 区分实际生效值和未覆盖快照。用 `evaluate` 做独立单帧对照，避免改变当前实时预览。
- 同一段录样比较 Value 输出、IR 目标与 Unity 绑定。检查直出或 Fixed 预设、双侧静音输入、键名大小写与 Unity 权重倍率。`Preview` 和 `RawForward` 的求值位置不同。
- 读取选区、临时覆盖和录放状态。恢复本次操作新增的临时状态，保留用户已有覆盖。

## 编辑与验证

先确认目标文件和修改范围。根据稳定节点 ID、行号或点索引定位，多处联动修改可通过完整文档一次校验。使用 `--file` 或 `--stdin` 传输含中文和路径的 JSON。文件对分别写入，批处理也没有跨请求事务。

未保存编辑或草稿存在时保留当前作品，不隐式丢弃。请求超时先回读状态与文档确认是否已应用。写入后对照目标行、节点和同帧输出。明确区分临时调试、已应用未保存及已保存。
