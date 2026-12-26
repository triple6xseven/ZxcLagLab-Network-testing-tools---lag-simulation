# 2.2.0-preview.35 — source release

The current Windows application, build scripts, examples and test harnesses are available under the MIT license. The separate WinDivert, font and runtime terms are in THIRD-PARTY-NOTICES.txt. The installer takes the version from the latest successful portable build.

## Historical notes

# 2.2.0-preview.30 — 2026-11-18

- Follow a TCP or UDP flow from a selected packet. The retained timeline shows directions, gaps and possible TCP retransmissions.
- Engine ON/OFF timestamps appear beside packet rows in the capture timeline and on flow charts.
- Save the retained packet view as PCAPNG for detailed external analysis.

# 2.2.0-preview.29 — 2026-11-18

- Passive capture defaults to TCP and UDP and displays the applied filter.
- A packet-table flow selection no longer changes the capture filter automatically.

# 2.2.0-preview.28 — 2026-11-18

- Restored live interface font selection and coalesced rapid keyboard changes.

# 2.2.0-preview.27 — 2026-11-18

- Font keyboard navigation updates a small preview. The full interface font changes on Apply or Enter.

# 2.2.0-preview.26 — 2026-11-18

- Font matches are shown in an inline list. Fira Mono retains its family name and matches the zxc alias.

# 2.2.0-preview.25 — 2026-11-18

- Switching to a Pixel theme preserves the selected interface font.
- A single font search match is shown directly as a selectable result.

# 2.2.0-preview.24 — 2026-11-18

- Added Pixel Terminal, Pixel Arcade and Pixel Glacier with Press Start 2P.
- Added Fira Mono with the zxc search tag and included its original license.

# 2.2.0-preview.23 — 2026-11-18

- Added 50 bundled typefaces with Russian and English alphabet coverage, font search and a bilingual preview.
- Increased the non-animated wheel step to match smooth scrolling.

# 2.2.0-preview.22 — 2026-11-18

- Reduced scroll layout requests and deferred traffic table refresh and log flushing while smooth scrolling is active.
- Maximized windows use lighter wallpaper scaling.

# 2.2.0-preview.21 — 2026-11-18

- Packets show the full UTC timestamp and expanded port labels. Both traffic tables export their current filtered and sorted rows as UTF-8 CSV.
- Clear packet history and reset connection statistics independently. Active connections remain open and incoming observations continue.
- Fields, dropdowns and charts share themed surfaces. Dark Fantasy uses a double frame. Other themes use their own colors and corner shapes.

# 2.2.0-preview.20 — 2026-11-18

- Clean profiles start with network effect switches, protocol targeting, fixed seed, driver-load permission and ping targets off.
- New exact-flow rules start disabled and with neutral effects. Saved settings and explicitly applied presets retain their values.

# 2.2.0-preview.19 — 2026-11-18

- TCP and UDP copy editors use the selected theme in the title bar, window controls and editor body.

# 2.2.0-preview.18 — 2026-11-18

- Packet rows show separate sender and receiver IP addresses and ports, with a protocol symbol.
- Added read-only DNS, mDNS, ICMP and ICMPv6 inspection alongside raw bytes.
- Added an offline UI check that exports a zero-payload TCP ACK copy and verifies the original and checksums.

# 2.2.0-preview.17 — 2026-11-18

- Ships the offline TCP copy editor in the standard portable package. Select a supported TCP packet in Packets and choose Edit copy.

# 2.2.0-preview.16 — 2026-11-18

- Replaced Hacker with a new palette and a single animated digital-rain tile.
- Gave zxc a blue, violet and pink backdrop with lighter rain.
- Added capture filter presets, syntax examples and a syntax check that does not start capture.

# 2.2.0-preview.15 — 2026-11-18

- WinDivert loading permission now persists across restarts and is applied when starting capture or effects.

# 2.2.0-preview.14 — 2026-11-18

- Kept maximized content inside the monitor work area and moved the top-corner zxc badge below the window controls.

# 2.2.0-preview.13 — 2026-11-18

- Moved session-only WinDivert loading consent into the sidebar and effects status beside the engine controls.

# 2.2.0-preview.12 — 2026-11-18

