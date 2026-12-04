using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.Platform.Tv;

/// <summary>Wakes the TV and switches it to the PC (the Xbox button's "wake the TV" action).</summary>
public interface ITvRemote
{
    /// <summary>Returns what was done, for the log.</summary>
    Task<string> WakeAndSwitchAsync(CancellationToken cancel);
}

public static class TvRemotes
{
    /// <summary>The remote for the chosen detection method; null when it can't wake or switch the TV.</summary>
    public static ITvRemote? Create(TvSettings tv)
    {
        ArgumentNullException.ThrowIfNull(tv);
        var address = new TvAddress(tv.Host, tv.FallbackIp);
        return tv.Detection switch
        {
            TvDetection.AndroidTvAdb => new AdbRemote(tv, address),
            TvDetection.Roku => new RokuRemote(tv, address),
            TvDetection.LgWebOs => new LgRemote(tv, address),
            TvDetection.Cec => new CecRemote(tv),
            TvDetection.PingOnly when MacAddress.Parse(tv.MacAddress) is not null => new WakeOnLanRemote(tv),
            _ => null,
        };
    }
}

/// <summary>Wake-on-LAN and the TV's network (MAC) address.</summary>
public static partial class WakeOnLan
{
    /// <summary>Sends the "magic packet" to the whole local network (UDP port 9). False when the address is invalid.</summary>
    public static bool Send(string mac)
    {
        if (MacAddress.Parse(mac) is not byte[] bytes)
        {
            return false;
        }
        byte[] packet = MacAddress.MagicPacket(bytes);
        using var udp = new UdpClient { EnableBroadcast = true };
        udp.Send(packet, packet.Length, new IPEndPoint(IPAddress.Broadcast, 9));
        return true;
    }

    /// <summary>The network address of a device on the local network, from Windows' own table (ARP); the device must be
    /// on. Null when unknown.</summary>
    public static string? MacOf(IPAddress ip)
    {
        ArgumentNullException.ThrowIfNull(ip);
        if (ip.AddressFamily != AddressFamily.InterNetwork)
        {
            return null;
        }
#pragma warning disable CS0618 // IPv4 address as a number, which SendARP needs
        uint dest = (uint)ip.Address;
#pragma warning restore CS0618
        var mac = new byte[8];
        uint length = (uint)mac.Length;
        return SendARP(dest, 0, mac, ref length) == 0 && length == 6 ? MacAddress.Format(mac.AsSpan(0, 6)) : null;
    }

    [LibraryImport("iphlpapi.dll")]
    private static partial int SendARP(uint destIp, uint srcIp, [Out] byte[] mac, ref uint length);
}

/// <summary>Only Wake-on-LAN (ping-only detection).</summary>
public sealed class WakeOnLanRemote(TvSettings tv) : ITvRemote
{
    public Task<string> WakeAndSwitchAsync(CancellationToken cancel) =>
        Task.FromResult(WakeOnLan.Send(tv.MacAddress) ? "Wake-on-LAN sent" : "no network address for Wake-on-LAN");
}

/// <summary>Android/Google TV: Wake-on-LAN (if set), ADB wake key, then the PC's HDMI input through the standard link.</summary>
public sealed class AdbRemote(TvSettings tv, TvAddress address) : ITvRemote
{
    private static readonly TimeSpan AdbTimeout = TimeSpan.FromSeconds(5);

