# ZxcLagLab

ZxcLagLab is a Windows network testing tool. It lets you see what happens when an app loses packets, gets a burst of latency, or has to recover on a slow connection. You can reproduce those conditions, inspect the traffic, and compare a run before and after a fix.

**[Get the source](https://github.com/triple6xseven/ZxcLagLab-Network-testing-tools---lag-simulation/archive/refs/heads/main.zip)** · **[Build preview.35](#build-from-source)** · **[Download the Windows x64 beta (preview.34)](https://github.com/triple6xseven/ZxcLagLab-Network-testing-tools---lag-simulation/releases/tag/v2.2.0-preview.34)** · **[Report a bug](https://github.com/triple6xseven/ZxcLagLab-Network-testing-tools---lag-simulation/issues)** · **[Join the discussion](https://github.com/triple6xseven/ZxcLagLab-Network-testing-tools---lag-simulation/discussions)**

The current application source is **2.2.0-preview.35** under the [MIT license](LICENSE). The previous Windows download is preview.34 and keeps its bundled terms. WinDivert, fonts and Microsoft runtime components have [their own notices](THIRD-PARTY-NOTICES.txt).

![UDP packet copy editor in the Pixel Terminal theme, over a packet capture](pixel-udp-editor.png)

<details>
<summary>More screenshots</summary>

**Packet inspector in Pixel Terminal**

![Packet inspector with captured traffic](pixel-packets.png)

**Dashboard**

![Dashboard showing target, preset, and start controls](dashboard.png)

**Scenarios and comparison**

![Timed scenario phases in the Hacker theme](hacker.png)

![Two scenario runs aligned on the same timeline](comparison-same.png)

**Connections and packet details**

![Connections with a selected TCP loopback flow](connections.png)

![TCP header details and original packet bytes](packets.png)

**Hotkeys**

![Hotkey, hold mode, and timed auto-off controls](hotkey.png)

</details>

## Install and launch

### Portable beta

Download and extract the [portable ZIP](https://github.com/triple6xseven/ZxcLagLab-Network-testing-tools---lag-simulation/releases/download/v2.2.0-preview.34/zxcLagLab-2.2.0-preview.34-public-beta-win-x64.zip), then run `zxcLagLab.exe` as administrator. The .NET 10 Desktop Runtime is included.

The beta is unsigned. See the [release page](https://github.com/triple6xseven/ZxcLagLab-Network-testing-tools---lag-simulation/releases/tag/v2.2.0-preview.34) for system requirements, SHA-256, and the SmartScreen notes.

### Build from source

On Windows x64, install the .NET 10 SDK specified in [global.json](global.json). Download the source above or clone this repository. Open PowerShell in the folder containing [zxcLagLab.csproj](zxcLagLab.csproj).

```powershell
dotnet build .\zxcLagLab.csproj -c Release
dotnet .\bin\Release\net10.0-windows\win-x64\zxcLagLab.dll --self-test
```

The self-test runs without a driver. Windows CI builds and runs driver-free core and Studio tests plus the bundled example validation, without opening a native WinDivert handle. For a self-contained ZIP, run `build.bat`. The output is `artifacts/zxcLagLab-<version>-portable.zip`. Use `run-latest.bat` to open the last successful portable build. The Windows application requests elevation for traffic control. Building the installer also requires Inno Setup 6 and its Russian language file.

Start with [the command line](CommandLine.cs), [the desktop application](App.cs), [the network model](NetworkModel.cs) or [the tests](SelfTests.cs). The [example scenarios](examples) work without private captures. See the [contribution guide](CONTRIBUTING.md) to submit changes.

## Run your first test

1. On **Dashboard**, choose **Local test · 127.0.0.1** to test software running on your own PC. For a targeted test, configure a process, IP address, port, or specific connection rule.
2. Apply a preset, click **Start effects**, and generate traffic from the app under test.
3. Use **Stop all** to end the session, then open the results. Packet capture and network effects require the bundled WinDivert driver to be available.

## Network effects and presets

Add latency and jitter, drop packets, cap throughput, hold packets with Freeze, or test spikes, duplicates, reordering, and periodic outages. Configure inbound and outbound traffic separately when you want to isolate one side of the connection. Reuse a preset for quick tests, or create rules that target specific flows.

Use traffic you own or have permission to test. The selected target and the engine status are shown separately, so you can check what the next run will affect before pressing Start. Process selection is a conservative port-ownership estimate, not guaranteed per-packet attribution. Ambiguous, expired and unsupported observations are passed through; use an explicit connection rule for controlled tests. Process estimates do not apply to loopback traffic.

## Scenarios and run comparison

Build a timeline with phases such as **Baseline → Degradation → Recovery**. Set when an effect starts, how long it lasts, and whether it ramps in or out. Scenarios can include conditional rules, and a recording can capture changes to effect settings for a later run.

After two runs, open **Scenarios → Run history** and choose a baseline and a follow-up. Graphs share the same time axis, starting at scenario launch. LagLab shows which test conditions changed and shows missing measurements as gaps. Live ICMP probing is off until you explicitly enter a host; leave it blank for an offline scenario. Adaptive-rule dwell requires distinct fresh measurements; stale evidence returns control to the scheduled profile. Completed reports publish after final accounting, and disposal of an active run stops its transport. Additive overlap preserves reorder duration and uses the later active periodic outage schedule as a unit. From a saved event you can inspect nearby retained packets and export the interval to PCAPNG when available.


## Connections and packet capture

**Connections** lists TCP and UDP endpoints. When Windows can reliably identify a process, the table shows its name and PID. Start passive capture to see observed traffic rates and packet counts without applying network effects. From a selected connection you can inspect its packets, create a rule, or open process monitoring.

**Packets** shows addresses, ports, decoded headers, and the original bytes in hex and ASCII. It can also decode supported DNS, mDNS, ICMP, and ICMPv6 packets. Save retained packets as PCAPNG for another analyzer, or export table data to CSV. Capture history is bounded, so older packets may be evicted.


## Packet copies and the local stream editor

Edit supported fields on a copy and recalculate checksums before exporting it. TCP packet editing is offline. The UDP editor supports a separate loopback-only send action for supported copies.

For variable-length edits to TCP data, the **Stream Editor** uses an explicit local proxy. Point your test client at its local port. Existing connections do not move to it automatically, and encrypted TLS payloads stay encrypted.

## Measurements, system monitor, and overlay

Use **Ping** and **Statistics** to check network RTT, jitter, loss, and how long packets spend inside LagLab. The system monitor shows local resources such as CPU, memory, disk, and network activity, with process-level measurements where available.

The optional overlay puts selected graphs and controls above other windows. Move it, adjust opacity, choose its style independently of the main theme, and toggle it with the configurable shortcut. The app can also toggle network effects with a keyboard or mouse bind, keep them active only while held, or turn them off after a timed pulse.


## Customization and hotkeys

Switch themes, choose an interface font and text size, or add your own wallpaper. The overlay has its own style and opacity settings, so you can keep it readable with any main theme.

Bind network effects to a keyboard or mouse button. Use a toggle, apply effects only while held, or set a timed pulse. The overlay also has its own configurable shortcut.



## Tested behavior

**Windows CI (source preview.35).** [Run 52023532458](https://github.com/triple6xseven/ZxcLagLab-Network-testing-tools---lag-simulation/actions/runs/52023532458) built the desktop application, passed 61 core and 89 Studio checks, and validated the three bundled scenarios (bufferbloat, mobile and Wi-Fi). The Studio tests used in-memory transport and loopback sockets. No WinDivert handle was opened.

**Local measurements (separate from CI).**

In a local UDP test with WinDivert, a configured 120 ms delay produced a measured median of 121.47 ms. After the effect stopped, the median returned to 0.01 ms. In a separate packet-loss test, all eight test packets were intentionally dropped with no send errors.

The packet inspector also handled 180,400 synthetic packets in a 30-second stress test with zero input-buffer drops. It retained about 614 KiB of packet data at the end of the run.

The stress test used synthetic input. It did not measure capture throughput on a physical network adapter, CPU load, or total application memory.

## Feedback and support

Use [Issues](https://github.com/triple6xseven/ZxcLagLab-Network-testing-tools---lag-simulation/issues) for reproducible bugs and [Discussions](https://github.com/triple6xseven/ZxcLagLab-Network-testing-tools---lag-simulation/discussions) for questions and ideas. When reporting a bug, include the version, the steps to reproduce it, and what you expected. Remove private addresses and payloads before sharing a capture.

The beta is free. Donations are optional and help fund development of the full release.

- **Bitcoin (BTC)** — `bc1qccr4u54zen9hqla573kxayy5mm58l96gnnkdey`
- **Ethereum (ETH, Ethereum mainnet)** — `0xF60d8A7e8bfa8402FE9A6f408682E929e18E5B10`

## GitHub Support

[![GitHub Support](https://img.shields.io/badge/GitHub-Support-ea4aaa?logo=githubsponsors)](https://github.com/sponsors/triple6xseven)
