using System.Diagnostics;
using System.Drawing;

namespace JiuguiPet;

internal sealed class PetController : ApplicationContext
{
    private readonly SpriteBank _sprites;
    private readonly PetSettings _settings;
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _menu;
    private readonly System.Windows.Forms.Timer _tickTimer;
    private readonly System.Windows.Forms.Timer _monitorTimer;

    private readonly PetWindow _mainPet;
    private readonly List<PetWindow> _clones = new();
    private bool _hiddenForFullscreen;
    private bool _manuallyHidden;
    private int _topMostKeepAliveCounter;

    // Menu items needing check-state sync
    private ToolStripMenuItem _miClickThrough = null!;
    private ToolStripMenuItem _miSound = null!;
    private ToolStripMenuItem _miAutoBehavior = null!;
    private ToolStripMenuItem _miAvoidCursor = null!;
    private ToolStripMenuItem _miHideFullscreen = null!;
    private ToolStripMenuItem _miAllowPerch = null!;
    private ToolStripMenuItem _miAutoStart = null!;
    private ToolStripMenuItem _miHideShow = null!;
    private readonly Dictionary<int, ToolStripMenuItem> _sizeItems = new();
    private readonly Dictionary<int, ToolStripMenuItem> _fpsItems = new();
    private readonly Dictionary<byte, ToolStripMenuItem> _opacityItems = new();

    private const int MaxClones = 6;

