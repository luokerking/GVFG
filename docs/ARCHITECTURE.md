# GVFG 架构设计

本文记录 v0.3.4 的设计决策，帮助贡献者快速理解代码，也为后续加入内置素材、音效板与自研虚拟声卡留好扩展点。

## 目标与非目标

**目标**

- 在 Windows 10/11 上把**电脑里的声音**（整台播放设备或指定应用）、真实麦克风和实时变声，可靠地混合成一路虚拟麦克风输入。
- 实时优先：默认 30 ms 缓冲；增益/音色/捕获范围/应用切换在运行中生效，需要时自动重启音频链路。
- 让「一边打游戏一边放歌」不把游戏声音送进语音：优先用按应用捕获，整台设备 loopback 作为兼容回退。
- 便于开源协作：纯 DSP 与混音逻辑可确定性测试；Windows 音频依赖集中在 `Gvfg.Audio`。
- 本地处理、无账号、无云依赖。

**当前非目标（见路线图）**

- 自研内核态虚拟声卡驱动；
- 本地媒体库/音效板；
- 安装器与代码签名；
- 多语言界面。

## 技术栈与模块

- .NET 10（LTS）、C# 14、WPF（`net10.0-windows`）
- NAudio 3.4.0（`NAudio.Core` + `NAudio.Wasapi`，MIT）
- 无其他第三方运行时依赖（发布包为自包含便携文件夹：`GVFG.exe` + 5 个原生 DLL）

| 项目 | 目标框架 | 职责 |
| --- | --- | --- |
| `src/Gvfg.Core` | `net10.0` | 音频常量、数学工具、预设目录、参数模型、双二阶滤波器、变声 DSP、电平表。依赖 NAudio.Core（`ISampleProvider`、SMB 变调）。 |
| `src/Gvfg.Audio` | `net10.0-windows` | 设备与应用枚举（`DeviceService`）、采集管线（`CapturePipeline`）、混音器（`AudioMixer`）、`MixWaveProvider`、`AudioEngine` 生命周期与错误翻译。 |
| `src/Gvfg.App` | `net10.0-windows` WPF | 视图、ViewModel、命令、设置服务、全局快捷键、托盘图标、诊断日志。 |
| `tests/Gvfg.Core.Tests` | `net10.0-windows` | 无测试框架依赖的控制台测试运行器（27 项，覆盖 Core 与 Audio 内部逻辑）。 |

依赖方向：`Gvfg.App → Gvfg.Audio → Gvfg.Core`。`Gvfg.Core` 不依赖 WPF 或 Windows 专用 API。

## 音频图

```mermaid
flowchart LR
  subgraph Capture["采集（统一为 48 kHz / 2 声道 / 32-bit float）"]
    A["电脑声音源 A\n整台播放设备 loopback"] --> R1["WasapiRecorder\nWithDevice + WithLoopbackCapture"]
    B["电脑声音源 B\n指定应用（进程树）"] --> R2["WasapiRecorder\nWithProcessLoopback"]
    C["所选麦克风"] --> R3["WasapiRecorder\nWithDevice"]
  end
  R1 --> BG1["BufferedWaveProvider\n2 秒 · ReadFully · 溢出丢旧"]
  R2 --> BG2["BufferedWaveProvider"]
  R3 --> BG3["BufferedWaveProvider"]
  BG3 --> MONO["StereoToMonoSampleProvider"]
  MONO --> VF["VoiceFxSampleProvider\nSMB 变调 → 滤波 → 饱和 → 回声 → 增益"]
  BG1 --> MX["AudioMixer\n源增益 + 混音 + 主增益\n软拐点限幅 + 电平表"]
  BG2 --> MX
  VF --> MX
  MX --> MW["MixWaveProvider\nIWaveProvider (Span<byte>)"]
  MW --> WP["WasapiPlayer\n共享模式 · 指定延迟"]
  WP --> OUT["虚拟声卡播放端\nCABLE Input"]
  OUT -. 虚拟声卡内部通道 .-> CAP["虚拟声卡录音端\nCABLE Output"]
  CAP --> GAME["游戏麦克风输入"]
```

> 一个引擎实例只会有一种「电脑声音源」：整台设备 loopback **或** 指定应用 loopback。麦克风始终可以独立启用/静音。

