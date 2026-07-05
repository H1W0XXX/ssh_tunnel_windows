using YamlDotNet.Serialization;

namespace SshTunnelProxy.Models;

public sealed class HostConfig
{
    [YamlMember(Alias = "name")]
    public string Name { get; set; } = "";

    [YamlMember(Alias = "host")]
    public string Host { get; set; } = "";

    [YamlMember(Alias = "port")]
    public int Port { get; set; } = 22;

    [YamlMember(Alias = "lanHost")]
    public string? LanHost { get; set; }

    [YamlMember(Alias = "lanPort")]
    public int? LanPort { get; set; }

    [YamlMember(Alias = "user")]
    public string User { get; set; } = "";

    [YamlMember(Alias = "auth")]
    public string Auth { get; set; } = "private_key";

    [YamlMember(Alias = "keyPath")]
    public string? KeyPath { get; set; }

    [YamlMember(Alias = "password")]
    public string? Password { get; set; }

    [YamlIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name)
        ? $"{User}@{Host}:{Port}"
        : $"{Name}  ·  {User}@{Host}:{Port}";

    [YamlIgnore]
    public bool UsesPrivateKey => string.Equals(Auth, "private_key", StringComparison.OrdinalIgnoreCase);

    [YamlIgnore]
    public bool UsesPassword => string.Equals(Auth, "password", StringComparison.OrdinalIgnoreCase);
}
