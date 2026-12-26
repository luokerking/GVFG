# 参与贡献

感谢你愿意让 GVFG 变得更好！无论是反馈问题、调校音色、改文档还是写代码，都很有价值。

## 开始之前

- 先读 [README.md](README.md)、[使用指南](docs/USER_GUIDE.md#常见问题) 与 [路线图](ROADMAP.md)，确认问题不是已知限制；
- 行为上请遵守 [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)；
- 安全漏洞请不要公开开 Issue，按 [SECURITY.md](SECURITY.md) 私下反馈。

## 反馈问题

请使用仓库的 **问题反馈 / Bug report** Issue 模板，尽量附上：

- GVFG 版本、Windows 版本（`winver`）；
- 虚拟声卡类型/版本、耳机、麦克风，以及是否蓝牙；
- 游戏名称与游戏内麦克风设置（如果相关）；
- 复现步骤、期望结果与实际结果；
- 必要的截图或 `gvfg.log` 相关片段（先移除不想公开的信息）。

如果问题是“队友听不到 / 有回声 / 变声没效果”，请先说明：

- GVFG 的电脑声音来源、虚拟麦克风输出、游戏语音输入分别选了什么；
- 顶栏是否显示「广播中」，调音台电平条是否在跳；
- 用的是按键说话还是自由麦。

## 功能建议

使用 **功能建议 / Feature request** 模板。优先描述使用场景与问题，而不只是具体实现；欢迎附界面草图、音色参数或参考实现。路线图里的条目同样欢迎讨论，但大的改动请先开 Issue 对齐方向再写代码。

## 开发与提交 PR

环境与命令见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)。基本流程：

1. Fork 仓库，从 `main` 创建聚焦的分支；
2. 保持改动小而清晰，不要混入无关的格式化或重排；
3. `.\build.cmd -Configuration Release` 必须零警告通过，27 项测试全部通过；
4. UI 改动请说明在 1380×880 与 1120×720 下的检查结果，并附截图（注意隐藏个人设备名/账号）；
5. 音频/DSP 改动请补客观测试，并说明真实听感验证的方式（用了什么设备/游戏）；
6. PR 描述里写清：改了什么、为什么、怎么验证、还有什么没验证。

### 贡献音色

音色是最适合新贡献者参与的部分！只需要修改 [VoicePresetCatalog.cs](src/Gvfg.Core/Audio/VoicePresetCatalog.cs)，并同步 README 音色表和测试（数量、循环等通常为数据驱动，不需要改断言）。请附：

- 新预设的 Id、中文名、Tagline、单字符图标、强调色；
- 主要参数与调校理由；
- 适用场景与你测试过的麦克风/游戏；
- 如果可能，一段无个人信息的干声试听或参数试听描述。

### 翻译与文档

欢迎修正中文/英文文档中的错别字、不准确描述和失效链接。界面多语言尚未实现，若想带头做，请先开 Issue 讨论资源抽取方案。

### 第三方组件

新增依赖前请先说明必要性，确保许可证与 MIT 兼容，并同步更新 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) 与锁定的版本号。不要把闭源/需要账号的软件打包进仓库。

## 提交信息的建议

使用简短的祈使句，例如：

- `feat(audio): add per-application loopback capture`
- `fix(ui): keep tray icon after restarting broadcast`
- `docs: clarify CABLE Input/Output pairing`
- `test(dsp): cover echo feedback tail`

## 许可

提交贡献即表示你同意以项目的 [MIT License](LICENSE) 发布你的贡献，并确认你有权这样做。不要提交从其他项目复制来的、许可证不兼容的代码或素材。