### 采集：NAudio 3.4 `WasapiRecorder`

NAudio 3.4 提供了新的录制器和构建器。`CapturePipeline` 用统一方式构建三种来源：

| 来源 | 构建方式 |
| --- | --- |
| 麦克风 | `new WasapiRecorderBuilder().WithDevice(device).WithSharedMode().WithFormat(EngineFormat).WithBufferLength(100).Build()` |
| 整台播放设备 | 同上，追加 `.WithLoopbackCapture()`，传入渲染端点 |
| 指定应用 | `new WasapiRecorderBuilder().WithProcessLoopback(pid, ProcessLoopbackMode.IncludeTargetProcessTree).WithSharedMode().WithFormat(EngineFormat).WithBufferLength(100).BuildAsync()` |

`EngineFormat = WaveFormat.CreateIeeeFloatWaveFormat(48_000, 2)`。共享模式下 NAudio / Windows 音频引擎会通过 AutoConvertPcm 把输入转换成该格式，因此不再需要旧版的手动格式归一化、WDL 重采样或声道映射层。`CapturePipeline` 构造时会再验证 `recorder.WaveFormat` 为 48 kHz / 2 声道 / 32-bit float，否则抛出清晰错误。

事件与数据路径：

- `WasapiRecorder.DataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)` 在采集线程上触发；缓冲区只在回调期间有效。`CapturePipeline` 以 `_buffer.AddSamples(buffer)` 复制进 2 秒容量的 `BufferedWaveProvider`（`ReadFully=true`、`DiscardOnBufferOverflow=true`）。
- `CapturePipeline.Read(Span<float>)` 把目标 span 视为字节写入 `BufferedWaveProvider.Read`；数据不足时由 `ReadFully` 补零。这样每次拉取始终得到连续 48 kHz 立体声浮点，不阻塞下游。
- 静音时 WASAPI loopback 不会发包；`ReadFully` + 2 秒缓冲保证仍输出静音而不是结束流。
- `Start()` 调用 `WasapiRecorder.StartRecording()`；`Stop()` 设置 `_stopping` 标志后调用 `StopRecording()`，以避免预期内的 `RecordingStopped` 误报故障。`RecordingStopped` 且不是主动停止时，`Faulted` 事件带中文原因上报给引擎。设备对象由采集管线负责释放，进程 loopback 没有固定端点。
- 构建失败/格式不支持时，静态工厂负责释放已创建的 recorder 和设备。

**按应用捕获的 API 约束**：`WithProcessLoopback` 仅支持 Windows 10 2004（Build 19041）及以上；NAudio 对该方法标注了 `SupportedOSPlatform("windows10.0.19041")`。`AudioEngine.StartCoreAsync` 先用 `OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)` 做守卫，再调用带 `[SupportedOSPlatform]` 标注的 `CapturePipeline.CreateProcessLoopbackAsync`。

**实测行为（Windows 11 Build 26100）**：目标进程被杀死后，NAudio / Windows 不会自动触发 `RecordingStopped`，进程 loopback 继续产生静音。因此 VM 有独立的进程存活看门狗（见下文）。不要假设目标退出等于引擎故障。

### 应用枚举（`DeviceService.GetAudioApplications`）

`AudioApplicationInfo(uint ProcessId, string DisplayName, string ProcessName, bool IsPlaying)`。列表来源是两部分并集：

1. 所有活跃渲染端点上的 `AudioSessionManager.Sessions`，筛选 `State == AudioSessionStateActive`、`IsSystemSoundsSession == false`、PID 非 0 且不是 GVFG 自身；这些应用标记为「正在播放」（`IsPlaying=true`）。
2. `Process.GetProcesses()` 中拥有非空 `MainWindowTitle` 的进程（跳过 SessionId 为 0 的会话与自身），标记为「运行中」。

显示名取窗口标题（若为空则取进程名），并按 PID 去重：同一 PID 只要出现在活跃音频会话里就保持「正在播放」。排序为「正在播放」优先，再按显示名、PID。某些最小化到托盘且没有活跃音频会话的应用可能暂时不会出现；用户先让它开始播放再刷新即可。语音会话/窗口标题来自不可信的应用元数据，仅作为 UI 文本展示，不参与命令执行。

