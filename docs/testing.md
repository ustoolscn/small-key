# 小密 · 构建与验证

账号库采用 [共享 SQL](../src/Shared/Assets/Schema.sql)。两个系统使用同一份[虚构样例](../tests/shared.sql)验证用户名、密码、验证码配置和快捷键。测试库应在临时目录内创建。不要提交本机数据库、真实截图、私密配置或导出文件。

## Windows

在项目根目录用 PowerShell 执行：

~~~powershell
.\scripts\build.ps1
.\scripts\test-windows.ps1
~~~

- 编译器取自系统 .NET Framework，程序通过 Windows 自带的 winsqlite3.dll 操作 SQLite。二维码解码依赖来自 [ZXing.Net 0.16.11](https://www.nuget.org/packages/ZXing.Net/0.16.11) 的 lib/net48/zxing.dll，构建时压缩嵌入。图标从共用的 Bee.png 生成。
- 测试使用独立 Win32 桌面和临时 LOCALAPPDATA，启动成品并操作管理员入口、录入、锁定、关闭重开及切换账号。通过合成的旧加密文件测试主动导入、去重和原文件保留。另测错误密码、冲突和损坏文件。
- 隐藏桌面无法使用真实系统前台和全局输入。测试适配器把成品生成的按键序列发给独立 Windows Forms 控件，检查 Unicode、单项、Tab 后密码框确认和焦点变化。剪贴板使用内存替身。快捷键使用系统注册，并用窗口消息验证动作分派。未在个人应用中试填，实际 SendInput、屏幕框选和第三方输入法仍需实机验证。
- 动态验证码覆盖 RFC 6238、合成二维码和时间边界。DeepSeek 协议用模拟 HTTP 响应验证，不需要密钥，不发生付费请求。

可选浏览器回放需要 Python 与 Playwright。临时安装的 Chrome for Testing 在离线页面重放测试输入，核对内容、顺序和未提交状态。

~~~powershell
$env:PLAYWRIGHT_BROWSERS_PATH = Join-Path $pwd '.checks\browser'
New-Item -ItemType Directory -Path '.checks\temp' -Force | Out-Null
python -m playwright install chromium --no-shell
$env:SMALLKEY_TEST_BROWSER = '1'
.\scripts\test-windows.ps1
~~~

## macOS

~~~sh
swift test
./scripts/build-macos.sh
codesign --verify --strict 成品/小密.app
~~~

测试覆盖 SQLite 文件复制和重开、数据列、锁定、事务回滚、冲突、交互、快捷键、剪贴板和验证码。实际辅助功能与录屏授权需在本机确认。仓库的 [macOS 检查](../.github/workflows/check.yml) 在 main 推送时运行测试、打包并检查签名和资源。

## 交换数据

- 数据库里的账号、密码、验证码密钥和 API Key 是明文。管理员校验值使用 PBKDF2-HMAC-SHA256，盐为 UUID 字符串的 UTF-8 字节，迭代 600000 次，输出 32 字节。管理员密码不用于加密。
- 记录使用 UUID，按 rowid 从新到旧显示。otp 列使用空字符串或 JSON，字段包括 seed、algorithm、digits、period、issuer 和 label。seed 使用 Base64。
- shortcuts 使用 Swift Codable 的动作与按键配置交替数组。Windows 会转换 Control、Option 与 Shift 的组合，未改动的 Command 专用组合原样保留。
- 请在应用完全退出时复制账号库。数据库文件不进 Git。移动程序本身不会搬移账号数据。
