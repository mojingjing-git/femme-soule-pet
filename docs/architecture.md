# 酒诡桌宠架构说明

本项目基于 .NET 8（WinForms + Win32 Layered Window）构建单文件 Windows 桌面宠物，将全套 44 帧透明 PNG 精灵、状态清单与应用图标全部内嵌进独立可执行文件。

## 模块划分

- **入口与生命周期**（`src/JiuguiPet/Program.cs`）：启用 Per-Monitor V2 高 DPI 感知与单实例互斥锁，防止重复启动多个托盘实例。
- **渲染与窗口壳**（`src/JiuguiPet/PetWindow.cs`、`src/JiuguiPet/NativeMethods.cs`）：基于 `WS_EX_LAYERED`、`WS_EX_TOOLWINDOW`、`WS_EX_TOPMOST`、`WS_EX_NOACTIVATE` 创建无焦点置顶透明窗口，使用持久 32 位预乘 BGRA `CreateDIBSection` 共享内存表面配合 `UpdateLayeredWindow` 实现零拷贝渲染与纯位移快速路径，并以 1ms 系统高精度计时器驱动高刷巡逻、拖拽与落体；原生支持透明区穿透、全屏应用检测、窗口顶边停靠检测与可选全局鼠标穿透。
- **内嵌资源库**（`src/JiuguiPet/SpriteBank.cs`）：启动时从程序集内嵌资源加载 `manifest.json`、44 帧精灵位图（按当前尺寸做一次性高质量双三次预缩放缓存）、点击音效 `audio/poke.wav`（常驻固定内存通过 `winmm.dll` 异步零延迟播放）及多尺寸应用图标。
- **行为与物理内核**（`src/JiuguiPet/PetStateMachine.cs`）：管理 12 种动作状态切换、自主行为调度、窗口顶边跟随与自由落体回弹；拖拽拎起时运行二阶弹簧阻尼钟摆模型，结合空气风阻与拖拽惯性加速度映射左摆、居中蹬腿与右摆帧。
- **交互控制与托盘**（`src/JiuguiPet/PetController.cs`、`src/JiuguiPet/PetSettings.cs`）：提供系统托盘图标与右键中文菜单、多显示器切换、分身召唤管理、全屏自动隐藏巡检、配置持久化（`%AppData%\JiuguiPet\settings.json`）及当前用户开机自启管理。

## 构建输出

- **本机轻量单文件版**：`dist/JiuguiPet.exe`（需目标机器安装 .NET 8 Desktop Runtime）。
- **独立分发单文件版（按需打包）**：执行 `dotnet publish src/JiuguiPet/JiuguiPet.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist-standalone`。
