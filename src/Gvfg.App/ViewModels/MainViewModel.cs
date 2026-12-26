using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Gvfg.App.Infrastructure;
using Gvfg.App.Services;
using Gvfg.Audio;
using Gvfg.Core.Audio;

namespace Gvfg.App.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private const double MaximumGainPercent = 150d;
    private const double MinimumGainPercent = 0d;
    private const string VbCableHintDefault =
        "VB-CABLE 标准版是 Donationware：个人使用免费，捐赠自愿，不是必须充值。下载后运行一次官方安装包（会弹管理员确认），装完这里会自动识别。";
    private static readonly string[] QuickPresetIds = ["original", "minion", "sweet", "uncle", "robot", "radio"];

    private readonly AudioEngine _engine;
    private readonly DeviceService _deviceService;
    private readonly Func<DeviceCatalog> _catalogProvider;
    private readonly Func<IReadOnlyList<AudioApplicationInfo>> _applicationProvider;
    private readonly SettingsService _settingsService;
    private readonly DispatcherTimer _meterTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly List<LatencyChoice> _latencyOptions;

    private GlobalHotkeyService? _hotkeys;
    private bool _initialized;
    private bool _disposed;
    private bool _suppressDeviceRestart = true;

    private readonly NavItem _homeNavItem;
    private NavItem _selectedNavItem;
    private string _currentPageKey = "home";

    private DeviceChoice _selectedSystemDevice;
    private DeviceChoice _selectedMicrophoneDevice;
    private DeviceChoice _selectedOutputDevice;
    private bool _hasAnyVirtualPlayback;
    private ApplicationChoice _selectedApplication;
    private SystemAudioCaptureMode _systemCaptureMode = SystemAudioCaptureMode.PlaybackDevice;

    private bool _systemEnabled;
    private double _systemGainPercent = 85d;
    private bool _microphoneEnabled = true;
    private double _microphoneGainPercent = 100d;
    private double _masterGainPercent = 100d;

    private string _selectedPresetId = VoicePresetCatalog.OriginalId;
    private string _lastEffectPresetId = VoicePresetCatalog.DefaultActiveId;
    private bool _voiceChangerEnabled;
    private VoiceTuning _tuning = VoiceTuning.None;

    private LatencyChoice _selectedLatencyOption;
    private bool _hotkeysEnabled = true;
    private bool _minimizeToTrayOnClose = true;
    private bool _setupBannerDismissed;
    private string _themeMode = ThemeService.Dark;
    private string _hotkeyStatusText = "主窗口就绪后自动注册";
    private bool _hotkeyStatusIsWarning;

    private double _systemLevel;
    private double _microphoneLevel;
    private double _outputLevel;
    private bool _isOutputClipping;

    private string _toastMessage = string.Empty;
    private bool _toastIsError;
    private bool _isToastVisible;
    private int _applicationWatchdogTicks;
    private uint? _applicationExitNotifiedFor;
    private int _setupPollTicks;
    private bool _vbCableDownloadInProgress;
    private string _vbCableDownloadHintText = VbCableHintDefault;
    private bool _showBrowserDownloadFallback;

    public MainViewModel()
        : this(new AudioEngine(), new DeviceService(), new SettingsService())
    {
    }

    public MainViewModel(
        AudioEngine engine,
        DeviceService deviceService,
        SettingsService settingsService,
        Func<DeviceCatalog>? catalogProvider = null,
        Func<IReadOnlyList<AudioApplicationInfo>>? applicationProvider = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _catalogProvider = catalogProvider ?? deviceService.GetCatalog;
        _applicationProvider = applicationProvider ?? deviceService.GetAudioApplications;

        NavItems =
        [
            new NavItem("dashboard", "调音台", "\uE80F"),
            new NavItem("voice", "变声工坊", "\uE720"),
            new NavItem("guide", "使用指南", "\uE897"),
            new NavItem("settings", "设置", "\uE713"),
        ];
        _homeNavItem = new NavItem("home", "开始", "\uE80F");
        SidebarNavItems = [_homeNavItem, NavItems[1], NavItems[3]];
        _selectedNavItem = _homeNavItem;

        _latencyOptions =
        [
            new LatencyChoice(20, "低延迟 · 20 ms", "适合网络和 CPU 状态都很好的时候；出现爆音时改用平衡。"),
            new LatencyChoice(30, "平衡 · 30 ms（推荐）", "默认选择，在实时感和稳定性之间取得平衡。"),
            new LatencyChoice(60, "稳定 · 60 ms", "适合蓝牙耳机、USB 麦克风或电脑负载较高时。"),
        ];
        _selectedLatencyOption = _latencyOptions[1];

        _selectedSystemDevice = DeviceChoice.None("不采集电脑声音");
        _selectedMicrophoneDevice = DeviceChoice.None("不使用麦克风");
        _selectedOutputDevice = DeviceChoice.None("选择虚拟声卡播放端…");
        _selectedApplication = ApplicationChoice.None("选择要捕获的应用…");

        PresetOptions = new ObservableCollection<PresetOption>(
            VoicePresetCatalog.All.Select(preset => new PresetOption(preset)));
        QuickPresetOptions = new ObservableCollection<PresetOption>(
            QuickPresetIds.Select(id => PresetOptions.First(option => option.Id == id)));

        ToggleEngineCommand = new AsyncRelayCommand(ToggleEngineAsync, () => CanToggleEngine);
        CycleVoicePresetCommand = new RelayCommand(CycleVoicePreset);
        SelectVoicePresetCommand = new RelayCommand(parameter => SelectVoicePresetById(parameter as string));
        NavigateCommand = new RelayCommand(parameter => Navigate(parameter as string));
        RefreshDevicesCommand = new RelayCommand(() => RefreshDevices(showToast: true));
        RefreshApplicationsCommand = new RelayCommand(() => RefreshApplications(showToast: true));
        OpenVbCableSiteCommand = new RelayCommand(OpenVbCableSite);
        DownloadVbCableCommand = new AsyncRelayCommand(DownloadVbCableAsync);
        ThemeToggleCommand = new RelayCommand(() => IsLightTheme = !IsLightTheme);
        SetCaptureModeCommand = new RelayCommand(parameter => SetSystemCaptureMode(parameter as string));
        DismissSetupBannerCommand = new RelayCommand(DismissSetupBanner);
        ResetTuningCommand = new RelayCommand(ResetTuning);
        ResetPreferencesCommand = new RelayCommand(ResetPreferences);

        _meterTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33),
        };
        _meterTimer.Tick += OnMeterTimerTick;

        _toastTimer = new DispatcherTimer();
        _toastTimer.Tick += OnToastTimerTick;

        _saveTimer = new DispatcherTimer();
        _saveTimer.Tick += OnSaveTimerTick;

        _engine.StateChanged += OnEngineStateChanged;
        AppSettings settings = _settingsService.Load();
        InitializeFromSettings(settings);

        _meterTimer.Start();
    }

    // ---------------------------------------------------------------------
    // Navigation
    // ---------------------------------------------------------------------

    public IReadOnlyList<NavItem> NavItems { get; }

    /// <summary>The short navigation shown in the sidebar. Detailed pages stay reachable from the home view.</summary>
    public IReadOnlyList<NavItem> SidebarNavItems { get; }

    public NavItem SelectedNavItem
    {
        get => _selectedNavItem;
        set
        {
            if (value is null || !SetProperty(ref _selectedNavItem, value))
            {
                return;
            }

            if (!string.Equals(_currentPageKey, value.Key, StringComparison.Ordinal))
            {
                _currentPageKey = value.Key;
                OnPropertyChanged(nameof(CurrentPageKey));
            }
        }
    }

    public string CurrentPageKey => _currentPageKey;

    public string ToggleShortcutLabel => GlobalHotkeyService.ToggleShortcutLabel;

    public string CycleShortcutLabel => GlobalHotkeyService.CycleShortcutLabel;

    public string FooterVersionText => "v0.3.3 · MIT";

    public string AppVersionText => "0.3.3";

    public string SettingsLocationText => _settingsService.DirectoryPath;

    public RelayCommand NavigateCommand { get; }

    public RelayCommand RefreshDevicesCommand { get; }

    public RelayCommand RefreshApplicationsCommand { get; }

    public RelayCommand OpenVbCableSiteCommand { get; }

    public RelayCommand ThemeToggleCommand { get; }

    public AsyncRelayCommand DownloadVbCableCommand { get; }

    public string VbCableDownloadButtonText => _vbCableDownloadInProgress ? "正在下载…" : "下载免费版（官方）";

    public string VbCableDownloadHintText => _vbCableDownloadHintText;

    public bool ShowBrowserDownloadFallback => _showBrowserDownloadFallback;

    public bool IsLightTheme
    {
        get => _themeMode == ThemeService.Light;
        set
        {
            string requested = value ? ThemeService.Light : ThemeService.Dark;
            if (string.Equals(_themeMode, requested, StringComparison.Ordinal))
            {
                return;
            }

            _themeMode = requested;
            ThemeService.Apply(_themeMode);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThemeToggleTooltip));
            OnPropertyChanged(nameof(ThemeToggleGlyph));
            ScheduleSave();
        }
    }

    public string ThemeToggleTooltip => IsLightTheme ? "切换到深色模式" : "切换到浅色模式";

    public string ThemeToggleGlyph => IsLightTheme ? "\uE708" : "\uE706";

    public RelayCommand SetCaptureModeCommand { get; }

    public RelayCommand DismissSetupBannerCommand { get; }

    // ---------------------------------------------------------------------
    // Devices
    // ---------------------------------------------------------------------

    public ObservableCollection<DeviceChoice> SystemSourceChoices { get; } = [];

    public ObservableCollection<DeviceChoice> MicrophoneChoices { get; } = [];

    public ObservableCollection<DeviceChoice> OutputChoices { get; } = [];

    public ObservableCollection<ApplicationChoice> ApplicationChoices { get; } = [];

    public ApplicationChoice SelectedApplication
    {
        get => _selectedApplication;
        set
        {
            if (value is null || !SetProperty(ref _selectedApplication, value))
            {
                return;
            }

            NotifyInputSelectionChanged();
            ScheduleSave();
            if (IsApplicationCaptureMode)
            {
                TriggerDeviceChangeRestartIfNeeded();
            }
        }
    }

    public bool IsProcessLoopbackSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041);

    public bool IsApplicationCaptureMode => _systemCaptureMode == SystemAudioCaptureMode.Application;

    public bool IsDeviceCaptureMode => !IsApplicationCaptureMode;

    public bool HasApplicationSource => _selectedApplication.ProcessId is not null;

    public bool ShowApplicationMissingHint => IsApplicationCaptureMode && !HasApplicationSource;

    public string EchoTipText => IsApplicationCaptureMode
        ? "当前只采集所选应用（含子进程）的声音。游戏自己的声音不会被带回虚拟麦克风，适合一边打游戏一边放歌。"
        : "提示：整台播放设备的声音都会进虚拟麦克风，游戏若也在该设备出声就会带上回声。换成「指定应用」可避免。";

    public string SystemSourceDescription => IsApplicationCaptureMode
        ? "只采集所选应用的声音，游戏与系统提示音不会混进来。"
        : "捕获所选播放设备的系统声音：音乐、网页、素材。";

    public DeviceChoice SelectedSystemDevice
    {
        get => _selectedSystemDevice;
        set
        {
            if (value is null || !SetProperty(ref _selectedSystemDevice, value))
            {
                return;
            }

            NotifyInputSelectionChanged();
            ScheduleSave();
            TriggerDeviceChangeRestartIfNeeded();
        }
    }

    public DeviceChoice SelectedMicrophoneDevice
    {
        get => _selectedMicrophoneDevice;
        set
        {
            if (value is null || !SetProperty(ref _selectedMicrophoneDevice, value))
            {
                return;
            }

            NotifyInputSelectionChanged();
            ScheduleSave();
            TriggerDeviceChangeRestartIfNeeded();
        }
    }

    public DeviceChoice SelectedOutputDevice
    {
        get => _selectedOutputDevice;
        set
        {
            if (value is null || !SetProperty(ref _selectedOutputDevice, value))
            {
                return;
            }

            NotifyOutputSelectionChanged();
            ScheduleSave();
            TriggerDeviceChangeRestartIfNeeded();
        }
    }

    public AudioDeviceInfo? OutputDevice => _selectedOutputDevice.Device;

    public AudioDeviceInfo? SystemDevice => _selectedSystemDevice.Device;

    public AudioDeviceInfo? MicrophoneDevice => _selectedMicrophoneDevice.Device;

    public bool HasVirtualOutput => OutputDevice?.IsLikelyVirtual == true;

    public bool IsNonVirtualOutput => OutputDevice is not null && !HasVirtualOutput;

    public bool HasOutputTarget => OutputDevice is not null;

    public string OutputStatusText => HasVirtualOutput ? "已就绪" : HasOutputTarget ? "非虚拟声卡" : "未设置";

    public bool IsSystemRouteInvalid =>
        IsDeviceCaptureMode &&
        SystemDevice is not null &&
        OutputDevice is not null &&
        string.Equals(SystemDevice.Id, OutputDevice.Id, StringComparison.OrdinalIgnoreCase);

    public bool ShowSetupBanner => !_hasAnyVirtualPlayback && !_setupBannerDismissed;

    public bool NeedsVirtualCableSetup => !_hasAnyVirtualPlayback;

    public string CaptureHintText
    {
        get
        {
            AudioDeviceInfo? output = OutputDevice;
            if (output is null)
            {
                return "—";
            }

            return string.IsNullOrWhiteSpace(output.PairedCaptureNameHint)
                ? output.Name
                : output.PairedCaptureNameHint;
        }
    }

    // ---------------------------------------------------------------------
    // Source controls
    // ---------------------------------------------------------------------

    public bool SystemEnabled
    {
        get => _systemEnabled;
        set
        {
            if (!SetProperty(ref _systemEnabled, value))
            {
                return;
            }

            ApplyRuntimeSettings();
            NotifyChainChanged();
            ScheduleSave();
        }
    }

    public double SystemGainPercent
    {
        get => _systemGainPercent;
        set
        {
            double clamped = ClampGain(value);
            if (!SetProperty(ref _systemGainPercent, clamped))
            {
                return;
            }

            OnPropertyChanged(nameof(SystemGainLabel));
            ApplyRuntimeSettings();
            ScheduleSave();
        }
    }

    public string SystemGainLabel => $"{_systemGainPercent:0}%";

    public bool MicrophoneEnabled
    {
        get => _microphoneEnabled;
        set
        {
            if (!SetProperty(ref _microphoneEnabled, value))
            {
                return;
            }

            ApplyRuntimeSettings();
            NotifyChainChanged();
            ScheduleSave();
        }
    }

    public double MicrophoneGainPercent
    {
        get => _microphoneGainPercent;
        set
        {
            double clamped = ClampGain(value);
            if (!SetProperty(ref _microphoneGainPercent, clamped))
            {
                return;
            }

            OnPropertyChanged(nameof(MicrophoneGainLabel));
            ApplyRuntimeSettings();
            ScheduleSave();
        }
    }

    public string MicrophoneGainLabel => $"{_microphoneGainPercent:0}%";

    public double MasterGainPercent
    {
        get => _masterGainPercent;
        set
        {
            double clamped = ClampGain(value);
            if (!SetProperty(ref _masterGainPercent, clamped))
            {
                return;
            }

            OnPropertyChanged(nameof(MasterGainLabel));
            ApplyRuntimeSettings();
            ScheduleSave();
        }
    }

    public string MasterGainLabel => $"{_masterGainPercent:0}%";

    public double SystemLevel
    {
        get => _systemLevel;
        private set => SetProperty(ref _systemLevel, value);
    }

    public double MicrophoneLevel
    {
        get => _microphoneLevel;
        private set => SetProperty(ref _microphoneLevel, value);
    }

    public double OutputLevel
    {
        get => _outputLevel;
        private set => SetProperty(ref _outputLevel, value);
    }

    public bool IsOutputClipping
    {
        get => _isOutputClipping;
        private set => SetProperty(ref _isOutputClipping, value);
    }

    public string SourceChainTitle
    {
        get
        {
            var parts = new List<string>(2);
            if (_systemEnabled && HasSelectedSystemSource)
            {
                parts.Add(IsApplicationCaptureMode ? "指定应用" : "电脑声音");
            }

            if (_microphoneEnabled && MicrophoneDevice is not null)
            {
                parts.Add("麦克风");
            }

            return parts.Count == 0 ? "未启用来源" : string.Join(" + ", parts);
        }
    }

    public string SourceChainDetail
    {
        get
        {
            int count = 0;
            if (_systemEnabled && HasSelectedSystemSource)
            {
                count++;
            }

            if (_microphoneEnabled && MicrophoneDevice is not null)
            {
                count++;
            }

            return count == 0 ? "在下方打开来源开关" : $"{count} 路输入 · 48 kHz";
        }
    }

    private bool HasSelectedSystemSource =>
        IsApplicationCaptureMode ? HasApplicationSource : SystemDevice is not null;

    // ---------------------------------------------------------------------
    // Voice presets and tuning
    // ---------------------------------------------------------------------

    public ObservableCollection<PresetOption> PresetOptions { get; }

    public ObservableCollection<PresetOption> QuickPresetOptions { get; }

    public RelayCommand SelectVoicePresetCommand { get; }

    public RelayCommand CycleVoicePresetCommand { get; }

    public RelayCommand ResetTuningCommand { get; }

    public RelayCommand ResetPreferencesCommand { get; }

    public string SelectedPresetId => _selectedPresetId;

    public VoicePreset SelectedPreset => VoicePresetCatalog.GetOrDefault(_selectedPresetId);

    public string SelectedPresetName => SelectedPreset.Name;

    public string SelectedPresetTagline => SelectedPreset.Tagline;

    public string SelectedPresetGlyph => SelectedPreset.Glyph;

    public SolidColorBrush SelectedPresetAccentBrush => BrushFactory.FromHex(SelectedPreset.AccentHex);

    public SolidColorBrush SelectedPresetSoftBrush => BrushFactory.FromHex(SelectedPreset.AccentHex, 0x2A);

    public SolidColorBrush SelectedPresetBorderBrush => BrushFactory.FromHex(SelectedPreset.AccentHex, 0xA6);

    public bool VoiceChangerEnabled
    {
        get => _voiceChangerEnabled;
        set
        {
            if (value == _voiceChangerEnabled)
            {
                return;
            }

            if (value && SelectedPreset.IsDry)
            {
                VoicePreset fallback = VoicePresetCatalog.GetOrDefault(_lastEffectPresetId);
                if (fallback.IsDry)
                {
                    fallback = VoicePresetCatalog.GetOrDefault(VoicePresetCatalog.DefaultActiveId);
                }

                ApplyPresetSelection(fallback, resetTuning: false, enableVoice: true);
                return;
            }

            _voiceChangerEnabled = value;
            OnPropertyChanged();
            NotifyVoiceChanged();
            ApplyRuntimeSettings();
            ScheduleSave();
        }
    }

    public bool VoiceEffectActive => _voiceChangerEnabled && !SelectedPreset.IsDry;

    public string VoiceToggleStatusText => VoiceEffectActive ? "变声已开启" : "原声直通";

    public string VoiceChainName => VoiceEffectActive ? SelectedPreset.Name : "原声直通";

    public string VoiceChainDetail => VoiceEffectActive ? $"实时变声 · {SelectedPreset.Tagline}" : "你的声音保持原样";

    public double PitchOffset
    {
        get => _tuning.PitchOffset;
        set => SetTuning(_tuning with { PitchOffset = (float)Math.Round(Math.Clamp(value, -6d, 6d), 1) });
    }

    public double WarmthOffset
    {
        get => _tuning.WarmthOffset;
        set => SetTuning(_tuning with { WarmthOffset = (float)Math.Round(Math.Clamp(value, -6d, 6d), 1) });
    }

    public double EchoOffset
    {
        get => _tuning.EchoOffset;
        set => SetTuning(_tuning with { EchoOffset = (float)Math.Round(Math.Clamp(value, 0d, 0.35d), 2) });
    }

    public double DriveOffset
    {
        get => _tuning.DriveOffset;
        set => SetTuning(_tuning with { DriveOffset = (float)Math.Round(Math.Clamp(value, 0d, 0.3d), 2) });
    }

    public string PitchOffsetLabel => MathF.Abs(_tuning.PitchOffset) < 0.05f ? "不变" : $"{_tuning.PitchOffset:+0.0;-0.0} st";

    public string WarmthOffsetLabel => MathF.Abs(_tuning.WarmthOffset) < 0.05f
        ? "平衡"
        : _tuning.WarmthOffset > 0f
            ? $"偏暖 +{_tuning.WarmthOffset:0.0}"
            : $"偏冷 {_tuning.WarmthOffset:0.0}";

    public string EchoOffsetLabel => _tuning.EchoOffset < 0.005f ? "无" : $"+{_tuning.EchoOffset:0.00}";

    public string DriveOffsetLabel => _tuning.DriveOffset < 0.005f ? "无" : $"+{_tuning.DriveOffset:0.00}";

    public bool HasTuning => !_tuning.IsNeutral;

    public string TuningSummaryText
    {
        get
        {
            var parts = new List<string>(4);
            if (MathF.Abs(_tuning.PitchOffset) >= 0.05f)
            {
                parts.Add($"音高 {_tuning.PitchOffset:+0.0;-0.0} st");
            }

            if (MathF.Abs(_tuning.WarmthOffset) >= 0.05f)
            {
                parts.Add(_tuning.WarmthOffset > 0f ? $"偏暖 +{_tuning.WarmthOffset:0.0}" : $"偏冷 {_tuning.WarmthOffset:0.0}");
            }

            if (_tuning.EchoOffset >= 0.005f)
            {
                parts.Add($"回响 +{_tuning.EchoOffset:0.00}");
            }

            if (_tuning.DriveOffset >= 0.005f)
            {
                parts.Add($"过载 +{_tuning.DriveOffset:0.00}");
            }

            return parts.Count == 0 ? "未微调" : string.Join(" · ", parts);
        }
    }

    // ---------------------------------------------------------------------
    // Settings
    // ---------------------------------------------------------------------

    public IReadOnlyList<LatencyChoice> LatencyOptions => _latencyOptions;

    public LatencyChoice SelectedLatencyOption
    {
        get => _selectedLatencyOption;
        set
        {
            if (value is null || !SetProperty(ref _selectedLatencyOption, value))
            {
                return;
            }

            OnPropertyChanged(nameof(LatencyDescription));
            ScheduleSave();
            TriggerDeviceChangeRestartIfNeeded();
        }
    }

    public string LatencyDescription => _selectedLatencyOption.Description;

    public bool HotkeysEnabled
    {
        get => _hotkeysEnabled;
        set
        {
            if (!SetProperty(ref _hotkeysEnabled, value))
            {
                return;
            }

            ApplyHotkeyPreference(announceFailure: true);
            ScheduleSave();
        }
    }

    public string HotkeyStatusText
    {
        get => _hotkeyStatusText;
        private set => SetProperty(ref _hotkeyStatusText, value);
    }

    public bool HotkeyStatusIsWarning
    {
        get => _hotkeyStatusIsWarning;
        private set => SetProperty(ref _hotkeyStatusIsWarning, value);
    }

    public bool MinimizeToTrayOnClose
    {
        get => _minimizeToTrayOnClose;
        set
        {
            if (!SetProperty(ref _minimizeToTrayOnClose, value))
            {
                return;
            }

            ScheduleSave();
        }
    }

    // ---------------------------------------------------------------------
    // Engine / status
    // ---------------------------------------------------------------------

    public AsyncRelayCommand ToggleEngineCommand { get; }

    public EngineState EngineState => _engine.State;

    public bool IsEngineRunning => _engine.State == EngineState.Running;

    public bool IsEngineBusy => _engine.State is EngineState.Starting or EngineState.Stopping;

    public string EngineStateLabel => _engine.State switch
    {
        EngineState.Running => "广播中",
        EngineState.Starting => "启动中",
        EngineState.Stopping => "停止中",
        EngineState.Faulted => "已中断",
        _ => "待机",
    };

    public string EngineHeadline => _engine.State switch
    {
        EngineState.Running => "正在把声音送进游戏麦克风",
        EngineState.Starting => "正在接通音频链路…",
        EngineState.Stopping => "正在安全关闭音频设备…",
        EngineState.Faulted => "音频链路已中断",
        _ => "链路待机，随时可以开播",
    };

    public string EngineSubline
    {
        get
        {
            switch (_engine.State)
            {
                case EngineState.Running:
                    return HasOutputTarget
                        ? $"正在发送到 {OutputDevice!.Name}。进游戏按住说话键即可测试。"
                        : "音频引擎正在运行。";
                case EngineState.Starting:
                    return "正在打开声卡、采集端和变声器…";
                case EngineState.Stopping:
                    return "正在释放音频设备…";
                case EngineState.Faulted:
                    return string.IsNullOrWhiteSpace(_engine.LastError)
                        ? "音频链路中断，请检查设备选择后重试。"
                        : _engine.LastError;
                default:
                    if (IsApplicationCaptureMode && !HasApplicationSource)
                    {
                        return HasOutputTarget
                            ? "还没有选择要捕获的应用。到「电脑声音」里选择一个应用，或刷新应用列表。"
                            : "还没有选择虚拟麦克风输出。先看下面的三步上手指南。";
                    }

                    return HasOutputTarget
                        ? (HasVirtualOutput
                            ? "点击「启动广播」，再在游戏里选择虚拟麦克风即可开麦。"
                            : "当前输出不像是虚拟声卡。安装虚拟声卡后再启动，队友才能听到。")
                        : "还没有选择虚拟麦克风输出。先看下面的三步上手指南。";
            }
        }
    }

    public string StartButtonText => _engine.State switch
    {
        EngineState.Starting => "正在启动…",
        EngineState.Stopping => "正在停止…",
        EngineState.Faulted => "重新启动",
        _ => "启动广播",
    };

    public string StopButtonText => _engine.State == EngineState.Stopping ? "正在停止…" : "停止广播";

    public string QuickStartText => _engine.State switch
    {
        EngineState.Starting => "正在启动…",
        EngineState.Stopping => "正在停止…",
        EngineState.Faulted => "重试",
        _ => "开始",
    };

    public string QuickStopText => _engine.State == EngineState.Stopping ? "正在停止…" : "停止";

    public string HomeHeadline => _engine.State switch
    {
        EngineState.Running => "正在广播，队友已经能听见",
        EngineState.Starting => "正在接通音频…",
        EngineState.Stopping => "正在停止…",
        EngineState.Faulted => "刚才没接通，点一下重试",
        _ => NeedsVirtualCableSetup ? "还差一块虚拟声卡" : "准备好了，点一下就开始",
    };

    public string HomeSubline => _engine.State switch
    {
        EngineState.Running => "进游戏按住说话键，就能听到你选的声音。",
        EngineState.Starting => "正在打开虚拟麦克风、采集和变声…",
        EngineState.Stopping => "正在安全释放音频设备…",
        EngineState.Faulted => string.IsNullOrWhiteSpace(_engine.LastError)
            ? "再次点击开始即可重试。"
            : _engine.LastError,
        _ => NeedsVirtualCableSetup
            ? "装好一次后 GVFG 会自动识别并选好输出，之后就不用再管它。"
            : IsApplicationCaptureMode && !HasApplicationSource
                ? "先在音乐或浏览器里播放声音，再点旁边的刷新按钮选择它。"
                : !HasVirtualOutput
                    ? "当前选的输出不是虚拟声卡，可以在高级调音里更换。"
                    : !_systemEnabled && !_microphoneEnabled
                        ? "电脑声音和麦克风都关着。到高级调音里打开至少一个来源，再点开始。"
                        : "默认用麦克风，加上你选中的电脑声音。需要细调时再打开「高级调音」。",
    };

    public bool CanToggleEngine =>
        _engine.State is not (EngineState.Starting or EngineState.Stopping) &&
        (IsEngineRunning ||
         (OutputDevice is not null &&
          (IsApplicationCaptureMode ? HasApplicationSource : !IsSystemRouteInvalid)));

    public SolidColorBrush EngineStateDotBrush => _engine.State switch
    {
        EngineState.Running => BrushFactory.FromHex("#4EE2A5"),
        EngineState.Starting or EngineState.Stopping => BrushFactory.FromHex("#FFC867"),
        EngineState.Faulted => BrushFactory.FromHex("#FF7080"),
        _ => BrushFactory.FromHex("#7886A0"),
    };

    public string SidebarStatusText => _engine.State switch
    {
        EngineState.Running => "广播中",
        EngineState.Starting => "正在启动",
        EngineState.Stopping => "正在停止",
        EngineState.Faulted => "需要处理",
        _ => "待机",
    };

    public string SidebarStatusDetail => _engine.State == EngineState.Running
        ? "48 kHz · 本地处理中"
        : "48 kHz · 不经过云端";

    public string OutputChainTitle => OutputDevice?.Name ?? "未选择虚拟声卡";

    public string OutputChainDetail => HasVirtualOutput
        ? $"游戏内选择：{CaptureHintText}"
        : HasOutputTarget
            ? "当前端点不是虚拟声卡"
            : "在「虚拟麦克风」卡片中选择输出";

    public string ToastMessage
    {
        get => _toastMessage;
        private set => SetProperty(ref _toastMessage, value);
    }

    public bool ToastIsError
    {
        get => _toastIsError;
        private set => SetProperty(ref _toastIsError, value);
    }

    public bool IsToastVisible
    {
        get => _isToastVisible;
        private set => SetProperty(ref _isToastVisible, value);
    }

    // ---------------------------------------------------------------------
    // Public operations used by window / lifecycle
    // ---------------------------------------------------------------------

    public void AttachHotkeys(GlobalHotkeyService hotkeyService)
    {
        _hotkeys = hotkeyService ?? throw new ArgumentNullException(nameof(hotkeyService));
        _hotkeys.Pressed += OnGlobalHotkeyPressed;
        ApplyHotkeyPreference(announceFailure: false);
    }

    public void SaveSettingsNow()
    {
        if (!_initialized)
        {
            return;
        }

        _saveTimer.Stop();
        _settingsService.Save(CaptureSettings());
    }

    public void FlushForShutdown()
    {
        if (_disposed)
        {
            return;
        }

        _saveTimer.Stop();
        if (_initialized)
        {
            _settingsService.Save(CaptureSettings());
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        FlushForShutdown();
        _disposed = true;
        _meterTimer.Stop();
        _toastTimer.Stop();
        _saveTimer.Stop();

        if (_hotkeys is not null)
        {
            _hotkeys.Pressed -= OnGlobalHotkeyPressed;
        }

        _engine.StateChanged -= OnEngineStateChanged;
        _engine.Dispose();
    }

    // ---------------------------------------------------------------------
    // Initialization, device refresh and settings persistence
    // ---------------------------------------------------------------------

    private void InitializeFromSettings(AppSettings settings)
    {
        bool firstRun = !File.Exists(_settingsService.FilePath);
        if (!VoicePresetCatalog.TryGet(settings.VoicePresetId, out VoicePreset storedPreset))
        {
            storedPreset = VoicePresetCatalog.GetOrDefault(VoicePresetCatalog.OriginalId);
        }

        _selectedPresetId = storedPreset.Id;
        VoicePreset lastEffect = VoicePresetCatalog.GetOrDefault(settings.LastEffectPresetId);
        _lastEffectPresetId = lastEffect.IsDry ? VoicePresetCatalog.DefaultActiveId : lastEffect.Id;
        _voiceChangerEnabled = settings.VoiceChangerEnabled && !storedPreset.IsDry;
        _tuning = ClampTuning(new VoiceTuning(
            (float)settings.PitchOffset,
            (float)settings.WarmthOffset,
            (float)settings.EchoOffset,
            (float)settings.DriveOffset));

        _systemEnabled = settings.SystemEnabled;
        _systemGainPercent = ClampGain(settings.SystemGainPercent);
        _microphoneEnabled = settings.MicrophoneEnabled;
        _microphoneGainPercent = ClampGain(settings.MicrophoneGainPercent);
        _masterGainPercent = ClampGain(settings.MasterGainPercent);
        _hotkeysEnabled = settings.HotkeysEnabled;
        _minimizeToTrayOnClose = settings.MinimizeToTrayOnClose;
        _setupBannerDismissed = settings.SetupBannerDismissed;
        _themeMode = ThemeService.Normalize(settings.ThemeMode);
        ThemeService.Apply(_themeMode);
        _selectedLatencyOption = _latencyOptions
            .OrderBy(option => Math.Abs(option.Milliseconds - settings.LatencyMilliseconds))
            .First();

        _systemCaptureMode =
            IsProcessLoopbackSupported &&
            string.Equals(settings.SystemCaptureMode, "Application", StringComparison.OrdinalIgnoreCase)
                ? SystemAudioCaptureMode.Application
                : SystemAudioCaptureMode.PlaybackDevice;
        IReadOnlyList<AudioApplicationInfo> applications = SafeGetApplications();
        PopulateApplicationChoices(
            applications,
            settings.SystemApplicationProcessId,
            settings.SystemApplicationProcessName,
            chooseDefaultIfMissing: _systemCaptureMode == SystemAudioCaptureMode.Application);

        DeviceCatalog catalog = _catalogProvider();

        string outputId = ResolveOutputId(catalog, settings.OutputDeviceId);
        string systemId = ResolveSystemId(catalog, settings.SystemDeviceId, outputId);
        string microphoneId = ResolveMicrophoneId(catalog, settings.MicrophoneDeviceId);
        ApplyCatalog(catalog, outputId, systemId, microphoneId);

        UpdatePresetSelectionFlags();
        _initialized = true;
        _suppressDeviceRestart = false;
        _engine.UpdateRuntime(BuildRuntime());
        NotifyAllDisplayState();
        if (firstRun)
        {
            ApplyQuickDefaults();
        }
    }

    /// <summary>
    /// Makes a fresh install useful without a setup wizard: pick the virtual cable, prefer an
    /// application that is actually playing, and switch PC audio on when there is audible content.
    /// Never replaces an existing user configuration.
    /// </summary>
    private bool ApplyQuickDefaults()
    {
        if (!_hasAnyVirtualPlayback)
        {
            return false;
        }

        bool changed = false;
        if (!HasVirtualOutput)
        {
            DeviceChoice? virtualChoice = OutputChoices.FirstOrDefault(choice => choice.Device?.IsLikelyVirtual == true);
            if (virtualChoice is not null && !ReferenceEquals(virtualChoice, SelectedOutputDevice))
            {
                SelectedOutputDevice = virtualChoice;
                changed = true;
            }
        }

        if (!IsProcessLoopbackSupported)
        {
            return changed;
        }

        ApplicationChoice? playing = ApplicationChoices.FirstOrDefault(choice => !choice.IsPlaceholder && choice.IsPlaying);
        if (playing is not null && (!_systemEnabled || !IsApplicationCaptureMode))
        {
            if (!IsApplicationCaptureMode)
            {
                SetSystemCaptureMode("application");
            }

            ApplicationChoice selected = ApplicationChoices.FirstOrDefault(choice => choice.Id == playing.Id) ?? playing;
            if (!ReferenceEquals(selected, SelectedApplication))
            {
                SelectedApplication = selected;
            }

            if (!_systemEnabled)
            {
                SystemEnabled = true;
                changed = true;
            }
        }
        else if (!IsApplicationCaptureMode && ApplicationChoices.Any(choice => !choice.IsPlaceholder))
        {
            // Having the app picker ready makes the next step obvious once music starts playing.
            SetSystemCaptureMode("application");
            changed = true;
        }

        return changed;
    }

    private void PollForVirtualCable()
    {
        if (_disposed || _hasAnyVirtualPlayback)
        {
            return;
        }

        DeviceCatalog catalog;
        try
        {
            catalog = _catalogProvider();
        }
        catch
        {
            return;
        }

        if (!catalog.Playback.Any(device => device.IsLikelyVirtual))
        {
            return;
        }

        RefreshDevices(showToast: false);
        if (!_hasAnyVirtualPlayback)
        {
            return;
        }

        ApplyQuickDefaults();
        ShowToast("已检测到虚拟声卡，输出已自动选好。点「开始」就能开播。");
    }

    private void OpenVbCableSite()
    {
        try
        {
            // Direct link to the free standard VB-CABLE package shown on the official page.
            // The page also advertises optional donation / A+B packages, which can confuse users
            // who only need the single free CABLE Input/Output pair.
            Process.Start(new ProcessStartInfo("https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            AppLog.Error("Failed to open the VB-CABLE download page.", exception);
            ShowToast("打不开浏览器。请手动访问 vb-audio.com/Cable 下载标准版。", isError: true);
        }
    }

    private async Task DownloadVbCableAsync()
    {
        if (_vbCableDownloadInProgress || _disposed)
        {
            return;
        }

        _vbCableDownloadInProgress = true;
        SetBrowserDownloadFallback(false);
        SetVbCableDownloadHint("正在从 vb-audio.com 下载官方标准版…");
        try
        {
            string downloadRoot = Path.Combine(_settingsService.DirectoryPath, "downloads");
            VbCableDownloadResult result = await VbCableDownloadService.DownloadAndExtractAsync(downloadRoot);
            SetVbCableDownloadHint("下载完成，正在打开安装程序…");

            if (Environment.GetEnvironmentVariable("GVFG_SKIP_INSTALLER_LAUNCH") != "1")
            {
                try
                {
                    Process.Start(new ProcessStartInfo(result.SetupPath)
                    {
                        WorkingDirectory = result.ExtractDirectory,
                        UseShellExecute = true,
                        Verb = "runas",
                    });
                }
                catch (Win32Exception)
                {
                    OpenInExplorer(result.SetupPath);
                    SetVbCableDownloadHint("已下载并解压。已打开所在文件夹，请手动运行 VBCABLE_Setup_x64.exe。");
                    ShowToast("安装程序没有启动。已打开所在文件夹，请手动运行 VBCABLE_Setup_x64.exe。", isError: true);
                    return;
                }
            }

            SetVbCableDownloadHint("安装程序已打开。完成安装（可能需要重启）后回到 GVFG，它会自动识别声卡。");
            ShowToast("已打开 VB-CABLE 安装程序。安装完成后 GVFG 会自动识别。");
        }
        catch (Exception exception)
        {
            AppLog.Error("Failed to download or launch the official VB-CABLE package.", exception);
            SetVbCableDownloadHint($"下载失败：{exception.Message} 请检查网络后重试。");
            SetBrowserDownloadFallback(true);
            ShowToast($"VB-CABLE 下载失败：{exception.Message} 请检查网络后重试。", isError: true);
        }
        finally
        {
            _vbCableDownloadInProgress = false;
            OnPropertyChanged(nameof(VbCableDownloadButtonText));
        }
    }

    private void SetVbCableDownloadHint(string text)
    {
        _vbCableDownloadHintText = text;
        OnPropertyChanged(nameof(VbCableDownloadHintText));
        OnPropertyChanged(nameof(VbCableDownloadButtonText));
    }

    private void SetBrowserDownloadFallback(bool value)
    {
        if (_showBrowserDownloadFallback == value)
        {
            return;
        }

        _showBrowserDownloadFallback = value;
        OnPropertyChanged(nameof(ShowBrowserDownloadFallback));
    }

    private static void OpenInExplorer(string filePath)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"") { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            AppLog.Error("Failed to open Explorer at the VB-CABLE installer.", exception);
        }
    }

    private void ApplyCatalog(DeviceCatalog catalog, string outputId, string systemId, string microphoneId)
    {
        bool previousSuppression = _suppressDeviceRestart;
        _suppressDeviceRestart = true;
        try
        {
            _hasAnyVirtualPlayback = catalog.Playback.Any(device => device.IsLikelyVirtual);

            SystemSourceChoices.Clear();
            SystemSourceChoices.Add(DeviceChoice.None("不采集电脑声音"));
            foreach (AudioDeviceInfo device in catalog.Playback)
            {
                SystemSourceChoices.Add(DeviceChoice.From(device));
            }

            MicrophoneChoices.Clear();
            MicrophoneChoices.Add(DeviceChoice.None("不使用麦克风"));
            foreach (AudioDeviceInfo device in catalog.Capture)
            {
                MicrophoneChoices.Add(DeviceChoice.From(device));
            }

            OutputChoices.Clear();
            OutputChoices.Add(DeviceChoice.None("选择虚拟声卡播放端…"));
            foreach (AudioDeviceInfo device in catalog.Playback
                         .OrderByDescending(device => device.IsLikelyVirtual)
                         .ThenByDescending(device => device.IsDefault)
                         .ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                OutputChoices.Add(DeviceChoice.From(device));
            }

            SelectedSystemDevice = SystemSourceChoices.FirstOrDefault(choice => choice.Id == systemId) ?? SystemSourceChoices[0];
            SelectedMicrophoneDevice = MicrophoneChoices.FirstOrDefault(choice => choice.Id == microphoneId) ?? MicrophoneChoices[0];
            SelectedOutputDevice = OutputChoices.FirstOrDefault(choice => choice.Id == outputId) ?? OutputChoices[0];
        }
        finally
        {
            _suppressDeviceRestart = previousSuppression;
        }

        NotifyAllDeviceDerived();
    }

    private void RefreshDevices(bool showToast)
    {
        if (_disposed)
        {
            return;
        }

        string oldOutput = SelectedOutputDevice.Id;
        string oldSystem = SelectedSystemDevice.Id;
        string oldMicrophone = SelectedMicrophoneDevice.Id;
        string oldApplication = SelectedApplication.Id;
        bool previousSuppression = _suppressDeviceRestart;
        _suppressDeviceRestart = true;

        try
        {
            DeviceCatalog catalog = _catalogProvider();
            string outputId = ResolveOutputId(catalog, oldOutput);
            string systemId = ResolveSystemId(catalog, oldSystem, outputId);
            string microphoneId = ResolveMicrophoneId(catalog, oldMicrophone);
            ApplyCatalog(catalog, outputId, systemId, microphoneId);
            IReadOnlyList<AudioApplicationInfo> applications = SafeGetApplications();
            PopulateApplicationChoices(
                applications,
                SelectedApplication.ProcessId,
                SelectedApplication.ProcessName,
                chooseDefaultIfMissing: IsApplicationCaptureMode && oldApplication == ApplicationChoice.NoneId);
        }
        catch (Exception exception)
        {
            ShowToast($"刷新设备失败：{exception.Message}", isError: true);
            return;
        }
        finally
        {
            _suppressDeviceRestart = previousSuppression;
        }

        NotifyAllDeviceDerived();
        NotifyChainChanged();
        if (showToast)
        {
            ShowToast("设备与应用列表已刷新。");
        }

        if (_initialized &&
            (oldOutput != SelectedOutputDevice.Id ||
             oldSystem != SelectedSystemDevice.Id ||
             oldMicrophone != SelectedMicrophoneDevice.Id ||
             (IsApplicationCaptureMode && oldApplication != SelectedApplication.Id)))
        {
            TriggerDeviceChangeRestartIfNeeded();
        }
    }

    private void RefreshApplications(bool showToast)
    {
        if (_disposed)
        {
            return;
        }

        string oldApplication = SelectedApplication.Id;
        uint? preferredProcessId = SelectedApplication.ProcessId;
        string? preferredProcessName = SelectedApplication.ProcessName;
        bool previousSuppression = _suppressDeviceRestart;
        _suppressDeviceRestart = true;
        try
        {
            IReadOnlyList<AudioApplicationInfo> applications = SafeGetApplications();
            PopulateApplicationChoices(
                applications,
                preferredProcessId,
                preferredProcessName,
                chooseDefaultIfMissing: IsApplicationCaptureMode && oldApplication == ApplicationChoice.NoneId);
        }
        finally
        {
            _suppressDeviceRestart = previousSuppression;
        }

        NotifyInputSelectionChanged();
        NotifyChainChanged();
        if (showToast)
        {
            if (ApplicationChoices.Count <= 1)
            {
                ShowToast(
                    "没有发现可捕获的应用。请先让音乐或视频程序开始播放，再点刷新。",
                    isError: IsApplicationCaptureMode);
            }
            else
            {
                ShowToast("应用列表已刷新。");
            }
        }

        if (_initialized && IsApplicationCaptureMode && oldApplication != SelectedApplication.Id)
        {
            TriggerDeviceChangeRestartIfNeeded();
        }
    }

    private void SetSystemCaptureMode(string? mode)
    {
        SystemAudioCaptureMode requested =
            IsProcessLoopbackSupported &&
            string.Equals(mode, "application", StringComparison.OrdinalIgnoreCase)
                ? SystemAudioCaptureMode.Application
                : SystemAudioCaptureMode.PlaybackDevice;
        if (requested == _systemCaptureMode)
        {
            return;
        }

        _systemCaptureMode = requested;
        bool previousSuppression = _suppressDeviceRestart;
        _suppressDeviceRestart = true;
        try
        {
            if (requested == SystemAudioCaptureMode.Application && !HasApplicationSource)
            {
                IReadOnlyList<AudioApplicationInfo> applications = SafeGetApplications();
                PopulateApplicationChoices(
                    applications,
                    SelectedApplication.ProcessId,
                    SelectedApplication.ProcessName,
                    chooseDefaultIfMissing: true);
            }
        }
        finally
        {
            _suppressDeviceRestart = previousSuppression;
        }

        NotifyCaptureModeChanged();
        ScheduleSave();
        TriggerDeviceChangeRestartIfNeeded();
    }

    private IReadOnlyList<AudioApplicationInfo> SafeGetApplications()
    {
        try
        {
            return _applicationProvider() ?? [];
        }
        catch (Exception exception)
        {
            AppLog.Error("Failed to enumerate applications for process loopback.", exception);
            return [];
        }
    }

    private void PopulateApplicationChoices(
        IReadOnlyList<AudioApplicationInfo> applications,
        uint? preferredProcessId,
        string? preferredProcessName,
        bool chooseDefaultIfMissing)
    {
        List<ApplicationChoice> choices = [ApplicationChoice.None("选择要捕获的应用…")];
        choices.AddRange(applications.Select(ApplicationChoice.From));

        ApplicationChoice? selected = null;
        if (preferredProcessId is uint processId)
        {
            selected = choices.FirstOrDefault(choice => choice.ProcessId == processId);
        }

        if (selected is null && !string.IsNullOrWhiteSpace(preferredProcessName))
        {
            selected = choices.FirstOrDefault(choice =>
                !choice.IsPlaceholder &&
                string.Equals(choice.ProcessName, preferredProcessName, StringComparison.OrdinalIgnoreCase));
        }

        if (chooseDefaultIfMissing && (selected is null || selected.IsPlaceholder))
        {
            selected = choices.FirstOrDefault(choice => !choice.IsPlaceholder) ?? choices[0];
        }

        selected ??= choices[0];
        ApplicationChoices.Clear();
        foreach (ApplicationChoice choice in choices)
        {
            ApplicationChoices.Add(choice);
        }

        SelectedApplication = ApplicationChoices.FirstOrDefault(choice => choice.Id == selected.Id) ?? ApplicationChoices[0];
    }

    private static string ResolveOutputId(DeviceCatalog catalog, string? preferred)
    {
        if (preferred == DeviceChoice.NoneId)
        {
            return DeviceChoice.NoneId;
        }

        if (!string.IsNullOrWhiteSpace(preferred) &&
            catalog.Playback.Any(device => string.Equals(device.Id, preferred, StringComparison.OrdinalIgnoreCase)))
        {
            return preferred;
        }

        return catalog.Playback.FirstOrDefault(device => device.IsLikelyVirtual)?.Id ?? DeviceChoice.NoneId;
    }

    private static string ResolveSystemId(DeviceCatalog catalog, string? preferred, string outputId)
    {
        if (preferred == DeviceChoice.NoneId)
        {
            return DeviceChoice.NoneId;
        }

        if (!string.IsNullOrWhiteSpace(preferred) &&
            catalog.Playback.Any(device => string.Equals(device.Id, preferred, StringComparison.OrdinalIgnoreCase)))
        {
            return preferred;
        }

        List<AudioDeviceInfo> candidates = catalog.Playback
            .Where(device => !string.Equals(device.Id, outputId, StringComparison.OrdinalIgnoreCase) && !device.IsLikelyVirtual)
            .ToList();

        AudioDeviceInfo? auto = candidates.FirstOrDefault(device => device.IsDefault) ??
                                candidates.FirstOrDefault() ??
                                catalog.Playback.FirstOrDefault(device => !string.Equals(device.Id, outputId, StringComparison.OrdinalIgnoreCase));
        return auto?.Id ?? DeviceChoice.NoneId;
    }

    private static string ResolveMicrophoneId(DeviceCatalog catalog, string? preferred)
    {
        if (preferred == DeviceChoice.NoneId)
        {
            return DeviceChoice.NoneId;
        }

        if (!string.IsNullOrWhiteSpace(preferred) &&
            catalog.Capture.Any(device => string.Equals(device.Id, preferred, StringComparison.OrdinalIgnoreCase)))
        {
            return preferred;
        }

        return catalog.DefaultCaptureId ?? catalog.Capture.FirstOrDefault()?.Id ?? DeviceChoice.NoneId;
    }

    private AppSettings CaptureSettings()
    {
        return new AppSettings
        {
            OutputDeviceId = SelectedOutputDevice.Id,
            SystemDeviceId = SelectedSystemDevice.Id,
            MicrophoneDeviceId = SelectedMicrophoneDevice.Id,
            SystemCaptureMode = IsApplicationCaptureMode ? "Application" : "PlaybackDevice",
            SystemApplicationProcessId = SelectedApplication.ProcessId,
            SystemApplicationProcessName = SelectedApplication.ProcessName,
            SystemEnabled = _systemEnabled,
            SystemGainPercent = _systemGainPercent,
            MicrophoneEnabled = _microphoneEnabled,
            MicrophoneGainPercent = _microphoneGainPercent,
            MasterGainPercent = _masterGainPercent,
            VoiceChangerEnabled = _voiceChangerEnabled,
            VoicePresetId = _selectedPresetId,
            LastEffectPresetId = _lastEffectPresetId,
            PitchOffset = _tuning.PitchOffset,
            WarmthOffset = _tuning.WarmthOffset,
            EchoOffset = _tuning.EchoOffset,
            DriveOffset = _tuning.DriveOffset,
            LatencyMilliseconds = _selectedLatencyOption.Milliseconds,
            HotkeysEnabled = _hotkeysEnabled,
            MinimizeToTrayOnClose = _minimizeToTrayOnClose,
            SetupBannerDismissed = _setupBannerDismissed,
            ThemeMode = _themeMode,
        };
    }

    private void ScheduleSave()
    {
        if (!_initialized || _disposed)
        {
            return;
        }

        _saveTimer.Stop();
        _saveTimer.Interval = TimeSpan.FromMilliseconds(450);
        _saveTimer.Start();
    }

    private void OnSaveTimerTick(object? sender, EventArgs e)
    {
        _saveTimer.Stop();
        SaveSettingsNow();
    }

    // ---------------------------------------------------------------------
    // Voice operations
    // ---------------------------------------------------------------------

    private void SelectVoicePresetById(string? presetId)
    {
        if (!VoicePresetCatalog.TryGet(presetId, out VoicePreset preset))
        {
            return;
        }

        bool changed = !string.Equals(_selectedPresetId, preset.Id, StringComparison.OrdinalIgnoreCase);
        ApplyPresetSelection(preset, resetTuning: changed, enableVoice: !preset.IsDry);
    }

    private void CycleVoicePreset()
    {
        VoicePreset next = VoicePresetCatalog.Next(_selectedPresetId);
        ApplyPresetSelection(next, resetTuning: true, enableVoice: !next.IsDry);
        ShowToast(next.IsDry ? "已切换为原声直通。" : $"音色已切换：{next.Name}", isError: false);
    }

    private void ApplyPresetSelection(VoicePreset preset, bool resetTuning, bool enableVoice)
    {
        _selectedPresetId = preset.Id;
        if (!preset.IsDry)
        {
            _lastEffectPresetId = preset.Id;
        }

        _voiceChangerEnabled = enableVoice;
        if (resetTuning)
        {
            _tuning = VoiceTuning.None;
            NotifyTuningChanged();
        }

        UpdatePresetSelectionFlags();
        NotifyVoiceChanged();
        ApplyRuntimeSettings();
        ScheduleSave();
    }

    private void UpdatePresetSelectionFlags()
    {
        foreach (PresetOption option in PresetOptions)
        {
            option.IsSelected = string.Equals(option.Id, _selectedPresetId, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void SetTuning(VoiceTuning tuning)
    {
        VoiceTuning clamped = ClampTuning(tuning);
        if (clamped == _tuning)
        {
            return;
        }

        _tuning = clamped;
        NotifyTuningChanged();
        ApplyRuntimeSettings();
        ScheduleSave();
    }

    private void ResetTuning()
    {
        if (_tuning.IsNeutral)
        {
            return;
        }

        _tuning = VoiceTuning.None;
        NotifyTuningChanged();
        ApplyRuntimeSettings();
        ScheduleSave();
        ShowToast("已清除当前音色的微调。");
    }

    private static VoiceTuning ClampTuning(VoiceTuning tuning)
    {
        return new VoiceTuning(
            Math.Clamp(tuning.PitchOffset, -6f, 6f),
            Math.Clamp(tuning.WarmthOffset, -6f, 6f),
            Math.Clamp(tuning.EchoOffset, 0f, 0.35f),
            Math.Clamp(tuning.DriveOffset, 0f, 0.3f));
    }

    private RuntimeAudioSettings BuildRuntime()
    {
        VoiceParameters parameters = SelectedPreset.Parameters.ApplyTuning(_tuning);
        return new RuntimeAudioSettings(
            SystemEnabled: _systemEnabled,
            SystemGain: (float)(_systemGainPercent / 100d),
            MicrophoneEnabled: _microphoneEnabled,
            MicrophoneGain: (float)(_microphoneGainPercent / 100d),
            VoiceChangerEnabled: _voiceChangerEnabled,
            VoiceParameters: parameters,
            MasterGain: (float)(_masterGainPercent / 100d));
    }

    private AudioEngineOptions BuildOptions()
    {
        return new AudioEngineOptions(
            OutputDeviceId: OutputDevice?.Id ?? string.Empty,
            SystemPlaybackDeviceId: IsApplicationCaptureMode ? null : SystemDevice?.Id,
            MicrophoneDeviceId: MicrophoneDevice?.Id,
            LatencyMilliseconds: _selectedLatencyOption.Milliseconds,
            SystemCaptureMode: IsApplicationCaptureMode
                ? SystemAudioCaptureMode.Application
                : SystemAudioCaptureMode.PlaybackDevice,
            SystemProcessId: IsApplicationCaptureMode ? SelectedApplication.ProcessId : null);
    }

    private void ApplyRuntimeSettings()
    {
        if (!_initialized || _disposed)
        {
            return;
        }

        _engine.UpdateRuntime(BuildRuntime());
    }

    private void ResetPreferences()
    {
        _systemEnabled = false;
        _systemGainPercent = 85d;
        _microphoneEnabled = true;
        _microphoneGainPercent = 100d;
        _masterGainPercent = 100d;
        _voiceChangerEnabled = false;
        _selectedPresetId = VoicePresetCatalog.OriginalId;
        _lastEffectPresetId = VoicePresetCatalog.DefaultActiveId;
        _tuning = VoiceTuning.None;
        _selectedLatencyOption = _latencyOptions[1];
        _hotkeysEnabled = true;
        _minimizeToTrayOnClose = true;
        _setupBannerDismissed = false;

        UpdatePresetSelectionFlags();
        ApplyRuntimeSettings();
        ApplyHotkeyPreference(announceFailure: true);

        foreach (string propertyName in new[]
                 {
                     nameof(SystemEnabled), nameof(SystemGainPercent), nameof(SystemGainLabel),
                     nameof(MicrophoneEnabled), nameof(MicrophoneGainPercent), nameof(MicrophoneGainLabel),
                     nameof(MasterGainPercent), nameof(MasterGainLabel),
                     nameof(VoiceChangerEnabled), nameof(VoiceToggleStatusText),
                     nameof(SelectedLatencyOption), nameof(LatencyDescription),
                     nameof(HotkeysEnabled), nameof(MinimizeToTrayOnClose), nameof(ShowSetupBanner),
                 })
        {
            OnPropertyChanged(propertyName);
        }

        NotifyTuningChanged();
        NotifyVoiceChanged();
        NotifyChainChanged();
        ScheduleSave();
        ShowToast("已恢复默认偏好设置，设备选择保持不变。");
    }

    // ---------------------------------------------------------------------
    // Engine operations
    // ---------------------------------------------------------------------

    private async Task ToggleEngineAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _operationGate.WaitAsync();
        try
        {
            if (_engine.State == EngineState.Running)
            {
                await _engine.StopAsync();
                ShowToast("广播已停止，游戏里的虚拟麦克风已静音。");
            }
            else if (_engine.State is EngineState.Stopped or EngineState.Faulted)
            {
                if (OutputDevice is null)
                {
                    ShowToast("还没有选择虚拟麦克风输出。先安装虚拟声卡，再在输出卡片中选择它。", isError: true);
                    Navigate("guide");
                    return;
                }

                if (IsSystemRouteInvalid)
                {
                    ShowToast("电脑声音来源和虚拟声卡输出不能是同一个设备。请更换电脑声音来源。", isError: true);
                    return;
                }

                if (IsApplicationCaptureMode && !HasApplicationSource)
                {
                    ShowToast("还没有选择要捕获的应用。到「电脑声音」里选择一个应用，或刷新应用列表。", isError: true);
                    return;
                }

                try
                {
                    await _engine.StartAsync(BuildOptions(), BuildRuntime());
                    ShowToast(
                        HasVirtualOutput
                            ? "广播已启动。进游戏按住说话键，队友就能听见了。"
                            : "引擎已启动，但当前输出不是虚拟声卡，游戏里可能听不到。",
                        isError: !HasVirtualOutput);
                }
                catch (AudioEngineException)
                {
                    // The engine raises StateChanged(Faulted) with the full message, which shows the toast.
                }
                catch (Exception exception)
                {
                    ShowToast($"启动失败：{exception.Message}", isError: true);
                }
            }
        }
        finally
        {
            _operationGate.Release();
            UpdateEngineDerived();
        }
    }

    private void TriggerDeviceChangeRestartIfNeeded()
    {
        if (!_initialized || _suppressDeviceRestart || _disposed)
        {
            return;
        }

        _ = RestartEngineForDeviceChangeAsync();
    }

    private async Task RestartEngineForDeviceChangeAsync()
    {
        await Task.Delay(160);
        if (_disposed)
        {
            return;
        }

        await _operationGate.WaitAsync();
        try
        {
            if (_engine.State != EngineState.Running)
            {
                return;
            }

            try
            {
                await _engine.StopAsync();
                if (OutputDevice is null || IsSystemRouteInvalid || (IsApplicationCaptureMode && !HasApplicationSource))
                {
                    ShowToast("设备或捕获来源已变更，广播已停止。请检查输出与电脑声音设置。", isError: true);
                    return;
                }

                await _engine.StartAsync(BuildOptions(), BuildRuntime());
                ShowToast("设备已切换，广播已恢复。");
            }
            catch (AudioEngineException)
            {
                // Surfaced by the engine Faulted event.
            }
            catch (Exception exception)
            {
                ShowToast($"切换设备失败：{exception.Message}", isError: true);
            }
        }
        finally
        {
            _operationGate.Release();
            UpdateEngineDerived();
        }
    }

    private void OnEngineStateChanged(object? sender, EngineStateChangedEventArgs e)
    {
        DispatchToUi(() =>
        {
            UpdateEngineDerived();
            if (e.State == EngineState.Faulted && !string.IsNullOrWhiteSpace(e.Message))
            {
                ShowToast(e.Message, isError: true);
            }
        });
    }

    // ---------------------------------------------------------------------
    // Hotkeys, toast and timers
    // ---------------------------------------------------------------------

    private void OnGlobalHotkeyPressed(object? sender, GlobalHotkeyAction action)
    {
        if (_disposed)
        {
            return;
        }

        if (action == GlobalHotkeyAction.ToggleEngine)
        {
            if (CanToggleEngine)
            {
                ToggleEngineCommand.Execute(null);
            }
        }
        else if (action == GlobalHotkeyAction.CycleVoicePreset)
        {
            CycleVoicePreset();
        }
    }

    private void ApplyHotkeyPreference(bool announceFailure)
    {
        if (_hotkeys is null)
        {
            HotkeyStatusText = "主窗口就绪后自动注册";
            HotkeyStatusIsWarning = false;
            return;
        }

        bool allRegistered = _hotkeys.SetEnabled(_hotkeysEnabled, out string message);
        HotkeyStatusText = message;
        HotkeyStatusIsWarning = _hotkeysEnabled && !allRegistered;
        if (announceFailure && _hotkeysEnabled && !allRegistered)
        {
            ShowToast(message, isError: true);
        }
    }

    private void ShowToast(string message, bool isError = false)
    {
        if (!_initialized || _disposed)
        {
            return;
        }

        ToastMessage = message;
        ToastIsError = isError;
        IsToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromMilliseconds(isError ? 7000 : 3800);
        _toastTimer.Start();
    }

    private void OnToastTimerTick(object? sender, EventArgs e)
    {
        _toastTimer.Stop();
        IsToastVisible = false;
    }

    private void OnMeterTimerTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        EngineLevels levels = _engine.GetLevels();
        SystemLevel = AudioMath.ToMeterUnit(levels.SystemRms) * 100d;
        MicrophoneLevel = AudioMath.ToMeterUnit(levels.MicrophoneRms) * 100d;
        OutputLevel = AudioMath.ToMeterUnit(levels.OutputRms) * 100d;
        IsOutputClipping = levels.OutputPeak >= 0.92f;

        if (!IsEngineRunning && !IsEngineBusy && NeedsVirtualCableSetup)
        {
            _setupPollTicks++;
            if (_setupPollTicks >= 60)
            {
                _setupPollTicks = 0;
                PollForVirtualCable();
            }
        }
        else
        {
            _setupPollTicks = 0;
        }

        if (IsEngineRunning && IsApplicationCaptureMode && _systemEnabled && SelectedApplication.ProcessId is uint pid)
        {
            _applicationWatchdogTicks++;
            if (_applicationWatchdogTicks >= 60)
            {
                _applicationWatchdogTicks = 0;
                bool alive = IsProcessAlive(pid);
                if (!alive && _applicationExitNotifiedFor != pid)
                {
                    _applicationExitNotifiedFor = pid;
                    ShowToast(
                        $"所选应用「{SelectedApplication.Name}」已退出，电脑声音现在是静音。请刷新应用列表并选择另一个应用，或停止广播。",
                        isError: true);
                }
                else if (alive)
                {
                    _applicationExitNotifiedFor = null;
                }
            }
        }
        else
        {
            _applicationWatchdogTicks = 0;
            _applicationExitNotifiedFor = null;
        }
    }

    private static bool IsProcessAlive(uint processId)
    {
        try
        {
            using Process process = Process.GetProcessById((int)processId);
            return !process.HasExited;
        }
        catch
        {
            return false;
        }
    }

    private void DismissSetupBanner()
    {
        if (_setupBannerDismissed)
        {
            return;
        }

        _setupBannerDismissed = true;
        OnPropertyChanged(nameof(ShowSetupBanner));
        ScheduleSave();
    }

    private void Navigate(string? pageKey)
    {
        if (string.Equals(pageKey, "home", StringComparison.OrdinalIgnoreCase))
        {
            SelectedNavItem = _homeNavItem;
            return;
        }

        NavItem? item = NavItems.FirstOrDefault(candidate =>
            string.Equals(candidate.Key, pageKey, StringComparison.OrdinalIgnoreCase));
        if (item is not null)
        {
            SelectedNavItem = item;
        }
    }

    // ---------------------------------------------------------------------
    // Notifications and derived helpers
    // ---------------------------------------------------------------------

    private void UpdateEngineDerived()
    {
        foreach (string propertyName in new[]
                 {
                     nameof(EngineState), nameof(IsEngineRunning), nameof(IsEngineBusy),
                     nameof(EngineStateLabel), nameof(EngineHeadline), nameof(EngineSubline),
                     nameof(StartButtonText), nameof(StopButtonText), nameof(CanToggleEngine),
                     nameof(QuickStartText), nameof(QuickStopText), nameof(HomeHeadline), nameof(HomeSubline),
                     nameof(EngineStateDotBrush), nameof(SidebarStatusText), nameof(SidebarStatusDetail),
                 })
        {
            OnPropertyChanged(propertyName);
        }

        ToggleEngineCommand.RaiseCanExecuteChanged();
    }

    private void NotifyOutputSelectionChanged()
    {
        foreach (string propertyName in new[]
                 {
                     nameof(OutputDevice), nameof(HasVirtualOutput), nameof(IsNonVirtualOutput),
                     nameof(HasOutputTarget), nameof(OutputStatusText), nameof(IsSystemRouteInvalid), nameof(CaptureHintText),
                     nameof(ShowSetupBanner), nameof(NeedsVirtualCableSetup), nameof(HomeHeadline), nameof(HomeSubline),
                     nameof(OutputChainTitle), nameof(OutputChainDetail),
                     nameof(CanToggleEngine), nameof(EngineSubline),
                 })
        {
            OnPropertyChanged(propertyName);
        }

        ToggleEngineCommand.RaiseCanExecuteChanged();
    }

    private void NotifyInputSelectionChanged()
    {
        foreach (string propertyName in new[]
                 {
                     nameof(SystemDevice), nameof(MicrophoneDevice), nameof(IsSystemRouteInvalid),
                     nameof(SelectedApplication), nameof(HasApplicationSource), nameof(ShowApplicationMissingHint),
                     nameof(EchoTipText), nameof(HomeHeadline), nameof(HomeSubline),
                     nameof(CanToggleEngine), nameof(EngineSubline), nameof(SourceChainTitle),
                     nameof(SourceChainDetail),
                 })
        {
            OnPropertyChanged(propertyName);
        }

        ToggleEngineCommand.RaiseCanExecuteChanged();
    }

    private void NotifyCaptureModeChanged()
    {
        foreach (string propertyName in new[]
                 {
                     nameof(IsApplicationCaptureMode), nameof(IsDeviceCaptureMode),
                     nameof(SelectedApplication), nameof(HasApplicationSource),
                     nameof(ShowApplicationMissingHint), nameof(EchoTipText), nameof(SystemSourceDescription),
                     nameof(IsSystemRouteInvalid), nameof(SourceChainTitle), nameof(SourceChainDetail),
                     nameof(CanToggleEngine), nameof(EngineSubline), nameof(HomeHeadline), nameof(HomeSubline),
                 })
        {
            OnPropertyChanged(propertyName);
        }

        ToggleEngineCommand.RaiseCanExecuteChanged();
    }

    private void NotifyChainChanged()
    {
        OnPropertyChanged(nameof(SourceChainTitle));
        OnPropertyChanged(nameof(SourceChainDetail));
        OnPropertyChanged(nameof(VoiceChainName));
        OnPropertyChanged(nameof(VoiceChainDetail));
        OnPropertyChanged(nameof(OutputChainTitle));
        OnPropertyChanged(nameof(OutputChainDetail));
        OnPropertyChanged(nameof(HomeSubline));
    }

    private void NotifyVoiceChanged()
    {
        foreach (string propertyName in new[]
                 {
                     nameof(SelectedPresetId), nameof(SelectedPreset), nameof(SelectedPresetName),
                     nameof(SelectedPresetTagline), nameof(SelectedPresetGlyph),
                     nameof(SelectedPresetAccentBrush), nameof(SelectedPresetSoftBrush),
                     nameof(SelectedPresetBorderBrush), nameof(VoiceChangerEnabled),
                     nameof(VoiceEffectActive), nameof(VoiceToggleStatusText),
                     nameof(VoiceChainName), nameof(VoiceChainDetail),
                 })
        {
            OnPropertyChanged(propertyName);
        }
    }

    private void NotifyTuningChanged()
    {
        foreach (string propertyName in new[]
                 {
                     nameof(PitchOffset), nameof(WarmthOffset), nameof(EchoOffset), nameof(DriveOffset),
                     nameof(PitchOffsetLabel), nameof(WarmthOffsetLabel), nameof(EchoOffsetLabel),
                     nameof(DriveOffsetLabel), nameof(HasTuning), nameof(TuningSummaryText),
                 })
        {
            OnPropertyChanged(propertyName);
        }
    }

    private void NotifyAllDeviceDerived()
    {
        foreach (string propertyName in new[]
                 {
                     nameof(OutputDevice), nameof(SystemDevice), nameof(MicrophoneDevice),
                     nameof(HasVirtualOutput), nameof(IsNonVirtualOutput), nameof(HasOutputTarget), nameof(OutputStatusText),
                     nameof(IsSystemRouteInvalid), nameof(CaptureHintText), nameof(ShowSetupBanner),
                     nameof(NeedsVirtualCableSetup), nameof(HomeHeadline), nameof(HomeSubline),
                     nameof(OutputChainTitle), nameof(OutputChainDetail), nameof(SourceChainTitle),
                     nameof(SourceChainDetail), nameof(SelectedApplication), nameof(HasApplicationSource),
                     nameof(ShowApplicationMissingHint), nameof(IsApplicationCaptureMode),
                     nameof(IsDeviceCaptureMode), nameof(IsProcessLoopbackSupported), nameof(EchoTipText),
                     nameof(SystemSourceDescription),
                     nameof(CanToggleEngine), nameof(EngineSubline),
                 })
        {
            OnPropertyChanged(propertyName);
        }

        ToggleEngineCommand.RaiseCanExecuteChanged();
    }

    private void NotifyAllDisplayState()
    {
        NotifyAllDeviceDerived();
        NotifyVoiceChanged();
        NotifyTuningChanged();
        NotifyChainChanged();
        UpdateEngineDerived();
        OnPropertyChanged(nameof(SystemGainLabel));
        OnPropertyChanged(nameof(MicrophoneGainLabel));
        OnPropertyChanged(nameof(MasterGainLabel));
        OnPropertyChanged(nameof(LatencyDescription));
    }

    private static double ClampGain(double value) =>
        double.IsFinite(value) ? Math.Clamp(value, MinimumGainPercent, MaximumGainPercent) : 100d;

    private static void DispatchToUi(Action action)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }
}
