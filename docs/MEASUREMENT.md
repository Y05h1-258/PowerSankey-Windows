# 功率、费用和读数来源

[返回首页](../README.md) · [其他硬件填写参考、设备规格与试算](OTHER-HARDWARE.md)

## 什么是整机功耗

面板的大数字是电脑端负载。外接电源时，插座取电还要考虑适配器损耗和电池充电。拔电后优先取电池放电瓦数，插座按零计费，避免在以后充电时重复计算。未接入本机供电的外接显示器不属于估算范围。

设 CPU 封装为 C，独显为 G，其他硬件为 R，电池功率为 B（充电为正），充电效率为 ηc，电源效率为 ηp。在普通插电估算模式下使用以下关系。

```text
L = C + G + R
D = L + max(B, 0) / ηc + min(B, 0)
W = D / ηp
```

L 为电脑负载，D 为电源直流输出，W 为插座输入。无系统电池的桌面按 B = 0 处理，核显不在封装外重复累计。未确认独显状态和功率的设备不把未知量写成 0。确认只有集显时不需要独显分项。电池放电与分项采样不同步时，不将负差额虚构成硬件读数。

默认 R = 12 W，ηc = ηp = 90%。这些是可替换的初始参数。风扇转速、屏幕亮度、存储和外设、负载及电源转换效率都能影响结果。可使用“辅助校准”输入相同 30 秒区间的独立电表平均值。建议在未充电且负载稳定时校准。使用最近 90 秒的电池差额只适合作参考。

## 采样与降级

- **CPU** 读取 [Windows Energy Metering Interface](https://learn.microsoft.com/windows/win32/api/emi/ns-emi-emi_channel_measurement_data) 的可识别封装通道。累积能量单位为 pWh，时间戳单位为 100 ns。用相邻有效点的能量差除以时间差，过滤复位、非法时间与越界功率。核心和核显子项只作展示。
- **GPU** 系统提供 DXCore 时按硬件适配器区分集成和独立设备。单 NVIDIA 独显优先调用 [NVML](https://docs.nvidia.com/deploy/nvml-api/latest/api/group__nvmlDeviceQueries.html) 功率接口。报告为 D3 休眠时不主动请求 NVML，使用标记为估算的 0 W。采样频率和驱动自身的平均周期可能掩盖瞬时峰值。
- **可选数据源** 已有 [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 运行时，可启用本地 `ROOT\LibreHardwareMonitor` WMI 回退，仅读取 Power 类别下可识别的 CPU Package、GPU Board Power、GPU Total Board Power、GPU Package 或 GPU Power 等字段。固件或驱动不一定暴露这些通道。多块独显必须有完整的对应读数才会计入。无法合并多块系统电池时，不将单块电池误报为整机。
- **电池** 仅使用 [BATTERY_STATUS](https://learn.microsoft.com/windows/win32/power/battery-status-str) 里有效的非相对单位速率。充放电百分比不参与积分。缺少电池放电读数时，如果分项完整可以估算负载。
- **采样中断** 时间回拨、长时间无采样、睡眠与供电状态切换边界不回填费用。托盘进程在用户登录期间运行，退出、注销及休眠时不记录。Windows 电池和其他传感器的时间分辨率不同，驱动读数本身不是实验室真值。

## 外部插座功率计

必须有自己的采集程序。只采集这台电脑电源适配器的有功功率。启用「设置 → 预算与数据源 → 外部插座功率计」后，计量进程读取固定本地文件 `%LOCALAPPDATA%\PowerSankey\wall-watts.txt`。不扫描局域网，不向设备发送指令。

数据为一行 ASCII 文本，第一项是 UTC Unix 毫秒，第二项是瓦数，中间一个空格，小数点用英文句点。以下是过期的格式示例。

```text
1731000000123 62.75
```

PowerShell 7 写入示例。参数必须取自真实设备，时间戳用设备的实际采集时刻。

```powershell
function Write-PowerReading([long]$SampleTimeMs, [double]$Watts) {
    $dir = Join-Path $env:LOCALAPPDATA 'PowerSankey'
    $temp = Join-Path $dir 'wall-watts.next'
    $number = $Watts.ToString('0.###', [Globalization.CultureInfo]::InvariantCulture)
    [IO.File]::WriteAllText($temp, "$SampleTimeMs $number", [Text.Encoding]::ASCII)
    [IO.File]::Move($temp, (Join-Path $dir 'wall-watts.txt'), $true)
}
```

建议每 1 至 2 秒更新。过期超过 8 秒、超前超过 1.5 秒、非正值、超过 10000 W 或格式错误均会被拒绝。连接外部电表时，插座用电按上报值积分。整机按 W × ηp 反推出直流输出再扣充电输入，仍为推算。接电状态下读数断流时暂停计费，直到相邻两个有效点恢复。输入值不做来源认证，务必自行确认其可信度。不使用时关闭此项。

## 账本

以单调时间计算时长，在本地时间的五分钟边界拆分记录。CPU 使用区间能量差，GPU 等瞬时功率按相邻有效读数近似积分。短时间波动、采样掉点、突发掉电均可能造成遗漏。未设单价的记录保留电量，金额不追溯。有效计费时长包括已知的零取电电池时段。

```text
电量 Wh = W × 秒数 / 3600
费用 元 = Wh × 当前单价 / 1000
```

SQLite 分别保存模型记录和外部读数，视图合并查询。旧版 usage 表不清空。每分钟左右写入一次，正常退出时刷新。异常断电可能损失末段。不要直接复制正在写入的 SQLite 主文件，先退出托盘再备份整个数据目录。

## English summary

CPU watts come from the delta of Windows EMI package energy. Integrated graphics and cores are subcomponents, not additional loads. NVML and optional local LibreHardwareMonitor WMI supply supported GPU readings. Unknown components are not silently replaced with zero. Grid energy is integrated over valid intervals. The optional file bridge accepts a single ASCII line with a UTC Unix timestamp in milliseconds, one space and positive active watts. Atomically replace the file every 1–2 seconds. Readings older than 8 seconds or more than 1.5 seconds ahead are rejected. With the bridge enabled, expired readings pause AC billing. This is a local estimate and is unsuitable for settlement or electrical protection.
