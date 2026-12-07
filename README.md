<p align="center"><img src="assets/deadware.png" width="128" alt="DeadWare skull processor emblem"></p>

# DeadWare

**Your hardware and network, in one clear view.**

A portable Windows desktop app for watching your PC's CPU, GPU, memory, drives and network, and for running its RGB lighting.

[![Latest release](https://img.shields.io/github/v/release/DeadeyeDuncan/DeadWare)](https://github.com/DeadeyeDuncan/DeadWare/releases/latest)
[![Windows build](https://github.com/DeadeyeDuncan/DeadWare/actions/workflows/build.yml/badge.svg)](https://github.com/DeadeyeDuncan/DeadWare/actions/workflows/build.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Platform: Windows x64](https://img.shields.io/badge/platform-Windows%20x64-lightgrey.svg)](#get-started)

[**Download for Windows**](https://github.com/DeadeyeDuncan/DeadWare/releases/latest) · [User guide](https://github.com/DeadeyeDuncan/DeadWare/blob/main/docs/user-guide.md) · [Release notes](https://github.com/DeadeyeDuncan/DeadWare/releases)

![DeadWare Overview with live CPU, GPU, memory, disk and network graphs](docs/images/overview.jpg)

*Live dashboard, captured on v0.14.0 before the move to WinUI 3 in 0.18.0.*

## What you can do

- **Watch your hardware:** live usage and temperature graphs, per-core CPU lines, fan and pump readings, drive health and searchable sensors, from one minute to six hours.
- **Find busy apps:** processes grouped by app with CPU, memory, I/O and GPU, plus **End task…** and **Open file location**.
- **See your connections:** observed destinations on a globe or 2D map, a Destinations table and up to 30 days of local history.
- **Look back:** Usage history, Battery history and Cooling Health, with CSV export.
- **Get alerts:** your own thresholds on CPU, GPU, RAM, network, an app's daily traffic or battery, plus an alert the first time an app uses the network.
- **Run your RGB lighting:** colours, effects, key painting and layers through an OpenRGB you install yourself. Off by default.
- **Drive a Corsair iCUE LINK hub:** light it and read its coolant, fan and pump readings. DeadWare never sets fan or pump speeds.
- **Build your workspace:** detachable graphs, a compact desktop widget and tray monitoring when the dashboard closes.
- **Native Windows look:** WinUI 3, following your light or dark mode and accent colour, with your own graph colours and line styles.
- **Updates in the app:** verified **Update & restart** and **Roll back & restart** from GitHub releases.

## In action

<details>
<summary><strong>More screenshots</strong> (sample data, pre-0.18.0 interface)</summary>

These previews use sample data and show the interface before 0.18.0, which moved to WinUI 3; the pages and their contents are the same.

| Processes | Connections |
| --- | --- |
| ![Processes grouped by application with sample resource readings](docs/images/processes.png) | ![Connections map with sample network traffic](docs/images/connections.png) |
| Find which applications are using resources. | Explore where observed network traffic goes. |

| Storage | Cooling Health |
| --- | --- |
| ![Storage page with sample drive readings](docs/images/storage.png) | ![Cooling Health with sample temperature history](docs/images/cooling-health.png) |
| Check drive activity, temperature, health and free space. | Track temperatures and compare cooling over time. |

</details>

## Get started

You need Windows 11, or Windows 10 version 2004 or later, on x64. Other platforms are not validated.

1. Download the **Windows x64 ZIP** from the [latest release](https://github.com/DeadeyeDuncan/DeadWare/releases/latest).
2. Extract the **entire** archive. The .NET runtime is included; the app is portable and unsigned.
3. Run `DeadWare.exe` inside the `DeadWare` folder.
4. Later, use **Updates → Update & restart** to upgrade. Choose **Quit DeadWare** before replacing files by hand.

Start as a normal user. Per-app Disk and Network, full drive health, and RAM, motherboard and GPU lighting need **Restart as administrator**.

## Settings worth knowing

| Setting | Default | What it does |
| --- | --- | --- |
| **Per-process monitoring** (Settings → Monitoring) | Off | Runs the process scan behind the Processes page and per-app history. |
| **Extended sensors** (Monitoring → Sensor sources) | Off | Adds motherboard, controller and memory sensors and the CPU pump. Needs a restart. |
| **Storage sensors** (Monitoring → Sensor sources) | On | Drive temperature, health and wear. Needs a restart. |
| **Show per-core CPU usage** (Settings → Monitoring) | Off | One thin line per core under the CPU total. |
| Polling interval (Settings) | 1 second | How often readings are taken: 0.5, 1, 2, 5 or 10 seconds. |
| **Record usage history on this device** | On | Saves per-minute usage for up to 400 days. |
| **Enable lighting** (Settings → Lighting) | Off | Starts the lighting helper and your chosen `OpenRGB.exe`. |
| **DeadWare drives the hub** (Settings → Lighting) | Off | Lets DeadWare take the Corsair iCUE LINK hub from OpenRGB. |

<details>
<summary><strong>Privacy and network use</strong></summary>

- Monitoring histories stay on your PC under `%LOCALAPPDATA%\DeadWare`.
- DeadWare does not upload observed activity or collect packet contents.
- Release checks contact GitHub; optional location-database downloads contact DB-IP.
- Apps in **Don't record these apps** are left out of saved history, and **Clear history…** removes it.

See the [privacy and measurement details](https://github.com/DeadeyeDuncan/DeadWare/blob/main/docs/user-guide.md#network-measurements-and-privacy).

</details>

<details>
<summary><strong>Build from source</strong></summary>

Install the .NET 10 SDK on Windows, then:

```powershell
dotnet build DeadWare.slnx -c Release
dotnet test DeadWare.slnx -c Release
dotnet run --project src/DeadWare.WinUI/DeadWare.WinUI.csproj
```

`pwsh -File scripts/publish.ps1 -Version <x.y.z>` runs the tests and builds the portable ZIP and its SHA-256 under `artifacts/`. Lighting needs `DeadWare.Devices.exe` beside `DeadWare.exe`, which the package has and `dotnet run` doesn't.

Full details: [Build from source](https://github.com/DeadeyeDuncan/DeadWare/blob/main/docs/user-guide.md#build) · [Development workflow](https://github.com/DeadeyeDuncan/DeadWare/blob/main/docs/development.md)

</details>

## More

[Full user guide](https://github.com/DeadeyeDuncan/DeadWare/blob/main/docs/user-guide.md) · [Build from source](https://github.com/DeadeyeDuncan/DeadWare/blob/main/docs/user-guide.md#build) · [Development workflow](https://github.com/DeadeyeDuncan/DeadWare/blob/main/docs/development.md) · [Report an issue](https://github.com/DeadeyeDuncan/DeadWare/issues/new/choose)

## License

Original code is [MIT licensed](LICENSE). See [third-party notices](THIRD-PARTY-NOTICES.md) for dependency licenses and attribution.
