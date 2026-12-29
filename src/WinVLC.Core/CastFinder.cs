using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace WinVLC.Core;

public sealed record CastDevice(string Id, string Name, string Address, int Port, bool HasScreen)
{
    /// <summary>Media options that send playback to this device through VLC's own casting modules.</summary>
    public string[] Options => [$":sout=#chromecast{{ip={Address},port={Port}{(HasScreen ? "" : ",no-video")}}}", ":demux-filter=demux_chromecast", ":no-sout-chromecast-show-perf-warning"];
}

/// <summary>
/// Finds cast devices by asking on every network the PC is on. VLC's own search only asks on one, which is
/// often a virtual network that WSL, Hyper-V or a VPN added, and then it never finds anything.
/// </summary>
public static class CastFinder
{
    private const string Service = "_googlecast._tcp.local";
    private static readonly IPEndPoint Everyone = new(IPAddress.Parse("224.0.0.251"), 5353);

    public static async Task<IReadOnlyList<CastDevice>> FindAsync(TimeSpan time)
    {
        var networks = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.SupportsMulticast && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork);
        var found = await Task.WhenAll(networks.Select(a => AskAsync(a, time)));
        return [.. found.SelectMany(f => f).DistinctBy(d => d.Id).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static async Task<List<CastDevice>> AskAsync(IPAddress from, TimeSpan time)
    {
        var devices = new List<CastDevice>();
        using var stop = new CancellationTokenSource(time);
        try
        {
            using var socket = new UdpClient(new IPEndPoint(from, 0));
            socket.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, from.GetAddressBytes());
            var question = Question();
            var asking = Task.Run(async () =>
            {
                // Wireless networks drop these messages now and then, so ask more than once.
                for (var i = 0; i < 3; i++) { await socket.SendAsync(question, Everyone, stop.Token); await Task.Delay(900, stop.Token); }
            });
            try { while (true) { var answer = await socket.ReceiveAsync(stop.Token); devices.AddRange(Read(answer.Buffer, answer.RemoteEndPoint.Address)); } }
            catch (OperationCanceledException) { }
            try { await asking; } catch (OperationCanceledException) { }
        }
        catch (SocketException) { } // A network that is only half connected.
        return devices;
    }

    public static byte[] Question()
    {
        var b = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var part in Service.Split('.')) { b.Add((byte)part.Length); b.AddRange(Encoding.ASCII.GetBytes(part)); }
        b.AddRange([0, 0, 12, 0, 1]);
        return [.. b];
    }

    /// <summary>Reads one answer. Anything malformed is ignored, because any device on the network can send these.</summary>
    public static List<CastDevice> Read(ReadOnlySpan<byte> packet, IPAddress sender)
    {
        var devices = new List<CastDevice>();
        try
        {
            if (packet.Length < 12 || (packet[2] & 0x80) == 0) return devices;
            var at = 12;
            for (var i = Short(packet, 4); i > 0; i--) { Name(packet, ref at); at += 4; }
            var ports = new Dictionary<string, (int Port, string Host)>();
            var texts = new Dictionary<string, Dictionary<string, string>>();
            var addresses = new Dictionary<string, string>();
            for (var i = Short(packet, 6) + Short(packet, 8) + Short(packet, 10); i > 0; i--)
            {
                var name = Name(packet, ref at);
                var (type, length) = (Short(packet, at), Short(packet, at + 8));
                at += 10;
                var data = packet.Slice(at, length);
                if (type == 1 && length == 4) addresses[name] = new IPAddress(data).ToString();
                else if (type == 33) { var host = at + 6; ports[name] = (Short(data, 4), Name(packet, ref host)); }
                else if (type == 16) texts[name] = Text(data);
                at += length;
            }
            foreach (var (name, (port, host)) in ports)
            {
                if (!name.EndsWith(Service, StringComparison.OrdinalIgnoreCase) || port == 0) continue;
                var text = texts.GetValueOrDefault(name) ?? [];
                // "ca" is a set of abilities; the first one is a screen.
                var screen = !int.TryParse(text.GetValueOrDefault("ca"), out var abilities) || (abilities & 1) != 0;
                devices.Add(new(text.GetValueOrDefault("id") ?? name, text.GetValueOrDefault("fn") ?? name.Split('.')[0], addresses.GetValueOrDefault(host) ?? sender.ToString(), port, screen));
            }
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException) { }
        return devices;
    }

    private static int Short(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt16BigEndian(b[at..]);

    private static Dictionary<string, string> Text(ReadOnlySpan<byte> data)
    {
        var values = new Dictionary<string, string>();
        for (var i = 0; i < data.Length; i += 1 + data[i])
            if (Encoding.UTF8.GetString(data.Slice(i + 1, data[i])).Split('=', 2) is [var key, var value]) values[key] = value;
        return values;
    }

    private static string Name(ReadOnlySpan<byte> b, ref int at)
    {
        var name = new StringBuilder();
        int i = at, jumps = 0;
        while (b[i] != 0)
        {
            if ((b[i] & 0xC0) == 0xC0)
            {
                if (jumps++ == 0) at = i + 2;
                if (jumps > 20) throw new ArgumentException("The name points at itself.");
                i = (b[i] & 0x3F) << 8 | b[i + 1];
                continue;
            }
            if (name.Length > 0) name.Append('.');
            name.Append(Encoding.UTF8.GetString(b.Slice(i + 1, b[i])));
            i += 1 + b[i];
        }
        if (jumps == 0) at = i + 1;
        return name.ToString();
    }
}