    public PetController()
    {
        _sprites = new SpriteBank();
        _settings = PetSettings.Load();
        _menu = BuildMenu();

        Screen[] screens = Screen.AllScreens;
        Screen startScreen = screens.Length > _settings.PreferredMonitor && _settings.PreferredMonitor >= 0
            ? screens[_settings.PreferredMonitor]
            : (Screen.PrimaryScreen ?? screens[0]);

        _mainPet = new PetWindow(_sprites, _settings, startScreen, _menu, isClone: false);
        _mainPet.Brain.AngryTriplePokeTriggered += () =>
        {
            if (_clones.Count < 2) SpawnClone();
        };

        _trayIcon = new NotifyIcon
        {
            Icon = _sprites.AppIcon,
            Text = L10n.T("酒诡桌宠（右键控制 · 拖拽拎起 · 双击摸头）", "Femme Soule Pet (Right-click: Menu · Drag: Swing)"),
            ContextMenuStrip = _menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ToggleManualVisibility();

        // Raise Windows multimedia timer resolution to 1ms for rock-steady 120Hz animation & drops
        NativeMethods.timeBeginPeriod(1);

        _mainPet.ShowNoActivate();
        SyncMenuChecks();

        _tickTimer = new System.Windows.Forms.Timer { Interval = 8 };
        _tickTimer.Tick += OnFrameTick;
        _tickTimer.Start();

        _monitorTimer = new System.Windows.Forms.Timer { Interval = 700 };
        _monitorTimer.Tick += OnMonitorTick;
        _monitorTimer.Start();
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();

        // Quick action triggers
        menu.Items.Add(L10n.T("🍺 喂她喝酒（连招）", "🍺 Feed Drink (Combo)"), null, (_, _) => EachPet(p => p.Brain.TriggerDrinkCombo()));
        menu.Items.Add(L10n.T("🎵 摸头开心蹦迪", "🎵 Headpat & Vibe"), null, (_, _) => EachPet(p => p.Brain.SetState("happy_vibing", 3.5f, new QueuedAction("walk", 0f))));
        menu.Items.Add(L10n.T("👀 缩头暗中观察", "👀 Hide & Peek"), null, (_, _) => EachPet(p => p.Brain.SetState("peek_hide", 3.2f, new QueuedAction("walk", 0f))));
        menu.Items.Add(L10n.T("👉 屏幕侧边偷窥", "👉 Side Edge Peek"), null, (_, _) => _mainPet.Brain.SetState("side_peek", 3.8f));
        menu.Items.Add(L10n.T("💤 喝断片趴底睡", "💤 Pass Out & Sleep"), null, (_, _) => EachPet(p => p.Brain.SetState("sleep_passed_out", 10f, new QueuedAction("walk", 0f))));
        menu.Items.Add(L10n.T("💢 惹她暴走炸毛", "💢 Trigger Rage Mode"), null, (_, _) => EachPet(p => p.Brain.SetState("angry_bonk", 2.5f, new QueuedAction("run_panic", 2.2f), new QueuedAction("walk", 0f))));
        menu.Items.Add(L10n.T("🚶 恢复巡逻", "🚶 Back to Patrol"), null, (_, _) => EachPet(p => p.Brain.SetState("walk", 0f)));

        menu.Items.Add(new ToolStripSeparator());

        // Clones
        menu.Items.Add(L10n.T("👯 召唤一只分身酒诡", "👯 Summon Clone"), null, (_, _) => SpawnClone());
        menu.Items.Add(L10n.T("🧹 收回全部分身", "🧹 Clear All Clones"), null, (_, _) => ClearClones());

        menu.Items.Add(new ToolStripSeparator());

        // Size submenu
        var sizeMenu = new ToolStripMenuItem(L10n.T("📐 尺寸大小", "📐 Size"));
        foreach (var (zh, en, px) in new[]
        {
            ("极小 (140px)", "Tiny (140px)", 140),
            ("小巧 (180px)", "Small (180px)", 180),
            ("标准 (220px)", "Standard (220px)", 220),
            ("大只 (280px)", "Large (280px)", 280),
            ("超大 (350px)", "XL (350px)", 350),
            ("4K 巨型 (440px)", "4K Giant (440px)", 440)
        })
        {
            var item = new ToolStripMenuItem(L10n.T(zh, en));
            item.Click += (_, _) =>
            {
                _settings.PetSize = px;
                _settings.Save();
                _mainPet.Brain.UpdateSize(px);
                foreach (var c in _clones) c.Brain.UpdateSize((int)(px * 0.82f));
                SyncMenuChecks();
            };
            _sizeItems[px] = item;
            sizeMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(sizeMenu);

        // FPS submenu
        var fpsMenu = new ToolStripMenuItem(L10n.T("⚡ 动作拍数", "⚡ Animation Rate"));
        foreach (var (zh, en, fps) in new[]
        {
            ("1拍2 · 丝滑 (12 FPS)", "On 2s · Smooth (12 FPS)", 12),
            ("1拍3 · 轻快 (8 FPS)", "On 3s · Snappy (8 FPS)", 8),
            ("1拍4 · 省电 (6 FPS)", "On 4s · Eco (6 FPS)", 6),
            ("默认混合节奏", "Auto Mixed Pace", 0)
        })
        {
            var item = new ToolStripMenuItem(L10n.T(zh, en));
            item.Click += (_, _) =>
            {
                _settings.TargetFps = fps;
                _settings.Save();
                SyncMenuChecks();
            };
            _fpsItems[fps] = item;
            fpsMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(fpsMenu);

        // Opacity submenu
        var opMenu = new ToolStripMenuItem(L10n.T("👻 透明度", "👻 Opacity"));
        foreach (var (zh, en, alpha) in new[]
        {
            ("100% 不透明", "100% Solid", (byte)255),
            ("85% 轻透", "85% Light", (byte)217),
            ("65% 半透摸鱼", "65% Semi-Ghost", (byte)166),
            ("45% 隐身挂机", "45% Stealth", (byte)115)
        })
        {
            var item = new ToolStripMenuItem(L10n.T(zh, en));
            item.Click += (_, _) =>
            {
                _settings.Opacity = alpha;
                _settings.Save();
                SyncMenuChecks();
            };
            _opacityItems[alpha] = item;
            opMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(opMenu);

        // Monitor switch submenu
        var screenMenu = new ToolStripMenuItem(L10n.T("🖥️ 切换显示器", "🖥️ Switch Monitor"));
        screenMenu.DropDownOpening += (_, _) =>
        {
            screenMenu.DropDownItems.Clear();
            Screen[] all = Screen.AllScreens;
            for (int i = 0; i < all.Length; i++)
            {
                int idx = i;
                Screen s = all[i];
                string primaryTag = s.Primary ? L10n.T(" [主屏]", " [Primary]") : "";
                string name = L10n.T(
                    $"显示器 {i + 1} ({s.Bounds.Width}×{s.Bounds.Height}){primaryTag}",
                    $"Monitor {i + 1} ({s.Bounds.Width}×{s.Bounds.Height}){primaryTag}");
                var item = new ToolStripMenuItem(name)
                {
                    Checked = _mainPet.Brain.CurrentScreen.DeviceName == s.DeviceName
                };
                item.Click += (_, _) =>
                {
                    _settings.PreferredMonitor = idx;
                    _settings.Save();
                    _mainPet.Brain.MoveToScreen(s);
                };
                screenMenu.DropDownItems.Add(item);
            }
        };
        menu.Items.Add(screenMenu);

        menu.Items.Add(new ToolStripSeparator());

        // Behavior toggles
        _miSound = new ToolStripMenuItem(L10n.T("🔊 点击音效", "🔊 Duck Squeak SFX"));
        _miSound.Click += (_, _) =>
        {
            _settings.SoundEnabled = !_settings.SoundEnabled;
            _settings.Save();
            if (_settings.SoundEnabled) _sprites.PlayPokeSound();
            SyncMenuChecks();
        };
        menu.Items.Add(_miSound);

        _miClickThrough = new ToolStripMenuItem(L10n.T("🖱️ 鼠标穿透（办公防误触）", "🖱️ Click-Through Mode"));
        _miClickThrough.Click += (_, _) =>
        {
            _settings.ClickThrough = !_settings.ClickThrough;
            _settings.Save();
            EachPet(p => p.ApplyClickThrough(_settings.ClickThrough));
            SyncMenuChecks();
        };
        menu.Items.Add(_miClickThrough);

        _miAutoBehavior = new ToolStripMenuItem(L10n.T("🎲 自主整活巡逻", "🎲 Autonomous Chaos"));
        _miAutoBehavior.Click += (_, _) =>
        {
            _settings.AutoBehavior = !_settings.AutoBehavior;
            _settings.Save();
            SyncMenuChecks();
        };
        menu.Items.Add(_miAutoBehavior);

        _miAvoidCursor = new ToolStripMenuItem(L10n.T("💨 鼠标靠近就躲开", "💨 Dodge Mouse Cursor"));
        _miAvoidCursor.Click += (_, _) =>
        {
            _settings.AvoidCursor = !_settings.AvoidCursor;
            _settings.Save();
            SyncMenuChecks();
        };
        menu.Items.Add(_miAvoidCursor);

        _miAllowPerch = new ToolStripMenuItem(L10n.T("🪟 拖拽允许趴在窗口顶边", "🪟 Perch on Window Tops"));
        _miAllowPerch.Click += (_, _) =>
        {
            _settings.AllowWindowPerch = !_settings.AllowWindowPerch;
            _settings.Save();
            SyncMenuChecks();
        };
        menu.Items.Add(_miAllowPerch);

        _miHideFullscreen = new ToolStripMenuItem(L10n.T("🎮 全屏应用自动隐藏", "🎮 Auto-Hide in Fullscreen"));
        _miHideFullscreen.Click += (_, _) =>
        {
            _settings.HideOnFullscreen = !_settings.HideOnFullscreen;
            _settings.Save();
            if (!_settings.HideOnFullscreen && _hiddenForFullscreen)
            {
                _hiddenForFullscreen = false;
                UpdateAllVisibility();
            }
            SyncMenuChecks();
        };
        menu.Items.Add(_miHideFullscreen);

        _miAutoStart = new ToolStripMenuItem(L10n.T("🚀 开机自动启动", "🚀 Launch on Startup"));
        _miAutoStart.Click += (_, _) =>
        {
            bool next = !PetSettings.IsAutoStartEnabled();
            PetSettings.SetAutoStart(next);
            SyncMenuChecks();
        };
        menu.Items.Add(_miAutoStart);

        menu.Items.Add(new ToolStripSeparator());

        _miHideShow = new ToolStripMenuItem(L10n.T("🙈 暂时藏起来", "🙈 Hide Pet"));
        _miHideShow.Click += (_, _) => ToggleManualVisibility();
        menu.Items.Add(_miHideShow);

        menu.Items.Add(L10n.T("❌ 退出酒诡桌宠", "❌ Quit Femme Soule Pet"), null, (_, _) => ExitThread());

        return menu;
    }

    private void SyncMenuChecks()
    {
        _miSound.Checked = _settings.SoundEnabled;
        _miClickThrough.Checked = _settings.ClickThrough;
        _miAutoBehavior.Checked = _settings.AutoBehavior;
        _miAvoidCursor.Checked = _settings.AvoidCursor;
        _miAllowPerch.Checked = _settings.AllowWindowPerch;
        _miHideFullscreen.Checked = _settings.HideOnFullscreen;
        _miAutoStart.Checked = PetSettings.IsAutoStartEnabled();
        _miHideShow.Text = _manuallyHidden
            ? L10n.T("👀 叫她出来", "👀 Show Pet")
            : L10n.T("🙈 暂时藏起来", "🙈 Hide Pet");

        foreach (var kv in _sizeItems) kv.Value.Checked = kv.Key == _settings.PetSize;
        foreach (var kv in _fpsItems) kv.Value.Checked = kv.Key == _settings.TargetFps;
        foreach (var kv in _opacityItems) kv.Value.Checked = kv.Key == _settings.Opacity;
    }

    private void SpawnClone()
    {
        if (_clones.Count >= MaxClones) return;
        int cloneSize = Math.Clamp((int)(_settings.PetSize * (0.72 + _clones.Count * 0.04)), 100, 260);
        var clone = new PetWindow(_sprites, _settings, _mainPet.Brain.CurrentScreen, _menu, isClone: true, sizeOverride: cloneSize);
        _clones.Add(clone);
        if (!_manuallyHidden && !_hiddenForFullscreen)
            clone.ShowNoActivate();
    }

    private void ClearClones()
    {
        foreach (var c in _clones)
        {
            c.Close();
            c.Dispose();
        }
        _clones.Clear();
    }

    private void ToggleManualVisibility()
    {
        _manuallyHidden = !_manuallyHidden;
        UpdateAllVisibility();
        SyncMenuChecks();
    }

    private void UpdateAllVisibility()
    {
        bool shouldShow = !_manuallyHidden && !_hiddenForFullscreen;
        EachPet(p =>
        {
            if (shouldShow)
            {
                if (!p.Visible) p.ShowNoActivate();
            }
            else
            {
                if (p.Visible) p.Hide();
            }
        });
    }

    private void EachPet(Action<PetWindow> action)
    {
        action(_mainPet);
        foreach (var c in _clones) action(c);
    }

    private void OnFrameTick(object? sender, EventArgs e)
    {
        if (_manuallyHidden || _hiddenForFullscreen) return;
        EachPet(p => p.StepAndRender());
    }

    private void OnMonitorTick(object? sender, EventArgs e)
    {
        if (_settings.HideOnFullscreen)
        {
            bool fs = NativeMethods.IsForegroundFullscreen();
            if (fs != _hiddenForFullscreen)
            {
                _hiddenForFullscreen = fs;
                UpdateAllVisibility();
            }
        }

        // Periodically reinforce topmost over taskbar without stealing focus
        _topMostKeepAliveCounter++;
        if (_topMostKeepAliveCounter >= 4 && !_manuallyHidden && !_hiddenForFullscreen)
        {
            _topMostKeepAliveCounter = 0;
            EachPet(p => p.EnsureTopMost());
        }
    }

    protected override void ExitThreadCore()
    {
        _tickTimer.Stop();
        _monitorTimer.Stop();
        _tickTimer.Dispose();
        _monitorTimer.Dispose();
        ClearClones();
        _mainPet.Close();
        _mainPet.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _menu.Dispose();
        _sprites.Dispose();
        NativeMethods.timeEndPeriod(1);
        base.ExitThreadCore();
    }
}
