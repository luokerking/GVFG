# GVFG 架构设计

本文记录 v0.1.0 的设计决策，帮助贡献者快速理解代码，也为后续加入「按应用捕获」、自研虚拟声卡与音效板留好扩展点。

## 目标与非目标

**目标**

- 在 Windows 10/11 上把选定播放设备的声音、真实麦克风和实时变声，可靠地混合成一路虚拟麦克风输入。
- 实时优先：默认 30 ms 缓冲；所有增益/音色切换在运行中立即生效，不重启音频链路。
- 便于开源协作：没有 UI 的 DSP 与混音逻辑可确定性测试；Windows 音频依赖集中在一个项目。
- 本地处理、无账号、无云依赖。

**当前非目标（见路线图）**

- 自研内核态虚拟声卡驱动；
- 按进程树捕获音频（Windows 10 2004+ 的 process loopback）；
- 本地媒体库/音效板；
- 安装器与代码签名。

## 模块

| 项目 | 目标框架 | 职责 |
| --- | --- | --- |
| `src/Gvfg.Core` | `net8.0` | 音频常量、数学工具、预设目录、参数模型、双二阶滤波器、变声 DSP、电平表。依赖 NAudio.Core（仅 `ISampleProvider` / SMB 变调实现）。 |
| `src/Gvfg.Audio` | `net8.0-windows` | 设备枚举（`DeviceService`）、采集管线（`CapturePipeline`）、混音器（`AudioMixer`）、`MixWaveProvider`、`AudioEngine` 生命周期与错误翻译。 |
| `src/Gvfg.App` | `net8.0-windows` WPF | 视图、ViewModel、命令、设置服务、全局快捷键、托盘图标、诊断日志。 |
| `tests/Gvfg.Core.Tests` | `net8.0-windows` | 零测试框架依赖的控制台测试运行器（27 项，覆盖 Core 与 Audio 内部逻辑）。 |

依赖方向：`Gvfg.App → Gvfg.Audio → Gvfg.Core`。`Gvfg.Core` 不依赖 WPF 或 Windows 专用 API。

## 音频图

```mermaid
flowchart LR
  subgraph Capture["采集（48 kHz 立体声浮点）"]
    A["所选播放设备"] --> AL["WasapiLoopbackCapture\n(loopback)"]
    B["所选麦克风"] --> AM["WasapiCapture"]
  end
  subgraph DSP["变声（仅麦克风）"]
    AM --> DM["StereoToMono"]
    DM --> VF["VoiceFxSampleProvider\nSMB 变调 → 滤波 → 均衡\n→ 环形调制 → 饱和 → 回声 → 增益"]
  end
  AL --> MX["AudioMixer\n源增益 + 混音 + 主增益\n软拐点限幅 + 电平表"]
  VF --> MX
  MX --> MW["MixWaveProvider\nIWaveProvider, 32-bit float LE"]
  MW --> WO["WasapiOut (共享模式, 事件驱动)"]
  WO --> OUT["虚拟声卡播放端\nCABLE Input"]
  OUT -. 虚拟声卡配对通道 .-> CAP["虚拟声卡录音端\nCABLE Output"]
  CAP --> GAME["游戏麦克风输入"]
```

### 采集管线（`CapturePipeline`）

1. `WasapiCapture`（麦克风）或 `WasapiLoopbackCapture`（播放端）的输出格式可能是 `WAVE_FORMAT_EXTENSIBLE` 32-bit float、PCM 等。`WaveFormatHelpers.ToStandardFormat` 先把 EXTENSIBLE 归一化为 NAudio 的采样转换器认识的普通 IEEE float / PCM 格式。
2. 采集回调写入 `BufferedWaveProvider`：2 秒容量、`ReadFully = true`、溢出丢弃旧数据。这样在下游读取稍慢或设备暂时停止发包时会读到静音，而不是结束播放或阻塞。
3. 如果输入采样率不是 48 kHz，则经过 `WdlResamplingSampleProvider`；声道数不是 2 时经过 `ChannelMapSampleProvider`（单声道复制到左右，多声道取前两路）。
4. 结果是连续的 48 kHz 立体声浮点流，向下游暴露 `ISampleProvider`。

> 提示：静音时 WASAPI loopback 不会发包；`ReadFully` 的缓冲区和混音器对不足样本的补零是必须的。

### 变声链（`VoiceFxSampleProvider`）

输入为单声道 48 kHz。`Configure(VoiceParameters, enabled)` 可从任意线程调用；实际参数切换在音频线程的下一次 `Read` 中原子应用。

