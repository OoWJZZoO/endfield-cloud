# endfield-cloud

「云·终末地」网页云游戏的极简桌面外壳：一个 WinForms 窗口，里面嵌 WebView2（与 Edge 同内核）。
串流、解码、键鼠输入全部由网页自带的客户端完成，外壳只提供一块画布。

## 为什么要做

- 给罗技 G HUB 单独配鼠标方案：G HUB 按可执行文件路径区分程序，需要一个独立的 `EndfieldCloud.exe`，且不影响普通浏览器。
- 不想看到 Edge 全屏时的「按 Esc 退出全屏」提示气泡：该气泡属于浏览器自身界面（Chromium 无法关闭），WebView2 没有这层界面。

## 行为

| 场景 | 表现 |
| --- | --- |
| 网页请求全屏 | 窗口自动变为无边框铺满当前显示器；退出全屏则恢复 |
| `F11` | 手动切换无边框全屏 |
| 键盘锁 / 指针锁 | 可用；网页锁定 Esc 后，按 Esc 不会退出全屏或释放鼠标 |
| 右键菜单 / 浏览器快捷键 | 已禁用（右键、F5、F7、Ctrl+P 等是游戏输入或会打断游戏） |
| 多开 | 不允许（同一份 WebView2 配置不能被两个宿主争用） |

命令行可传入一个 http(s) URL 覆盖默认地址：`EndfieldCloud.exe https://...`

## 数据位置

WebView2 的登录态/缓存在 `%LOCALAPPDATA%\EndfieldCloud\`，与 Edge 互不相通，首次使用需重新登录。删除该目录即可重置。

## 构建与发布

依赖：.NET 8 SDK、已安装的 .NET 8 桌面运行时、WebView2 运行时（Windows 11 自带）。

```bash
dotnet publish EndfieldCloud.csproj -c Release -r win-x64 --self-contained false -o "D:\Program Files\EndfieldCloud"
```

## 诊断

设置环境变量 `ENDFIELD_DEBUG_PORT=9333` 后启动，会开放 Chrome DevTools Protocol（`http://127.0.0.1:9333/json`），
并启用 DevTools，可用来检查页面、测试全屏 / 键盘锁行为。未设置时不开放任何调试端口。
