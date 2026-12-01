using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PcTvConsoleBridge.Platform.Tv;

/// <summary>
/// The TV's address: its host name looked up again every minute (DHCP can move it), else the fallback IP.
/// Lookups have a time limit and never block the caller's thread.
/// </summary>
public sealed class TvAddress(string host, string fallbackIp)
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LookupTimeout = TimeSpan.FromSeconds(2);

    private IPAddress? _current;
    private DateTime _resolvedAt = DateTime.MinValue;

    public async Task<IPAddress?> GetAsync(CancellationToken cancel)
    {
        if (_current is not null && DateTime.UtcNow - _resolvedAt < Refresh)
        {
            return _current;
        }
        _resolvedAt = DateTime.UtcNow;
        _current = await ResolveAsync(cancel).ConfigureAwait(false);
        return _current;
    }

    private async Task<IPAddress?> ResolveAsync(CancellationToken cancel)
    {
        if (IPAddress.TryParse(host, out IPAddress? direct))
        {
            return direct;
        }
        if (host.Length > 0)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            cts.CancelAfter(LookupTimeout);
            try
            {
                IPAddress[] found = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cts.Token).ConfigureAwait(false);
                if (found.Length > 0)
                {
                    return found[0];
                }
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException && !cancel.IsCancellationRequested)
            {
                // Name not found or too slow: use the fallback.
            }
        }
        return IPAddress.TryParse(fallbackIp, out IPAddress? ip) ? ip : null;
    }
}

public static class TvPing
{
    /// <summary>One ping; a fully switched-off TV doesn't answer. Async with a time limit, so it can't hang the app.</summary>
    public static async Task<bool> AnswersAsync(IPAddress address, TimeSpan timeout, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(address);
        using var ping = new Ping();
        try
        {
            PingReply reply = await ping.SendPingAsync(address, timeout, cancellationToken: cancel).ConfigureAwait(false);
            return reply.Status == IPStatus.Success;
        }
        catch (PingException)
        {
            return false;
        }
    }
}
