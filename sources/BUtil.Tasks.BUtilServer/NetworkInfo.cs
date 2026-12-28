using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;

namespace BUtil.Core.TasksTree.BUtilServer.Server;

internal sealed class NetworkInfo(NetworkInterface networkInterface)
{
    public string Name { get; } = networkInterface.Name;
    public string Description { get; } = networkInterface.Description;
    public NetworkInterfaceType InterfaceType { get; } = networkInterface.NetworkInterfaceType;
    public List<IPAddress> Addresses { get; set; } = [];
}