- Sidebar overlay actions keep a neutral background when the overlay is open. Renamed the Roflan dashboard to «Сетевой обзор».

# 2.2.0-preview.11 — 2026-11-18

- Redesigned the first-run language dialog to match the studio theme and fit all four options.

# 2.2.0-preview.10 — 2026-11-18

- Fixed overlay ICMP target labels in the dropdown.
- Moved overlay configuration to Appearance and added a direct sidebar shortcut.
- Added a shared cursor status switch under Window. The cursor label is hidden on a single display.
- Distinguished the traffic rule icon and broadened Roflan labels and wording.

# 2.2.0-preview.9 — 2026-11-18

- F7 toggles the overlay by default. The shortcut can be changed or cleared from its settings.
- Appearance includes the overlay controls and shared system monitoring switches.
- Expanded Roflan labels across the studio and clarified the idle transparency hint.

# 2.2.0-preview.8 — 2026-11-18

- Added optional overlay idle transparency with a configurable timeout, a separate idle level and hover to restore.
- Expanded Roflan with original gaming-style labels, jokes and tips.
- Reduced Hacker background rendering work and preserved rain columns during resize.
- Network settings now explain when the selected effects are configured, when they apply, and which rules use them.

# 2.2.0-preview.7 — 2026-11-18

- Dashboard guides target selection, explicit preset application, engine start/stop and actual run results.
- The first scenario profile is applied before packet processing. Launch failures report whether the previous session is still active.
- Connection actions expose packet, rule and process context, with a separate local TCP proxy setup.
- Sidebar overlay control and automatic startup restoration of its visibility, widgets and position.
- Renamed zxc OVERDRIVE to zxc. Custom wallpaper stays across theme changes, and restoring the theme wallpaper resets its framing.
- Added Roflan as a fourth UI language option.

# 2.2.0-preview.6 — 2026-11-18

- Added position lock, opacity, process selection and telemetry recovery hints to the network overlay.
- Moved language to Settings. Curated typefaces around Cascadia Code, Calibri, Rubik and PT Serif.
- The recent-page button explains itself inline when the history is empty.
- Hacker animates retained glyph columns. zxc OVERDRIVE uses red rain photography and retained stroke animation.

# 2.2.0-preview.5 — 2026-11-18

- Middle click and the sidebar switch jump between the last two viewed pages without adding history entries.
- Appearance uses compact visible settings and independent overlay style tiles.
- Reworked zxc OVERDRIVE with early-2000s prototype artwork, a new palette and content-sized decorative buttons.
- Drag and wheel-zoom custom or theme wallpapers. Save a separate framing for each theme.
- New profiles default to bundled Cascadia Code. Existing font choices remain available.

# 2.2.0-preview.4 — 2026-11-18

- Added zxc OVERDRIVE, custom wallpaper drag and offset saving, a bundled Cascadia Code font and 80–150% interface text sizing.
- Consolidated panel outlines, layout, language and animation options in Appearance.
- Added cursor confinement for extended desktops with a configurable keyboard shortcut, independent sound and overlay status.
- Show and retain table sort direction and remember connection filters.

# 2.2.0-preview.3 — 2026-11-18

- Added custom window wallpapers with Stretch, Center and Tile placement. Theme artwork uses its original resolution and spans the title bar and workspace.
- Enlarged experimental caption controls and made the Alienwave button edges clickable. Removed floating crosses from Dark Fantasy.
- Reuse existing connection rows when only counters change. Defer chart rendering during smooth scrolling and update visible monitor charts on new samples.
- Side mouse buttons navigate page history unless assigned to a hotkey.

# 2.2.0-preview.2 — 2026-11-18

- Added Alienwave, Dark Fantasy and zxc 2003 artwork and an Experimental collection. Compacted the gallery, revised Glass and set explicit WPF text antialiasing.
- Added global Stop all, a passive capture indicator, visible capture errors, packet flow filtering and a draggable inspector divider.
- Added an inline process picker, guided flow-rule selection and denser network settings.
- Added separately selectable overlay styles, direct controls, selectable charts, independent chart windows and optional observed UDP DNS questions.
- Added `run-latest.bat` for the last successfully published full portable build.
- Maximized windows temporarily disable system glass to avoid extending blur into the taskbar margin. The material preference is restored with the normal window.
- Applied mark 10, the white ZXC with a violet X, to the executable, window, application header and installer.