- **直通**：关闭或参数与 `VoiceParameters.Dry` 等价时，直接返回源采样，不做任何处理。
- **变调**：仅当音高偏移的比率与 1 相差超过 0.2% 时创建 `SmbPitchShiftingSampleProvider(source, fftSize: 1024, osamp: 4, pitchFactor)`。其余效果在同一链路上逐采样处理。
- **滤波**：`BiquadFilter` 实现 RBJ cookbook 高低通、低架/高架搁架，使用双精度转置直接 II 型；不使用/截止频率无效时 `Enabled=false`。
- **非线性**：环形调制 `x * ((1-mix) + sin(phase)*mix)`；过载使用归一化 `tanh` 并设置上限 1。
- **回声**：1 秒环形缓冲，按 `EchoDelayMs` 计算读指针偏移，写入 `value + delayed * feedback`，输出叠加 `delayed * echoMix`。反馈限制在 0–0.75，回声量限制在 0–0.8。
- **输出**：dB 增益，结果限制在 ±4 交由混音器限幅。
- 参数修改会重新初始化滤波状态与回声缓冲；这会造成一次极短的过渡，但不会中断采集。

`VoiceParameters.ApplyTuning(VoiceTuning)` 在预设上叠加四个用户偏移并 clamp；`VoiceTuning` 为不可变 record。所有预设只是 `VoicePresetCatalog.All` 的数据。

### 混音器（`AudioMixer`）

- 固定格式：48 kHz、2 声道、IEEE float32。
- 运行时设置是不可变 `RuntimeAudioSettings` record；`UpdateRuntime` 在锁内替换引用并调用 `VoiceFx.Configure`。音频线程在每次 `Read` 开始时取一次快照，因此增益改变不会撕裂同一块数据。
- 每次 `Read(count)`：
  1. 清零输出缓冲；
  2. 无论是否静音，都从系统采集管线读取并丢弃/叠加（保持缓冲排空，防止延迟累积）；静音来源仍会更新电平表，但增益为 0；
  3. 读取变声后的麦克风单声道并居中叠加到左右；
  4. 应用主增益，再逐采样 `AudioMath.SoftLimit`（阈值 -0.8 dBFS，上限 0.999 满刻度）；
  5. 更新输出电平表；输入不足的采样补零。
- 对 `count` 奇数或缓冲区不足做了防御性处理。`MixWaveProvider` 始终返回请求的字节数，尾部不足一帧的字节清零，避免 `WasapiOut` 因短读而提前结束。

### 输出

`WasapiOut(outputDevice, AudioClientShareMode.Shared, useEventSync: true, latencyMs)`。引擎将 `MixWaveProvider` 交给 `WasapiOut.Init`。

> 实测 Windows 共享模式会接受并转换 48 kHz / 44.1 kHz 的 IEEE float 输入；当前开发和测试以 48 kHz 为主。若目标设备拒绝格式，`WasapiOut.Init` 的 COM 异常会被翻译为中文错误信息。

## 引擎生命周期

```mermaid
stateDiagram-v2
  [*] --> Stopped
  Stopped --> Starting: StartAsync
  Starting --> Running: 启动成功
  Starting --> Faulted: 校验/设备/初始化错误
  Running --> Stopping: StopAsync
  Running --> Faulted: 输出中断 / 采集中断
  Faulted --> Stopping: StopAsync
  Faulted --> Starting: StartAsync（重试）
  Stopping --> Stopped: CleanupCore
```

`AudioEngine` 要点：

- `SemaphoreSlim _lifecycle` 串行化启动与停止；`StartCore`/`CleanupCore` 在线程池线程执行，避免阻塞 WPF UI。
- 启动顺序：打开输出端点与采集端点 → 构建采集管线/变声/混音/输出 → 在 `_runtimeGate` 锁内赋给字段并应用当前运行时设置 → 启动两路采集 → `output.Play()`。
- 无论哪一步失败，都会释放已创建的资源；错误转成 `AudioEngineException` 或由 `StateChanged(Faulted)` 发出中文描述。
- 停止时先把状态置为 `Stopping`，再解除事件订阅、停止并释放输出、释放采集（含设备 COM 对象）、清空混音器引用；因此采集中断事件不会误触发新的故障。
- 运行期间如果 `PlaybackStopped` 或采集 `RecordingStopped` 意外发生，`TriggerFault` 将状态置为 `Faulted`、发出事件，并调度一次清理。UI 会显示 Toast 和红色/警示状态，用户可点击「重新启动」。
- 设备选择或延迟档位改变时，ViewModel 会等待 160 ms 防抖，在串行锁中停止并用新选项重新启动当前运行的广播。