`ApplicationChoice`（App 层）把每项包装为 ComboBox 数据：`Id`（PID 字符串或 `none`）、`ProcessId`、`ProcessName`、`Name`、`Detail`、`Badge`。

### 陈旧的桌面会话？——环境差异

在受限的自动化会话中，`Process.MainWindowTitle` 可能为空，只有活跃音频会话能被枚举到。正常桌面会话下两部分都应工作；物理真机/交互式桌面验证列入发布检查清单。核心「正在播放」来源不依赖窗口标题。

## 变声链（`VoiceFxSampleProvider`）

输入为单声道 48 kHz（`StereoToMonoSampleProvider` 把麦克风的左右声道各取 0.5 相加）。`Configure(VoiceParameters, enabled)` 可从 UI 线程调用；参数在音频线程下一次 `Read` 时原子应用。

- **直通**：关闭或参数与 `VoiceParameters.Dry` 等价时，直接返回源采样。
- **变调**：仅当音高比率与 1 相差超过 0.2% 时创建 `SmbPitchShiftingSampleProvider(source, fftSize: 1024, osamp: 4, pitchFactor)`；其余阶段逐采样处理。
- **滤波**：`BiquadFilter` 实现 RBJ cookbook 高低通、低架/高架搁架；双精度、转置直接 II 型；截止无效或增益为 0 时旁路。
- **非线性**：环形调制 `x * ((1-mix) + sin(phase)*mix)`；过载使用归一化 `tanh`，结果限制在 ±1。
- **回声**：1 秒环形缓冲；环形读指针为 `write - delay`，写入 `value + delayed * feedback`，输出叠加 `delayed * echoMix`。反馈 clamp 到 0–0.75，回声量 clamp 到 0–0.8。
- **输出**：dB 增益；效果链结果限制在 ±4，最终由混音器软限幅。
- 预设通过 `VoiceParameters.ApplyTuning(VoiceTuning)` 叠加四个用户偏移（音高 ±6、冷暖 ±6、回响 +0–0.35、过载 +0–0.30）并 clamp。预设与参数均为不可变 record。

NAudio 3.4 的 `ISampleProvider.Read(Span<float>)` 接口替代了旧的 `(float[], offset, count)`；`VoiceFxSampleProvider` 已采用 Span 形式。所有预设在 `VoicePresetCatalog.All` 中数据驱动。

## 混音器（`AudioMixer`）

- 固定格式：48 kHz、2 声道、IEEE float32。`Read(Span<float>)`。
- 运行时设置是不可变 `RuntimeAudioSettings` record；`UpdateRuntime` 在锁内替换引用并调用 `VoiceFx.Configure`。音频线程每次 `Read` 取一次快照。
- 每次 `Read`：
  1. 清零输出 span；
  2. 若存在系统来源，调用 `_systemSource.Read(systemScratch)`，不足部分清零；按系统增益更新电平表并叠加到输出；未启用时仍读取排空，增益为 0；
  3. 若存在麦克风，调用 `_voiceFx.Read(micScratch)`（传入整段帧数），测量后按麦克风增益居中叠加到左右（静音时仍排空并测量）；
  4. 应用主增益，逐采样 `AudioMath.SoftLimit`（阈值 -0.8 dBFS、渐近上限 0.999）；
  5. 更新输出电平表。
- 无来源或处于下溢时输出静音。`count` 为奇数时最后一个采样清零。
- `MixWaveProvider.Read(Span<byte>)` 通过 `ArrayPool<float>` 借出临时缓冲；调用 `_mixer.Read(samples)`，将浮点字节复制到输出 byte span，尾部不完整帧清零，始终返回 `buffer.Length`，保证 `WasapiPlayer` 不会因为短读而提前结束。`WaveFormat` 为 48 kHz / 2 声道 float。

### 输出：`WasapiPlayer`

`WasapiPlayerBuilder().WithDevice(outputDevice).WithSharedMode().WithLatency(latencyMs).Build()`，随后 `PlaybackStopped +=`、`Init(new MixWaveProvider(mixer))`、`Play()`。由 `PlaybackStopped` 报错或设备移除时 `TriggerFault`。引擎仍持有并释放 `outputDevice`。旧版 `WasapiOut` 在 NAudio 3.4 中已标记 obsolete，未在项目中使用。