# 2.2.0-preview.1 — 2026-11-18

- Added system metrics and a separately configurable network overlay. Disabled metric groups stop acquisition.
- Added app icons, scope and ownership labels, filters, adjustable splitters, and persistent widths to network views.
- Preset drafts and recording preview now make applying, saving and reopening explicit.
- GPU temperature via installed NVIDIA NVML is beta. The portable package retains PDB symbols.

See [MONITORING-MVP.md](MONITORING-MVP.md) for evidence and limitations.

# Network Traffic Studio preview 1 — 2.1.0-studio.1

Adds real Windows connection inventory, passive packet observation, metadata/hex/ASCII inspection, validated UDP drafts, exact-flow rule profiles/statistics, scenario-following flows, local run history and an explicit loopback-only binary TCP editing proxy.

See STUDIO-IMPLEMENTATION.md for exact functionality, test evidence and remaining work. Live WinDivert acceptance is not claimed: the passive NO_INSTALL check returned 1060 because the driver service was absent. The program provides explicit driver-load consent; it was not exercised during this implementation.

# Preview 4 changes

Snow and Merry Christmas themes; animated snowfall can be disabled through Animated background.
Themed/native window caption toggle in Appearance. Alien/fantasy controls use their own geometry; modern captions use flat controls.
Material buttons and opacity slider synchronize both directions; Solid selects 100%, Frosted 55%, Transparent 15%.
Packet equalizer defaults off for new settings; existing saved preferences are preserved.
Network settings moved to a persistent sidebar section. Direction editors no longer require opening an outer expander.
Scenario library is always visible; redundant Library button removed.
Event feed moved below the activation button to the lower-right corner.
Theme preview sidebar now contains navigation items rather than an empty rectangle.
Animations label and neutral Russian/English animation terminology; zxc terminology retained. Removed Meme mode from zxc preset descriptions.
Full portable includes .NET 10 runtime. Workspace SDK/cache is not shipped.
Verification: 45 model regressions; 48 theme/page renders; material-button percentage/slider assertions; native-caption style toggle check.
Native live interaction for the new caption toggle and high-DPI/short-window layout remain manual QA tasks.

# zxc LagLab 2.0 Preview 3

Built from the supplied archive and Preview 1/2 changes in this workspace.
.NET 10 LTS / WPF; SDK 10.0.404, runtime 10.0.15; Windows x64.

## Studio redesign

- Persistent navigation, compact zxc / LagLab identity, shared page header,
  engine toggle and emergency stop. The themed zxc icon contains no standalone
  Z or cross symbol.
- Responsive sidebar collapses below 1100 px. Layout modes control columns
  without repeatedly resizing the native window. Single-card pages occupy
  the available width after leaving Scenarios.
- Overview puts target selection and effects beside packet residence, scenario
  Now / Next, a timeline, hotkeys and quick presets. Filters, protocols and less
  frequent effects live in labelled expandable groups.
- Appearance includes a searchable, filtered, stable gallery, vector thumbnails,
  material settings and preview. Prism Glass is an independent pastel theme
  with a static gradient backdrop. Existing palettes share the new structure;
  Alienwave has a graphite/cyan material treatment.
- Separate chamfered alien buttons, forged/gem fantasy buttons, XP controls
  and Aero caption buttons. A stable UI font prevents reflow. Original static
  textures are documented in assets/ASSETS.md.
- Transparency and 0-100% tint are available in every theme. Material choices
  are tint presets using native DWM glass; 0% removes the app tint, while DWM
  may still blur/tint the desktop. Text/controls retain their opacity. Supported
  on Windows 11 22H2+ with compatible DWM; unsupported systems use an opaque
  fallback. Very low tint can reduce contrast on some desktops.
- Scenarios retain library, timeline, virtualized clip table and independent
  clip/project/rule inspectors. Separate planned delay (ms), loss (%) and
  bandwidth (KiB/s) lines show inbound/outbound effects. These are evaluated
  effects, not measured RTT or actual packet loss. Adaptive rules and live
  traffic can change actual outcomes. Preview samples are cached while the
  playhead moves. Overlapping clip lanes and markers remain selectable.