    public async Task<string> WakeAndSwitchAsync(CancellationToken cancel)
    {
        var done = new List<string>();
        if (WakeOnLan.Send(tv.MacAddress))
        {
            done.Add("Wake-on-LAN sent");
        }
        IPAddress? ip = await WaitForAnswerAsync(address, TimeSpan.FromSeconds(20), cancel).ConfigureAwait(false);
        if (ip is null)
        {
            done.Add("the TV didn't answer (it may need \"network standby\" or Wake-on-LAN turned on)");
            return string.Join("; ", done);
        }
        string target = $"{ip}:{tv.AdbPort}";
        await Task.Run(() => SafeProcess.Run(tv.AdbPath, ["connect", target], AdbTimeout, cancel), cancel).ConfigureAwait(false);
        ProcessResult wake = await Task.Run(() => SafeProcess.Run(tv.AdbPath, ["-s", target, "shell", "input", "keyevent", "KEYCODE_WAKEUP"], AdbTimeout, cancel), cancel)
            .ConfigureAwait(false);
        done.Add(wake.ExitCode == 0 ? "woken over ADB" : "ADB wake failed");
        if (tv.AdbSwitchInputId.Length == 0 || !AndroidTvInputs.IsSafeInputId(tv.AdbSwitchInputId))
        {
            done.Add("no PC input set to switch to (Settings → Behaviour → Find)");
            return string.Join("; ", done);
        }
        string uri = AndroidTvInputs.PassthroughUri(tv.AdbSwitchInputId);
        ProcessResult open = await Task.Run(() => SafeProcess.Run(tv.AdbPath,
            ["-s", target, "shell", "am", "start", "-a", "android.intent.action.VIEW", "-d", uri], AdbTimeout, cancel), cancel).ConfigureAwait(false);
        if (open.ExitCode == 0 && !open.Output.Contains("Error", StringComparison.OrdinalIgnoreCase))
        {
            done.Add("switched to the PC input");
            return string.Join("; ", done);
        }
        // The standard link needs the TV's own live-TV app (missing, or disabled for another launcher): press the
        // HDMI input key for the PC's port instead.
        ProcessResult inputs = await Task.Run(() => SafeProcess.Run(tv.AdbPath, ["-s", target, "shell", "dumpsys", "tv_input"], TimeSpan.FromSeconds(10), cancel), cancel)
            .ConfigureAwait(false);
        if (AndroidTvInputs.HdmiPort(inputs.Output, tv.AdbSwitchInputId) is not int port)
        {
            done.Add("switching input failed (the TV has no app for it, and the PC's HDMI port wasn't found)");
            return string.Join("; ", done);
        }
        ProcessResult key = await Task.Run(() => SafeProcess.Run(tv.AdbPath, ["-s", target, "shell", "input", "keyevent", AndroidTvInputs.HdmiKey(port)], AdbTimeout, cancel), cancel)
            .ConfigureAwait(false);
        done.Add(key.ExitCode == 0 ? $"pressed the TV's HDMI {port} input key" : "switching input failed");
        return string.Join("; ", done);
    }

    internal static async Task<IPAddress?> WaitForAnswerAsync(TvAddress address, TimeSpan within, CancellationToken cancel)
    {
        DateTime until = DateTime.UtcNow + within;
        while (DateTime.UtcNow < until)
        {
            if (await address.GetAsync(cancel).ConfigureAwait(false) is IPAddress ip &&
                await TvPing.AnswersAsync(ip, TimeSpan.FromMilliseconds(900), cancel).ConfigureAwait(false))
            {
                return ip;
            }
            await Task.Delay(1000, cancel).ConfigureAwait(false);
        }
        return null;
    }

    /// <summary>The TV's inputs and its network address, for the Behaviour page's "Find" button (TV on).</summary>
    public static async Task<(IReadOnlyList<string> Inputs, string? Mac, string? Problem)> FindAsync(TvSettings tv, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(tv);
        IPAddress? ip = await new TvAddress(tv.Host, tv.FallbackIp).GetAsync(cancel).ConfigureAwait(false);
        if (ip is null || !await TvPing.AnswersAsync(ip, TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false))
        {
            return ([], null, "the TV doesn't answer: turn it on first");
        }
        string? mac = WakeOnLan.MacOf(ip);
        if (tv.Detection != TvDetection.AndroidTvAdb)
        {
            return ([], mac, null);
        }
        string target = $"{ip}:{tv.AdbPort}";
        await Task.Run(() => SafeProcess.Run(tv.AdbPath, ["connect", target], AdbTimeout, cancel), cancel).ConfigureAwait(false);
        ProcessResult r = await Task.Run(() => SafeProcess.Run(tv.AdbPath, ["-s", target, "shell", "dumpsys", "tv_input"], TimeSpan.FromSeconds(10), cancel), cancel)
            .ConfigureAwait(false);
        IReadOnlyList<string> inputs = AndroidTvInputs.ParseInputIds(r.Output);
        return (inputs, mac, inputs.Count == 0 ? "the TV didn't list its inputs over ADB" : null);
    }
}

