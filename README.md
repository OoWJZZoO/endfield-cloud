# endfield-cloud

「云·终末地」网页云游戏的极简桌面客户端。

这是一层很薄的 [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) 封装：串流、解码、键鼠输入全部由网页自带的客户端完成，本程序只提供一个窗口，不重新实现任何串流逻辑。

## 特点

- **没有「退出全屏」提示弹窗。** 该提示属于浏览器自身界面，Chromium / Edge 没有任何设置、策略或启动参数可以关闭它；WebView2 宿主没有这层界面，因此不会出现。
- **全屏行为自然。** 网页请求全屏时，窗口自动变为无边框并铺满当前显示器，退出后恢复；也可用 `F11` 手动切换。
- **键盘锁 / 指针锁可用。** 网页锁定 Esc 后，按 Esc 不会退出全屏，也不会释放鼠标。
- **干净的游戏窗口。** 禁用右键菜单和浏览器快捷键（F5、F7、Ctrl+P 等），避免打断游戏。
- **云端截图自动归档。** 游戏内拍的照片（云游戏下载的 `CloudShareEvent_ENDFIELD_SHARE_<时间戳>.png`）会静默保存到「图片\ENDFIELD」，并改名为本地客户端的格式 `ENDFIELD_SHARE_<时间戳>.png`，不弹出任何下载提示；重名时自动加 ` (1)`。其他下载保持浏览器默认行为。
- **中文输入法不再吞游戏按键。** 网页在 PC 模式下会一直聚焦一个隐藏输入框来接收输入法文字，中文模式下 WASD、技能键等字母键会被当成拼音。外壳让该输入框保持英文输入状态（Chromium 对密码框禁用输入法）。需要在游戏里经由它输入中文时，按 `F9` 临时开启（标题栏出现「[中文输入]」），再按一次关闭；刷新页面后恢复默认。

## 使用

运行环境：Windows 11（自带 WebView2 运行时）与 [.NET 8 桌面运行时](https://dotnet.microsoft.com/download/dotnet/8.0)。仅在 Windows 11 上测试过；Windows 10 需自行安装 [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/#download)。

构建（需要 .NET 8 SDK）：

```powershell
dotnet publish EndfieldCloud.csproj -c Release -r win-x64 --self-contained false -o publish
publish\EndfieldCloud.exe
```

可选参数：传入一个 http(s) 地址可覆盖默认页面，例如 `EndfieldCloud.exe https://example.com`。

## 说明

- 登录态与缓存保存在 `%LOCALAPPDATA%\EndfieldCloud\`，与 Edge 互不相通，首次使用需要登录；删除该目录即可重置。
- 同一时间只允许运行一个实例（同一份 WebView2 配置不能被两个宿主同时占用）。
- 游戏站点（`hypergryph.com`）发起的「读取剪贴板」（用于把本地剪贴板同步给云端、在游戏内粘贴）和「下载多个文件」权限请求会被自动放行，不再弹出确认框；其他站点和其他权限保持默认。
- 调试：设置环境变量 `ENDFIELD_DEBUG_PORT=9333` 后启动，会开放 Chrome DevTools Protocol（`http://127.0.0.1:9333/json`）并启用 DevTools；未设置时不开放任何调试端口。

## 许可与声明

代码以 [MIT 协议](LICENSE) 发布。

这是非官方的第三方工具，与鹰角网络无关。`endfield.ico` 图标取自「云·终末地」官方网页，版权归鹰角网络所有，不在 MIT 授权范围内。
