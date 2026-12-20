# Build and verify

## Requirements

Use Windows x64 with PowerShell 7, the .NET 10 SDK, Visual Studio 2022 17.14 or newer with the Desktop development with C++ workload and the Windows 11 SDK. Install the matching MSVC ARM64 tools for cross-compilation. The Windows SDK supplies the EMI, DXCore and WinSQLite headers. No administrator account or third-party kernel driver is required to run the app.

Run from the project root, one architecture at a time. The scripts share an intermediate .NET directory.

```powershell
./build.ps1 -Arch x64 -Zip
./scripts/check-package.ps1 -Arch x64
./build.ps1 -Arch x86 -Zip
./scripts/check-package.ps1 -Arch x86
./build.ps1 -Arch arm64 -Zip
./scripts/check-package.ps1 -Arch arm64
```

The default build runs native tests when possible and publishes a self-contained panel. Outputs in `out/` include a directory, a ZIP and a SHA-256 sidecar. Use `-FrameworkDependent` on both commands for a smaller distribution requiring the matching .NET 10 Desktop Runtime. Use a fresh checkout to avoid carrying local build products between releases.

The actions workflow builds packages and stores workflow artifacts. It does not create a public release. Review run logs, download the artifacts and attach the verified ZIPs and hashes to a release when ready. Keep release binaries out of Git. Check project licensing and attribution before distribution.

## Architecture

- `src/main.cpp` owns the hidden message window, sampler timer, tray, event log, budget notifications and single-instance routing.
- `src/sensors.h`, `inventory.h` and `links.h` read Windows power sources, classify GPUs, and handle optional local inputs. Never add nominal TDP to a measurement or double-count integrated graphics.
- `src/engine.h` handles accounting intervals, source selection, SQLite, daily rollovers and shared memory. `src/tests.cpp` exercises this code with in-memory data.
- `src/Meter.cs` mirrors the native shared-memory layout and reads the database. Update both sides and the protocol version together if the binary layout changes. WinSQLite P/Invokes must use the Windows calling convention, especially on x86.
- `src/Windowing.cs`, `Dashboard.cs`, `Flow.cs`, `Charts.cs` and `Panel.cs` implement the responsive panel. The meter continues to run when WPF exits.
- `src/Bills.cs`, `Devices.cs`, `Diagnostics.cs` and `Settings.cs` expose billing, device information, connectivity and configuration.

## Local UI smoke tests

Use a graphical Windows session with an available EMI package counter. The UI test checks a live CPU reading. A host without that channel can still build and run the native fixtures. On an x64 test system the x86 package runs under WOW64. A cross-build does not validate ARM64 runtime or hardware behavior.

```powershell
./scripts/smoke.ps1 -Arch x64
```

The script extracts a **new copy** of the built ZIP into a unique folder in `out/`, enables the lab process environment, and exercises the panel without controlling the mouse. The temporary copy stores a private SQLite database, actual sensor values, synthetic charging states and test tariffs. Do not publish this directory. The script stops its own meter afterwards.

Test before releasing changes to sizing or accounting.

1. Drag each border and a corner, verify compact mode at 350 × 186, intermediate cards at 680 × 535 and the full layout at 852 × 744. Move to a second display, check F11 and restore, maximize, Ctrl+M, and the position after reopening. Check 100%, 125%, 150% and 200% DPI where possible.
2. Inspect the active data source in the hardware tab. Check battery, AC, charging, hybrid power and power transitions on real hardware when available. Mark fixtures and estimates explicitly in reports.
3. Verify a changed price only applies to subsequent entries. Test a full day rollover, missing samples, resume, and reconciling the CSV with SQLite. Do not modify a user's original ledger during regression tests.
4. If reporting a missing sensor, use the compatibility issue form. Review any exported text before sharing. Do not attach SQLite files, full logs or raw energy records.

## 仓库维护

默认界面语言是简体中文。新增数据源请注明单位、有效范围、更新周期和缺失策略。不要把测试数据写到正式账本，也不要把实机截图中的用户名、序列号、账单或文件路径提交到仓库。