### 校验

- 输出设备 ID 不能为空；
- 电脑声音来源不能和输出播放端是同一个端点（防止回环啸叫）；
- 延迟被 clamp 到 10–200 ms（UI 提供 20/30/60 ms 三档）；
- 来源设备 ID 为空字符串或 null 时跳过该来源；
- 设备 ID 在 `DeviceService.OpenDevice` 时再次确认 DataFlow，拒绝方向不匹配的端点。

## 设备发现与虚拟声卡

`DeviceService.GetCatalog()` 用 `MMDeviceEnumerator.EnumerateAudioEndPoints(Active)` 枚举播放/录音端点：

- 默认播放取 `DataFlow.Render` + `Role.Multimedia`，默认录音取 `DataFlow.Capture` + `Role.Communications`；
- `IsLikelyVirtual` 按 FriendlyName 匹配 `CABLE Input/Output`、`VB-Audio`、`VoiceMeeter`、`Virtual Audio Cable`、`GVFG Virtual`、`Scream`、`Steam Streaming` 等关键字；
- 对虚拟播放端给出建议录音端提示（如 CABLE Input → CABLE Output）。输出下拉框把疑似虚拟声卡排在前面，但允许选择任意活跃端点（给非标准虚拟声卡留余地）；选了非虚拟端点时界面会明确警告。
- 首次选择：保存过且仍存在的 ID 优先；否则输出自动选第一块疑似虚拟声卡，来源选默认的、非虚拟且不与输出相同的播放设备，麦克风选默认录音设备。没有虚拟声卡时输出保持「未选择」并展示上手指引。

> 虚拟声卡只是系统里的常规端点，GVFG 不安装或修改驱动。v0.1 的「自带驱动」问题因此被隔离在设备发现/提示层，未来替换或附带驱动时不影响 DSP 与混音。

## ViewModel、界面与线程模型

- WPF UI 线程拥有 `MainViewModel`、`DispatcherTimer`（33 ms 电平轮询、Toast 自动关闭、450 ms 设置防抖保存）。
- `AudioEngine.StateChanged` 和采集/输出回调来自引擎线程；ViewModel 通过 `Dispatcher.BeginInvoke` 切回 UI 线程后再改可观察状态并弹 Toast。
- `MainViewModel` 使用 `SemaphoreSlim _operationGate` 串行化启停与设备切换重启；`AsyncRelayCommand` 防重入，捕获并记录未处理异常（引擎错误由状态事件显示）。
- 设置是普通 C# `AppSettings` 类，`SettingsService` 负责读写 JSON（`%APPDATA%\GVFG\settings.json`，支持 `GVFG_DATA_DIR` 环境变量覆盖，仅用于开发/测试）。保存写临时文件后 `File.Move(overwrite: true)`，原子替换；失败只记录 `LastError`，不会让应用崩溃。
- 全局热键由 `GlobalHotkeyService` 用 `RegisterHotKey`（`MOD_CONTROL|MOD_ALT|MOD_NOREPEAT`）注册并通过 `HwndSource` 钩子接收 `WM_HOTKEY`。支持停用；部分注册失败会返回具体哪个组合被占用。
- 托盘由 `TrayIconService`（WinForms `NotifyIcon`）负责，只在窗口隐藏时显示气泡提示；应用退出时释放。
- 窗口为自定义 chrome（`WindowChrome`）与 DWM 圆角/暗色属性；关闭窗口在默认情况下只是 `Hide()`。`App.OnExit` 与窗口 `Closed` 均做设置落盘与资源释放，重复调用被防抖/幂等保护。

### 界面结构

- `MainWindow.xaml`：侧栏、标题栏、四个叠加的页面 UserControl（通过 `CurrentPageKey` + 可见性转换器切换）、Toast。
- `Themes/Colors.xaml`、`Themes/Controls.xaml`：颜色、字体、卡片、按钮、ComboBox、Slider、ToggleSwitch、ProgressBar 电平条和滚动条的自定义样式。
- 视图：`DashboardView`（调音台）、`VoiceLabView`（变声工坊）、`GuideView`（使用指南）、`SettingsView`（设置）。
- `MainViewModel` 既是对外绑定根，也是应用层协调者；v0.1 有意保持单 ViewModel 以降低复杂度。若后续音频捕获模式/音效板使状态继续增长，可按页面拆分子 ViewModel。

## 诊断与隐私

