using SshTunnelProxy.Models;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SshTunnelProxy.Services;

public sealed class HostConfigLoader
{
    private readonly IDeserializer _deserializer = new StaticDeserializerBuilder(new YamlStaticContext())
        .IgnoreUnmatchedProperties()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .Build();

    public string FindDefaultPath()
    {
        var candidates = new[]
        {
            @"D:\go\ssh-gui\hosts.yaml",
            Path.Combine(AppContext.BaseDirectory, "hosts.yaml"),
            Path.Combine(Environment.CurrentDirectory, "hosts.yaml")
        };

        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    public IReadOnlyList<HostConfig> Load(string path)
    {
        if (!File.Exists(path))
        {
            return Array.Empty<HostConfig>();
        }

        var yaml = File.ReadAllText(path);
        var hosts = _deserializer.Deserialize<List<HostConfig>>(yaml) ?? new List<HostConfig>();
        return hosts
            .Where(host => !string.IsNullOrWhiteSpace(host.Host) && !string.IsNullOrWhiteSpace(host.User))
            .ToList();
    }
}
