# Snapshot of what an Android/Google TV reports over ADB (read only), saved under a label for comparison.
# Example: .\tv-state.ps1 -Tv 192.168.1.50 -Label pc     (with the TV showing the PC)
#          .\tv-state.ps1 -Tv 192.168.1.50 -Label home   (with the TV on its home screen)
param(
    [Parameter(Mandatory)][string]$Tv,          # TV IP address or host name
    [string]$Label = 'now',
    [string]$Adb = 'adb.exe',                   # full path if adb.exe isn't on PATH
    [int]$Port = 5555
)
if ($Label -notmatch '^[\w-]+$') { throw 'Label: letters, digits, - and _ only.' }
& $Adb connect "${Tv}:$Port" | Out-Null
$t = '-s', "${Tv}:$Port"
$out = [ordered]@{}
$out.front    = (& $Adb @t shell "dumpsys activity activities | grep ResumedActivity" | ForEach-Object Trim) -join ' | '   # the name differs per Android version
$out.awake    = (& $Adb @t shell "dumpsys power | grep mWakefulness=").Trim()
$out.focus    = (& $Adb @t shell "dumpsys window | grep -m1 mCurrentFocus").Trim()
$out.sessions = (& $Adb @t shell "dumpsys tv_input | grep -A1 'SessionState@' | grep inputId") -join ' | '
$out.hdmiStat = (& $Adb @t shell "dumpsys tv_input | grep -m4 'TvInputHardwareInfo {id='") -join ' | '
$out.settings = (& $Adb @t shell "settings list global | grep -iE 'input|source|hdmi' ; settings list secure | grep -iE 'tv_input|source' ; settings list system | grep -iE 'source|input'") -join ' | '
$out.props    = (& $Adb @t shell "getprop | grep -iE 'source|input|hdmi' | head -15") -join ' | '
$out | ConvertTo-Json | Set-Content (Join-Path $PSScriptRoot "tv-$Label.json") -Encoding UTF8
$out.GetEnumerator() | ForEach-Object { "== $($_.Key)"; $_.Value }
