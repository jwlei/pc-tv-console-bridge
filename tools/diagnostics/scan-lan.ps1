# Pings every address of a /24 home network once, in parallel, and saves which ones answered
# plus their hardware (MAC) address and name. Run once with the TV off and once with it on, then compare.
# Example: .\scan-lan.ps1 -Prefix 192.168.1 -Label tv-on
param(
    [Parameter(Mandatory)][ValidatePattern('^\d{1,3}\.\d{1,3}\.\d{1,3}$')][string]$Prefix,   # first three parts of the address
    [string]$Label = 'scan'
)
if ($Label -notmatch '^[\w-]+$') { throw 'Label: letters, digits, - and _ only.' }
$prefix = "$Prefix."
$tasks = @{}
foreach ($i in 1..254) { $ip = "$prefix$i"; $tasks[$ip] = (New-Object System.Net.NetworkInformation.Ping).SendPingAsync($ip, 1500) }
[System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]$tasks.Values) | Out-Null
$alive = foreach ($ip in $tasks.Keys) { if ($tasks[$ip].Result.Status -eq 'Success') { $ip } }
# devices that ignore ping still show up in the neighbour table after being asked
$neigh = Get-NetNeighbor -AddressFamily IPv4 | Where-Object { $_.IPAddress -like "$prefix*" -and $_.State -in 'Reachable', 'Stale', 'Delay', 'Probe' -and $_.LinkLayerAddress -notmatch '^(00-00-00-00-00-00|FF-FF|01-00-5E)' }
$all = @($alive) + @($neigh.IPAddress) | Sort-Object { [version]$_ } -Unique
$rows = foreach ($ip in $all) {
    $mac = ($neigh | Where-Object IPAddress -eq $ip | Select-Object -First 1).LinkLayerAddress
    $name = try { [System.Net.Dns]::GetHostEntry($ip).HostName } catch { '' }
    [pscustomobject]@{ IP = $ip; MAC = $mac; Ping = ($alive -contains $ip); Name = $name }
}
$rows | Export-Clixml (Join-Path $PSScriptRoot "lan-$Label.xml")
$rows | Format-Table -AutoSize | Out-String -Width 200
