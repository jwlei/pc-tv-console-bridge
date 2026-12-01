#Requires AutoHotkey v2.0
#SingleInstance Off
; 90-second probe, exits by itself. Logs (1) every keyboard event Windows sees, incl.
; ones injected by other programs, and (2) D-pad/A changes read straight from the
; controller - so we can see whether controller presses also arrive as key presses.
Persistent
logFile := A_ScriptDir "\input-probe.log"
try FileDelete(logFile)
Log(t) => FileAppend(FormatTime(, "HH:mm:ss") "." SubStr("00" Mod(A_TickCount, 1000), -2) " " t "`n", logFile)
Log("probe started")

; low-level keyboard hook: sees every key press and tells real vs injected ones
global hookCb := CallbackCreate(LLKeyboard, "Fast", 3)
global hHook := DllCall("SetWindowsHookEx", "int", 13, "ptr", hookCb, "ptr", DllCall("GetModuleHandle", "ptr", 0, "ptr"), "uint", 0, "ptr")
LLKeyboard(nCode, wParam, lParam) {
    if (nCode >= 0 && (wParam = 0x100 || wParam = 0x104)) {    ; WM_KEYDOWN / WM_SYSKEYDOWN
        vk := NumGet(lParam, 0, "uint"), flags := NumGet(lParam, 8, "uint")
        Log("KEY " GetKeyName(Format("vk{:x}", vk)) " (vk=" Format("{:02X}", vk) ")" (flags & 0x10 ? " INJECTED by a program" : " real keyboard"))
    }
    return DllCall("CallNextHookEx", "ptr", 0, "int", nCode, "ptr", wParam, "ptr", lParam, "ptr")
}

; controller state (XInputGetStateEx shows the Guide button too)
hX := DllCall("LoadLibrary", "str", "xinput1_4.dll", "ptr")
getState := DllCall("GetProcAddress", "ptr", hX, "ptr", 100, "ptr")
global lastButtons := 0
SetTimer(PollPad, 10)
PollPad() {
    global lastButtons
    st := Buffer(16, 0)
    if (DllCall(getState, "uint", 0, "ptr", st, "uint") != 0)
        return
    b := NumGet(st, 4, "ushort")
    if (b != lastButtons) {
        names := ""
        for bit, n in Map(0x1, "UP", 0x2, "DOWN", 0x4, "LEFT", 0x8, "RIGHT", 0x1000, "A", 0x2000, "B")
            if (b & bit)
                names .= n " "
        Log("PAD " (names = "" ? "(released)" : names))
        lastButtons := b
    }
}

SetTimer(() => (DllCall("UnhookWindowsHookEx", "ptr", hHook), Log("probe finished"), ExitApp()), -90000)
