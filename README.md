<div align="center">
  <img src="docs/images/icon.png" width="104" alt="GVFG 图标" />
  <h1>GVFG · Get Voice For Game</h1>
  <p><strong>让电脑里的声音，成为你的游戏麦克风。</strong></p>
  <p>把系统音频、真实麦克风和实时变声混合成一路游戏能直接识别的虚拟麦克风。</p>
  <p>
    <img alt="Platform: Windows 10/11 x64" src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-3D7EFF?style=flat-square" />
    <img alt="License: MIT" src="https://img.shields.io/badge/license-MIT-4EE2A5?style=flat-square" />
    <img alt="Version: 0.3.4" src="https://img.shields.io/badge/version-0.3.4-8A6CFF?style=flat-square" />
    <img alt="Local only" src="https://img.shields.io/badge/audio-local%20only-44D9EB?style=flat-square" />
    <img alt="CI" src="https://github.com/luokerking/GVFG/actions/workflows/ci.yml/badge.svg?branch=main" />
  </p>
</div>

[English](README.en.md) · [使用指南](docs/USER_GUIDE.md) · [架构设计](docs/ARCHITECTURE.md) · [开发文档](docs/DEVELOPMENT.md) · [路线图](ROADMAP.md) · [参与贡献](CONTRIBUTING.md)