/// <summary>Roku TV through its local control API (plain HTTP on the local network, port 8060).</summary>
public static class RokuClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    public static async Task<string?> GetAsync(IPAddress ip, string path, CancellationToken cancel)
    {
        try
        {
            using HttpResponseMessage r = await Http.GetAsync(new Uri($"http://{ip}:{RokuEcp.Port}{path}"), cancel).ConfigureAwait(false);
            return r.IsSuccessStatusCode ? await r.Content.ReadAsStringAsync(cancel).ConfigureAwait(false) : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            return null;
        }
    }

    public static async Task<bool> PostAsync(IPAddress ip, string path, CancellationToken cancel)
    {
        try
        {
            using HttpResponseMessage r = await Http.PostAsync(new Uri($"http://{ip}:{RokuEcp.Port}{path}"), null, cancel).ConfigureAwait(false);
            return r.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            return false;
        }
    }
}

public sealed class RokuDetector(TvSettings tv, TvAddress address) : ITvDetector
{
    public async Task<TvObservation> CheckAsync(CancellationToken cancel)
    {
        IPAddress? ip = await address.GetAsync(cancel).ConfigureAwait(false);
        if (ip is null || !await TvPing.AnswersAsync(ip, TvDetectors.PingTimeout, cancel).ConfigureAwait(false))
        {
            return TvObservation.NoAnswer;
        }
        string? power = await RokuClient.GetAsync(ip, "/query/device-info", cancel).ConfigureAwait(false);
        string? app = await RokuClient.GetAsync(ip, "/query/active-app", cancel).ConfigureAwait(false);
        return new TvObservation(true, RokuEcp.Parse(app, power, tv.PcInputId));
    }
}

public sealed class RokuRemote(TvSettings tv, TvAddress address) : ITvRemote
{
    public async Task<string> WakeAndSwitchAsync(CancellationToken cancel)
    {
        var done = new List<string>();
        if (WakeOnLan.Send(tv.MacAddress))
        {
            done.Add("Wake-on-LAN sent");
        }
        IPAddress? ip = await AdbRemote.WaitForAnswerAsync(address, TimeSpan.FromSeconds(20), cancel).ConfigureAwait(false);
        if (ip is null)
        {
            done.Add("the TV didn't answer (turn on Settings → System → Power → Fast TV start)");
            return string.Join("; ", done);
        }
        done.Add(await RokuClient.PostAsync(ip, "/keypress/PowerOn", cancel).ConfigureAwait(false) ? "powered on" : "power on refused (Control by mobile apps?)");
        string input = RokuEcp.IsSafeAppId(tv.PcInputId) ? tv.PcInputId : "";
        if (input.Length > 0)
        {
            done.Add(await RokuClient.PostAsync(ip, "/launch/" + input, cancel).ConfigureAwait(false) ? "switched to the PC input" : "switching input failed");
        }
        return string.Join("; ", done);
    }

    /// <summary>The input in front now (the TV on the PC: that's the PC input).</summary>
    public static async Task<string?> CurrentInputAsync(TvSettings tv, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(tv);
        IPAddress? ip = await new TvAddress(tv.Host, tv.FallbackIp).GetAsync(cancel).ConfigureAwait(false);
        return ip is null ? null : RokuEcp.ActiveApp(await RokuClient.GetAsync(ip, "/query/active-app", cancel).ConfigureAwait(false));
    }
}

/// <summary>LG webOS through its local control connection (WebSocket over TLS, port 3001; the TV's own certificate).</summary>
public sealed class LgClient : IDisposable
{
    private readonly ClientWebSocket _socket = new();

