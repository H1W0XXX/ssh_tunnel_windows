using SshTunnelProxy.Models;

namespace SshTunnelProxy.Services;

public sealed class SshCommandBuilder
{
    public IReadOnlyList<string> BuildArguments(HostConfig host, ForwardModeOption mode, string listenAddr, string targetAddr)
    {
        if (string.IsNullOrWhiteSpace(host.Host))
        {
            throw new InvalidOperationException("主机地址不能为空。");
        }

        if (string.IsNullOrWhiteSpace(host.User))
        {
            throw new InvalidOperationException("登录用户不能为空。");
        }

        listenAddr = NormalizeEndpoint(listenAddr, "127.0.0.1");
        targetAddr = mode.NeedsTarget ? NormalizeEndpoint(targetAddr, "127.0.0.1") : "";

        var args = new List<string>
        {
            "-N",
            "-T",
            "-o",
            "ExitOnForwardFailure=yes",
            "-o",
            "ServerAliveInterval=30",
            "-p",
            host.Port.ToString()
        };

        if (host.UsesPrivateKey && !string.IsNullOrWhiteSpace(host.KeyPath))
        {
            args.Add("-i");
            args.Add(Environment.ExpandEnvironmentVariables(host.KeyPath));
        }

        args.Add(mode.OpenSshFlag);
        args.Add(mode.NeedsTarget ? $"{listenAddr}:{targetAddr}" : listenAddr);
        args.Add($"{host.User}@{host.Host}");

        return args;
    }

    public string BuildCommandLine(HostConfig host, ForwardModeOption mode, string listenAddr, string targetAddr)
    {
        var parts = new[] { "ssh" }.Concat(BuildArguments(host, mode, listenAddr, targetAddr));
        return string.Join(" ", parts.Select(QuoteForCommandLine));
    }

    public string BuildWarning(HostConfig host, ForwardModeOption mode, string listenAddr)
    {
        var warnings = new List<string>();

        if (host.UsesPassword)
        {
            warnings.Add("密码认证不会被写入命令行；一键启动会打开 ssh 进程让你输入密码，或者复制命令到 Windows Terminal 里运行。");
        }

        if (host.UsesPrivateKey && !string.IsNullOrWhiteSpace(host.KeyPath))
        {
            var expandedKeyPath = Environment.ExpandEnvironmentVariables(host.KeyPath);
            if (!File.Exists(expandedKeyPath))
            {
                warnings.Add($"私钥文件不存在：{expandedKeyPath}");
            }
        }

        if (mode.Kind is ForwardKind.RemotePort or ForwardKind.RemoteSocks && IsWildcardListen(listenAddr))
        {
            warnings.Add("远端监听 0.0.0.0 需要在 sshd_config 开启 GatewayPorts yes 或 clientspecified，并重启 sshd。");
        }

        if (mode.Kind is ForwardKind.RemoteSocks)
        {
            warnings.Add("远程 SOCKS5 会在服务器侧开放代理入口，请只绑定 127.0.0.1，除非你明确知道远端防火墙和 GatewayPorts 设置。");
        }

        return string.Join(Environment.NewLine, warnings);
    }

    private static string NormalizeEndpoint(string value, string defaultHost)
    {
        value = value.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException("监听或目标地址不能为空。");
        }

        if (value.StartsWith(":", StringComparison.Ordinal))
        {
            return $"{defaultHost}:{value.TrimStart(':')}";
        }

        if (!value.Contains(':'))
        {
            return $"{defaultHost}:{value}";
        }

        return value;
    }

    private static bool IsWildcardListen(string value)
    {
        value = value.Trim();
        return value.StartsWith("0.0.0.0:", StringComparison.Ordinal)
            || value.Equals("0.0.0.0", StringComparison.Ordinal)
            || value.StartsWith("[::]:", StringComparison.Ordinal)
            || value.StartsWith(":::", StringComparison.Ordinal);
    }

    private static string QuoteForCommandLine(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        var needsQuote = value.Any(ch => char.IsWhiteSpace(ch) || ch is '"' or '\'' or '&' or '|' or '<' or '>' or '^');
        return needsQuote ? $"\"{value.Replace("\"", "\\\"")}\"" : value;
    }
}
