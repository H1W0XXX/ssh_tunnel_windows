using System.Collections.ObjectModel;
using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Windowing;
using SshTunnelProxy.Models;
using SshTunnelProxy.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;

namespace SshTunnelProxy;

public sealed partial class MainWindow : Window
{
    private readonly ObservableCollection<HostConfig> _hosts = new();
    private readonly ObservableCollection<ForwardModeOption> _modes = new();
    private readonly ObservableCollection<TunnelSession> _sessions = new();
    private readonly HostConfigLoader _hostLoader = new();
    private readonly SshCommandBuilder _commandBuilder = new();
    private readonly DispatcherQueue _dispatcherQueue;

    public MainWindow()
    {
        InitializeComponent();
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        AppWindow.Resize(new SizeInt32(1120, 820));
        SetWindowSizeLimits();
        RootGrid.RequestedTheme = ElementTheme.Light;
        ThemeSwitch.IsOn = false;
        ConfigureTitleBar();

        Closed += (_, _) => DisposeSessions();

        InitializeModes();
        LoadHosts();
        RefreshSshVersion();
        RefreshModeUi();
        RefreshPreview();
    }

    private void InitializeModes()
    {
        _modes.Add(new ForwardModeOption
        {
            Kind = ForwardKind.LocalPort,
            Title = "本地监听 -> 远端目标 (-L)",
            Description = "本机访问远端的 `python3 -m http.server 3888`：远端先启动 `python3 -m http.server 3888`，然后你本机通过 SSH 访问它。你这台电脑监听 listenAddr，流量再转到远端机器的 targetAddr。",
            ListenLabel = "本地监听地址",
            TargetLabel = "远端目标地址",
            DefaultListen = "127.0.0.1:2888",
            DefaultTarget = "127.0.0.1:3888"
        });
        _modes.Add(new ForwardModeOption
        {
            Kind = ForwardKind.RemotePort,
            Title = "远端监听 -> 本地目标 (-R)",
            Description = "远端访问你本机的 `python -m http.server 2888`：你本机先启动 `python -m http.server 2888`，然后让远端机器通过 SSH 访问它。远端机器监听 listenAddr，流量再转到你这台电脑的 targetAddr。",
            ListenLabel = "远端监听地址",
            TargetLabel = "本地目标地址",
            DefaultListen = "127.0.0.1:3888",
            DefaultTarget = "127.0.0.1:2888"
        });
        _modes.Add(new ForwardModeOption
        {
            Kind = ForwardKind.LocalSocks,
            Title = "本机 SOCKS5 代理 (-D)",
            Description = "你这台电脑开放 SOCKS5 入口，浏览器或工具连到 listenAddr 后通过远端出网。",
            ListenLabel = "本机 SOCKS5 地址",
            TargetLabel = "SOCKS5 不需要目标地址",
            DefaultListen = "127.0.0.1:1080",
            DefaultTarget = ""
        });
        _modes.Add(new ForwardModeOption
        {
            Kind = ForwardKind.RemoteSocks,
            Title = "远程 SOCKS5 代理 (-R dynamic)",
            Description = "远端机器开放 SOCKS5 入口，流量通过这台电脑侧的 SSH 连接转发。",
            ListenLabel = "远端 SOCKS5 地址",
            TargetLabel = "SOCKS5 不需要目标地址",
            DefaultListen = "127.0.0.1:1080",
            DefaultTarget = ""
        });

        ModeCombo.Items.Clear();
        foreach (var mode in _modes)
        {
            ModeCombo.Items.Add(mode);
        }

        ModeCombo.SelectedIndex = 0;
    }

    private void LoadHosts()
    {
        var path = _hostLoader.FindDefaultPath();
        ConfigPathBox.Text = path;

        _hosts.Clear();
        foreach (var host in _hostLoader.Load(path))
        {
            _hosts.Add(host);
        }

        HostCombo.Items.Clear();
        foreach (var host in _hosts)
        {
            HostCombo.Items.Add(host);
        }

        HostCombo.SelectedIndex = _hosts.Count > 0 ? 0 : -1;

        StatusText.Text = _hosts.Count > 0
            ? $"已读取 {_hosts.Count} 台主机。"
            : "没有读取到主机，请确认 YAML 配置路径存在且格式正确。";

        if (_hosts.Count > 0)
        {
            StatusText.Text = "支持本地映射到远端，也支持远端映射到本地。";
        }
    }

    private void RefreshSshVersion()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "ssh.exe",
                ArgumentList = { "-V" },
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            if (process is null)
            {
                SshVersionText.Text = "OpenSSH 未找到";
                return;
            }

