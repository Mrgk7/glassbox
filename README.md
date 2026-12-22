<div align="center">

# GlassBox

**Lightweight Translucent .NET 8 WPF Desktop Shell for Windows 11**

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](GlassBox.csproj)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?logo=windows&logoColor=white)](#prerequisites)
[![WPF](https://img.shields.io/badge/UI-WPF%20%2B%20Win32%20Glass-38BDF8)](Interop/Win32Glass.cs)
[![Privacy First](https://img.shields.io/badge/Privacy-No%20Telemetry-10B981)](SECURITY.md)

</div>

---

GlassBox is a minimal, fast, native **.NET 8 WPF** desktop overlay shell for Windows 11. It brings floating translucent folder tiles, an instant app drawer, keyboard-driven quick search, always-on-top window pinning, and clean desktop widgets without the bloat of heavy customization suites.

## Key Features

| Feature | Description |
| :--- | :--- |
| **Native Win32 Glass** | Translucent blur/acrylic window styling and clean borders via `Interop/Win32Glass.cs`. |
| **Floating Folder Tiles** | Customizable translucent desktop tiles (`FolderTileWindow`) for instant file access. |
| **App Drawer & Quick Search** | Fast launcher drawer (`AppDrawerWindow`) and keyboard search (`QuickSearchWindow`). |
| **Always-On-Top Pinning** | Pin any window above others with a crisp visual border overlay (`AlwaysOnTopService` + `PinBorderOverlay`). |
| **Desktop Widgets** | Lightweight translucent Clock (`ClockWidgetWindow`) and Calendar (`CalendarWidgetWindow`) widgets. |
| **System Tray & Auto-Start** | Lives quietly in the tray (`TrayService`) with optional Windows startup toggle (`StartupService`). |
| **Theme Palettes** | Customizable glass color themes (`ThemePalette`) and clean settings UI (`SettingsWindow`). |

## Prerequisites

- **Windows 10 or Windows 11**
- **.NET 8.0 SDK** (`net8.0-windows`)

## Build & Run

```bash
git clone https://github.com/Mrgk7/glassbox.git
cd glassbox
dotnet restore
dotnet build -c Release
dotnet run -c Release
```

## Project Structure

```text
glassbox/
├── GlassBox.csproj              # .NET 8 WPF project file
├── App.xaml / App.xaml.cs       # Application entry point & lifecycle
├── Interop/
│   └── Win32Glass.cs            # Win32 P/Invoke glass & window helpers
├── Models/
│   ├── AppConfig.cs             # Portable configuration model
│   └── ThemePalette.cs          # Theme color palettes
├── Services/
│   ├── AlwaysOnTopService.cs    # Always-on-top window pinning service
│   ├── FolderItemService.cs     # Desktop folder tile loader
│   ├── FolderPicker.cs          # Native folder picker dialog
│   ├── IconCache.cs             # Shell icon cache
│   ├── StartupService.cs        # Optional Windows startup registration
│   ├── StudySyncService.cs      # Optional external launcher integration
│   └── TrayService.cs           # System tray icon & context menu
├── Views/                       # WPF windows, widgets & overlays
├── SECURITY.md                  # Security & privacy policy
├── CONTRIBUTING.md              # Contribution guide
└── LICENSE                      # MIT License
```

## Configuration & Privacy

- No telemetry, no cloud calls, no credentials, and no hardcoded machine paths.
- Local build artifacts (`bin/`, `obj/`) and runtime data (`Data/`) are excluded via `.gitignore`.
- The default library directory resolves portably to `%USERPROFILE%\GlassBox_Library`.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for how to contribute improvements or report issues.

## License

Released under the [MIT License](LICENSE).
