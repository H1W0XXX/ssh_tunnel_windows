using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using SshTunnelProxy.Services;

namespace SshTunnelProxy.Models;

public sealed class TunnelSession : INotifyPropertyChanged, IDisposable
{
    private string _status = "启动中";
    private bool _isRunning = true;

    public TunnelSession(
        HostConfig host,
        ForwardModeOption mode,
        string listenAddr,
        string targetAddr,
        string commandLine,
        string warning,
        SshProcessRunner runner)
    {
        Host = host;
        Mode = mode;
        ListenAddr = listenAddr;
        TargetAddr = targetAddr;
        CommandLine = commandLine;
        Warning = warning;
        Runner = runner;
        StartedAt = DateTime.Now;
    }

    public Guid Id { get; } = Guid.NewGuid();

    public HostConfig Host { get; }

    public ForwardModeOption Mode { get; }

    public string ListenAddr { get; }

    public string TargetAddr { get; }

    public string CommandLine { get; }

    public string Warning { get; }

    public DateTime StartedAt { get; }

    public SshProcessRunner Runner { get; }

    public ObservableCollection<string> Logs { get; } = new();

    public string Title => $"{Host.DisplayName}  ·  {Mode.Title}";

    public string Route => Mode.NeedsTarget ? $"{ListenAddr} -> {TargetAddr}" : ListenAddr;

    public string StartedAtText => StartedAt.ToString("HH:mm:ss");

    public string Status
    {
        get => _status;
        set => SetField(ref _status, value);
    }

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (SetField(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(CanStop));
            }
        }
    }

    public bool CanStop => IsRunning;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void AddLog(string line)
    {
        var prefix = DateTime.Now.ToString("HH:mm:ss");
        Logs.Add($"[{prefix}] {line}");
    }

    public string BuildLogText()
    {
        return Logs.Count == 0 ? "暂无日志。" : string.Join(Environment.NewLine, Logs);
    }

    public void Dispose()
    {
        Runner.Dispose();
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
