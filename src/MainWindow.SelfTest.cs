#if COUNTDOWN_TEST
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CountdownTop
{
    /// <summary>
    /// 开发用自检，只在 /define:COUNTDOWN_TEST 时编译，不会进入正式发布的 exe。
    /// 用法：CountdownTest.exe --selftest &lt;输出目录&gt; [hold]
    /// 把界面各个状态渲染成 PNG，并核对计时、提醒、置顶、配置读写等行为。
    /// </summary>
    public sealed partial class MainWindow
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const uint GW_HWNDNEXT = 2;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetTopWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        private string _selfTestLog;
        private int _selfTestPassed;
        private int _selfTestFailed;

        /// <summary>显示之前调用：窗口挪到屏幕外，测试过程不打扰桌面。</summary>
        internal void PrepareSelfTest()
        {
            _skipScreenClamp = true;
            Left = -20000;
            Top = -20000;
            ShowInTaskbar = false;
        }

        internal async void RunSelfTest(string outDir, string[] args)
        {
            try
            {
                Directory.CreateDirectory(outDir);
                _selfTestLog = Path.Combine(outDir, "selftest.log");
                bool holdOnly = args != null && args.Length >= 3
                    && string.Equals(args[2], "holdonly", StringComparison.OrdinalIgnoreCase);
                if (holdOnly)
                {
                    // 只占位等待，用于验证单实例逻辑
                    await HoldUntilStopFile(outDir);
                    Application.Current.Shutdown();
                    return;
                }

                Log("=== self test start ===");
                Log("exe: " + Assembly.GetExecutingAssembly().Location);

                // 上一次自检可能留下过别的档位，先回到 100% 再开始
                _settings.Opacity = 1.0;
                ApplyBackground();

                await Task.Delay(500);

                // ---------- 初始状态 ----------
                Check("初始时长 25:00", _timeText.Text == "00:25:00", _timeText.Text);
                Check("初始按钮为「开始」", (string)_btnStart.Content == "开始", (string)_btnStart.Content);
                Check("初始状态 Ready", _state == CountdownState.Ready, _state.ToString());
                Capture(outDir, "01-ready.png");

                // ---------- 开始 / 暂停 / 继续 / 重置 ----------
                Start();
                await Task.Delay(2000);
                Check("运行中按钮为「暂停」", (string)_btnStart.Content == "暂停", (string)_btnStart.Content);
                double running = _remaining.TotalSeconds;
                Check("运行约 2 秒后剩余约 1498 秒", running > 1497.4 && running < 1498.3, running.ToString("0.00"));
                Capture(outDir, "02-running.png");

                Pause();
                double paused = _remaining.TotalSeconds;
                await Task.Delay(1200);
                Check("暂停后剩余时间不再变化", Math.Abs(_remaining.TotalSeconds - paused) < 0.001, _remaining.TotalSeconds.ToString("0.00"));
                Check("暂停后按钮为「继续」", (string)_btnStart.Content == "继续", (string)_btnStart.Content);
                Capture(outDir, "03-paused.png");

                Start();
                await Task.Delay(700);
                Check("继续后时间继续减少", _remaining.TotalSeconds < paused - 0.4, _remaining.TotalSeconds.ToString("0.00"));

                Reset();
                Check("重置后回到 25:00", _timeText.Text == "00:25:00", _timeText.Text);

                // ---------- 键盘快捷键 ----------
                PressKey(this, Key.Space);
                Check("空格开始", _state == CountdownState.Running, _state.ToString());
                PressKey(this, Key.Space);
                Check("空格暂停", _state == CountdownState.Paused, _state.ToString());
                PressKey(this, Key.R);
                Check("R 重置", _state == CountdownState.Ready, _state.ToString());
                PressKey(this, Key.T);
                Check("T 打开设置", _setPanelOpen);
                PressKey(this, Key.Escape);
                Check("Esc 关闭设置", !_setPanelOpen);
                PressKey(this, Key.M);
                Check("M 进入迷你模式", _settings.Mini);
                PressKey(this, Key.M);
                Check("M 退出迷你模式", !_settings.Mini);

                // ---------- 设置面板 ----------
                OpenSetPanel();
                await Task.Delay(300);
                Check("设置面板已显示", _setPanel.Visibility == Visibility.Visible && _mainPanel.Visibility == Visibility.Collapsed);
                Check("步进器显示当前时长", _hourBox.Text == "00" && _minBox.Text == "25" && _secBox.Text == "00",
                    _hourBox.Text + ":" + _minBox.Text + ":" + _secBox.Text);

                StackPanel stepperRow = Find<StackPanel>("StepperRow");
                var minuteColumn = (StackPanel)stepperRow.Children[1];
                var minuteUp = (Button)minuteColumn.Children[0];
                var minuteDown = (Button)minuteColumn.Children[2];
                minuteUp.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check("步进 +1", _minBox.Text == "26", _minBox.Text);
                minuteDown.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                minuteDown.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check("步进 -1", _minBox.Text == "24", _minBox.Text);

                _hourBox.Text = "1a2b";
                Check("输入框只保留数字", _hourBox.Text == "12", _hourBox.Text);
                _hourBox.Text = "00";
                _minBox.Text = "03";
                _secBox.Text = "30";
                await Task.Delay(150);
                Capture(outDir, "04-set-panel.png");

                ApplySet();
                Check("确定后时长为 00:03:30", _timeText.Text == "00:03:30", _timeText.Text);
                Check("确定后回到 Ready", _state == CountdownState.Ready, _state.ToString());
                Check("设置面板已收起", _setPanel.Visibility == Visibility.Collapsed);

                OpenSetPanel();
                await Task.Delay(150);
                _hourBox.Text = "00";
                _minBox.Text = "07";
                _secBox.Text = "00";
                PressKey(_minBox, Key.Enter);
                Check("输入框回车确定", !_setPanelOpen && _timeText.Text == "00:07:00", _timeText.Text);

                OpenSetPanel();
                await Task.Delay(150);
                _hourBox.Text = "00";
                _minBox.Text = "00";
                _secBox.Text = "00";
                ApplySet();
                Check("0 时长被拒绝并提示", _setPanelOpen && _setHint.Text.Contains("大于 0"), _setHint.Text);
                CancelSet();

                OpenSetPanel();
                await Task.Delay(150);
                Button preset = FindPreset("1 分钟");
                preset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check("预设 1 分钟后立即开始", _timeText.Text == "00:01:00" && _state == CountdownState.Running,
                    _timeText.Text + " " + _state);
                Reset();

                // ---------- 到点提醒 ----------
                SetDuration(2);
                Start();
                await Task.Delay(2600);
                Check("结束后状态为 Finished", _state == CountdownState.Finished, _state.ToString());
                Check("结束后显示 00:00:00", _timeText.Text == "00:00:00", _timeText.Text);
                Check("结束后按钮为「停止提醒」", (string)_btnStart.Content == "停止提醒", (string)_btnStart.Content);
                Check("提醒计时器已启动", _alarmTimer.IsEnabled && _flashTimer.IsEnabled);
                Color firstBackground = ((SolidColorBrush)_rootBorder.Background).Color;
                await Task.Delay(600);
                Check("结束后窗口背景闪烁", ((SolidColorBrush)_rootBorder.Background).Color != firstBackground);
                // 固定截在闪烁的「亮」那一帧，方便核对红色提醒
                _flashOn = true;
                ApplyBackground();
                Capture(outDir, "05-alarm.png");

                string wave = DescribeWave(ChimePlayer.BuildWave());
                Check("提示音数据有效", wave.StartsWith("ok"), wave);

                Reset();
                Check("重置后提醒停止", !_alarmTimer.IsEnabled && !_flashTimer.IsEnabled);
                Check("重置后背景恢复", ((SolidColorBrush)_rootBorder.Background).Color == ScaleAlpha(_bgNormalColor, _settings.Opacity));

                // ---------- 迷你模式 ----------
                ToggleMini();
                await Task.Delay(300);
                Check("迷你模式隐藏标题栏和按钮",
                    _titleBar.Visibility == Visibility.Collapsed && _buttonRow.Visibility == Visibility.Collapsed);
                Capture(outDir, "06-mini.png");
                Finish();
                await Task.Delay(600);
                Capture(outDir, "07-mini-alarm.png");
                Reset();
                ToggleMini();
                await Task.Delay(300);
                Check("退出迷你模式后恢复", _titleBar.Visibility == Visibility.Visible);

                // ---------- 大小 / 不透明度 ----------
                double baseWidth = ActualWidth;
                SetScale(1.5);
                await Task.Delay(400);
                Check("150% 后窗口变宽", ActualWidth > baseWidth * 1.4, ActualWidth.ToString("0.#"));
                Capture(outDir, "08-scale150.png");
                SetScale(1.0);
                await Task.Delay(300);
                Check("恢复 100% 后宽度还原", Math.Abs(ActualWidth - baseWidth) < 1.0, ActualWidth.ToString("0.#"));

                SetOpacity(0.7);
                Color bg70 = ((SolidColorBrush)_rootBorder.Background).Color;
                Check("背景不透明度生效", Math.Abs(bg70.A - _bgNormalColor.A * 0.7) <= 1.0,
                    "alpha=" + bg70.A + " 期望≈" + Math.Round(_bgNormalColor.A * 0.7));
                Check("窗口本身保持不透明", Math.Abs(Opacity - 1.0) < 0.001, Opacity.ToString());
                Check("时间数字保持不透明", _timeText.Opacity == 1.0
                    && ((SolidColorBrush)_timeText.Foreground).Color.A == 255);
                SetOpacity(0.4);
                await Task.Delay(300);
                CaptureOverCheckerboard(outDir, "11-bg-opacity40.png");

                SetOpacity(0.0);
                Check("0% 时背景完全透明", ((SolidColorBrush)_rootBorder.Background).Color.A == 0
                    && ((SolidColorBrush)_rootBorder.BorderBrush).Color.A == 0);
                Check("0% 时时间数字仍不透明", _timeText.Opacity == 1.0
                    && ((SolidColorBrush)_timeText.Foreground).Color.A == 255);
                await Task.Delay(300);
                CaptureOverCheckerboard(outDir, "12-bg-opacity0.png");
                SetOpacity(1.0);
                Check("恢复 100% 后背景还原", ((SolidColorBrush)_rootBorder.Background).Color == _bgNormalColor);

                // ---------- 右键菜单 ----------
                ContextMenu menu = _root.ContextMenu;
                menu.IsOpen = true;
                await Task.Delay(400);
                Check("右键菜单可打开", menu.IsOpen);
                CapturePopup(menu, outDir, "09-menu.png");
                MenuItem sizeMenu = FindMenuItem(menu, "显示大小");
                sizeMenu.IsSubmenuOpen = true;
                await Task.Delay(400);
                CaptureSubPopup(menu, outDir, "10-menu-size.png");
                sizeMenu.IsSubmenuOpen = false;

                MenuItem opacityMenu = FindMenuItem(menu, "背景不透明度");
                Check("不透明度菜单共 10 档", opacityMenu != null && opacityMenu.Items.Count == 10,
                    opacityMenu == null ? "null" : opacityMenu.Items.Count.ToString());
                opacityMenu.IsSubmenuOpen = true;
                await Task.Delay(400);
                CaptureSubPopup(menu, outDir, "13-menu-opacity.png");
                opacityMenu.IsSubmenuOpen = false;
                menu.IsOpen = false;
                await Task.Delay(200);
                Check("右键菜单可关闭", !menu.IsOpen);

                // ---------- 置顶 ----------
                IntPtr self = new WindowInteropHelper(this).Handle;
                Check("置顶时带 WS_EX_TOPMOST", (GetWindowStyle(self) & WS_EX_TOPMOST) != 0);

                var dummy = new Window
                {
                    Title = "CountdownTop.SelfTest.Dummy",
                    Width = 240,
                    Height = 140,
                    Left = -20200,
                    Top = -20000,
                    WindowStyle = WindowStyle.None,
                    ShowInTaskbar = false,
                    Topmost = false
                };
                dummy.Show();
                IntPtr dummyHandle = new WindowInteropHelper(dummy).Handle;
                BringToTop(dummyHandle);
                await Task.Delay(300);
                Check("普通窗口在最前时倒计时仍在其上", IsAbove(self, dummyHandle));

                SetTopmost(false);
                BringToTop(dummyHandle);
                await Task.Delay(200);
                Check("取消置顶后不带 WS_EX_TOPMOST", (GetWindowStyle(self) & WS_EX_TOPMOST) == 0);
                Check("取消置顶后会被普通窗口盖住", IsAbove(dummyHandle, self));

                // 另一个窗口先变成置顶，倒计时随后重新置顶：
                // Windows 会把新置顶的窗口排在已有置顶窗口之后，所以此刻它被压在下面，
                // 2 秒内自动重申后回到最前。
                dummy.Topmost = true;
                await Task.Delay(200);
                Check("另一个窗口已置顶", (GetWindowStyle(dummyHandle) & WS_EX_TOPMOST) != 0);

                SetTopmost(true);
                await Task.Delay(200);
                Check("重新置顶后带 WS_EX_TOPMOST", (GetWindowStyle(self) & WS_EX_TOPMOST) != 0);
                bool dummyFirst = IsAbove(dummyHandle, self);
                Log("重新置顶后: dummyAbove=" + dummyFirst);

                int ticks = 0;
                _topmostTimer.Tick += delegate { ticks++; };
                ticks = 0;
                await Task.Delay(2600);
                bool selfFirstAfterTimer = IsAbove(self, dummyHandle);
                Check("被其它置顶窗口压住后 2 秒内自动回到最前", dummyFirst && selfFirstAfterTimer,
                    "dummyFirst=" + dummyFirst + " selfFirst=" + selfFirstAfterTimer + " ticks=" + ticks);
                dummy.Close();

                // ---------- 配置读写 ----------
                SetDuration(900);
                _lastLeft = 123.5;
                _lastTop = 67.25;
                SetOpacity(0.8);
                string iniPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, AppSettings.FileName);
                Check("配置文件已写入", File.Exists(iniPath), iniPath);
                if (File.Exists(iniPath))
                {
                    Log("ini: " + File.ReadAllText(iniPath).Replace("\r\n", " | ").Replace("\n", " | "));
                }
                AppSettings reloaded = AppSettings.Load();
                Check("重新读取配置一致",
                    reloaded.DurationSeconds == 900 && Math.Abs(reloaded.Opacity - 0.8) < 0.001
                    && Math.Abs(reloaded.Left - 123.5) < 0.001 && Math.Abs(reloaded.Top - 67.25) < 0.001
                    && reloaded.Topmost && reloaded.Sound,
                    "duration=" + reloaded.DurationSeconds + " opacity=" + reloaded.Opacity + " left=" + reloaded.Left);
                SetOpacity(0.0);
                Check("0% 能保存并读回", Math.Abs(AppSettings.Load().Opacity) < 0.001);
                SetOpacity(1.0);

                Log(string.Format("=== done: {0} passed, {1} failed ===", _selfTestPassed, _selfTestFailed));

                if (args != null && args.Length >= 3 && string.Equals(args[2], "hold", StringComparison.OrdinalIgnoreCase))
                {
                    await HoldUntilStopFile(outDir);
                }
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                Log("EXCEPTION: " + ex);
                Application.Current.Shutdown(2);
            }
        }

        private static async Task HoldUntilStopFile(string outDir)
        {
            string stopFile = Path.Combine(outDir, "stop.txt");
            for (int i = 0; i < 300 && !File.Exists(stopFile); i++) await Task.Delay(100);
        }

        private void PressKey(UIElement target, Key key)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), 0, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            target.RaiseEvent(args);
        }

        private void CaptureSubPopup(FrameworkElement mainPopupElement, string outDir, string name)
        {
            PresentationSource main = PresentationSource.FromVisual(mainPopupElement);
            PresentationSource window = PresentationSource.FromVisual(this);
            foreach (PresentationSource source in PresentationSource.CurrentSources)
            {
                if (ReferenceEquals(source, main) || ReferenceEquals(source, window)) continue;
                Visual root = source.RootVisual;
                Rect bounds = VisualTreeHelper.GetDescendantBounds(root);
                if (bounds.IsEmpty) continue;

                SaveVisual(root, new Size(bounds.Right + 2, bounds.Bottom + 2), Path.Combine(outDir, name));
                Log(string.Format("captured {0}  ({1:0.#} x {2:0.#})", name, bounds.Right + 2, bounds.Bottom + 2));
                return;
            }
            Log("sub popup not found: " + name);
        }

        private void Check(string name, bool ok, string detail = null)
        {
            if (ok) _selfTestPassed++;
            else _selfTestFailed++;
            Log((ok ? "PASS " : "FAIL ") + name + (detail != null ? "  [" + detail + "]" : ""));
        }

        private void Log(string message)
        {
            try { File.AppendAllText(_selfTestLog, message + Environment.NewLine, Encoding.UTF8); }
            catch (Exception) { }
        }

        private void Capture(string outDir, string name)
        {
            UpdateLayout();
            SaveVisual(this, new Size(ActualWidth, ActualHeight), Path.Combine(outDir, name));
            Log(string.Format("captured {0}  ({1:0.#} x {2:0.#})", name, ActualWidth, ActualHeight));
        }

        /// <summary>把窗口画在彩色棋盘格上再截图：能一眼看出哪些部分透出了底色。</summary>
        private void CaptureOverCheckerboard(string outDir, string name)
        {
            UpdateLayout();
            int width = (int)Math.Ceiling(ActualWidth);
            int height = (int)Math.Ceiling(ActualHeight);
            if (width <= 0 || height <= 0) return;

            var window = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            window.Render(this);

            var canvas = new DrawingVisual();
            using (DrawingContext dc = canvas.RenderOpen())
            {
                Brush light = MakeBrush("#FF3FA796");
                Brush dark = MakeBrush("#FF2C7F72");
                for (int y = 0; y < height; y += 20)
                {
                    for (int x = 0; x < width; x += 20)
                    {
                        dc.DrawRectangle(((x / 20 + y / 20) % 2 == 0) ? light : dark, null, new Rect(x, y, 20, 20));
                    }
                }
                dc.DrawImage(window, new Rect(0, 0, width, height));
            }

            SaveVisual(canvas, new Size(width, height), Path.Combine(outDir, name));
            Log(string.Format("captured {0}  ({1} x {2})", name, width, height));
        }

        private void CapturePopup(FrameworkElement element, string outDir, string name)
        {
            PresentationSource source = PresentationSource.FromVisual(element);
            if (source == null) { Log("popup not connected: " + name); return; }

            Visual root = source.RootVisual;
            Rect bounds = VisualTreeHelper.GetDescendantBounds(root);
            if (bounds.IsEmpty) { Log("popup empty: " + name); return; }

            SaveVisual(root, new Size(bounds.Right + 2, bounds.Bottom + 2), Path.Combine(outDir, name));
            Log(string.Format("captured {0}  ({1:0.#} x {2:0.#})", name, bounds.Right + 2, bounds.Bottom + 2));
        }

        private static void SaveVisual(Visual visual, Size size, string path)
        {
            int width = (int)Math.Ceiling(size.Width);
            int height = (int)Math.Ceiling(size.Height);
            if (width <= 0 || height <= 0) return;

            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (FileStream stream = File.Create(path))
            {
                encoder.Save(stream);
            }
        }

        private Button FindPreset(string content)
        {
            UniformGrid grid = Find<UniformGrid>("PresetGrid");
            foreach (object child in grid.Children)
            {
                var button = child as Button;
                if (button != null && string.Equals(button.Content as string, content, StringComparison.Ordinal)) return button;
            }
            return null;
        }

        private static MenuItem FindMenuItem(ItemsControl parent, string header)
        {
            foreach (object item in parent.Items)
            {
                var menuItem = item as MenuItem;
                if (menuItem != null && string.Equals(menuItem.Header as string, header, StringComparison.Ordinal)) return menuItem;
            }
            return null;
        }

        private static string DescribeWave(byte[] wav)
        {
            if (wav == null || wav.Length < 44) return "bad: too short";
            if (wav[0] != 'R' || wav[1] != 'I' || wav[2] != 'F' || wav[3] != 'F') return "bad: no RIFF";
            if (wav[8] != 'W' || wav[9] != 'A' || wav[10] != 'V' || wav[11] != 'E') return "bad: no WAVE";

            int samples = (wav.Length - 44) / 2;
            double sum = 0.0;
            double peak = 0.0;
            for (int i = 0; i < samples; i++)
            {
                short v = (short)(wav[44 + i * 2] | (wav[45 + i * 2] << 8));
                double f = v / 32768.0;
                sum += f * f;
                if (Math.Abs(f) > peak) peak = Math.Abs(f);
            }
            double rms = Math.Sqrt(sum / Math.Max(1, samples));
            string text = string.Format("bytes={0} samples={1} rms={2:0.000} peak={3:0.000}", wav.Length, samples, rms, peak);
            return rms > 0.01 && peak <= 1.0 ? "ok: " + text : "bad: " + text;
        }

        private static int GetWindowStyle(IntPtr hwnd)
        {
            return IntPtr.Size == 8
                ? (int)GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64()
                : GetWindowLong32(hwnd, GWL_EXSTYLE);
        }

        private static void BringToTop(IntPtr hwnd)
        {
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        /// <summary>按 Z 序判断 above 是否排在 below 之前（更靠前）。</summary>
        private static bool IsAbove(IntPtr above, IntPtr below)
        {
            IntPtr hwnd = GetTopWindow(GetDesktopWindow());
            int guard = 0;
            while (hwnd != IntPtr.Zero && guard++ < 2000)
            {
                if (hwnd == above) return true;
                if (hwnd == below) return false;
                hwnd = GetWindow(hwnd, GW_HWNDNEXT);
            }
            return false;
        }
    }
}
#endif