    private LgClient(string pinnedCertificate)
    {
        // The TV has its own self-signed certificate: trusted at pairing ("trust on first use"), then only that one.
        Certificate = pinnedCertificate;
        _socket.Options.RemoteCertificateValidationCallback = (_, cert, _, errors) =>
        {
            if (errors == System.Net.Security.SslPolicyErrors.None)
            {
                return true;
            }
            string? seen = cert?.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256);
            if (seen is null)
            {
                return false;
            }
            if (Certificate.Length == 0)
            {
                Certificate = seen;   // first pairing
                return true;
            }
            return string.Equals(seen, Certificate, StringComparison.OrdinalIgnoreCase);
        };
    }

    /// <summary>The TV certificate's fingerprint (new after a first pairing).</summary>
    public string Certificate { get; private set; }

    /// <summary>Connects and registers. With no key, the TV asks the user to allow the app (up to 60 s) and
    /// <see cref="ClientKey"/> holds the new key.</summary>
    public static async Task<LgClient> ConnectAsync(IPAddress ip, string clientKey, string pinnedCertificate, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(ip);
        var c = new LgClient(clientKey.Length == 0 ? "" : pinnedCertificate);
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            await c._socket.ConnectAsync(new Uri($"wss://{ip}:{LgSsap.Port}"), cts.Token).ConfigureAwait(false);
            await c.SendAsync(LgSsap.Register(clientKey), cancel).ConfigureAwait(false);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            wait.CancelAfter(clientKey.Length > 0 ? TimeSpan.FromSeconds(5) : TimeSpan.FromSeconds(60));
            while (true)
            {
                var msg = LgSsap.Read(await c.ReceiveAsync(wait.Token).ConfigureAwait(false));
                if (msg is { Type: "registered" } m)
                {
                    c.ClientKey = (string?)m.Payload?["client-key"] ?? clientKey;
                    return c;
                }
                if (msg is { Type: "error" })
                {
                    throw new InvalidOperationException("the TV refused the connection");
                }
            }
        }
        catch
        {
            c.Dispose();
            throw;
        }
    }

    public string ClientKey { get; private set; } = "";

    public async Task<string?> ForegroundAppAsync(CancellationToken cancel)
    {
        await SendAsync(LgSsap.ForegroundApp(), cancel).ConfigureAwait(false);
        return (string?)(await ResponseAsync("fg_0", cancel).ConfigureAwait(false))?["appId"];
    }

    public async Task<bool> LaunchAsync(string appId, CancellationToken cancel)
    {
        await SendAsync(LgSsap.Launch(appId), cancel).ConfigureAwait(false);
        return await ResponseAsync("launch_0", cancel).ConfigureAwait(false) is not null;
    }

    private async Task<System.Text.Json.Nodes.JsonObject?> ResponseAsync(string id, CancellationToken cancel)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        cts.CancelAfter(TimeSpan.FromSeconds(4));
        while (true)
        {
            var msg = LgSsap.Read(await ReceiveAsync(cts.Token).ConfigureAwait(false));
            if (msg is { } m && m.Id == id)
            {
                return m.Type == "response" ? m.Payload : null;
            }
        }
    }

    private Task SendAsync(string text, CancellationToken cancel) =>
        _socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, cancel);

    private async Task<string> ReceiveAsync(CancellationToken cancel)
    {
        var buffer = new byte[16 * 1024];
        using var ms = new MemoryStream();
        WebSocketReceiveResult r;
        do
        {
            r = await _socket.ReceiveAsync(buffer, cancel).ConfigureAwait(false);
            if (r.MessageType == WebSocketMessageType.Close)
            {
                throw new WebSocketException("the TV closed the connection");
            }
            ms.Write(buffer, 0, r.Count);
            if (ms.Length > 1024 * 1024)
            {
                throw new WebSocketException("message too large");
            }
        }
        while (!r.EndOfMessage);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public void Dispose() => _socket.Dispose();
}

public sealed class LgDetector(TvSettings tv, TvAddress address) : ITvDetector
{
    public async Task<TvObservation> CheckAsync(CancellationToken cancel)
    {
        IPAddress? ip = await address.GetAsync(cancel).ConfigureAwait(false);
        if (ip is null || !await TvPing.AnswersAsync(ip, TvDetectors.PingTimeout, cancel).ConfigureAwait(false))
        {
            return TvObservation.NoAnswer;
        }
        if (tv.LgClientKey.Length == 0)
        {
            return new TvObservation(true, PcInput.Unknown);   // not paired yet (Settings → TV → Pair)
        }
        try
        {
            using LgClient c = await LgClient.ConnectAsync(ip, tv.LgClientKey, tv.LgCertificate, cancel).ConfigureAwait(false);
            return new TvObservation(true, LgSsap.Parse(await c.ForegroundAppAsync(cancel).ConfigureAwait(false), tv.PcInputId));
        }
        catch (Exception e) when (e is WebSocketException or InvalidOperationException or OperationCanceledException && !cancel.IsCancellationRequested)
        {
            return new TvObservation(true, PcInput.Unknown);
        }
    }
}