            var output = process.StandardError.ReadToEnd();
            output += process.StandardOutput.ReadToEnd();
            process.WaitForExit(2000);
            SshVersionText.Text = string.IsNullOrWhiteSpace(output) ? "OpenSSH 已找到" : output.Trim();
        }
        catch
        {
            SshVersionText.Text = "OpenSSH 未找到";
        }
    }

    private void HostCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshPreview();
    }

    private void ModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshModeUi();
        RefreshPreview();
    }

    private void Input_TextChanged(object sender, TextChangedEventArgs e)
    {
        RefreshPreview();
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        SshProcessRunner? runner = null;

        try
        {
            var host = GetSelectedHost();
            var mode = GetSelectedMode();
            var arguments = _commandBuilder.BuildArguments(host, mode, ListenAddrBox.Text, TargetAddrBox.Text);
            var commandLine = _commandBuilder.BuildCommandLine(host, mode, ListenAddrBox.Text, TargetAddrBox.Text);
            var warning = _commandBuilder.BuildWarning(host, mode, ListenAddrBox.Text);
            runner = new SshProcessRunner();
            var session = new TunnelSession(host, mode, ListenAddrBox.Text.Trim(), TargetAddrBox.Text.Trim(), commandLine, warning, runner);

            runner.OutputReceived += line => AppendSessionLog(session, line);
            runner.Exited += exitCode => MarkSessionExited(session, exitCode);
            runner.Start(host, arguments);

            session.Status = "运行中";
            session.AddLog($"已启动：{commandLine}");
            if (!string.IsNullOrWhiteSpace(warning))
            {
                session.AddLog($"警告：{warning}");
            }
            _sessions.Insert(0, session);
            TunnelList.Items.Insert(0, session);
            TunnelList.SelectedItem = session;
            MainPivot.SelectedIndex = 1;
            RefreshTunnelSummary();
            RefreshSelectedTunnel();

            StatusText.Text = host.UsesPassword
                ? "ssh 已启动，已加入状态页。密码认证主机会打开控制台窗口，请在窗口里输入密码。"
                : "ssh 已启动，已加入状态页。保持本窗口运行即可维持隧道。";
        }
        catch (Exception ex)
        {
            runner?.Dispose();
            StatusText.Text = ex.Message;
        }
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var command = BuildPreviewCommand();
            var dataPackage = new DataPackage();
            dataPackage.SetText(command);
            Clipboard.SetContent(dataPackage);
            StatusText.Text = "命令已复制到剪贴板。";
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
    }

    private void RemoteExampleButton_Click(object sender, RoutedEventArgs e)
    {
        ApplyTunnelExample(
            ForwardKind.RemotePort,
            "127.0.0.1:3888",
            "127.0.0.1:2888",
            "已把例子填入表单，你可以直接点“一键启动”。");
    }

    private void LocalExampleButton_Click(object sender, RoutedEventArgs e)
    {
        ApplyTunnelExample(
            ForwardKind.LocalPort,
            "127.0.0.1:2888",
            "127.0.0.1:3888",
            "已把例子填入表单，你可以直接点“一键启动”。");
    }

    private void ThemeSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        RootGrid.RequestedTheme = ThemeSwitch.IsOn ? ElementTheme.Dark : ElementTheme.Light;
        ConfigureTitleBar();
    }

    private void ConfigureTitleBar()
    {
        ExtendsContentIntoTitleBar = false;

        var titleBar = AppWindow.TitleBar;
        if (ThemeSwitch.IsOn)
        {
            titleBar.BackgroundColor = Windows.UI.Color.FromArgb(255, 7, 16, 23);
            titleBar.InactiveBackgroundColor = Windows.UI.Color.FromArgb(255, 7, 16, 23);
            titleBar.ForegroundColor = Colors.White;
            titleBar.InactiveForegroundColor = Windows.UI.Color.FromArgb(255, 175, 198, 219);
            titleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(255, 7, 16, 23);
            titleBar.ButtonInactiveBackgroundColor = Windows.UI.Color.FromArgb(255, 7, 16, 23);
            titleBar.ButtonForegroundColor = Colors.White;
            titleBar.ButtonInactiveForegroundColor = Windows.UI.Color.FromArgb(255, 175, 198, 219);
            titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 32, 58, 82);
            titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 20, 38, 54);
            return;
        }

        titleBar.BackgroundColor = Windows.UI.Color.FromArgb(255, 251, 253, 255);
        titleBar.InactiveBackgroundColor = Windows.UI.Color.FromArgb(255, 251, 253, 255);
        titleBar.ForegroundColor = Windows.UI.Color.FromArgb(255, 19, 33, 48);
        titleBar.InactiveForegroundColor = Windows.UI.Color.FromArgb(255, 99, 119, 139);
        titleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(255, 251, 253, 255);
        titleBar.ButtonInactiveBackgroundColor = Windows.UI.Color.FromArgb(255, 251, 253, 255);
        titleBar.ButtonForegroundColor = Windows.UI.Color.FromArgb(255, 19, 33, 48);
        titleBar.ButtonInactiveForegroundColor = Windows.UI.Color.FromArgb(255, 99, 119, 139);
        titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(255, 232, 243, 252);
        titleBar.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(255, 211, 227, 240);
    }

    private void SetWindowSizeLimits()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 900;
            presenter.PreferredMinimumHeight = 660;
        }
    }

    private void RefreshModeUi()
    {
        if (GetSelectedModeOrNull() is not { } mode)
        {
            return;
        }

        ListenAddrBox.Header = mode.ListenLabel;
        TargetAddrBox.Header = mode.TargetLabel;
        ModeHintText.Text = mode.Description;
        TargetAddrBox.IsEnabled = mode.NeedsTarget;
        TargetAddrBox.Opacity = mode.NeedsTarget ? 1 : 0.55;

        ListenAddrBox.Text = mode.DefaultListen;
        TargetAddrBox.Text = mode.DefaultTarget;
    }

    private void ApplyTunnelExample(ForwardKind kind, string listenAddr, string targetAddr, string status)
    {
        foreach (var mode in _modes)
        {
            if (mode.Kind == kind)
            {
                ModeCombo.SelectedItem = mode;
                break;
            }
        }

        ListenAddrBox.Text = listenAddr;
        TargetAddrBox.Text = targetAddr;
        StatusText.Text = status;
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        try
        {
            CommandPreviewBox.Text = BuildPreviewCommand();
            RefreshWarning();
        }
        catch (Exception ex)
        {
            CommandPreviewBox.Text = "";
            WarningBar.IsOpen = true;
            WarningBar.Message = ex.Message;
        }
    }

    private void RefreshWarning()
    {
        if (GetSelectedHostOrNull() is not { } host || GetSelectedModeOrNull() is not { } mode)
        {
            WarningBar.IsOpen = false;
            WarningBar.Message = "";
            return;
        }

        var warning = _commandBuilder.BuildWarning(host, mode, ListenAddrBox.Text);
        WarningBar.IsOpen = !string.IsNullOrWhiteSpace(warning);
        WarningBar.Message = warning;
    }

    private string BuildPreviewCommand()
    {
        return _commandBuilder.BuildCommandLine(GetSelectedHost(), GetSelectedMode(), ListenAddrBox.Text, TargetAddrBox.Text);
    }

    private HostConfig GetSelectedHost()
    {
        return GetSelectedHostOrNull() ?? throw new InvalidOperationException("请先选择一个主机。");
    }

    private ForwardModeOption GetSelectedMode()
    {
        return GetSelectedModeOrNull() ?? throw new InvalidOperationException("请先选择一个转发模式。");
    }

    private HostConfig? GetSelectedHostOrNull()
    {
        return HostCombo.SelectedItem as HostConfig;
    }

    private ForwardModeOption? GetSelectedModeOrNull()
    {
        return ModeCombo.SelectedItem as ForwardModeOption;
    }

    private void TunnelList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshSelectedTunnel();
    }

    private void StopTunnelButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is TunnelSession session)
        {
            StopSession(session);
        }
    }

    private void StopAllButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var session in _sessions.Where(session => session.IsRunning).ToList())
        {
            StopSession(session);
        }
    }

    private void AppendSessionLog(TunnelSession session, string line)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            session.AddLog(line);
            if (ReferenceEquals(TunnelList.SelectedItem, session))
            {
                RefreshSelectedTunnel();
            }
        });
    }

    private void MarkSessionExited(TunnelSession session, int? exitCode)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (session.Status is not "已关闭")
            {
                session.Status = exitCode is null ? "已退出" : $"已退出 ({exitCode})";
                session.IsRunning = false;
            }

            RefreshTunnelSummary();
            if (ReferenceEquals(TunnelList.SelectedItem, session))
            {
                RefreshSelectedTunnel();
            }
        });
    }

    private void StopSession(TunnelSession session)
    {
        if (!session.IsRunning)
        {
            return;
        }

        session.Status = "关闭中";
        session.AddLog("正在关闭隧道...");
        session.Runner.Stop();
        session.IsRunning = false;
        session.Status = "已关闭";
        session.AddLog("隧道已关闭。");
        RefreshTunnelSummary();

        if (ReferenceEquals(TunnelList.SelectedItem, session))
        {
            RefreshSelectedTunnel();
        }
    }

    private void RefreshTunnelSummary()
    {
        var runningCount = _sessions.Count(session => session.IsRunning);
        TunnelSummaryText.Text = _sessions.Count == 0
            ? "当前还没有活动隧道。你可以在上面新建本地映射到远端，或者远端映射到本地。"
            : $"共 {_sessions.Count} 条隧道，{runningCount} 条运行中。";
        StopAllButton.IsEnabled = runningCount > 0;
    }

    private void RefreshSelectedTunnel()
    {
        if (TunnelList.SelectedItem is not TunnelSession session)
        {
            SelectedTunnelTitleText.Text = "选中一个隧道查看日志";
            SelectedTunnelCommandBox.Text = "";
            SelectedTunnelLogBox.Text = "暂无日志。";
            return;
        }

        SelectedTunnelTitleText.Text = $"{session.Status}  ·  {session.Title}";
        SelectedTunnelCommandBox.Text = session.CommandLine;
        SelectedTunnelLogBox.Text = session.BuildLogText();
    }

    private void DisposeSessions()
    {
        foreach (var session in _sessions)
        {
            session.Dispose();
        }
    }
}
