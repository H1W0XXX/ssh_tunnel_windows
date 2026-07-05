using SshTunnelProxy.Models;
using YamlDotNet.Serialization;

namespace SshTunnelProxy.Services;

[YamlStaticContext]
[YamlSerializable(typeof(HostConfig))]
public partial class YamlStaticContext : StaticContext
{
}