20 / 30 / 60 ms 三个 UI 延迟档位及 clamp 范围 10–200 ms 均已在本机真机冒烟中成功初始化。

## 引擎生命周期（`AudioEngine`）

```mermaid
stateDiagram-v2
  [*] --> Stopped
  Stopped --> Starting: StartAsync
  Starting --> Running: StartCoreAsync 成功
  Starting --> Faulted: 校验 / 构建 / 启动错误
  Running --> Stopping: StopAsync
  Running --> Faulted: 输出中断 / 采集 RecordingStopped
  Faulted --> Stopping: StopAsync
  Faulted --> Starting: StartAsync（重试）
  Stopping --> Stopped: CleanupCore
```

关键点：

- `_lifecycle`（`SemaphoreSlim`）串行化启动/停止；`StartCoreAsync` 在线程池上运行，因此可在 Process Loopback 的 `BuildAsync` 上异步等待而不阻塞 UI。
- `AudioEngineOptions`：`OutputDeviceId`、`SystemPlaybackDeviceId`、`MicrophoneDeviceId`、`LatencyMilliseconds`、`SystemCaptureMode`（`PlaybackDevice` / `Application`）、`SystemProcessId`。
- **校验**：
  - 输出 ID 不能为空；
  - 设备模式：来源设备不能与输出端点相同（防止回环啸叫）；来源为空时允许只输出静音或麦克风；
  - 应用模式：`SystemProcessId` 必须非空且非 0；必须是 Windows 10 2004+；`SystemPlaybackDeviceId` 被忽略；
  - 延迟 clamp 到 10–200 ms。
- 启动顺序：打开输出端点（`DeviceService.OpenDevice` 校验 DataFlow）→ 构建系统来源（设备/应用）→ 构建麦克风来源（若有）→ 构建变声/混音 → 构建 `WasapiPlayer` 并 `Init` → 在 `_runtimeGate` 内赋字段并应用运行时设置 → `Start` 两路采集 → `Play`。
- 生命周期中的所有权：`CapturePipeline` 拥有传入的 `MMDevice`（含构建失败路径）；`outputDevice` 由引擎释放；赋字段前的失败在本地清理，赋字段后的失败调用 `CleanupCore`。
- `CleanupCore` 先取走字段，再依次停止/释放 `WasapiPlayer`、系统采集、麦克风采集、输出设备；输出停止期间 detach 事件，避免误报。状态置 `Stopping` 后预期内停止事件被忽略。
- **故障路径**：输出 `PlaybackStopped` 或采集 `Faulted` 在 `Running` 状态下调用 `TriggerFault`：置 `Faulted`、保存 `LastError`、触发 `StateChanged`，并 fire-and-forget 一个 `Task.Run` 等待 `_lifecycle` 后清理资源。用户点击「重新启动」会再次 `StartAsync`；`StopAsync` 可把 `Faulted` 正常变为 `Stopped`。
- 错误翻译：`COMException` 的常见 HRESULT（不支持格式/设备独占/设备不可用/拒绝访问）转为中文提示；其他异常拼装为 `AudioEngineException`。
- 退出：`Dispose` 先 `StopAsync().GetAwaiter().GetResult()`，失败时兜底 `CleanupCore`，最后释放 semaphore。

## ViewModel、界面与线程模型