public sealed class LgRemote(TvSettings tv, TvAddress address) : ITvRemote
{
    public async Task<string> WakeAndSwitchAsync(CancellationToken cancel)
    {
        var done = new List<string>();
        done.Add(WakeOnLan.Send(tv.MacAddress) ? "Wake-on-LAN sent" : "no network address for Wake-on-LAN (Settings → Behaviour → Find)");
        IPAddress? ip = await AdbRemote.WaitForAnswerAsync(address, TimeSpan.FromSeconds(25), cancel).ConfigureAwait(false);
        if (ip is null || tv.LgClientKey.Length == 0 || !RokuEcp.IsSafeAppId(tv.PcInputId))
        {
            done.Add(ip is null ? "the TV didn't answer (turn on Wake-on-LAN / Quick Start+ on the TV)" : "not paired or no PC input set");
            return string.Join("; ", done);
        }
        try
        {
            using LgClient c = await LgClient.ConnectAsync(ip, tv.LgClientKey, tv.LgCertificate, cancel).ConfigureAwait(false);
            done.Add(await c.LaunchAsync(tv.PcInputId, cancel).ConfigureAwait(false) ? "switched to the PC input" : "switching input failed");
        }
        catch (Exception e) when (e is WebSocketException or InvalidOperationException or OperationCanceledException && !cancel.IsCancellationRequested)
        {
            done.Add("couldn't connect to the TV: " + e.Message);
        }
        return string.Join("; ", done);
    }

    /// <summary>Pairs (the TV asks to allow the app) and reads the input in front. Returns (key, certificate, input, problem).</summary>
    public static async Task<(string? Key, string? Certificate, string? Input, string? Problem)> PairAsync(TvSettings tv, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(tv);
        IPAddress? ip = await new TvAddress(tv.Host, tv.FallbackIp).GetAsync(cancel).ConfigureAwait(false);
        if (ip is null)
        {
            return (null, null, null, "the TV's address isn't known");
        }
        try
        {
            using LgClient c = await LgClient.ConnectAsync(ip, tv.LgClientKey, tv.LgCertificate, cancel).ConfigureAwait(false);
            return (c.ClientKey, c.Certificate, await c.ForegroundAppAsync(cancel).ConfigureAwait(false), null);
        }
        catch (Exception e) when (e is WebSocketException or InvalidOperationException or OperationCanceledException && !cancel.IsCancellationRequested)
        {
            return (null, null, null, e is OperationCanceledException ? "no answer: allow the app on the TV within a minute" : e.Message);
        }
    }
}

/// <summary>HDMI-CEC through a Pulse-Eight adapter and libCEC's cec-client: TV on = showing the PC.</summary>
public sealed class CecDetector(TvSettings tv) : ITvDetector
{
    public async Task<TvObservation> CheckAsync(CancellationToken cancel)
    {
        ProcessResult r = await Task.Run(() => SafeProcess.Run(tv.CecClientPath, ["-s", "-d", "1"], TimeSpan.FromSeconds(8), "pow 0\n", cancel), cancel)
            .ConfigureAwait(false);
        return CecOutput.TvPower(r.Output) switch
        {
            true => new TvObservation(true, PcInput.Shown),
            false => TvObservation.NoAnswer,
            null => new TvObservation(true, PcInput.Unknown),
        };
    }
}

public sealed class CecRemote(TvSettings tv) : ITvRemote
{
    public async Task<string> WakeAndSwitchAsync(CancellationToken cancel)
    {
        ProcessResult on = await Task.Run(() => SafeProcess.Run(tv.CecClientPath, ["-s", "-d", "1"], TimeSpan.FromSeconds(8), "on 0\n", cancel), cancel)
            .ConfigureAwait(false);
        ProcessResult active = await Task.Run(() => SafeProcess.Run(tv.CecClientPath, ["-s", "-d", "1"], TimeSpan.FromSeconds(8), "as\n", cancel), cancel)
            .ConfigureAwait(false);
        return $"{(on.ExitCode == 0 ? "TV turned on" : "turn on failed")}; {(active.ExitCode == 0 ? "PC made the active input" : "switching input failed")} (HDMI-CEC)";
    }
}
