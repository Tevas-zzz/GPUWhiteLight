![GPU White Light · 显卡灯光调节，显卡为概念示意](https://raw.githubusercontent.com/Tevas-zzz/GPUWhiteLight/main/banner.jpg)

# GPU White Light

**技嘉 RTX 5060 雪鹰单区灯控工具**　·　[English](#english)　·　[官网与配色预览](https://tevas-zzz.github.io/GPUWhiteLight/)　·　[下载 Windows x64](https://github.com/Tevas-zzz/GPUWhiteLight/releases/latest)　·　[反馈](https://github.com/Tevas-zzz/GPUWhiteLight/issues/new)

想让显卡的白光跟机箱更搭？可以先在屏幕上试试冷白、暖白或自选色，再独立调整亮度。应用后可以退出，无需让技嘉 GCC 常驻。仅控制显卡标志灯，不调整主板、风扇、频率或显存。

> **先核对硬件 ID。** 仅面向下列 PCI 标识和单区控制器。不支持所有技嘉显卡，同名型号也可能使用不同硬件。独立社区项目，与技嘉、NVIDIA 或 OpenRGB 无隶属关系。

| 要求 | 具体条件 |
| --- | --- |
| 系统 | Windows 11 x64、.NET Framework 4.8、已安装 NVIDIA 驱动 |
| 硬件 ID | `PCI\VEN_10DE&DEV_2D05&SUBSYS_41A01458`（可带 REV 后缀） |
| 控制器 | 程序还会检查回复是否为 `01-01-01-00`。校验失败请停止使用 |
| 控制方式 | 实验性 NVAPI 显卡灯控通道，单区静态颜色 |

设备管理器 → 显示适配器 → 显卡属性 → 详细信息 → 硬件 ID。可在[官网](https://tevas-zzz.github.io/GPUWhiteLight/#check)粘贴核对，检查在浏览器本地进行。

## 开始使用

1. 下载 [GPUWhiteLight-1.3.0-Win11-x64.zip](https://github.com/Tevas-zzz/GPUWhiteLight/releases/download/v1.3.0/GPUWhiteLight-1.3.0-Win11-x64.zip)，完整解压到固定目录。先退出可能抢占控制的 GCC、RGB Fusion、OpenRGB 和 SignalRGB。
2. 运行 **GPUWhiteLight.exe**，点击「检测显卡」。请勿绕过硬件检查。程序未进行商业代码签名，可核对发布页 SHA-256 或自行编译。
3. 选择白光色温（约 2000–10000 K）、九种常用颜色或输入 `#RRGGBB`，调整 1–100% 亮度。拖动只更新预览，点「应用灯光」才实际调色。色温为 RGB 近似值，6500 K 对应纯白。
4. 要关灯请点「关闭灯光」，要恢复纯白请点「一键纯白」。实际效果取决于灯珠与扩散材料。

<p align="center"><img src="https://raw.githubusercontent.com/Tevas-zzz/GPUWhiteLight/main/app.png" width="630" alt="1.3 程序在模拟模式下的暖白预览"></p>

## 保存方式

| 操作 | 行为 |
| --- | --- |
| 保存到电脑 | 保留选择，供下次运行或登录任务读取 |
| 登录后应用 | 先应用并确认效果，再开启登录任务。请保留程序路径 |
| 保存到显卡 | **可选、实验性。** 先应用颜色，再尝试覆盖灯光控制器中的预设。没有读回验证，指令发送成功不保证断电保持或开机第一秒就生效 |

卸载前点击「取消登录应用」，退出后删除解压目录。个人设置和日志位于 `%LOCALAPPDATA%\GPUWhiteLight`。移除软件不会撤销已写入的硬件灯光预设。如果需要改变预设，请在移除前选择并保存新颜色。

## 验证与反馈

本版已重新编译并通过 **106 项模拟断言**，覆盖设备不匹配、颜色转换、亮度、保存顺序和失败中止。早期版本的白光与亮度曾在目标卡上实机确认。本次没有向显卡写入数据，未验证断电保持。软件没有刷写显卡 BIOS 的功能。

如果检测失败，请核对硬件 ID、驱动与其他灯控软件。请勿反复点击硬件保存。[提交问题](https://github.com/Tevas-zzz/GPUWhiteLight/issues/new)时附系统版本、驱动版本、操作步骤和脱敏后的错误提示。日志可能含用户名和路径。

## English

GPU White Light is an independent, Chinese-language lighting utility for a **specific GIGABYTE RTX 5060 variant**. Windows 11 x64, .NET Framework 4.8 and an installed NVIDIA driver are required. Check the exact PCI ID above before use. The experimental native adapter also requires a matching single-zone controller response.

Extract the entire [release ZIP](https://github.com/Tevas-zzz/GPUWhiteLight/releases/latest), close competing RGB utilities and start **GPUWhiteLight.exe**. Click **检测显卡** (detect), choose an approximate white temperature or a hex color, set brightness and press **应用灯光** (apply). **关闭灯光** switches the light off. **登录后应用** enables a Windows sign-in task. Use **取消登录应用** before removing the folder.

**保存到显卡** optionally attempts to replace the controller’s lighting preset. There is no read-back verification. Power-cycle persistence is unconfirmed. Removing the app does not reset a stored preset. The release passed 106 simulated checks without accessing real hardware. The illustration is conceptual. The application screenshot was rendered in test mode.

## Build & test

From this repository root in Windows PowerShell with .NET Framework 4.8:

```powershell
.\Build.ps1
.\Test.ps1
```

The repository build writes to `dist\`. The release ZIP also includes the corresponding source under `src\` with scripts that build into the package root. Tests use simulated devices and save UI previews to `work\`.

## License & credits

The combined application is distributed under [GPL-2.0-or-later](LICENSE). Original wrapper code retains its [MIT notice](MIT.txt). Thanks to [OpenRGB](https://github.com/CalcProgrammer1/OpenRGB) contributors and Tanner Helland. See [third-party credits and technical references](THIRD_PARTY.txt). NVIDIA drivers and OpenRGB binaries are not bundled.

