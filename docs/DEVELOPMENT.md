# Lyra HR Desktop — Developer Notes

## Local build

Requirements: Windows 10/11 x64 and .NET 8 SDK.

    dotnet restore src/LyraHR.Desktop/LyraHR.Desktop.csproj
    dotnet build src/LyraHR.Desktop/LyraHR.Desktop.csproj -c Release
    dotnet run --project src/LyraHR.Desktop/LyraHR.Desktop.csproj

## Self-contained publish

    dotnet publish src/LyraHR.Desktop/LyraHR.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/publish

The Windows GitHub Actions workflow builds the app and creates an Inno Setup installer. The installer is a per-user installation and intentionally leaves the user's LocalAppData database directory untouched during uninstall.

## Current MVP features

- Persian RTL WPF desktop shell.
- Local SQLite employee and attendance database.
- Employee create/edit/archive/search.
- ESP32 JSON-lines serial transport (115200 baud).
- Device ping/status, fingerprint event processing, enrollment and deletion workflow.
- Alternating Entry/Exit policy with an 8-second per-fingerprint duplicate guard.
- Manual attendance entry with a mandatory reason.
- Date-filtered attendance list.
- CSV and XLSX export.
- SQLite backup.

## Hardware validation still required

The CI build cannot validate the ESP32, MicroPython stdin polling, AS608 UART, fingerprint matching, or actual enrollment/deletion. These must be tested with the exact board, firmware, sensor, wiring, and Windows COM driver. The current firmware reports fingerprint IDs, not explicit Entry/Exit; direction is inferred by the desktop app.

## Current limitations

- Shift schedules, lateness/overtime/absence calculation.
- Jalali calendar controls and Persian PDF output.
- Employee CSV/XLSX import.
- User login, role-based permissions, and audit-log viewer.
- Editing/voiding attendance events with full before/after audit.
- Multi-device synchronization and network mode.
- Sensor-side ID inventory/reconciliation (the current firmware does not expose a list-IDs command).
- Robust command correlation IDs/timeouts and automatic reconnect strategy.

Do not treat this MVP as payroll software or a production-certified time clock until the outstanding items and physical-device tests are complete.