- WPF UI 线程拥有 `MainViewModel` 和三个 `DispatcherTimer`：33 ms 电平轮询、Toast 自动关闭、450 ms 设置防抖保存。
- `AudioEngine.StateChanged` / 采集回调来自引擎线程；ViewModel 用 `Dispatcher.BeginInvoke` 切回 UI 线程后再更新状态或弹 Toast。
- `_operationGate` 串行化启停与设备/捕获范围/应用切换重启：切换选择后，后台任务先等 160 ms 防抖，再在锁内判断是否 Running，`StopAsync` 后用当前选项 `StartAsync`。若新选择无效（例如应用模式没有应用、来源设备等于输出），则停在 Stopped 并显示中文错误。
- **捕获范围**：`MainViewModel.SystemCaptureMode` 绑定到调音台两个 `RadioButton`（样式 `SegmentRadioStyle`、`GroupName=CaptureScope`），通过 `SetCaptureModeCommand` 切换。切到应用模式且没有选中应用时，会枚举应用并默认选择第一项（排序保证正在播放的应用优先）。
- **应用选择**：`ApplicationChoices` + `SelectedApplication`。切到应用模式、刷新应用、启动时都会调用 `PopulateApplicationChoices`：按 PID → 进程名匹配旧选择；可配置在缺失时点选第一个应用。设置保存 `systemCaptureMode`、`systemApplicationProcessId`、`systemApplicationProcessName`。
- **进程存活看门狗**：`OnMeterTimerTick` 每 60 个 tick（约 2 秒）在「运行中 + 应用模式 + 系统来源启用 + 有 PID」时检查目标是否仍存活。若 PID 消失，对同一 PID 只弹一次错误 Toast 提醒用户刷新并重选；不强制停止引擎（静音状态由混音器保持），用户选择其他应用时会走重启路径恢复。PID 复用导致的极端情况下 Toast 可能不出现/误报，但不会执行目标进程代码。
- **输入/输出派生字段**：`IsSystemRouteInvalid` 仅在设备模式有意义；`SourceChainTitle` 在应用模式下显示「指定应用」作为短标签；`EchoTipText`、`SystemSourceDescription` 随模式切换；`CanToggleEngine` 在应用模式要求已选应用、在设备模式要求不构成回环。
- **设置**：`SettingsService` 默认读写 `%APPDATA%\GVFG\settings.json`（`GVFG_DATA_DIR` / `GVFG_LOG_FILE` 仅开发用覆盖）；若该目录不可写，会按顺序尝试 `%LOCALAPPDATA%\GVFG`、`<exe 目录>\Data`、`%TEMP%\GVFG`，选择第一个实际可写的目录，并在设置页展示。新增 `ThemeMode` 保存深浅主题。保存使用临时文件 + `File.Move(overwrite: true)` 原子写入，失败只记录 `LastError`。
- **全局热键**：`GlobalHotkeyService` 用 `RegisterHotKey`（`MOD_CONTROL|MOD_ALT|MOD_NOREPEAT`）注册 `Ctrl+Alt+M` / `Ctrl+Alt+V`，`HwndSource` 钩子接收 `WM_HOTKEY`。`SetEnabled` 返回是否二者都注册成功，状态文字会区分哪个快捷键被占用。快捷键在设置页可关闭。
- **托盘**：`TrayIconService` 包装 WinForms `NotifyIcon`；关闭窗口默认 `Hide()`，广播继续；托盘菜单提供显示、启停、切换音色、退出；气泡提示只显示一次。窗口/应用退出时由 `MainWindow.Closed` 和 `App.OnExit` 负责保存设置与释放资源。
- **窗口**：无边框 `WindowChrome`（自绘标题栏/窗口按钮）+ DWM 暗色/圆角属性；`WindowStyle=None`、`ResizeMode=CanResize`。
- **单实例**：`App.OnStartup` 在创建 `MainViewModel` 之前用 `Local\\GVFG.SingleInstance.v1` 命名 `Mutex` 判断主实例；主实例创建 `Local\\GVFG.Activate.v1` 自动重置事件并在窗口显示后启动后台监听线程。后续启动的副本不创建窗口/引擎，调用 `AllowSetForegroundWindow`、给事件发信号后立即退出（退出码 0）。主实例收到信号后通过 Dispatcher 调用 `MainWindow.ShowFromExternalActivation()`：恢复显示（含隐藏到托盘/最小化的情况）、置前并 `SetForegroundWindow`。`App.OnExit` 释放互斥体与事件。该机制按 Windows 会话隔离（`Local\\`），不阻止其他用户会话各自的实例。
- **托盘**：`TrayIconService` 使用 WinForms `NotifyIcon`，图标优先从内嵌资源 `Assets/gvfg.ico` 加载；上下文菜单含「显示 GVFG」「开始广播/停止广播」「切换下一种音色」「退出 GVFG」。关闭窗口默认隐藏到托盘；右键「退出 GVFG」设置 `_allowClose` 后关闭主窗口，由 `OnExit` 释放引擎、热键和托盘。托盘创建失败/成功会写入 `gvfg.log`；UI QA 通过反射核对 `NotifyIcon.Visible` 与菜单项。
- **托盘权限隔离（v0.3.4）**：`ProcessIntegrity` 比较当前进程与 `Shell_TrayWnd` 所属进程的完整性级别。Windows 会静默拦截低完整性进程发给高完整性任务栏的 `Shell_NotifyIcon`（测试方法：`NIM_MODIFY` 返回 false、`Shell_NotifyIconGetRect` 返回 E_FAIL），WinForms `NotifyIcon.Visible` 此时仍为 true，不能作为成功判据。若任务栏权限更高，主窗口 `Loaded` 时询问是否以管理员身份重启（`Verb=runas`，参数 `--elevated-restart`）；新进程在 `TryBecomePrimaryInstance` 中等待旧实例释放互斥体最多 10 秒。点「否」继续普通权限，但不会有托盘图标。测试可用 `GVFG_DISABLE_TRAY_ELEVATION_PROMPT=1` 或非 `GVFG.exe` 进程名抑制弹窗。
- **界面结构**：
  - `MainWindow.xaml`：侧栏、标题栏、五个叠加页面（`CurrentPageKey` + `PageVisibility` 转换器切换）、Toast、隐私标记。侧栏只绑定 `SidebarNavItems`（开始 / 变声工坊 / 设置）；`NavItems` 还包含可从首页按钮进入的「高级调音」与「使用指南」。
  - 视图：`HomeView`（默认的「开始」一键开播首页，单一主按钮与两个来源开关）、`DashboardView`（高级调音，保留全部细调能力）、`VoiceLabView`（变声工坊）、`GuideView`（使用指南）、`SettingsView`（设置）。
  - **首次启动自动配置**：`InitializeFromSettings` 在设置文件不存在且已有虚拟声卡时调用 `ApplyQuickDefaults`：选虚拟输出；若存在 `IsPlaying` 的应用，切到应用捕获、选中该应用并打开电脑声音；若只有运行中的应用，则预选应用但保持电脑声音关闭。已有设置不做任何自动改写。
  - **虚拟声卡热发现**：没有虚拟输出且未在广播时，`OnMeterTimerTick` 每约 2 秒（60 tick）调用 `PollForVirtualCable`，轻量枚举设备；发现虚拟声卡后刷新设备/应用并调用 `ApplyQuickDefaults`，弹出一次性提示，不要求用户重启或手动设置。HomeView 缺声卡状态只显示「下载免费版（官方）」（`OpenVbCableSiteCommand`，直接访问官方免费标准版下载包）与「已安装，刷新设备」。
  - **主题**：`App.xaml` 在顶层依次合并 `Themes/Colors.xaml` 与 `Themes/Controls.xaml`；`ThemeService` 在运行时替换顶层的颜色字典（`Colors.xaml` 深色 / `ColorsLight.xaml` 浅色），用 Remove + Insert 触发 WPF 资源失效通知。**不要把颜色字典再嵌套进 `Controls.xaml`**：那样只有部分动态资源会刷新，真实窗口切换浅色时会仍保持深色，还可能留下白色的选中/按钮外观。XAML 中的画刷引用均使用 `DynamicResource`；模板里的字面色被提升为 `Literal…Brush` 主题 token。字体 key 保留在 `Controls.xaml`。主题保存在 `AppSettings.ThemeMode`，由顶栏太阳 / 月亮或设置页「浅色模式」开关修改。`DashboardView` 页头「← 返回首页」调用 `NavigateCommand("home")`，`Navigate` 对只存在于 `SidebarNavItems` 的 `home` 做专门查找。
  - **VB-CABLE 下载**：`VbCableDownloadService` 用 `HttpClient` 下载 `https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip` 到设置目录的 `downloads` 子目录，解压后以 `Verb="runas"` 启动 `VBCABLE_Setup_x64.exe`（UAC 由官方安装程序触发），不再调用默认浏览器，避免 Edge 已提权实例的弹窗。下载失败时显示错误并给出浏览器官网回退按钮；测试可用 `GVFG_SKIP_INSTALLER_LAUNCH=1` 跳过启动安装程序。
  - 样式：`Themes/Controls.xaml`；卡片、按钮、ComboBox、Slider、ToggleSwitch、SegmentRadio、ProgressBar 电平条、细滚动条均为自定义样式。