- `AppLog` 只追加生命周期与异常信息到 `%APPDATA%\GVFG\gvfg.log`（或 `GVFG_LOG_FILE` 覆盖路径，仅开发用）；包含异常堆栈，不含音频内容、用户输入或设备列表快照。
- 全局未处理异常：Dispatcher 异常会记录、弹窗并标记已处理；AppDomain 未处理异常只记录。启动异常会显示失败原因和日志路径并退出。
- 应用不包含网络客户端代码；打开 VB-Cable 官网与 Windows 声音设置由 `Process.Start(UseShellExecute=true)` 交给系统默认程序。GitHub 链接只出现在文档里。

## 测试策略

- **Core 单元测试**（`tests/Gvfg.Core.Tests`，27 项）：音频数学/限幅、预设目录与调优、双二阶滤波器频率响应、变声直通透传、运行时启停、回声延迟与反馈、变调后基频（440 → 880 Hz）、环形调制、过载饱和与边界、电平表、混音求和/静音排空/限幅/电平、`MixWaveProvider` 填充、设备提示识别、WFEXT float 归一化。
- 测试使用确定性信号源与自定义断言，不依赖硬件或测试框架包，可在 CI 直接以控制台执行。
- 开发期间另外做了真实 WASAPI 冒烟：在该机上以 `AudioEngine` 启动/停止、在静音输出下采集/混音，并验证 440 Hz 实际 loopback 信号到达电平表与输出；对不存在的输出配置验证了干净故障。
- 开发期间的离屏 WPF 渲染与真实窗口绑定 QA（47 项）覆盖页面布局/绑定/命令/设备选择/设置落盘，但不属于提交的测试项目。发布前的人工清单见 [RELEASE_CHECKLIST.md](RELEASE_CHECKLIST.md)。

## 扩展指南

### 增加一个音色

1. 在 `VoicePresetCatalog.All` 添加 `VoicePreset`，给出唯一 `Id`、中文名、Tagline、单字/短字符图标、强调色 hex，以及 `VoiceParameters`（半音、滤波、驱动、环形调制、回声等）。
2. 如需新 DSP 阶段，在 `VoiceParameters` 增加字段，在 `VoiceFxSampleProvider.ApplyPendingConfiguration` 中构建状态，并在 `ProcessSample` 中加入；同时在 `IsTransparent` 中纳入该字段。
3. 给 `CoreTests.Presets_*` 和 `DspTests` 补断言。UI 的卡片与快捷按钮由数据驱动，自动出现。

### 按应用捕获（下一步）

计划保留现有设备选择 UI 作为「整台设备」模式，新增「应用」模式：

- 获取活跃音频会话（`MMDevice.AudioSessionManager.Sessions`）或带窗口的进程列表，由用户选择目标 PID；
- 通过 `ActivateAudioInterfaceAsync`（`VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK`、`AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK`）创建捕获 `IAudioClient`，事件驱动模式读取 `IAudioCaptureClient`；
- 将读取到的帧转换成与 `CapturePipeline` 相同的 48 kHz 立体声浮点 `ISampleProvider`，即可直接接入现有 `AudioMixer`；
- `AudioEngineOptions` 增加来源类型（设备 loopback / 进程 loopback），`StartCore` 按类型创建来源。进程退出可用 `RecordingStopped` 等价路径转为 Faulted；目标进程树选择与权限错误要有可读提示；
- 需要在 Windows 10 2004+ 做真机测试；Windows 版本不足时在 UI 中隐藏/禁用此模式。

### 自带虚拟声卡驱动

不在 v0.1 中。驱动需考虑：WDK 构建、内核签名与 EV 证书、安装/卸载权限、Windows Update 兼容、驱动认证、不同音频栈版本、卸载后麦克风端点清理。首版可先研究公开开源实现与许可，做独立 PoC，验证签名/安装流程后再纳入发布。

## 已知风险与待办

- 原生 loopback 的设备端回声限制（文档与 UI 已明确警告，按应用捕获为后续首要项）。
- 只做了本机一套 Realtek / HyperX / NVIDIA 设备的硬件冒烟，更多声卡、采样格式、独占模式和蓝牙设备需社区验证。
- `TriggerFault` 的清理任务是 fire-and-forget；在极短时间内「故障 → 立即再次启动」时会由 `_lifecycle` 串行化，但若清理任务异常将被吞掉。后续可改为可观察的 `Task` 并记录日志。
- 真实听觉质量（变声音色、回声、压缩感）还没有经过大范围主观评测；当前 DSP 测试仅验证客观行为。
- 全局快捷键固定为两组，冲突时的降级只做到提示；自定义热键在路线图中。
- UI 文本目前为简体中文；未做多语言资源化。
