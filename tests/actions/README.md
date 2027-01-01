# 桌面操作测试

适用于 Navi24-TwinBoot 1.9.0 的两个桌面程序。在 Windows x64 使用 Python 3.11 或更高版本与 Zig 0.13.0。请在包含本测试目录的项目根目录启动 PowerShell。

```powershell
$zig = (Get-Command zig.exe -CommandType Application).Source
$trial = (New-Item -ItemType Directory -Path (Join-Path $PWD ('actions-' + [guid]::NewGuid().ToString('N').Substring(0,8)))).FullName
$env:ZIG_GLOBAL_CACHE_DIR = Join-Path $trial 'global'
$env:ZIG_LOCAL_CACHE_DIR = Join-Path $trial 'local'
$env:TEMP = Join-Path $trial 'tmp'
$env:TMP = $env:TEMP
New-Item -ItemType Directory -Path $env:TEMP | Out-Null
python -B .\tests\actions\run.py $zig (Join-Path $trial 'work')
```

`run.py` 从选定文件读取当前的 C 回调函数。若提取边界变化，先核对模拟范围再运行。测试产物在新目录中。测试不打开系统设置、不运行 AppKit，也不操作真实的无线网络、定位、钥匙串、键盘或鼠标。测试数据及线程完成顺序由本地模拟对象提供。

- 键鼠测试复用 `input/tests` 的 HID 和鼠标模拟对象，用三类外接设备跑 30 组应用与恢复。检查重排、拔出、已有映射、拒绝写入、权限撤回、事件源关闭和退出时的恢复。方向和手势的额外覆盖在 `tests/native_drivers.py`。
- 无线测试遍历 1,152 组服务、版本、接口、连接状态、会话和地址组合。另测授权超时、撤回、网络选择、列表过期、重复请求、任务失败、认证后保存、取消删除以及八种连通检查结果。替代了系统存储、实际无线认证、网络、工作线程和系统消息发送，无法证明真机可以连接。

实机请使用 [检查表](../../mac/N24/Checklist.txt) 和 [键鼠实测页](../../extras/README.md)。1.9 同时验证两次点击才会创建网络服务、确认提示过期、控制器更换和 11 种回读结果。实际配置事务另由 [PortCases.c](../../wireless/tests/PortCases.c) 通过内存替身执行。

无线界面完成路径还包含双栈回退、会话改变、超时、网口替换和超过 32 位的帧数显示。另见 [RouteCases.c](../../wireless/tests/RouteCases.c) 的模拟网络测试，不会访问真实网络。