## 诊断、隐私与安全

- `AppLog` 追加生命周期/异常信息到设置目录下的 `gvfg.log`（默认 `%APPDATA%\GVFG`，不可写时遵循上面的回退顺序；或 `GVFG_LOG_FILE`），不含音频、用户输入或设备枚举快照。异常堆栈可能包含本机路径；分享前请自查。
- 启动异常会记录、弹窗并 `Shutdown(1)`；Dispatcher 未处理异常会记录、弹窗并 `Handled=true`；AppDomain 未处理异常只记录。
- 应用代码不包含网络客户端或遥测；外链（VB-Cable 官网、Windows 声音设置）仅由用户点击后通过 `Process.Start(UseShellExecute=true)` 交给系统默认程序。
- 应用清单使用 `asInvoker`，不需要也不会请求管理员权限；不包含驱动。第三方虚拟声卡由用户自行安装。
- Process Loopback 只读取目标应用的渲染音频，不注入进程、不执行目标代码；应用元数据（标题、进程名）仅作文本展示。对不可信的进程名/标题，不将其用作路径或命令。

## 启动、分发与受限会话

发布包是**免临时解压**的可移植目录：除了 `GVFG.exe`，旁边还有 5 个 WPF / VC 原生 DLL（`PresentationNative_cor3.dll`、`wpfgfx_cor3.dll`、`D3DCompiler_47_cor3.dll`、`PenImc_cor3.dll`、`vcruntime140_cor3.dll`）。exe 内仍包含 .NET 托管程序集与运行时，因此目标机器不需要另装 .NET，而启动时也不需要先向 `%TEMP%` 解压。

