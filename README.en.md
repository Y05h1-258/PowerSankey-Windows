# PowerSankey for Windows

**[Download latest release](https://github.com/Y05h1-258/PowerSankey-Windows/releases/latest)**

[简体中文](README.md) · [Build and test](CONTRIBUTING.md) · [Measurement notes](docs/MEASUREMENT.md)

Watch power flow from the adapter or battery to the computer, CPU package, discrete GPU and remaining loads. The native tray process keeps metering after the WPF panel closes. Charts and settings are currently in Simplified Chinese. Prices are in CNY per kWh.

![Dark dashboard, illustrative data](docs/img/dark.png)

## Quick start

Extract the complete portable ZIP for your Windows architecture and open **PowerSankey.exe**. Keep the adjacent **panel** directory. Use x64 on most Intel or AMD PCs, ARM64 on Windows on Arm, and x86 for 32-bit Windows. The ZIP includes the .NET 10 desktop runtime. If no release is available, see [build instructions](CONTRIBUTING.md).

Enter a tariff in 设置 and save with Ctrl+S. Without a tariff the app records energy and leaves earlier intervals unpriced. Starting at sign-in is optional. The separate PowerShell installer creates a desktop shortcut and enables sign-in launch unless called with `-NoStartup`.

Resize the window to switch layouts. **F** toggles a diagram-only view, **F11** enters or leaves fullscreen on the current display, **Ctrl+M** toggles the floating window, and **Esc** backs out of the current mode. Closing the panel keeps the meter running. Right-click the notification icon to stop metering.

![Compact view with example data](docs/img/diagram.gif)

## What goes into “Other hardware”?

Open **设置 → 其他硬件 → 填写参考**. Include the internal display and peripherals that draw power from the computer. A separately powered monitor or console belongs on its own bill. Count a USB hub's upstream draw or its individual loads, never both. The worksheet total replaces the initial 12 W. Review it before saving. See the [worked examples and device specifications](docs/OTHER-HARDWARE.md) in Chinese.

## Accuracy and compatibility

Native Windows energy counters, NVIDIA NVML and battery rates are used when available. An optional [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) WMI fallback can supply compatible CPU package and GPU readings. The app never silently installs a kernel driver. Windows support depends on the OS, driver and sensor interface.

While plugged in, load and wall watts are estimates unless an external wall meter feeds the local file interface. Defaults of 12 W for other loads and 90% for each efficiency are assumptions. The hardware panel distinguishes device readings, estimates, residuals and missing channels. On battery the app uses valid discharge watts and records zero grid use. A missing or stale external input pauses grid accounting. No data is uploaded automatically.

Target platforms are supported desktop Windows 10 and 11 versions. x86 and x64 have been tested on one Windows 11 x64 host. ARM64 is cross-built only. See [Microsoft's OS support table](https://learn.microsoft.com/dotnet/core/install/windows). Hardware coverage is device-specific.

Data lives in `%LOCALAPPDATA%\PowerSankey`. Exit the tray process before backing up the folder. Never share your database, settings, bills or raw logs in bug reports.

Inspired by the macOS project [luyexuan0319/PowerSankey](https://github.com/luyexuan0319/PowerSankey). This is an independent Windows implementation. The images above use illustrative data. See [NOTICE](NOTICE.md).

## License

This project is licensed under the [MIT License](LICENSE). Third-party components retain their respective licenses. See [NOTICE](NOTICE.md).