- Presets have a library beside the detail editor. Saved inbound/outbound
  parameters can be edited directly without first applying the preset.
- Effect inspectors group settings by effect. Jitter amplitude, distribution
  and correlation are available on Overview and per scenario/preset direction.

## Confirmed bug fixes

- Fixed the layout-switch crash: resizing could reenter Rendering and invalidate
  the animation list during iteration. Frames now reject reentry and remove
  callbacks by identity from a stable snapshot. New callbacks start next frame;
  exceptions are logged safely.
- Fixed WinDivert error 87 caused by `not (icmp or icmpv6)`. The installed native
  parser rejects that expression. Baseline exclusion now uses `not icmp and not
  icmpv6`. The actual engine filter is compiled before Open; parse positions
  and Open errors are written to the log.
- Background rain continues during wheel scrolling at its 30 fps update target.
  It no longer waits for SmoothWheel to become idle. Particle emission is bounded.
- Continuous resizing arranges widgets immediately instead of restarting a
  spring every frame. Column changes can use a short compositor transition.
- Smooth scrolling also handles wheel input over custom sliders when their own
  wheel input is disabled. Enabled slider input and nested scrolling retain
  control of their events.
- Preview 2 chart predecessor/clipping fixes, themed popup/list/expander colors
  and removal of diagonal ramp strokes are retained.

## Verification on 2026-11-16

- C# compilation: no warnings or errors. Self-contained publish reported NuGet NU1900: vulnerability metadata was unavailable from api.nuget.org. This audit was not completed.
- 45 self-tests: queue/Freeze, scenarios, jitter, scroll integration, chart
  boundary raster checks and nested animation callback regressions.
- Native WinDivert helper accepts 468 filters generated by the actual engine:
  protocols, directions, IPv4/IPv6, port, loopback and probe-feedback modes.
- 36 offscreen PNG fixtures: six themes across Overview, Presets, Settings,
  Log, Scenarios and Appearance. Control foregrounds are checked.
- Navigation out of Scenarios at 760/1000/1440/1800 px, 72 layout changes,
  and theme tile positions across all palettes are checked.
- Native isolated test window: Prism Glass/Alienwave transparency, Hacker
  scrolling with background animation, resizing and Scenarios to Presets.
- Driver-open test with an empty filter reached error 5 because the test process
  lacks administrator rights. Live packet QA was not completed. The shipped
  unsigned executable requests administrator elevation.

The earlier Application Control block no longer prevents UI/model checks.
No Windows security/privacy settings were changed by this implementation.
These checks are not high-traffic CPU/GPU or frame-time benchmarks.

## Build and run

- build.bat: artifacts/2.0.0-preview.3/portable/zxcLagLab.exe
- build-light.bat: artifacts/2.0.0-preview.3/portable-light/zxcLagLab.exe
- build-release.ps1 -FrameworkDependent: portable-framework, requiring installed
  .NET 10 Desktop Runtime x64; smaller because it omits the runtime.

ZIPs include licenses, WinDivert source, material assets, examples and SHA256SUMS.
The workspace SDK/cache and old releases are not part of the portable package.

Developer checks:

    dotnet zxcLagLab.dll --self-test
    dotnet zxcLagLab.dll --driver-check
    dotnet zxcLagLab.dll --driver-check --open
    dotnet zxcLagLab.dll --render-checks OUTPUT_DIRECTORY
    dotnet zxcLagLab.dll --ui-check CONFIG_DIRECTORY

`--driver-check` compiles filters without opening the driver. `--open` also
opens/closes an empty sniff filter, capturing no traffic; elevation is required.
UI checks write only to their separate test configuration directories.

## Before public release

Exercise TCP/UDP fixtures, queue limits, delayed Freeze, send failures, rapid
start/stop, scenario stop policies, adaptive baseline/feedback isolation,
minimized operation and long runs. Check high DPI, high contrast and Remote
Desktop. Test installer and packages on clean machines. Publisher signing
remained a separate release task.

Process selection uses local port ownership, not exact per-flow PID isolation.
Shared ports and IPv6 extension headers need dedicated tests. RTT jitter is
mean absolute successive RTT variation, not one-way IPDV. ICMP loss is not
application packet loss. A seed does not reproduce different traffic or OS timing.
