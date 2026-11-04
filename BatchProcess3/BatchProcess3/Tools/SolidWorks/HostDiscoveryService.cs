using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using BatchProcess3.Core.SolidWorksHost;

namespace BatchProcess3.Tools.SolidWorks;

/// <summary>
/// 视频链接：https://www.youtube.com/watch?v=axQ-oQKxHH4&list=PLrW43fNmjaQWwIdZxjZrx5FSXcNzaucOO
/// </summary>
public class HostDiscoveryService
{
    public async Task<List<string>> DiscoverHostsAsync(CancellationToken cancellationToken = default)
    {
        var discoveredHosts = new List<string>();

        var request = Encoding.UTF8.GetBytes(BatchProcessHostUrls.DiscoveryRequest);
        using var udpClient = new UdpClient();
        udpClient.EnableBroadcast = true;

        // Send the directed broadcast message to each active NIC (Network Interface Card)
        var targets = GetSubnetBroadcastAddresses();
        targets.Insert(0, IPAddress.Loopback);

        foreach (var target in targets)
        {
            try
            {
                // Send broadcast to targets on subnet
                await udpClient.SendAsync(request, new IPEndPoint(target, BatchProcessHostUrls.DiscoveryPort), cancellationToken);
            }
            catch (Exception e)
            {
                // Ignore
            }
        }
        
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(2000);

        try
        {
            while (true)
            {
                var result = await udpClient.ReceiveAsync(timeoutCts.Token);
                var response = Encoding.UTF8.GetString(result.Buffer);
                if (response == BatchProcessHostUrls.DiscoveryResponse)
                {
                    var ip = result.RemoteEndPoint.Address.ToString();
                    if (!discoveredHosts.Contains(ip))
                        discoveredHosts.Add(ip);
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // 2-second timeout
        }
        catch (Exception e)
        {
            // Ignore
        }
        
        return discoveredHosts;
    }

    public static List<IPAddress> GetSubnetBroadcastAddresses()
    {
        var broadcasts = new List<IPAddress>();
        try
        {
            var networkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
            foreach (var networkInterface in networkInterfaces)
            {
                if (networkInterface.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (networkInterface.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;
                var unicastAddresses = networkInterface.GetIPProperties().UnicastAddresses;
                foreach (var unicastAddress in unicastAddresses)
                {
                    if (unicastAddress.Address.AddressFamily != AddressFamily.InterNetwork)
                        continue;
                    // if (unicastAddress.IPv4Mask == null)
                    //     continue;
                    var ip = unicastAddress.Address.GetAddressBytes();
                    var mask = unicastAddress.IPv4Mask.GetAddressBytes();
                    var broadcast = new byte[4];
                    for (int i = 0; i < 4; i++)
                        broadcast[i] = (byte)(ip[i] | ~mask[i]);
                    broadcasts.Add(new IPAddress(broadcast));
                }
            }
        }
        catch (Exception e)
        {
            // ignore
        }
        
        return broadcasts;
    }
    
}