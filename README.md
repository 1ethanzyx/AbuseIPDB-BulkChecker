<div align="center">

<img src="assets/logo.png" alt="AbuseIPDB Bulk Checker logo" width="120">

# AbuseIPDB Bulk Checker

**A fast, modern Windows app for checking lists of IP addresses against [AbuseIPDB](https://www.abuseipdb.com/).**

![Platform](https://img.shields.io/badge/platform-Windows-0a1a5c)
![Language](https://img.shields.io/badge/C%23-.NET%20Framework%204-245ce8)
![Install](https://img.shields.io/badge/install-none%20required-2ea44f)

</div>

<!-- Add a screenshot of the app to assets/ and uncomment the line below:
![AbuseIPDB Bulk Checker screenshot](assets/screenshot.png)
-->

Give it a CSV with one IP per line and your AbuseIPDB API key, press **RUN**, and get a clean CSV report with abuse confidence scores, ISP, domain, country, report counts and more. It is built for quick SOC triage: no Python, no PowerShell, just a single `.exe`.

## Features

- **One-click bulk checks** of IPv4 and IPv6 addresses
- **Automatic output** to `Documents\OSINT\AbuseIPChecker\output.csv`
- **Previous results are never overwritten.** An existing `output.csv` is archived with a timestamp first
- **Light and dark mode**, plus a configurable output folder (Settings)
- **API key handling.** Type your key in, and optionally tick *Remember API key* to store it encrypted with Windows DPAPI, readable only by your Windows user on that PC
- **Input clean-up.** Duplicates are removed (saves your daily quota), and invalid lines are skipped and reported instead of crashing the run
- **Responsive UI** with a progress bar and live log while checks run
- **Safe failure.** A rejected key (HTTP 401/403) or a rate limit (HTTP 429) stops the run cleanly and saves everything collected so far

## Getting started

### Option 1: Download the app (Cooming soon)

1. Go to the [**Releases**](../../releases) page and download `AbuseIPChecker.exe`.
2. Double-click it. There is nothing to install.

### Option 2: Build it yourself (no tools to install)

The app is a single C# file that compiles with the compiler already included in Windows.

1. Download or clone this repository.
2. Double-click **`Build.bat`**.
3. Run the new `AbuseIPChecker.exe` that appears in the same folder.

> Requires Windows 10/11 (or any Windows with .NET Framework 4.x, which is built in).

## Usage

1. **Get an API key** from [abuseipdb.com/account/api](https://www.abuseipdb.com/account/api). A free account works. The app has a *No key? Click here* link that opens that page.
2. **Paste your API key** into the app (tick *Remember API key* if you want it saved).
3. **Choose your CSV** of IP addresses.
4. Press **RUN**.
5. Open the results with **Open folder**, or go to `Documents\OSINT\AbuseIPChecker\output.csv`.

### Input format

A plain CSV or text file, one IP per line. Only the first column of each line is used, and a header row such as `ip` is ignored.

```
8.8.8.8
1.1.1.1
2001:4860:4860::8888
```

### Output columns

| Column | Description |
| --- | --- |
| `ipAddress` | The IP that was checked |
| `abuseConfidenceScore` | AbuseIPDB confidence score (0-100) |
| `isp` | Internet service provider |
| `domain` | Associated domain |
| `countryCode` | Two-letter country code |
| `totalReports` | Number of abuse reports |
| `lastReportedAt` | When the IP was last reported |
| `isPublic` | Whether the IP is public |
| `isWhitelisted` | Whether the IP is on AbuseIPDB's allowlist |
| `usageType` | Type of use (e.g. Data Center, Fixed Line ISP) |
| `hostnames` | Hostnames, separated by `;` |

The app uses AbuseIPDB's default look-back window for reports (30 days).

## Settings

Open **Settings** to:

- Switch between **light** and **dark** mode (previews live)
- Change the **output folder** (or reset it to the default)

Settings are saved to `%APPDATA%\AbuseIPChecker\settings.json`.

## Limits and notes

- AbuseIPDB applies **daily request limits** that depend on your plan. See [AbuseIPDB's pricing and API docs](https://www.abuseipdb.com/pricing) for current limits. If you hit the limit, the app saves what it collected and tells you.
- Your API key is only ever sent to `api.abuseipdb.com`.
- Never commit `settings.json`, API keys or result files to a public repository. The included `.gitignore` already excludes them.

## Project structure

```
.
├── AbuseIPChecker.cs    # the whole application (C# / WinForms)
├── AbuseIPChecker.ico   # app icon used by Build.bat
├── Build.bat            # one-click build script
├── assets/
│   └── logo.png
└── README.md
```

## Credits

This project builds on the work of others, and full credit goes to them:

- **Original tool: [AdmiralSYN-ACKbar/bulkcheck](https://github.com/AdmiralSYN-ACKbar/bulkcheck)** by **Admiral SYN-ACKbar**. The original PowerShell and WinForms bulk checker, and the idea and workflow this app is based on.
- **Fork: [krlplm/AbuseIPDB-bulkcheck](https://github.com/krlplm/AbuseIPDB-bulkcheck/tree/master)** by **krlplm**. The fork this version was taken from.
- [AbuseIPDB](https://www.abuseipdb.com/) for the reputation data and API.
- Thanks to the original project's acknowledgements: [PoshGUI](https://poshgui.com/) and Potatrix.

**What's different here:** a rewrite as a standalone C# Windows application (no PowerShell needed), with a redesigned interface, light/dark theme, configurable output folder, encrypted API key storage, background processing, input validation and error handling.

## Licence

This is a derivative work. Please see the original repositories linked above for their licence terms, which apply to the parts derived from them.

## Disclaimer

This project is not affiliated with or endorsed by AbuseIPDB. Use it in line with AbuseIPDB's terms of service and only for legitimate security and defensive purposes.
