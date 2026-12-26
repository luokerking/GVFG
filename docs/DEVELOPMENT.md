# 开发文档

## 环境要求

- Windows 10 / 11 x64（WPF 与 WASAPI 都是 Windows 专属）；
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（SDK 已包含 WPF 所需的引用包；无需安装 Visual Studio）；
- Git；
- 仅当你要手工验证完整音频链路时，才需要安装 [VB-CABLE](https://vb-audio.com/Cable/)。

仓库的 `global.json` 请求 10.0.100 并允许 `latestFeature` 滚动，因此任何 10.0.4xx SDK 都能工作。音频层依赖 `NAudio.Core` / `NAudio.Wasapi` 3.4.0（MIT）；采集使用 `WasapiRecorder`，输出使用 `WasapiPlayer`。

## 仓库结构

```text
src/Gvfg.Core/          纯 .NET 的 DSP、预设、数学工具和电平表
src/Gvfg.Audio/         Windows 设备、采集、混音、引擎
src/Gvfg.App/           WPF 应用（视图、ViewModel、设置、托盘、热键）
tests/Gvfg.Core.Tests/  控制台测试运行器
docs/                   用户、架构、开发、发布文档与截图
scripts/build.ps1       恢复、构建、测试、发布、打包
packaging/              发布 zip 中的快速上手文本
tools/make_icon.py      图标生成脚本
.github/                CI、Dependabot、Issue 模板
```

本地工具链（`.tools/`）、构建输出（`bin/`、`obj/`）和发布输出（`dist/`）已加入 `.gitignore`。

## 常用命令

```powershell
# 完整流水线：恢复 + 构建 + 27 项测试 + 免解压便携目录发布 + zip
.\build.cmd -Configuration Release -Publish -Package

# 只构建并测试
.\build.cmd -Configuration Release

# 直接运行 PowerShell 脚本（绕过仅对本次进程生效的执行策略限制）
pwsh -ExecutionPolicy Bypass -File ./scripts/build.ps1 -Configuration Release -Publish -Package

# 分步执行
dotnet restore GVFG.sln
dotnet build GVFG.sln -c Release --no-restore
dotnet tests/Gvfg.Core.Tests/bin/Release/net10.0-windows/Gvfg.Core.Tests.dll

# 离线的本地 NuGet 源（例如仓库自带的工具缓存）
.\build.cmd -Configuration Release -RestoreSource .tools\nuget-source -Publish -Package
```

`build.cmd` 调用 `scripts/build.ps1`，并用仅对本次进程生效的 `-ExecutionPolicy Bypass` 避免“未签名脚本被禁止运行”的默认策略问题，不会修改系统设置。脚本会优先使用仓库内的 `.tools\dotnet\dotnet.exe`（如果存在），否则使用 PATH 中的 `dotnet`。可用参数：

| 参数 | 含义 |
| --- | --- |
| `-Configuration Debug\|Release` | 构建配置，默认 Release |
| `-SkipTests` | 不运行测试（不建议在发布前使用） |
| `-Publish` | 生成免解压的自包含便携目录 `dist\GVFG\`（`GVFG.exe` + 5 个原生 DLL） |
| `-Package` | 同时压缩为 `dist\GVFG-v<版本>-win-x64.zip` 与 SHA-256 文件（隐含发布） |
| `-RestoreSource <路径>` | 恢复与发布时只使用指定 NuGet 源（可离线） |
| `-NoRestore` | 跳过恢复步骤（要求资产文件已就绪） |

### 手动发布命令

```powershell
dotnet publish src/Gvfg.App/Gvfg.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=false `
  -p:EnableCompressionInSingleFile=false `
  -p:DebugType=None -p:DebugSymbols=false `
  -o dist/GVFG
```

产物是**免临时解压**的便携目录：`GVFG.exe`（约 142 MB）加上 5 个原生 DLL（`PresentationNative_cor3.dll`、`wpfgfx_cor3.dll`、`D3DCompiler_47_cor3.dll`、`PenImc_cor3.dll`、`vcruntime140_cor3.dll`，合计约 149 MB）。自带 .NET 10 运行时与 WPF，目标机器不需要另装 .NET，启动时也不会向 `%TEMP%` 解压任何文件。

> **不要改回 `IncludeNativeLibrariesForSelfExtract=true` + `EnableCompressionInSingleFile=true` 的完全自解压单文件模式。** 它会在运行任何应用代码之前把原生组件解压到默认 `%TEMP%`；在受限或沙箱化会话里 `%TEMP%` 不可写时，进程会静默退出（实测退出码 `-2147450721`），既没有窗口也没有 `gvfg.log`。v0.2.1 已因此改为原生 DLL 与 exe 同目录。发布 zip 时请复制整个 `dist\GVFG` 目录。

`build.cmd -Publish -Package` 会自动处理这些：清理并重新生成 `dist\GVFG`，再打包所有运行文件、许可证、第三方说明与 `QUICKSTART.txt`。

## 测试

`tests/Gvfg.Core.Tests` 是一个独立的控制台程序（没有 xUnit/MSTest 依赖），`Program.Main` 返回失败数量是否为 0。运行方式：

```powershell
dotnet tests/Gvfg.Core.Tests/bin/Release/net10.0-windows/Gvfg.Core.Tests.dll
```

覆盖范围（27 项）：

- `CoreTests`：音频数学、限幅、预设完整性、循环、调优 clamp、透明判定；
- `DspTests`：双二阶滤波频响、直通透明、运行时启停、回声时间/反馈、变调基频 440→880 Hz、环形调制 RMS、过载边界、单声道校验；
- `AudioTests`：电平表攻/放、混音与增益、静音排空、主增益 + 软限幅、只对麦克风应用变声、`MixWaveProvider` 字节填充、设备名称提示，以及「按应用模式缺少进程 ID 时快速失败且不触碰设备」。

测试不访问真实声卡；硬件相关验证请按 [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) 手工执行。

### 可选的硬件冒烟

最直接的验证：

1. 安装 VB-CABLE，启动 GVFG，选择 `CABLE Input` 输出。
2. 在「电脑声音」中选择「指定应用 · 推荐」，点刷新，选中正在播放测试音频的音乐软件/浏览器；打开「电脑声音」开关。同时让一个游戏或另一段音频在默认耳机上播放，用来验证回声是否被排除。
3. 启动广播，另开一个游戏或录音软件选择 `CABLE Output` 作为麦克风，确认能听见所选应用与麦克风的混音，且**听不到**另一个应用的音频。
4. 打开/关闭麦克风与变声，确认变声只作用于麦克风；切换「整台播放设备」模式重复一次，检查来源设备选择与回声提示。
5. 尝试关掉正在被捕获的应用，确认约 2 秒内会出现静音提醒；刷新应用列表后可选择另一个应用恢复广播。

不要用扬声器外放并把同一扬声器选作来源，否则会把 GVFG 输出再次录回。

## 调试与开发辅助

- `GVFG_DATA_DIR` 环境变量：把设置与日志写到指定目录，便于隔离测试数据。
- `GVFG_LOG_FILE` 环境变量：覆盖诊断日志路径。
- 未设置 `GVFG_DATA_DIR` 时，`SettingsService` 会按顺序尝试 `%APPDATA%\GVFG`、`%LOCALAPPDATA%\GVFG`、`<exe 所在目录>\Data`、`%TEMP%\GVFG`，选择第一个可写目录；设置页「隐私与数据」会显示实际选中的目录。
- 设置加载/保存失败不会崩溃；`SettingsService.LastError` 和 `gvfg.log` 中有错误信息（如果首选目录不可写，`gvfg.log` 也位于上面选中的回退目录）。
- `AppLog` 位于 `src/Gvfg.App/Infrastructure/AppLog.cs`，记录启动、退出、未处理异常和热键/托盘初始化失败（`Debug.WriteLine`）。
- 若从命令行验证启动，可将 stdout/stderr 重定向到文件；WPF 应用正常启动后主窗口应可见且进程保持运行。

## 代码约定

- C# 14（.NET 10 SDK 默认）、`Nullable=enable`、`ImplicitUsings=enable`、`TreatWarningsAsErrors=true`。新增代码必须零警告。
- 使用文件范围命名空间、4 空格缩进、系统 using 在前（见 `.editorconfig`）。
- 库代码注释与标识符使用英文；界面字符串面向用户使用简体中文，集中在 ViewModel/XAML 中。后续做多语言时建议先抽取 `.resx`。
- Core / Audio 的新逻辑尽量写成纯函数或可注入依赖；`VoiceFxSampleProvider`、`AudioMixer` 已做成不依赖硬件的 `ISampleProvider`/`IWaveProvider`，可以继续用确定性信号做单测。NAudio 3.4 的读取接口是 `Read(Span<float>)` / `Read(Span<byte>)`（原地填充并返回写入数量），写测试信号源时请遵循新签名。
- UI 的视觉规范在 `Themes/Colors.xaml`、`Themes/Controls.xaml`，新控件优先复用已有样式（`CardStyle`、`PrimaryButtonStyle`、`DarkComboBoxStyle`、`DarkSliderStyle`、`ToggleSwitchStyle`、`SegmentRadioStyle`、`MeterBarStyle` 等）。
- 不要提交任何带有真实账号、个人音频、设备 ID 或未经处理的日志。

## 修改音色

预设完全由数据驱动：[src/Gvfg.Core/Audio/VoicePresetCatalog.cs](../src/Gvfg.Core/Audio/VoicePresetCatalog.cs)。

一个 `VoicePreset` 包含：

- `Id`（唯一、稳定、用于持久化）、`Name`（中文名）、`Tagline`、`Glyph`（卡片上 1 个字符的图标）、`AccentHex`；
- `Parameters`：`PitchSemitones`（±12）、`LowCutHz`、`HighCutHz`、`LowShelfDb`、`HighShelfDb`、`Drive`（0–1）、`RingHz`、`RingMix`（0–1）、`EchoMix`（0–0.8）、`EchoDelayMs`、`EchoFeedback`（0–0.75）、`OutputGainDb`。

添加后界面卡片/快捷按钮自动出现，无需改 XAML。请同步更新测试与 README 音色表。

## 音频线程与 UI 线程

阅读 [ARCHITECTURE.md](ARCHITECTURE.md) 的「线程模型」一节。新增引擎操作时：

- 不要在音频 `Read` 回调里阻塞、分配大对象或同步触发 UI；
- 参数更新使用不可变快照或短锁，不要用多个并发的可变字段；
- 新设备/新来源启动失败必须释放已创建的所有资源并转为用户能读懂的错误；
- 如果修改设备选择、捕获范围或应用选择，记得走 ViewModel 的 160 ms 防抖 + `_operationGate` 重启路径；应用模式下的 `StartCoreAsync` 会等待 `WasapiRecorderBuilder.BuildAsync()` 完成 Process Loopback 激活。
- 应用模式调用 `WithProcessLoopback` 的代码已用 `OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)` 保护；不要在未判断版本的新入口里直接调用，否则 CA1416 会直接导致构建失败。

## 发布与版本

- 版本号在 [Directory.Build.props](../Directory.Build.props) 的 `<Version>` 中统一管理。
- 打包脚本把 `GVFG.exe`、`LICENSE`、`THIRD-PARTY-NOTICES.md`、`packaging/QUICKSTART.txt` 放进 zip，并在 `dist/` 生成 SHA-256 文件。
- 发布前请完成 [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md) 的检查项，尤其是尚未自动化的真实声卡、真实游戏与听觉验证。
- 当前构建无代码签名。不要对外宣称已签名或已通过 SmartScreen。

## 新增贡献检查清单

- [ ] 构建零警告
- [ ] 27 项测试全部通过（新增逻辑应附测试）
- [ ] UI 改动在 1380×880 与 1120×720 两种窗口尺寸下检查过
- [ ] 新文案已同步到使用指南/README（如适用）
- [ ] 未引入新的闭源依赖；若有新第三方组件，已更新 `THIRD-PARTY-NOTICES.md`
- [ ] 不包含个人信息、真实设备 ID 或音频数据
