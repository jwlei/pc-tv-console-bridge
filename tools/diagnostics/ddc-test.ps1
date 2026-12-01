# Asks every screen over DDC/CI (read only) for its input source (VCP 0x60) and power mode (VCP 0xD6).
Add-Type @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class Ddc {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  public struct PHYSICAL_MONITOR { public IntPtr hPhysicalMonitor; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szPhysicalMonitorDescription; }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  public struct MONITORINFOEX { public int cbSize; public int l, t, r, b, wl, wt, wr, wb; public uint dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice; }
  delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, IntPtr rc, IntPtr data);
  [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFOEX mi);
  [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMon, out uint n);
  [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMon, uint n, [Out] PHYSICAL_MONITOR[] arr);
  [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, out uint type, out uint cur, out uint max);
  [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, PHYSICAL_MONITOR[] arr);
  public static List<string> Run() {
    var r = new List<string>();
    EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, dc, rc, d) => {
      var mi = new MONITORINFOEX(); mi.cbSize = Marshal.SizeOf(mi); GetMonitorInfo(h, ref mi);
      uint n; GetNumberOfPhysicalMonitorsFromHMONITOR(h, out n);
      var arr = new PHYSICAL_MONITOR[n]; GetPhysicalMonitorsFromHMONITOR(h, n, arr);
      foreach (var pm in arr) {
        uint t, cur, max; string line = mi.szDevice + " (" + pm.szPhysicalMonitorDescription + "): ";
        line += GetVCPFeatureAndVCPFeatureReply(pm.hPhysicalMonitor, 0x60, out t, out cur, out max) ? "input=0x" + cur.ToString("X2") : "input=no answer";
        line += GetVCPFeatureAndVCPFeatureReply(pm.hPhysicalMonitor, 0xD6, out t, out cur, out max) ? "  power=" + cur : "  power=no answer";
        r.Add(line);
      }
      DestroyPhysicalMonitors(n, arr); return true; }, IntPtr.Zero);
    return r; }
}
'@
[Ddc]::Run()
'(TV is \\.\DISPLAY3. Input codes: 0x11/0x12 = HDMI 1/2, 0x0F = DisplayPort 1. Power: 1 = on, 4/5 = standby/off)'
