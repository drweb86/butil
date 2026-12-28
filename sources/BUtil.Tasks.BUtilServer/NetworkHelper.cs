using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;

namespace BUtil.Core.TasksTree.BUtilServer.Server;

internal static class NetworkHelper
{
    public static IEnumerable<NetworkInfo> GetMyLocalIps()
    {
        var items = new List<NetworkInfo>();
        foreach (NetworkInterface netInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (netInterface.OperationalStatus == OperationalStatus.Down)
                continue;

            var item = new NetworkInfo(netInterface);

            IPInterfaceProperties ipProps = netInterface.GetIPProperties();
            foreach (UnicastIPAddressInformation addr in ipProps.UnicastAddresses)
                item.Addresses.Add(addr.Address);

            if (item.Addresses.Any())
            {
                items.Add(item);
                item.Addresses = item.Addresses.OrderBy(x => x.AddressFamily).ToList();
            }
        }

        return items;
    }
}
