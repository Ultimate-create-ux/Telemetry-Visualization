# Telemetry Visualization

双链路遥测是一款 Windows 桌面应用。它通过两个独立的串口接收 MAVLink 1/2 数据，把双路链路状态、姿态和时间序列放在同一界面中，并支持录制与回放。

## 功能

- **实时总览**显示两路链路状态、人工地平仪和关键曲线。姿态来源可切换。
- **曲线对比**支持按姿态、IMU、飞行和链路分类，双路曲线可叠加或上下分栏。同样本匹配成功时显示两路接收时间差。
- **飞行记录**支持 `.dlt` 文件录制、回放、拖动定位与 CSV 导出。可选将其中一路收到的数据转发到本机 UDP 端口。
- **模拟模式**无需硬件即可体验界面和录制回放。

## 编译与运行

需要 64 位 Windows、系统提供的 .NET Framework 4.x 编译器与 WPF 组件。使用 Windows PowerShell 或 PowerShell 7，在仓库根目录运行下面的命令。构建脚本直接调用系统的 `csc.exe`，无需安装 Visual Studio 或还原 NuGet 包。

```powershell
.\Telemetry\build.ps1
```

编译成功后，双击根目录下的 `双链路遥测.exe` 启动。也可直接进入模拟模式。

```powershell
.\双链路遥测.exe --demo
```

## 接入串口

打开「连接设置」，为 X7 和 LR24-F 分别选择不同的 COM 口及实际波特率，默认值为 `57600`。程序仅读取串口。若启用 UDP 转发，默认发送到本机 `127.0.0.1:14550`。串口被其他程序独占时，释放后应用会自动重试。

连接配置和飞行记录默认存放在 `%LOCALAPPDATA%\DualLinkTelemetry`。设置环境变量 `DRONE_TELEMETRY_HOME` 可以指定其他数据目录。

## 自测

自测无需串口设备，覆盖 MAVLink 解析和校验、双路模拟、录制回放、CSV 导出与单路断开隔离。运行后可在临时目录查看 `selftest.txt`。

```powershell
$testDir = Join-Path $env:TEMP ('TelemetryVisualization-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $testDir | Out-Null
$log = Join-Path $testDir 'selftest.txt'
$test = Start-Process -FilePath '.\双链路遥测.exe' -ArgumentList @('--selftest', ('"' + $log + '"')) -Wait -PassThru
if ($test.ExitCode -ne 0) { throw "自测失败，请查看 ${log}.error.txt" }
Get-Content -LiteralPath $log
```

## 源码布局

| 文件 | 内容 |
| --- | --- |
| `Telemetry/Dashboard.cs`、`Telemetry/Theme.xaml`、`Telemetry/Appearance.cs` | 界面、主题与动画 |
| `Telemetry/Plot.cs` | 曲线与人工地平仪 |
| `Telemetry/Transport.cs`、`Telemetry/UsbPorts.cs` | 串口读取、USB 识别、录制、回放与本地转发 |
| `Telemetry/Protocol.cs` | MAVLink 解析、遥测样本与缓存 |
| `Telemetry/Program.cs`、`Telemetry/Verification.cs` | 程序入口、模拟数据与自测 |
