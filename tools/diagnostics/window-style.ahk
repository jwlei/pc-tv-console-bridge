#Requires AutoHotkey v2.0
#SingleInstance Off
; Read-only: style of a program's windows (title bar? fullscreen? maximised?).
DllCall("SetThreadDpiAwarenessContext", "ptr", -4, "ptr")
exe := A_Args.Length ? A_Args[1] : "eden.exe"
out := ""
for hwnd in WinGetList("ahk_exe " exe) {
    st := WinGetStyle(hwnd), ex := WinGetExStyle(hwnd)
    WinGetPos(&x, &y, &w, &h, hwnd)
    WinGetClientPos(&cx, &cy, &cw, &ch, hwnd)
    out .= Format("'{1}'`n  window {2},{3} {4}x{5}  client {6},{7} {8}x{9}`n  title bar (WS_CAPTION): {10}   resizable border: {11}   maximised: {12}   topmost: {13}`n"
        , WinGetTitle(hwnd), x, y, w, h, cx, cy, cw, ch
        , (st & 0xC00000) = 0xC00000 ? "yes" : "NO", (st & 0x40000) ? "yes" : "no", WinGetMinMax(hwnd) = 1 ? "yes" : "no", (ex & 8) ? "yes" : "no")
}
MonitorGetWorkArea(MonitorGetPrimary(), &wl, &wt, &wr, &wb)
out .= Format("Main screen work area (without taskbar): {1},{2} to {3},{4}`n", wl, wt, wr, wb)
FileAppend(out, "*")
