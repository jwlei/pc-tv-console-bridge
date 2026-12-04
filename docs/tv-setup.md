# Setting up your TV

PlayBridge needs to know **when the TV is showing the PC**. HDMI can't tell (TVs keep the connection
alive when they're off or on another input), so the app asks the TV over your home network, or over HDMI-CEC.

Pick the section for your TV. Settings → TV → **Test now** tells you whether it works.

- [Before you start (all TVs)](#before-you-start-all-tvs)
- [Android TV / Google TV](#android-tv--google-tv) — TCL, Sony, Philips, Hisense, Xiaomi, Sharp, Chromecast…
- [Roku TV](#roku-tv) — TCL Roku, Hisense Roku, Roku-branded TVs
- [LG webOS](#lg-webos-experimental) (experimental)
- [Any TV with HDMI-CEC](#any-tv-through-hdmi-cec-experimental) (experimental)
- [Other TVs](#other-tvs-samsung-panasonic-older-tvs) — Samsung, Panasonic, older TVs
- [Waking the TV with the controller](#waking-the-tv-with-the-controller)

## Before you start (all TVs)

1. Connect the TV to the PC over HDMI and set Windows to **Extend** the desktop (Windows + P → Extend).
2. Give the TV a **fixed address** on your network: in your router, a "DHCP reservation" for the TV. A host name
   your router knows (e.g. `living-room-tv`) works too.
3. In Settings → TV, choose which screen is the TV (**Identify screens** shows a big number on each screen).

## Android TV / Google TV

The most complete option: the TV says which input is on screen, and the Xbox / PS button can turn it on and switch
it to the PC.

1. **Turn on developer options** on the TV: Settings → System → About (or Device preferences → About) → select
   **Build** seven times.
2. In Settings → System → **Developer options**, turn on **USB debugging** and, if listed, **Network debugging** /
   **ADB over network**. (On some TVs it's under Device preferences → Developer options.)
3. Download Google's [platform-tools](https://developer.android.com/tools/releases/platform-tools), unzip them
   anywhere, and in the app's Settings → TV choose **Android / Google TV (ADB)**, then **Find** or **Browse…** for
   `adb.exe`.
4. Enter the TV's name or address and press **Test now**. The TV shows *Allow USB debugging?* the first time: tick
   **Always allow from this computer** and choose **Allow**.
5. Press **Learn PC input…** and follow the two steps (TV on the PC, then on another HDMI input). This teaches the app
   how your TV reports the PC's input, so other inputs don't count.

What ADB allows: see [Security and privacy](../README.md#security-and-privacy). You can revoke it any time in the
TV's Developer options (*Revoke USB debugging authorizations*).

## Roku TV

1. On the TV: Settings → System → Advanced system settings → **Control by mobile apps** → **Network access**:
   *Default* or *Permissive* (not *Disabled*; *Limited* only allows apps on the same network, which is fine).
2. For waking the TV with the controller: Settings → System → Power → **Fast TV start** on.
3. In the app's Settings → TV choose **Roku TV**, enter the TV's address, switch the TV to the PC and press **Use the
   input showing now** (it fills in e.g. `tvinput.hdmi2`). **Test now** should say the TV shows the PC.

## LG webOS (experimental)

Not yet tried on a real LG TV — please report how it works in an issue.

1. On the TV: Settings → General → Devices → **TV management / External devices** → turn on **LG Connect Apps**
   (older models: Settings → Network → LG Connect Apps).
2. For waking the TV with the controller: **Quick Start+** on, and **Turn on via Wi-Fi** / Wake-on-LAN on (Settings →
   General → Devices → TV management, or Network).
3. In the app's Settings → TV choose **LG webOS**, enter the TV's address, switch the TV to the PC and press **Pair
   and use the input showing now**. The TV asks to allow the connection: accept it within a minute. The app keeps the
   key the TV gives and trusts only that TV's certificate.

## Any TV through HDMI-CEC (experimental)

Not yet tried on real hardware — please report how it works.

Needs a [Pulse-Eight USB-CEC adapter](https://www.pulse-eight.com/) between the PC and the TV, and
[libCEC](https://github.com/Pulse-Eight/libcec/releases) installed (it includes `cec-client.exe`).

1. Turn on HDMI-CEC on the TV (it has brand names: Anynet+, Bravia Sync, SimpLink, VIERA Link, CEC…).
2. In the app's Settings → TV choose **HDMI-CEC adapter** and **Browse…** for `cec-client.exe`.
3. With CEC, the app knows whether the TV is **on**, not which input it shows: on counts as showing the PC. The Xbox /
   PS button can turn the TV on and make the PC the active input.

## Other TVs (Samsung, Panasonic, older TVs)

- **Ping only**: the TV answering on the network counts as "showing the PC". Fine if the TV is mostly used with the
  PC. Some TVs keep answering in standby (network standby); then use Manual instead.
- **Manual**: TV mode only switches with the hotkey, the tray menu or the Xbox / PS button.

## Waking the TV with the controller

Settings → Behaviour → Xbox button → **Wake the TV and switch it to the PC**. With the TV off or on another input, the
button then turns it on and onto the PC, and "TV switches to the PC" does the rest (TV mode, console home).

In Settings → Behaviour → **Wake the TV with the controller**, with the TV on, press **Find**: it reads the TV's network address (for
Wake-on-LAN) and, on Android TVs, its HDMI inputs (the PC's is picked when the app knows it). The TV must stay
reachable in standby — look for *network standby*, *Wake on LAN*, *Quick Start+* or *Fast TV start* in its settings.
