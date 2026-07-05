namespace SshTunnelProxy.Models;

public enum ForwardKind
{
    LocalPort,
    RemotePort,
    LocalSocks,
    RemoteSocks
}

public sealed class ForwardModeOption
{
    public ForwardKind Kind { get; init; }

    public string Title { get; init; } = "";

    public string Description { get; init; } = "";

    public string ListenLabel { get; init; } = "监听地址";

    public string TargetLabel { get; init; } = "目标地址";

    public string DefaultListen { get; init; } = "127.0.0.1:8080";

    public string DefaultTarget { get; init; } = "127.0.0.1:80";

    public bool NeedsTarget => Kind is ForwardKind.LocalPort or ForwardKind.RemotePort;

    public string OpenSshFlag => Kind switch
    {
        ForwardKind.LocalPort => "-L",
        ForwardKind.RemotePort => "-R",
        ForwardKind.LocalSocks => "-D",
        ForwardKind.RemoteSocks => "-R",
        _ => throw new InvalidOperationException("未知的转发模式。")
    };
}
