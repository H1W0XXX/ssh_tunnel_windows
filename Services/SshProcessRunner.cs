using System.Diagnostics;
using SshTunnelProxy.Models;

namespace SshTunnelProxy.Services;

public sealed class SshProcessRunner : IDisposable
{
    private Process? _process;
    private bool _isStopping;

    public event Action<string>? OutputReceived;
    public event Action<int?>? Exited;

    public bool IsRunning => _process is { HasExited: false };

    public void Start(HostConfig host, IReadOnlyList<string> arguments)
    {
        Stop();

        var needsConsole = host.UsesPassword;
        var startInfo = new ProcessStartInfo
        {
            FileName = "ssh.exe",
            UseShellExecute = false,
            CreateNoWindow = !needsConsole,
            RedirectStandardOutput = !needsConsole,
            RedirectStandardError = !needsConsole,
            RedirectStandardInput = false
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var process = new Process
        {
            StartInfo = startInfo,
            EnableRaisingEvents = true
        };

        process.Exited += (_, _) =>
        {
            int? exitCode = null;
            try
            {
                exitCode = process.ExitCode;
            }
            catch
            {
                // ExitCode can be unavailable if the process object was already disposed.
            }

            if (!_isStopping)
            {
                OutputReceived?.Invoke(exitCode is null ? "ssh 已退出。" : $"ssh 已退出，退出码：{exitCode}");
            }

            Exited?.Invoke(exitCode);
        };

        if (!process.Start())
        {
            throw new InvalidOperationException("ssh.exe 启动失败。");
        }

        _process = process;

        if (!needsConsole)
        {
            process.OutputDataReceived += (_, eventArgs) => Emit(eventArgs.Data);
            process.ErrorDataReceived += (_, eventArgs) => Emit(eventArgs.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }
    }

    public void Dispose()
    {
        Stop();
    }

    public void Stop()
    {
        if (_process is not { HasExited: false })
        {
            _process?.Dispose();
            _process = null;
            return;
        }

        try
        {
            _isStopping = true;
            _process.Kill(entireProcessTree: true);
        }
        catch
        {
            // The process may have exited between the state check and Kill.
        }
        finally
        {
            _process.Dispose();
            _process = null;
            _isStopping = false;
        }
    }

    private void Emit(string? line)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            OutputReceived?.Invoke(line);
        }
    }
}
