#Requires AutoHotkey v2.0
#SingleInstance Off
; Lists the visible windows of one program with position and screen (read only).
DllCall("SetThreadDpiAwarenessContext", "ptr", -4, "ptr")
exe := A_Args.Length ? A_Args[1] : "eden.exe"
out := ""
for hwnd in WinGetList("ahk_exe " exe) {
    WinGetPos(&x, &y, &w, &h, hwnd)
    mon := DllCall("MonitorFromWindow", "ptr", hwnd, "uint", 2, "ptr")
    mi := Buffer(104, 0), NumPut("uint", 104, mi)
    DllCall("GetMonitorInfoW", "ptr", mon, "ptr", mi)
    out .= Format("{1} | '{2}' | class {3} | {4},{5} {6}x{7} | state {8} | screen {9}`n"
        , hwnd, WinGetTitle(hwnd), WinGetClass(hwnd), x, y, w, h, WinGetMinMax(hwnd), StrGet(mi.Ptr + 40, 32, "UTF-16"))
}
FileAppend(out = "" ? "no visible windows`n" : out, "*")
