using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PcTvConsoleBridge.Core.Tv;

/// <summary>
/// Android TV inputs. Every Android/Google TV names its inputs "package/.Service/HWnn" in its TV input list
/// ("dumpsys tv_input"), and opens one from the standard link content://android.media.tv/passthrough/&lt;input&gt;.
/// </summary>
public static partial class AndroidTvInputs
{
    /// <summary>The input IDs in "dumpsys tv_input" output, in order, without repeats.</summary>
    public static IReadOnlyList<string> ParseInputIds(string? dumpsys)
    {
        if (string.IsNullOrEmpty(dumpsys))
        {
            return [];
        }
        return [.. InputIdPattern().Matches(dumpsys).Select(m => m.Value).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The input whose hardware number matches the PC input the TV reports (TCL and MediaTek-based TVs:
    /// setting value 15 = ".../HW15"). Null when none matches.</summary>
    public static string? PickForPc(IReadOnlyList<string> inputIds, string? pcInputId)
    {
        ArgumentNullException.ThrowIfNull(inputIds);
        if (string.IsNullOrEmpty(pcInputId))
        {
            return null;
        }
        return inputIds.FirstOrDefault(i => i.EndsWith("/HW" + pcInputId, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsSafeInputId(string? id) => !string.IsNullOrEmpty(id) && id.Length <= 200 && SafeId().IsMatch(id);

    /// <summary>The link that opens that input. Every character outside letters/digits is %-encoded, so it is safe to
    /// pass through the TV's shell.</summary>
    public static string PassthroughUri(string inputId)
    {
        if (!IsSafeInputId(inputId))
        {
            throw new ArgumentException("Not a TV input ID.", nameof(inputId));
        }
        return "content://android.media.tv/passthrough/" + Uri.EscapeDataString(inputId);
    }

    /// <summary>
    /// The HDMI port (1-4) of an input from "dumpsys tv_input" ("id=15, type=9, … hdmi_port=1" for …/HW15), for the
    /// TV's HDMI input keys. They work where the standard link doesn't: the link needs the TV's own live-TV app, which
    /// some TVs don't have or users disable (e.g. with another launcher).
    /// </summary>
    public static int? HdmiPort(string? dumpsys, string? inputId)
    {
        if (string.IsNullOrEmpty(dumpsys) || HardwareNumber().Match(inputId ?? "") is not { Success: true } hw)
        {
            return null;
        }
        foreach (Match m in HardwareInfo().Matches(dumpsys))
        {
            if (m.Groups[1].Value == hw.Groups[1].Value)
            {
                return int.TryParse(m.Groups[2].Value, CultureInfo.InvariantCulture, out int port) && port is >= 1 and <= 4 ? port : null;
            }
        }
        return null;
    }

    /// <summary>Android's key for an HDMI input (KEYCODE_TV_INPUT_HDMI_1 … _4).</summary>
    public static string HdmiKey(int port) => "KEYCODE_TV_INPUT_HDMI_" + port.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"/HW(\d+)$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex HardwareNumber();

    [GeneratedRegex(@"\bid=(\d+),[^}\n]*?\bhdmi_port=(\d+)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex HardwareInfo();

    [GeneratedRegex(@"\b[A-Za-z][\w.]*/[\w.$]+/HW\d+\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex InputIdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9._/$-]+$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SafeId();
}

/// <summary>Network (MAC) addresses for Wake-on-LAN.</summary>
public static class MacAddress
{
    /// <summary>"AA:BB:CC:DD:EE:FF" or "aa-bb-cc-dd-ee-ff" → 6 bytes; null when it isn't one (or is all zeros).</summary>
    public static byte[]? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        string[] parts = text.Trim().Split(':', '-');
        if (parts.Length != 6)
        {
            return null;
        }
        var bytes = new byte[6];
        for (int i = 0; i < 6; i++)
        {
            if (parts[i].Length != 2 || !byte.TryParse(parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
            {
                return null;
            }
        }
        return bytes.All(b => b == 0) ? null : bytes;
    }

    public static string Format(ReadOnlySpan<byte> mac) => mac.Length != 6 ? "" : string.Join(':', mac.ToArray().Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

    /// <summary>The Wake-on-LAN "magic packet": 6 × 0xFF, then the address 16 times.</summary>
    public static byte[] MagicPacket(ReadOnlySpan<byte> mac)
    {
        if (mac.Length != 6)
        {
            throw new ArgumentException("A MAC address has 6 bytes.", nameof(mac));
        }
        var packet = new byte[102];
        packet.AsSpan(0, 6).Fill(0xFF);
        for (int i = 0; i < 16; i++)
        {
            mac.CopyTo(packet.AsSpan(6 + (i * 6)));
        }
        return packet;
    }
}

/// <summary>
/// Roku TVs' local control API (ECP, http://tv:8060): which "app" is in front (inputs are apps such as
/// "tvinput.hdmi1"), the power state, and commands to power on and open an input. Roku: Settings → System → Advanced
/// system settings → Control by mobile apps → Network access: Default or Permissive.
/// </summary>
public static class RokuEcp
{
    public const int Port = 8060;

    /// <summary>The id of the app in front, from /query/active-app; null when unreadable.</summary>
    public static string? ActiveApp(string? xml)
    {
        XDocument? doc = Load(xml);
        return doc?.Root?.Element("app")?.Attribute("id")?.Value is { Length: > 0 } id ? id : null;
    }

    /// <summary>From /query/device-info: "PowerOn", "DisplayOff", "Ready"…; null when unreadable.</summary>
    public static string? PowerMode(string? xml) => Load(xml)?.Root?.Element("power-mode")?.Value;

    public static PcInput Parse(string? activeAppXml, string? powerXml, string pcInputApp)
    {
        string? power = PowerMode(powerXml);
        if (power is not null && !power.Equals("PowerOn", StringComparison.OrdinalIgnoreCase))
        {
            return PcInput.NotShown;   // display off / standby
        }
        string? app = ActiveApp(activeAppXml);
        return app is null ? PcInput.Unknown
            : pcInputApp.Length == 0 ? (app.StartsWith("tvinput.hdmi", StringComparison.OrdinalIgnoreCase) ? PcInput.Shown : PcInput.NotShown)
            : app.Equals(pcInputApp, StringComparison.OrdinalIgnoreCase) ? PcInput.Shown : PcInput.NotShown;
    }

    public static bool IsSafeAppId(string? id) => !string.IsNullOrEmpty(id) && id.Length <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private static XDocument? Load(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return null;
        }
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1_000_000 });
            return XDocument.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }
    }
}

/// <summary>
/// LG webOS TVs' local control connection (SSAP over a WebSocket on port 3001). The TV asks once to allow the app;
/// it then gives a key that is kept in the settings. Inputs are apps such as "com.webos.app.hdmi1".
/// </summary>
public static class LgSsap
{
    public const int Port = 3001;

    public static readonly string[] Permissions =
    [
        "LAUNCH", "READ_RUNNING_APPS", "READ_INSTALLED_APPS", "READ_INPUT_DEVICE_LIST", "CONTROL_INPUT_TV", "READ_POWER_STATE",
    ];

    public static string Register(string? clientKey)
    {
        var payload = new JsonObject
        {
            ["forcePairing"] = false,
            ["pairingType"] = "PROMPT",
            ["manifest"] = new JsonObject
            {
                ["manifestVersion"] = 1,
                ["appVersion"] = "1.0",
                ["permissions"] = new JsonArray([.. Permissions.Select(p => (JsonNode)JsonValue.Create(p))]),
            },
        };
        if (!string.IsNullOrEmpty(clientKey))
        {
            payload["client-key"] = clientKey;
        }
        return new JsonObject { ["type"] = "register", ["id"] = "register_0", ["payload"] = payload }.ToJsonString();
    }

    public static string Request(string id, string uri, JsonObject? payload = null)
    {
        var o = new JsonObject { ["type"] = "request", ["id"] = id, ["uri"] = uri };
        if (payload is not null)
        {
            o["payload"] = payload;
        }
        return o.ToJsonString();
    }

    public static string ForegroundApp() => Request("fg_0", "ssap://com.webos.applicationManager/getForegroundAppInfo");

    public static string Launch(string appId) => Request("launch_0", "ssap://system.launcher/launch", new JsonObject { ["id"] = appId });

    /// <summary>(type, id, payload) of a message from the TV; null when it isn't JSON.</summary>
    public static (string Type, string Id, JsonObject? Payload)? Read(string? json)
    {
        try
        {
            if (JsonNode.Parse(json ?? "") is not JsonObject o)
            {
                return null;
            }
            return ((string?)o["type"] ?? "", (string?)o["id"] ?? "", o["payload"] as JsonObject);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static PcInput Parse(string? foregroundAppId, string pcInputApp) =>
        foregroundAppId is null ? PcInput.Unknown
        : pcInputApp.Length == 0 ? (foregroundAppId.StartsWith("com.webos.app.hdmi", StringComparison.OrdinalIgnoreCase) ? PcInput.Shown : PcInput.NotShown)
        : foregroundAppId.Equals(pcInputApp, StringComparison.OrdinalIgnoreCase) ? PcInput.Shown : PcInput.NotShown;
}

/// <summary>libCEC's cec-client (Pulse-Eight USB-CEC adapter): its answers to "pow 0" (TV power).</summary>
public static class CecOutput
{
    /// <summary>True = on, false = standby, null = no answer.</summary>
    public static bool? TvPower(string? output)
    {
        if (string.IsNullOrEmpty(output))
        {
            return null;
        }
        int at = output.IndexOf("power status:", StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            return null;
        }
        string rest = output[(at + "power status:".Length)..].TrimStart();
        return rest.StartsWith("on", StringComparison.OrdinalIgnoreCase) ? true
            : rest.StartsWith("standby", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("in transition", StringComparison.OrdinalIgnoreCase) ? false
            : null;
    }
}
