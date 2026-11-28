# Lyra HR — Implementation Status

**Current work branch:** feature/windows-desktop-mvp  
**Desktop PR:** #2  
**Build target:** Windows x64, .NET 8 WPF  
**Status:** Per-employee work-hours reporting and visual refresh implemented; latest CI validation pending.

## Implemented in the current branch

- Modern Persian RTL WPF interface with gradient cards, icon labels, rounded surfaces, updated typography, and modernized tables.
- Local SQLite database under the current Windows user's LocalAppData.
- Employee create, edit, archive, and search.
- Fingerprint slot mapping is assigned only after the firmware reports enrollment success; employee form shows the assigned ID read-only.
- ESP32 serial JSON-lines adapter at 115200 baud.
- Parsing for the firmware event names and snake_case fields.
- Device status, ping, fingerprint match, unknown fingerprint, enrollment progress/success/error, and delete success/error.
- Enrollment and delete controls require an active serial connection and firmware command-reader availability.
- Entry/Exit is inferred by alternating the last event per employee for the local calendar day.
- Eight-second duplicate suppression per fingerprint ID.
- Manual attendance entry with a mandatory reason.
- Date-filtered attendance event list.
- Per-employee work-hours report with daily, current-month-to-date, and custom date range selection.
- Work-hours report shows each employee separately: employee number, name, department, workdays, hours, unmatched entries, and current status.
- Work-hours report export to CSV and XLSX; raw event exports remain available.
- SQLite backup with WAL checkpoint.
- Windows x64 self-contained publish and Inno Setup per-user installer workflow.
- Optional per-user auto-start at Windows sign-in (enabled by default in the installer and configurable from the tray menu).
- Persistent System Tray mode: closing the window hides it without terminating attendance capture; full exit is an explicit tray-menu action.
- Automatic ESP32 COM-port discovery, periodic ready/ping health checks, and unattended reconnection after USB disconnect/reconnect.

## Work-hours calculation rules

Completed Entry→Exit intervals are accumulated for each employee. An unfinished entry from today is displayed as live elapsed time and marked as currently working. Unmatched historical entries are flagged rather than silently counted. Overnight shifts and range-boundary proration are not implemented yet.

## CI

GitHub Actions workflow: .github/workflows/windows-desktop.yml

It restores, builds, publishes a self-contained win-x64 app, creates the installer, and uploads build artifacts. A successful CI run proves compilation and packaging, not physical hardware operation.

## Not yet implemented

- Real hardware acceptance on the exact ESP32 + MicroPython + AS608 board.
- Robust command correlation IDs/timeouts and sensor-side ID inventory/reconciliation.
- Device-side fingerprint slot inventory/reconciliation.
- Employee bulk import.
- Shift calendars, overnight shifts, grace periods, late/early/absence/overtime calculations.
- Jalali calendar widgets and PDF report export.
- Attendance edit/void with before/after audit history.
- Login, user management, roles and permissions.
- Backup restore wizard and automated retention policy.
- Multi-device/network mode.

## Operational caution

The firmware does not label fingerprint matches as Entry or Exit. The current desktop MVP infers direction using an alternating rule. Do not rely on this inference for payroll or legal timekeeping until shifts, exceptions, correction controls, and hardware acceptance tests are complete.


## Background service behavior

The application starts at the signed-in Windows user's session when the installer startup task is enabled. Closing the window keeps the process alive in the notification area; select the tray menu's full-exit action to terminate it. COM-port discovery and reconnection run automatically in the background. Hardware disconnect/reconnect behavior still requires validation on the actual ESP32 + AS608 setup.