[下载最新版](https://github.com/luokerking/GVFG/releases/latest) · [问题反馈](https://github.com/luokerking/GVFG/issues) · [参与讨论](https://github.com/luokerking/GVFG/discussions)

![GVFG 一键开播首页](docs/images/home.png)

## 这是什么

打 FPS 时想开麦放歌、放一段整活音频，或者换一种声线和队友聊天？游戏内的语音系统通常只认「录音设备」，而 Kook、Discord 这类语音软件的频道只存在于软件内部，音乐没法直接进游戏的语音输入。

**GVFG（Get Voice For Game）** 在 Windows 上搭起一座桥：

- 把**电脑声音**采集下来：可以只选一个音乐/视频应用（推荐），也可以采集整台播放设备；
- 叠加经过**实时变声**的真实麦克风；
- 混音、限幅后写入一块虚拟声卡的播放端；
- 游戏只要像平时一样选择虚拟声卡的录音端作为麦克风，按住说话键就能把混好的声音送进局内语音。

它不需要登录账号、没有频道、不经过云端，也不会拦截或修改游戏的语音流量。

> 当前版本是 **v0.3.4**。它依赖已经安装在系统里的虚拟声卡（推荐免费 VB-CABLE 标准版）；首次装好 VB-CABLE 后，GVFG 会自动识别并选好设备与应用，首页只需点一下「开始」。v0.2 的「指定应用」捕获只录音乐或浏览器、不录游戏，直接从源头避免回声。自研虚拟声卡驱动仍在路线图中，见 [ROADMAP.md](ROADMAP.md)。

> **实测反馈（2026-12-26）**：维护者在 **CS2、无畏契约、KOOK** 的语音链路中完成实测，未发现 bug。Windows 10 2004 与更多游戏仍欢迎反馈。

## 功能

- **打开就能用** —— 新首页只有「开始」一个大按钮；首次启动自动选好虚拟声卡输出与正在播放的应用，检测到虚拟声卡安装完成后也会自动刷新、自动配置。细调设置收进「高级调音」。
- **深色 / 浅色主题** —— 右上角太阳 / 月亮图标或「设置 → 浅色模式」可随时切换，立即生效并记住选择。
- **单实例 + 托盘常驻** —— 关闭窗口后再次双击 GVFG 会唤回原来的窗口，不会在后台重复开进程；托盘图标右键「退出 GVFG」会停止广播并完全结束进程。
- **托盘权限检测** —— 如果 Windows 任务栏以管理员权限运行、而 GVFG 是普通权限，系统会拦截托盘图标；GVFG 会提示以管理员身份重启（UAC），重启后托盘图标可用。点「否」可继续当前会话。
- **电脑声音进游戏麦克风** —— 两种捕获范围：**指定应用（推荐）** 只录所选音乐/浏览器及其子进程 (Windows 10 2004+)；**整台播放设备** 捕获所选播放端的全部系统声音。
- **实时变声** —— 8 种开箱即用的音色：原声、小黄人、元气甜妹、磁性大叔、未来机器人、午夜电台、空灵回响、深渊恶魔；点击即切换，不打断广播。
- **自由微调** —— 在当前音色上叠加音高、冷暖、回响、过载四项偏移，一键归零。
- **两路来源独立控制** —— 电脑声音与麦克风可以分别开关、独立调音量；总输出另有一路总增益。
- **48 kHz 立体声混音** —— 48 kHz 浮点内部处理，软拐点限幅防止爆音；默认 30 ms 缓冲，可在 20 / 30 / 60 ms 间选择。
- **全局快捷键** —— `Ctrl + Alt + M` 启停广播，`Ctrl + Alt + V` 切换下一种音色。
- **托盘常驻** —— 关闭窗口时最小化到系统托盘，广播不中断；双击托盘图标返回。
- **设备热刷新** —— 打开 GVFG 后安装好虚拟声卡，它会自动检测并选中，无需重启；插上耳机也能随时刷新。
- **本地设置持久化** —— 记住你的设备、捕获范围、所选应用、音量、音色和微调；所有音频只在本机流转。
- **内置上手指南** —— 三步安装、正确接法速查、回声避坑和常见问题。

## 快速开始

### 1. 准备虚拟声卡（只需一次）

Windows 不允许普通程序凭空创建麦克风，所以先安装一块虚拟声卡。[VB-CABLE 标准版](https://vb-audio.com/Cable/) 是 Donationware：**个人使用免费，捐赠自愿**（公司 / 专业用途需按官方许可购买）。首页的「下载免费版（官方）」按钮由 GVFG 直接从 vb-audio.com 下载标准版、解压并打开官方安装程序（不会再经过 Edge，也不需要购买 A+B 等扩展套餐）。安装后会出现两个端点：

- `CABLE Input (VB-Audio Virtual Cable)`：播放端，**GVFG 往这里写**；
- `CABLE Output (VB-Audio Virtual Cable)`：录音端，**游戏从这里读**。

> 听到 `Input` / `Output` 容易选反：记住「GVFG 写 Input，游戏读 Output」。GVFG 也兼容 VoiceMeeter、Virtual Audio Cable 等名字里带有虚拟声卡关键字的端点；也可以在输出下拉框中手动选择。

### 2. 在 GVFG 里启动广播

1. 下载并解压 [GVFG-v0.3.4-win-x64.zip](https://github.com/luokerking/GVFG/releases/download/v0.3.4/GVFG-v0.3.4-win-x64.zip)。解压后请保留整个文件夹，双击其中的 `GVFG.exe`（它需要和同目录的 5 个原生 DLL 放在一起）；无需另装 .NET。
   > 请认准发布包解压出的文件夹，或 `dist/GVFG/`（约 150 MB）。`src/**/bin`、`obj` 下的同名文件只有约 200 KB，是给开发工具使用的中间产物，需要本机预装 .NET 10 桌面运行时，不能当成发布版直接运行。
2. 如果还没装虚拟声卡，首页只显示 **下载免费版（官方）**。GVFG 会从官方下载标准版、解压并打开官方安装程序（会弹一次管理员确认）；安装完成后回到 GVFG，它会自动发现 `CABLE Input` 并完成全部设备选择，无需重启或手动刷新。
3. 在音乐或浏览器里播放声音。GVFG 首次启动会自动选中正在播放的应用、打开电脑声音，并选用系统默认麦克风。
4. 点首页的大按钮 **开始**。想换应用、调音量或换声线，再点右下角的「高级调音」或「全部音色与微调」；日常使用不需要进去。

### 3. 在游戏里选麦克风

进入游戏 → 设置 → 音频 / 语音 → 语音输入麦克风，选择 **CABLE Output (VB-Audio Virtual Cable)**。按住游戏里的说话键或使用自由麦，队友就能听到混合后的声音。

**一句话速查：**

| 位置 | 选择 |
| --- | --- |
| GVFG 电脑声音来源 · 默认 | 自动选择正在播放音乐/视频的应用（只录它，不录游戏） |
| GVFG 电脑声音来源 · 备选 | 整台播放设备 → 音乐实际播放到的设备 |
| GVFG 虚拟麦克风输出 | `CABLE Input` |
| 游戏语音输入麦克风 | `CABLE Output` |

### 快捷键

| 快捷键 | 动作 |
| --- | --- |
| `Ctrl + Alt + M` | 启动 / 停止广播 |
| `Ctrl + Alt + V` | 切换到下一种音色（切到「原声」会自动关闭变声） |

快捷键可以从「设置 → 全局快捷键」关闭；若被其他程序占用，设置页会显示提示，主界面的按钮和调音台始终可用。

## 回声？默认就只录你选的应用

GVFG 默认使用「只录一个应用」，选中正在放音乐或视频的应用（例如音乐播放器或浏览器）。GVFG 使用 Windows 的 Process Loopback 只采集该应用及其子进程的声音，游戏自己的枪声、脚步和队友语音不会进入虚拟麦克风。这个模式需要 **Windows 10 2004（Build 19041）或更高版本**。

如果使用「整台播放设备」模式，则所选播放设备上的**所有**声音都会被采集。当游戏也从同一台设备出声时，请这样避开回声：

1. **把游戏和音乐分到两个播放设备**：例如游戏走耳机，音乐走另一个播放设备，然后让 GVFG 采集音乐所在的那个设备；或
2. **关闭「电脑声音」开关**，只使用麦克风 + 变声器；以及
3. 不要把「电脑声音来源」和「虚拟麦克风输出」选成同一个设备（GVFG 会阻止这样启动并给出提示）。

应用选择支持「正在播放」和「运行中」两类：如果你刚打开音乐软件，先让它开始播放，再点应用下拉框旁的刷新按钮。应用退出后，按当前应用捕获的那一路会静音，GVFG 会提示你刷新并重新选择。完整说明见 [docs/USER_GUIDE.md](docs/USER_GUIDE.md#避开回声)。

## 界面

| 变声工坊 | 使用指南 |
| --- | --- |
| ![变声工坊](docs/images/voice-lab.png) | ![使用指南](docs/images/guide.png) |
| **设置** | **首次启动（未安装虚拟声卡）** |
| ![设置](docs/images/settings.png) | ![首次启动](docs/images/first-run.png) |
| **浅色模式首页** | **高级调音（右上角「← 返回首页」）** |
| ![浅色模式](docs/images/home-light.png) | ![高级调音](docs/images/dashboard.png) |

## 工作原理

```mermaid
flowchart LR
  A["音乐 / 网页 / 系统声音\n整台播放设备或指定应用"] -->|WASAPI loopback\n或 Process Loopback| C["GVFG 混音器"]
  B["真实麦克风"] --> D["实时变声链\n变调 → 滤波 → 饱和 → 回声"] --> C
  C -->|48 kHz 立体声 + 软限幅| E["虚拟声卡播放端\nCABLE Input"]
  E -. "虚拟声卡内部通道" .-> F["虚拟声卡录音端\nCABLE Output"]
  F --> G["游戏语音输入"]
```

1. **采集**：基于 NAudio 3.4 的 `WasapiRecorder`。麦克风走普通录音；电脑声音可选整台播放设备的 loopback，或只针对某个进程树的 Process Loopback；统一由 Windows 自动转换为 48 kHz 立体声浮点。
2. **变声**：只处理麦克风。支持相位声码器变调（NAudio SMB 实现）、高低通、搁架均衡、环形调制、软饱和、延迟回声与输出增益；每路参数都是不可变快照，UI 线程可随时切换。
3. **混音**：按来源增益相加、乘以总增益，再经过透明软拐点限幅，最终输出到所选虚拟声卡的播放端。
4. **游戏**：游戏选择与虚拟播放端配对的录音端，就能像使用普通麦克风一样收到这路声音。

更详细的设计、线程模型和扩展点见 [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)。

## 内置音色

| 音色 | 关键处理 | 适合 |
| --- | --- | --- |
| 原声 | 直通 | 日常开黑 |
| 小黄人 | +8 半音、轻微高频提升与饱和 | 整活、制造气氛 |
| 元气甜妹 | +4.5 半音、提亮、轻微去低频 | 明亮软萌的声线 |
| 磁性大叔 | −4.5 半音、低频提升、高频收敛 | 低沉厚实的声线 |
| 未来机器人 | 带通、55 Hz 环形调制、轻回声 | 机械感、未来感 |
| 午夜电台 | 200–3400 Hz 带通、饱和、短回声 | 复古电台腔 |
| 空灵回响 | +2 半音、185 ms 回声、低通 | 空间感、氛围声线 |
| 深渊恶魔 | −7 半音、27 Hz 环形调制、饱和、回声 | 低沉暗黑的魔音 |

所有预设只是 [VoicePresetCatalog.cs](src/Gvfg.Core/Audio/VoicePresetCatalog.cs) 中的数据，新增音色不需要修改 DSP 代码。变声听感会受麦克风、耳机和游戏语音编码影响；欢迎在体验后反馈，帮助我们继续调校。

## 当前限制

- **依赖外部虚拟声卡**：v0.3 仍不自带虚拟声卡驱动。推荐官方免费的 VB-CABLE 标准版（Donationware，个人使用免费、捐赠自愿）；自研开源驱动正在进行可行性评估，未验证的驱动不会随本项目发布。
- **「整台播放设备」模式的固有回声问题**：请优先使用「指定应用」；旧版 Windows 或特殊应用场景才需要退回设备模式，并按上面的方法分离游戏与音乐的播放设备。
- **应用列表范围**：当前列出有活跃音频会话或带主窗口的应用；最小化到托盘且没有活跃音频会话的应用可能不会出现，让它开始播放并点刷新即可。
- **按应用捕获需要 Windows 10 2004（Build 19041）及以上**；旧版 Windows 只能使用整台播放设备模式。
- **仅支持 Windows 10 / 11 x64**；暂未支持 macOS、Linux、ARM64。
- **没有耳返 / 本地试听**：目前通过游戏内按键说话或查看输出电平来确认效果。
- **音色是实时 DSP 近似**：不是 AI 声纹转换；变调类音色会有约 20–30 ms 的额外分析延迟。音色质量会继续打磨。
- **未签名二进制**：自行构建的发布文件没有代码签名，Windows SmartScreen 可能首次提示；请只从你信任的仓库 Releases 下载并核对 SHA-256。
- **蓝牙设备的延迟偏高**：优先使用有线耳机/麦克风，或在设置里选择「稳定 · 60 ms」。

## 路线图

完整计划见 [ROADMAP.md](ROADMAP.md)。近期重点：

1. **本地音频 / 音效板**：内置播放本地素材，不依赖外部播放器，并可与麦克风混合。
2. **更友好的虚拟声卡引导**：检测、下载引导与安装前后自检。
3. **可自定义快捷键、音色与更多预设**：支持导入/导出。
4. **自研或集成开源虚拟声卡驱动**（需解决签名、安装权限与兼容性验证）。
5. **安装包、签名与自动更新**。

## 从源码构建

需要：Windows 10/11 x64、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)、Git。无需 Visual Studio。

```powershell
git clone https://github.com/luokerking/GVFG.git GVFG
cd GVFG

# 构建、运行 27 项测试，并生成免解压的便携目录版本与发布 zip
.\build.cmd -Configuration Release -Publish -Package
```

只想快速构建并测试：

```powershell
.\build.cmd -Configuration Release
```

`build.cmd` 只是用 `-ExecutionPolicy Bypass` 调用 `scripts/build.ps1`，不会修改系统执行策略。也可以直接运行 PowerShell 脚本：

```powershell
pwsh -ExecutionPolicy Bypass -File ./scripts/build.ps1 -Configuration Release -Publish -Package
```

更多内容： [开发文档](docs/DEVELOPMENT.md) · [发布检查清单](docs/RELEASE_CHECKLIST.md) · [更新日志](CHANGELOG.md)。

## 项目结构

```text
GVFG/
├─ src/
│  ├─ Gvfg.Core/    音频数学、预设、DSP、电平表（纯 .NET，可独立测试）
│  ├─ Gvfg.Audio/   Windows WASAPI 设备、采集、混音、引擎生命周期
│  └─ Gvfg.App/     WPF 界面、ViewModel、设置、托盘、全局快捷键
├─ tests/Gvfg.Core.Tests/   无外部测试框架依赖的确定性测试运行器
├─ docs/            用户指南、架构、开发与发布文档
├─ scripts/         构建与打包脚本
├─ packaging/       发布包内的快速上手文本
└─ tools/           图标生成器等辅助脚本
```

## 贡献

欢迎提交问题、音色预设、文档修正与代码改进。开始前请阅读 [CONTRIBUTING.md](CONTRIBUTING.md) 和 [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)。安全相关问题请按 [SECURITY.md](SECURITY.md) 私下反馈，不要公开粘贴包含个人音频或设备信息的材料。

## 许可证

GVFG 以 [MIT License](LICENSE) 开源，可免费使用、修改和再分发。第三方组件许可见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。VB-CABLE 属于 VB-Audio，本项目不分发、不捆绑它，也不受其赞助或认可。

界面设计参考了两份开源 skill：[Anthropic frontend-design](https://github.com/anthropics/skills/tree/main/skills/frontend-design) 与 [yg2224/app-shell-ui](https://github.com/yg2224/app-shell-ui)：单一品牌强调色、克制的表面层级、每页一个主要任务、首屏完成主操作。它们仅作设计参考，不是运行时依赖。

---

如果 GVFG 让你的开黑多了一点乐趣，欢迎给项目点一颗 Star，或者把你调出的好音色分享回来。