v0.2.0 曾使用完全自解压单文件（`IncludeNativeLibrariesForSelfExtract=true` + `EnableCompressionInSingleFile=true`）。它在受限或沙箱化会话中会因默认 `%TEMP%` 不可写而在应用代码运行前就退出（实测退出码 `-2147450721`），表现为「双击无反应、无日志、无进程」。因此 v0.2.1 起构建脚本固定使用 `IncludeNativeLibrariesForSelfExtract=false` / `EnableCompressionInSingleFile=false` 并把 5 个 DLL 与 exe 一起打包；`scripts/build.ps1 -Publish -Package` 会复制整个发布目录。

`SettingsService` 在构造时按上述顺序挑选第一个可写目录（仅对默认路径生效；显式目录或 `GVFG_DATA_DIR` 不参与回退），因此即使在 AppData 被锁定的环境中设置和启动日志也能工作。

## 测试策略

- **自动化单元测试** `tests/Gvfg.Core.Tests`（27 项）：音频数学/限幅，预设目录/调优/透明判定，双二阶滤波频响，变声直通、运行时启停、回声时间/反馈、变调基频 440→880 Hz、环形调制、过载边界与单声道校验，电平表，混音求和/静音排空/限幅/电平，`MixWaveProvider` 字节填充与格式，设备名称提示，应用模式缺少 PID 的快速失败。
- 测试不依赖真实声卡；Process Loopback、WasapiRecorder/WasapiPlayer 实际行为通过开发期冒烟与发布前人工清单验证。
- **开发期真机冒烟结果（Windows 11 Build 26100，本机 Realtek/HyperX/NVIDIA 端点）**：
  - 麦克风采集、整台设备 loopback、真实 440 Hz loopback 信号到达电平表与输出；
  - 20 / 30 / 60 ms 输出档位均能启动；
  - Process Loopback：只捕获选中测试音进程；第二个独立应用（880 Hz）同时播放时系统电平不增加；杀死目标进程后电平归零、引擎仍为 Running、另一个应用不受影响；
  - 不存在的输出设备/缺少应用时干净失败。
