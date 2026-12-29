# GUET Dr.COM 校园网认证工具（含轻量原生 Windows 11 GUI）

桂林电子科技大学（GUET）校园网 Dr.COM 认证工具，支持自动登录、注销、掉线检测与自动重连。本仓库 Fork 自 [`bbbstyyy/guet-drcom`](https://github.com/bbbstyyy/guet-drcom)，在保持原版极简脚本与配置 100% 兼容的基础上，新增了**零外部依赖的轻量原生 Windows 11 深色图形客户端（约 100 KB）**并优化了多处认证与保活细节。

**`main` 是默认分支**：适合运行在电脑上，并由这台电脑自身作为校园网认证终端的场景。

- **`gui/` + `build_gui.bat`** — **Windows 11 轻量原生 WPF 客户端**（极简纯黑风格，系统自带 `.NET Framework 4.x` 的 `csc.exe` 一键编译，单文件产物约 100 KB，零运行时依赖，内置无窗 `--check` 保活引擎）。
- **`guet_drcom.ps1`** — Windows（PowerShell），支持开机登录后无窗自启动，通过计划任务自动重连。
- **`guet_drcom.bat`** — Windows 命令行菜单启动器。
- **`guet_drcom.sh`** — macOS / Linux（Bash），使用 crontab 保活。

macOS/Linux 与 Windows 版本采用相同的 Dr.COM 认证流程，按平台选择即可。

## 本 Fork 主要改进

1. **轻量原生 Windows 11 桌面客户端（`gui/`）**
   - **原生体验**：内嵌 `PerMonitorV2` 高 DPI 清单与多尺寸 `app.ico`，支持原生 `WindowChrome` 标题栏（右键系统菜单、原生拖动与 DWM 最小化/还原动画）、窗口位置记忆与多屏越界保护。
   - **高效交互**：极简纯黑深色界面，支持快捷键（`Enter` 登录、`F5` 刷新检测、`Esc` 最小化）、Wi-Fi/网卡切换热感知自动刷新、单实例唤醒、系统托盘单击切换显示/隐藏（含托盘不可用防幽灵保护）与可折叠实时日志终端。
   - **无窗静默保活**：内置 `--check` 模式，直接由 Windows 计划任务调度，无需每次动态编译临时启动器，且与界面手动登录共享进程互斥锁避免冲突。
   - **配置 100% 互通**：直接复用同一份 Windows DPAPI 加密配置（`guet_drcom.config.json`），CLI 与 GUI 无缝切换。
2. **脚本与协议健壮性优化**
   - **智能注销等待**：仅在旧会话确实注销成功（`result=1`）时等待 `LOGOUT_DELAY`（支持 `FORCE_LOGOUT_DELAY=1` 强制等待），离线直连不再白等 16 秒。
   - **登录超时放宽与二次在线核验**：登录超时放宽至 18 秒，适配运营商 RADIUS 认证较慢的场景；登录后自动向门户核验“注销页”状态，并智能识别 `clientip online` 与解析 GBK/UTF-8 错误信息。
   - **虚拟网卡过滤**：自动优先跳过 TUN / VPN 虚拟网卡，避免开启代理 TUN 模式时误采虚拟网卡。
   - **日志轮转与僵死锁清理**：为后台保活日志增加 512 KB 自动轮转；修复 Bash 版异常终止后锁目录可能残留的问题。

## 选择分支

仓库目前维护三个使用场景不同的分支：

| 分支 | 脚本运行位置 | 认证使用的网络信息 | 适用场景 |
| --- | --- | --- | --- |
| **[`main`](https://github.com/bbbstyyy/guet-drcom/tree/main)** | **电脑** | **自动读取电脑网卡** | **电脑直接接入校园网，由电脑自身认证** |
| [`router`](https://github.com/bbbstyyy/guet-drcom/tree/router) | 电脑 | 手动填写路由器 WAN IPv4 / MAC | 电脑在路由器 LAN 后面，由电脑替路由器 WAN 身份完成认证 |
| [`miwifi`](https://github.com/bbbstyyy/guet-drcom/tree/miwifi) | 小米路由器 | 自动读取路由器 WAN 接口 / IPv4 / MAC | 脚本直接运行在 MiWiFi / XiaoQiang / BusyBox ash 路由器上 |

简单判断：

```text
电脑直接接校园网              -> main
校园网 -> 路由器 -> 电脑      -> router（脚本仍跑在电脑上）
校园网 -> 小米路由器          -> miwifi（脚本直接跑在路由器上）
```

> 如果中间有路由器，不要直接照搬 `main`：认证门户看到的可能是路由器 WAN 的 IP/MAC。脚本仍运行在电脑上时使用 `router`；若希望小米路由器自己完成认证和保活，使用 `miwifi`。

---

## 运行示例

以下为脚本运行的终端输出截图（macOS 终端风格）。

> 说明：截图均以 `DRY_RUN=1`（干跑）模式生成，仅展示交互与输出格式，**不真实发送任何认证请求**；网络信息、账号均为模拟值。实际运行去掉 `DRY_RUN` 即可正常登录。

<table>
<tr>
<td><b><code>./guet_drcom.sh help</code></b><br>查看帮助与当前状态<br><img src="docs/screenshot-help.png" width="100%" alt="help 运行截图" /></td>
<td><b><code>DRY_RUN=1 ./guet_drcom.sh login</code></b><br>登录流程（干跑，不发请求）<br><img src="docs/screenshot-login.png" width="100%" alt="login 运行截图" /></td>
</tr>
<tr>
<td><b><code>DRY_RUN=1 ./guet_drcom.sh logout</code></b><br>单独注销（干跑，不发请求）<br><img src="docs/screenshot-logout.png" width="100%" alt="logout 运行截图" /></td>
<td><b><code>./guet_drcom.sh auto</code></b><br>启用每分钟自动检测与重连<br><img src="docs/screenshot-auto.png" width="100%" alt="auto 运行截图" /></td>
</tr>
</table>

---

## 快速开始

### macOS / Linux

在脚本目录下：

```bash
./guet_drcom.sh init      # 初始化：填学号、密码、选运营商
./guet_drcom.sh login     # 登录
./guet_drcom.sh auto      # 开启每分钟自动检测与重连（推荐）
./guet_drcom.sh disable   # 关闭自动重连
./guet_drcom.sh help      # 查看帮助与状态
```

自动检测仍按每分钟调度，但 `check` 带互斥保护：如果上一轮检查/重连尚未结束，本轮会直接跳过，不会并发执行。

### Windows

**方式一（原生图形界面，推荐）**：双击 `build_gui.bat` 自动调用系统自带的 `.NET Framework` 编译器生成 `guet_drcom_gui.exe`（约 100 KB，零外部依赖），然后双击 `guet_drcom_gui.exe` 使用：

- **模块结构**：`gui/MainWindow.cs`（界面与交互）、`gui/DrcomCore.cs`（协议与 DPAPI 配置）、`gui/HeadlessChecker.cs`（无窗保活与计划任务）、`gui/NativeInterop.cs`（Win32 DWM/托盘互操作）、`gui/app.manifest`（Win11 高 DPI 清单）与 `gui/app.ico`；
- **开箱即用**：自动探测物理网卡、IPv4/IPv6 与 MAC（绕过系统代理直连门户），支持五大运营商一键切换、密码显隐、开机自启与掉线重连滑动开关、关闭时隐藏到托盘选项；
- **安全软件提示**：由于本地编译的 `.exe` 未附带商业代码签名，若卡巴斯基/火绒等安全软件将其归入受限组导致托盘图标注册失败（错误码 5），请在安全软件的「应用程序控制 / 信任区」中将 `guet_drcom_gui.exe` 设为**受信任**。

**方式二（交互菜单）**：双击 `guet_drcom.bat`，按菜单数字选择。

**方式三（命令行）**：在脚本目录打开 PowerShell：

```powershell
powershell -ExecutionPolicy Bypass -File .\guet_drcom.ps1 init
powershell -ExecutionPolicy Bypass -File .\guet_drcom.ps1 login
powershell -ExecutionPolicy Bypass -File .\guet_drcom.ps1 auto
```

> 若已设为允许本地脚本（`Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`），可直接 `.\guet_drcom.ps1 login`。

#### Windows 自动重连

已有配置时，在脚本目录运行 `.\guet_drcom.bat auto` 即可更新原有计划任务，继续使用现有账号配置。

- **后台无窗运行。** `auto` 使用系统自带的 .NET Framework 编译器生成启动器。任务计划程序运行启动器，由它通过 `CREATE_NO_WINDOW` 创建 PowerShell 进程。支持 Windows PowerShell 5.1 和 PowerShell 7，无需 VBScript。
- **开机自启动。** 开机后登录启用 `auto` 时使用的 Windows 账号，约 10 秒后自动执行 `check`。任务使用该用户的登录会话读取 DPAPI 加密的校园网密码。
- **唤醒或联网后检查。** Windows 从睡眠（包括现代待机）恢复或连接到网络后，任务等待约 10 秒再执行 `check`。每分钟的检查继续兜底。`WakeToRun` 已关闭，电脑睡眠时不会被这项任务主动唤醒。
- **按触发来源记录日志。** 默认日志 `guet_drcom.log` 使用 `[开机自启动]`、`[睡眠唤醒]` 和 `[网络恢复]` 标记检查及结果。唤醒和联网日志还会记录 Windows 事件 ID。多个触发会排队执行，同一事件也可能留下多次检查记录。每分钟的例行检查在会话在线时保持静默。

已在 Windows 实机验证重启后登录、S3 睡眠唤醒和以太网断开后恢复。三种情况均自动完成检查，并在日志中确认校园网会话在线。

---

## 命令一览

| 命令 | 作用 |
|------|------|
| `init` | 交互式录入学号、密码、运营商，生成配置文件 |
| `login` | 注销旧会话后重新登录 |
| `logout` | 单独注销 |
| `auto` | 启用每分钟检测与自动重连，Windows 还会在登录、唤醒和联网后检查 |
| `disable` | 移除自动重连任务 |
| `check` | 检测是否在线，掉线则自动登录（供定时任务调用） |
| `help` | 显示帮助与当前状态 |

## 运营商

`init` 时用 ↑/↓ 或数字 1–5 选择，决定账号后缀：

| 选项 | 运营商 | 账号后缀 |
|------|--------|----------|
| 1 | 校园网 | （无） |
| 2 | 中国移动 | `@cmcc` |
| 3 | 中国联通 | `@unicom` |
| 4 | 中国电信 | `@telecom` |
| 5 | 中国广电 | `@glgd` |

---

## 注意事项

> **安全提示**：bash 版密码以明文存在 `.env`，务必 `chmod 600` 限本人访问；Windows 版用 DPAPI 加密，配置文件绑定本机当前用户，换用户或换电脑需重新 `init`。

## 环境变量（可选）

以下变量可覆盖默认值，两平台一致：

`SERVER_IP`、`STATUS_URL`、`LOGIN_URL`、`LOGOUT_URL`、`LOGOUT_DELAY`、`DRY_RUN`、`AUTO_LOG`、`GUET_DRCOM_ENV`（配置文件路径），以及 `INTERFACE`/`CLIENT_IP`/`CLIENT_IPV6`/`CLIENT_MAC`（手动指定网络信息）。

`LOGOUT_DELAY` 默认值为 **16 秒**。该等待发生在 logout 请求之后、login 请求之前。自动检测由互斥机制避免任务重叠。

```powershell
# 示例：只探测网络、不真正发请求
$env:DRY_RUN = '1'; .\guet_drcom.ps1 login
```

---

## 卸载

macOS / Linux：

```bash
./guet_drcom.sh disable        # 移除 crontab
rm -f .env guet_drcom.log      # 删除配置与日志
```

Windows：双击 `guet_drcom.bat` 选 disable，或运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\guet_drcom.ps1 disable
```

然后删除 `guet_drcom.config.json` 与日志即可。

---

## 支持作者

如果这个工具帮到了你，欢迎给项目点个 ⭐ Star，或请作者喝杯咖啡 ☕

<img src="qrcode.jpg" width="200" alt="二维码" />

本工具免费开源，你的支持是我持续维护的动力。

---

## 许可证

本项目采用 [MIT License](LICENSE) 许可。

## 关于作者

本工具代码风格严格遵循 Andrej Karpathy 编码规范（极简主义），追求清晰、简洁、易维护。

**原作者**：bbbstyyy