- **开发期 UI QA**：在真实显示的窗口内进行 85 项检查（首页默认进入与首次自动配置、侧栏精简、主按钮绑定、控件绑定、ComboBox 弹层宽度、滑块、开关、预设按钮/命令、捕获范围切换、应用选择、设置持久化、**运行时深浅主题切换与恢复、主题持久化、返回首页、托盘服务与菜单**，以及模拟「运行中安装虚拟声卡→自动发现→自动配置→可立即开播」）；UI QA 会直接读取真实窗口元素的前景色并在切到浅色后截屏核对。另做真实多进程测试：关闭到托盘后再启动，新进程退出码 0 且只保留 1 个 GVFG，原窗口恢复；第三次启动同样只保留 1 个。离屏渲染覆盖新首页、调音台、变声、指南、设置与首次启动的深/浅色页面（1380×880、1380×720、1120 高），并检查 WPF 绑定警告为零。本地工具脚本不提交。

## 扩展指南

### 增加一个音色

1. 在 `VoicePresetCatalog.All` 添加 `VoicePreset`：唯一 `Id`、中文名、Tagline、单字图标、强调色 hex、`VoiceParameters`。
2. 如需新 DSP 阶段，在 `VoiceParameters` 增加字段，在 `VoiceFxSampleProvider.ApplyPendingConfiguration` 构建状态，在 `ProcessSample` 处理，并更新 `IsTransparent`。
3. 补测试与 README 音色表。界面自动由数据生成。

### 改进按应用捕获

- 在 `DeviceService.GetAudioApplications` 扩展应用枚举（例如合并子进程、补充应用图标、监听音频会话事件）。保持列表对象不可变、最多几百项，避免在 UI 线程频繁枚举。
- 让列表自动刷新时可复用 `RefreshApplications` 的抑制重启 + 变化检测模式；不要在 `SelectedItem` setter 中直接同步启停引擎。
- 若希望应用退出时自动停止广播，在 `MainViewModel` 看门狗中把「提示」改为调用 `ToggleEngineCommand`/`StopAsync`，但要给用户明确提示并避免重复触发。
- 测试 `ProcessLoopbackMode.IncludeTargetProcessTree` 对浏览器/Electron 等多进程应用的实际覆盖；必要时提供「排除目标进程树」模式或让用户选择子进程。
- 新版 Windows 的音频会话行为可能变化；不要硬编码 PID 或进程名白名单。

### 内置素材 / 音效板（计划）

在 `Gvfg.Audio` 增加一个 `ISampleProvider`（如 `ClipPlayerSource`），持有已解码为 48 kHz 立体声浮点的片段，挂到 `AudioMixer` 作为第三个混音输入。它与电脑声音/麦克风独立，因此不经过 loopback，也不会带入游戏回声；解码可使用 NAudio 3.4 的读取器（需评估并补充对应包）。UI 侧添加素材列表/播放命令与持久化路径；注意文件路径与用户隐私，只读取用户显式选择的文件。

### 自带虚拟声卡驱动

未在 v0.2 中引入。需要独立验证：WDK 构建、内核签名与 EV 证书、安装/卸载权限与清理、Windows Update 兼容、驱动认证、不同音频栈、卸载后端点清理、许可。先做独立 PoC 与安全评估，再决定自研或与合适的开源实现协作。

## 已知风险与待办

- 按应用捕获只在 Windows 11 Build 26100 上真机验证；Windows 10 2004 的行为和 UI 可用性需要实测。
- 应用列表在受限/非交互会话中可能拿不到 `MainWindowTitle`，只剩活跃音频会话；正常桌面会话需人工确认。
- 进程退出后采集不会自动响应 `RecordingStopped`（已实测），依赖 VM 看门狗提示；PID 复用可能造成不准确提示。
- 除 48 kHz float 外的采集/输出格式依赖 NAudio AutoConvertPcm；其他硬件/独占模式/特殊编码蓝牙设备需更多验证。
- `TriggerFault` 的清理任务 fire-and-forget；极短时间内的故障→重启由 `_lifecycle` 串行化，但清理任务中的异常不会上报，可后续改为日志化 Task。
- 变声音色尚未经大规模主观听感评测；DSP 测试只验证客观行为。
- 全局快捷键固定为两组；冲突只做提示，自定义在路线图中。
- UI 文案内嵌简体中文，尚未资源化。
