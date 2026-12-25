using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace CountdownTop
{
    internal enum CountdownState
    {
        Ready,
        Running,
        Paused,
        Finished
    }

    /// <summary>置顶倒计时主窗口：界面来自内嵌的 MainWindow.xaml，逻辑全部在这里。</summary>
    public sealed partial class MainWindow : Window
    {
        private const string XamlResourceName = "MainWindow.xaml";
        private const int MaxAlarmCycles = 30;

        private static readonly double[] ScaleLevels = { 0.75, 1.0, 1.25, 1.5, 2.0 };
        private static readonly double[] OpacityLevels = { 1.0, 0.9, 0.8, 0.7, 0.6, 0.4, 0.3, 0.2, 0.1, 0.0 };

        private readonly AppSettings _settings;
        private readonly ChimePlayer _chime = new ChimePlayer();

        private readonly Grid _root;
        private readonly Border _rootBorder;
        private readonly Grid _titleBar;
        private readonly Grid _mainPanel;
        private readonly Grid _setPanel;
        private readonly Grid _progressBar;
        private readonly StackPanel _buttonRow;
        private readonly TextBlock _timeText;
        private readonly TextBlock _statusText;
        private readonly TextBlock _setHint;
        private readonly Border _progFill;
        private readonly ColumnDefinition _progLeft;
        private readonly ColumnDefinition _progRight;
        private readonly Button _btnStart;
        private readonly Button _btnReset;
        private readonly Button _btnSet;
        private readonly Button _btnMini;
        private readonly Button _btnPin;
        private readonly Button _btnMinimize;
        private readonly Button _btnClose;
        private readonly Button _btnSetOk;
        private readonly Button _btnSetCancel;

        private readonly DispatcherTimer _tickTimer;
        private readonly DispatcherTimer _alarmTimer;
        private readonly DispatcherTimer _flashTimer;
        private readonly DispatcherTimer _topmostTimer;

        private readonly Color _bgNormalColor;
        private readonly Color _bgAlarmColor;
        private readonly Color _borderColor;
        private readonly DropShadowEffect _shadow;
        private readonly double _shadowOpacity;
        private readonly Brush _accent;
        private readonly Brush _textSecondary;
        private readonly Brush _textPrimary;
        private readonly Brush _alarmBrush;

        private readonly List<MenuItem> _menuOpacityItems = new List<MenuItem>();
        private readonly List<MenuItem> _menuScaleItems = new List<MenuItem>();

        private TextBox _hourBox;
        private TextBox _minBox;
        private TextBox _secBox;
        private MenuItem _menuStart;
        private MenuItem _menuPin;
        private MenuItem _menuMini;
        private MenuItem _menuSound;

        private CountdownState _state = CountdownState.Ready;
        private int _totalSeconds;
        private TimeSpan _remaining;
        private DateTime _endTimeUtc;
        private int _shownSeconds = -1;
        private int _alarmCycles;
        private bool _flashOn;
        private bool _setPanelOpen;
        private bool _wasRunningBeforeSet;
        private bool _wasMiniBeforeSet;
        private bool _positionApplied;
        private bool _skipScreenClamp = false; // 只在自检版里赋值
        private double _lastLeft;
        private double _lastTop;

        public MainWindow()
        {
            _settings = AppSettings.Load();
            _totalSeconds = _settings.DurationSeconds;
            _remaining = TimeSpan.FromSeconds(_totalSeconds);

            // 无边框、可透明、按内容自适应大小
            Title = "倒计时";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ShowInTaskbar = true;
            Topmost = _settings.Topmost;
            // 窗口本身始终不透明：「不透明度」只作用于面板背景，时间数字和文字保持清晰

            _root = LoadRootVisual();
            Content = _root;

            _rootBorder = Find<Border>("RootBorder");
            _titleBar = Find<Grid>("TitleBar");
            _mainPanel = Find<Grid>("MainPanel");
            _setPanel = Find<Grid>("SetPanel");
            _progressBar = Find<Grid>("ProgressBar");
            _buttonRow = Find<StackPanel>("ButtonRow");
            _timeText = Find<TextBlock>("TimeText");
            _statusText = Find<TextBlock>("StatusText");
            _setHint = Find<TextBlock>("SetHint");
            _progFill = Find<Border>("ProgFill");
            Grid progressGrid = Find<Grid>("ProgressGrid");
            _progLeft = progressGrid.ColumnDefinitions[0];
            _progRight = progressGrid.ColumnDefinitions[1];
            _btnStart = Find<Button>("BtnStart");
            _btnReset = Find<Button>("BtnReset");
            _btnSet = Find<Button>("BtnSet");
            _btnMini = Find<Button>("BtnMini");
            _btnPin = Find<Button>("BtnPin");
            _btnMinimize = Find<Button>("BtnMinimize");
            _btnClose = Find<Button>("BtnClose");
            _btnSetOk = Find<Button>("BtnSetOk");
            _btnSetCancel = Find<Button>("BtnSetCancel");

            _bgNormalColor = ((SolidColorBrush)_rootBorder.Background).Color;
            _bgAlarmColor = (Color)ColorConverter.ConvertFromString("#F2C62828");
            _borderColor = ((SolidColorBrush)_rootBorder.BorderBrush).Color;
            _shadow = _rootBorder.Effect as DropShadowEffect;
            _shadowOpacity = _shadow != null ? _shadow.Opacity : 0.0;
            _accent = MakeBrush("#FF38BDF8");
            _textSecondary = MakeBrush("#FF9AA4B2");
            _textPrimary = MakeBrush("#FFFFFFFF");
            _alarmBrush = MakeBrush("#FFFF5252");

            BuildSteppers();
            BuildPresets();
            BuildContextMenu();

            _tickTimer = NewTimer(250, OnTick);
            _alarmTimer = NewTimer(1600, OnAlarmTick);
            _flashTimer = NewTimer(500, OnFlashTick);
            _topmostTimer = NewTimer(2000, OnTopmostTick);

            _btnStart.Click += delegate { ToggleStartPause(); };
            _btnReset.Click += delegate { if (!_setPanelOpen) Reset(); };
            _btnSet.Click += delegate { OpenSetPanel(); };
            _btnMini.Click += delegate { ToggleMini(); };
            _btnPin.Click += delegate { SetTopmost(!_settings.Topmost); };
            _btnMinimize.Click += delegate { WindowState = WindowState.Minimized; };
            _btnClose.Click += delegate { Close(); };
            _btnSetOk.Click += delegate { ApplySet(); };
            _btnSetCancel.Click += delegate { CancelSet(); };

            _rootBorder.MouseLeftButtonDown += OnRootMouseLeftButtonDown;
            PreviewKeyDown += OnPreviewKeyDown;
            PreviewMouseWheel += OnPreviewMouseWheel;
            Loaded += OnLoaded;
            SizeChanged += OnWindowSizeChanged;
            LocationChanged += OnLocationChanged;
            Closing += OnClosing;

            ApplyScale();
            ApplyMini();
            ApplyTopmost();
            UpdateUi();

            // 显示前先排一次版，这样第一帧就落在正确位置，不会先闪在左上角
            _root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _root.Arrange(new Rect(new Point(0, 0), _root.DesiredSize));
            _root.UpdateLayout();

            if (double.IsNaN(_settings.Left) || double.IsNaN(_settings.Top))
            {
                Rect work = SystemParameters.WorkArea;
                Left = work.Right - _root.DesiredSize.Width - 40;
                Top = work.Top + 40;
            }
            else
            {
                Left = _settings.Left;
                Top = _settings.Top;
            }
            _lastLeft = Left;
            _lastTop = Top;
        }

        // ------------------------------------------------------------------
        // 界面加载
        // ------------------------------------------------------------------

        private static Grid LoadRootVisual()
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream(XamlResourceName))
            {
                if (stream == null) throw new InvalidOperationException("未找到界面资源：" + XamlResourceName);
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var root = XamlReader.Parse(reader.ReadToEnd()) as Grid;
                    if (root == null) throw new InvalidOperationException("界面资源格式不正确：" + XamlResourceName);
                    return root;
                }
            }
        }

        private T Find<T>(string name) where T : class
        {
            T element = _root.FindName(name) as T;
            if (element == null) throw new InvalidOperationException("界面元素缺失：" + name);
            return element;
        }

        private static Brush MakeBrush(string color)
        {
            return MakeBrush((Color)ColorConverter.ConvertFromString(color));
        }

        private static Brush MakeBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>只缩放颜色的透明度通道，色相和饱和度保持不变。</summary>
        private static Color ScaleAlpha(Color color, double factor)
        {
            if (factor < 0.0) factor = 0.0;
            if (factor > 1.0) factor = 1.0;
            return Color.FromArgb((byte)Math.Round(color.A * factor), color.R, color.G, color.B);
        }

        private static DispatcherTimer NewTimer(int milliseconds, EventHandler handler)
        {
            var timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
            timer.Tick += handler;
            return timer;
        }

        // ------------------------------------------------------------------
        // 计时
        // ------------------------------------------------------------------

        private void ToggleStartPause()
        {
            if (_setPanelOpen) return;
            switch (_state)
            {
                case CountdownState.Running:
                    Pause();
                    break;
                case CountdownState.Finished:
                    Reset(); // 结束状态下点的是「停止提醒」
                    break;
                default:
                    Start();
                    break;
            }
        }

        private void Start()
        {
            if (_state == CountdownState.Finished) Reset();
            if (_state != CountdownState.Ready && _state != CountdownState.Paused) return;
            if (_remaining <= TimeSpan.Zero) _remaining = TimeSpan.FromSeconds(_totalSeconds);

            // 以「结束时刻」为准计算剩余时间，系统休眠或界面卡顿都不会让倒计时走慢
            _endTimeUtc = DateTime.UtcNow + _remaining;
            _state = CountdownState.Running;
            _tickTimer.Start();
            UpdateUi();
        }

        private void Pause()
        {
            if (_state != CountdownState.Running) return;
            TimeSpan left = _endTimeUtc - DateTime.UtcNow;
            _remaining = left > TimeSpan.Zero ? left : TimeSpan.Zero;
            _tickTimer.Stop();
            _state = CountdownState.Paused;
            UpdateUi();
        }

        private void Reset()
        {
            StopAlarm();
            _tickTimer.Stop();
            _remaining = TimeSpan.FromSeconds(_totalSeconds);
            _state = CountdownState.Ready;
            UpdateUi();
        }

        private void SetDuration(int seconds)
        {
            StopAlarm();
            _tickTimer.Stop();
            _totalSeconds = seconds;
            _settings.DurationSeconds = seconds;
            _remaining = TimeSpan.FromSeconds(seconds);
            _state = CountdownState.Ready;
            UpdateUi();
        }

        private void OnTick(object sender, EventArgs e)
        {
            TimeSpan left = _endTimeUtc - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                Finish();
                return;
            }
            _remaining = left;
            UpdateTimeDisplay(false);
        }

        private void UpdateUi()
        {
            switch (_state)
            {
                case CountdownState.Ready:
                    _btnStart.Content = "开始";
                    _statusText.Text = "按空格或点击「开始」 · 右键打开菜单";
                    _statusText.Foreground = _textSecondary;
                    break;
                case CountdownState.Running:
                    _btnStart.Content = "暂停";
                    _statusText.Text = string.Format("预计 {0} 结束 · 共 {1}",
                        DescribeEndTime(_endTimeUtc.ToLocalTime()), FormatTime(_totalSeconds));
                    _statusText.Foreground = _textSecondary;
                    break;
                case CountdownState.Paused:
                    _btnStart.Content = "继续";
                    _statusText.Text = "已暂停 · 按空格继续";
                    _statusText.Foreground = _textSecondary;
                    break;
                case CountdownState.Finished:
                    _btnStart.Content = "停止提醒";
                    _statusText.Text = "时间到！点击「停止提醒」结束";
                    _statusText.Foreground = _textPrimary;
                    break;
            }
            ApplyBackground();
            UpdateTimeDisplay(true);
            RefreshMenu();
        }

        private void UpdateTimeDisplay(bool force)
        {
            int seconds = _state == CountdownState.Finished ? 0 : (int)Math.Ceiling(_remaining.TotalSeconds);
            if (seconds < 0) seconds = 0;
            if (force || seconds != _shownSeconds)
            {
                _shownSeconds = seconds;
                _timeText.Text = FormatTime(seconds);
            }

            double fraction = _totalSeconds > 0 ? _remaining.TotalSeconds / _totalSeconds : 0.0;
            if (fraction < 0.0) fraction = 0.0;
            if (fraction > 1.0) fraction = 1.0;
            _progLeft.Width = new GridLength(fraction, GridUnitType.Star);
            _progRight.Width = new GridLength(1.0 - fraction, GridUnitType.Star);
        }

        private static string FormatTime(int totalSeconds)
        {
            int hours = totalSeconds / 3600;
            int minutes = (totalSeconds % 3600) / 60;
            int seconds = totalSeconds % 60;
            return hours.ToString("D2") + ":" + minutes.ToString("D2") + ":" + seconds.ToString("D2");
        }

        private static string DescribeEndTime(DateTime local)
        {
            DateTime today = DateTime.Now.Date;
            if (local.Date == today) return local.ToString("HH:mm:ss");
            if (local.Date == today.AddDays(1)) return "明天 " + local.ToString("HH:mm:ss");
            return local.ToString("MM-dd HH:mm:ss");
        }

        // ------------------------------------------------------------------
        // 到点提醒
        // ------------------------------------------------------------------

        private void Finish()
        {
            _tickTimer.Stop();
            _remaining = TimeSpan.Zero;
            _state = CountdownState.Finished;
            _alarmCycles = 0;
            _flashOn = true;
            _alarmTimer.Start();
            _flashTimer.Start();
            UpdateUi();
            PlayAlarmCycle();

            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            try { Activate(); } catch (Exception) { }
            NativeMethods.FlashTaskbar(new WindowInteropHelper(this).Handle);
        }

        private void OnAlarmTick(object sender, EventArgs e)
        {
            if (_state == CountdownState.Finished) PlayAlarmCycle();
        }

        private void OnFlashTick(object sender, EventArgs e)
        {
            if (_state != CountdownState.Finished) return;
            _flashOn = !_flashOn;
            ApplyBackground();
        }

        private void PlayAlarmCycle()
        {
            if (_settings.Sound) _chime.Play();
            _alarmCycles++;
            if (_alarmCycles >= MaxAlarmCycles)
            {
                // 响够一阵后自动安静下来，但保持红色提示直到用户确认
                _alarmTimer.Stop();
                _flashTimer.Stop();
                _flashOn = true;
                ApplyBackground();
            }
        }

        private void StopAlarm()
        {
            _alarmTimer.Stop();
            _flashTimer.Stop();
            _chime.Stop();
            _flashOn = false;
        }

        /// <summary>按当前状态和「背景不透明度」刷新面板底色；面板里的数字和文字不跟着变透明。</summary>
        private void ApplyBackground()
        {
            bool alarm = _state == CountdownState.Finished && _flashOn;
            double opacity = _settings.Opacity;

            _rootBorder.Background = MakeBrush(ScaleAlpha(alarm ? _bgAlarmColor : _bgNormalColor, opacity));
            _rootBorder.BorderBrush = MakeBrush(ScaleAlpha(_borderColor, opacity));
            if (_shadow != null) _shadow.Opacity = _shadowOpacity * opacity;
            _progFill.Background = alarm ? _alarmBrush : _accent;
        }

        // ------------------------------------------------------------------
        // 设置时长
        // ------------------------------------------------------------------

        private void BuildSteppers()
        {
            StackPanel row = Find<StackPanel>("StepperRow");
            _hourBox = AddStepper(row, "时", 99);
            _minBox = AddStepper(row, "分", 59);
            _secBox = AddStepper(row, "秒", 59);
        }

        private TextBox AddStepper(StackPanel row, string label, int max)
        {
            var column = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(10, 0, 10, 0)
            };
            var up = new Button { Style = (Style)_root.FindResource("StepButton"), Content = "▲" };
            var box = new TextBox { Style = (Style)_root.FindResource("StepBox"), Text = "00", MaxLength = 2 };
            var down = new Button { Style = (Style)_root.FindResource("StepButton"), Content = "▼" };
            var caption = new TextBlock
            {
                Text = label,
                Foreground = _textSecondary,
                FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei"),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0)
            };

            up.Click += delegate { Step(box, 1, max); };
            down.Click += delegate { Step(box, -1, max); };

            box.PreviewTextInput += delegate(object sender, TextCompositionEventArgs e)
            {
                e.Handled = !IsDigits(e.Text);
            };
            box.TextChanged += delegate
            {
                string clean = KeepDigits(box.Text);
                if (clean.Length != box.Text.Length)
                {
                    box.Text = clean;
                    box.CaretIndex = clean.Length;
                }
            };
            box.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Up) { Step(box, 1, max); e.Handled = true; }
                else if (e.Key == Key.Down) { Step(box, -1, max); e.Handled = true; }
                else if (e.Key == Key.Enter) { ApplySet(); e.Handled = true; }
            };
            box.MouseWheel += delegate(object sender, MouseWheelEventArgs e)
            {
                Step(box, e.Delta > 0 ? 1 : -1, max);
                e.Handled = true;
            };
            box.LostFocus += delegate { box.Text = ParseBox(box, max).ToString("D2"); };
            DataObject.AddPastingHandler(box, delegate(object sender, DataObjectPastingEventArgs e)
            {
                bool digits = false;
                try { digits = IsDigits(e.DataObject.GetData(DataFormats.Text) as string); }
                catch (Exception) { }
                if (!digits) e.CancelCommand();
            });

            column.Children.Add(up);
            column.Children.Add(box);
            column.Children.Add(down);
            column.Children.Add(caption);
            row.Children.Add(column);
            return box;
        }

        private void BuildPresets()
        {
            UniformGrid grid = Find<UniformGrid>("PresetGrid");
            AddPreset(grid, "1 分钟", 60);
            AddPreset(grid, "5 分钟", 300);
            AddPreset(grid, "10 分钟", 600);
            AddPreset(grid, "25 分钟", 1500);
            AddPreset(grid, "45 分钟", 2700);
            AddPreset(grid, "1 小时", 3600);
        }

        private void AddPreset(UniformGrid grid, string text, int seconds)
        {
            var button = new Button { Style = (Style)_root.FindResource("ChipButton"), Content = text };
            button.Click += delegate
            {
                SetDuration(seconds);
                _wasRunningBeforeSet = false;
                CloseSetPanel(false);
                Start();
                SaveSettings();
            };
            grid.Children.Add(button);
        }

        private void OpenSetPanel()
        {
            if (_setPanelOpen) return;
            if (_state == CountdownState.Finished) Reset();

            // 打开设置时先暂停，取消时自动恢复
            _wasRunningBeforeSet = (_state == CountdownState.Running);
            if (_wasRunningBeforeSet) Pause();
            _wasMiniBeforeSet = _settings.Mini;
            if (_settings.Mini)
            {
                _settings.Mini = false;
                ApplyMini();
            }

            _hourBox.Text = (_totalSeconds / 3600).ToString("D2");
            _minBox.Text = ((_totalSeconds % 3600) / 60).ToString("D2");
            _secBox.Text = (_totalSeconds % 60).ToString("D2");
            _setHint.Text = "点击预设会立即开始倒计时";
            _setHint.Foreground = _textSecondary;

            _setPanelOpen = true;
            _mainPanel.Visibility = Visibility.Collapsed;
            _setPanel.Visibility = Visibility.Visible;
            _minBox.Focus();
            _minBox.SelectAll();
        }

        private void CloseSetPanel(bool resume)
        {
            _setPanelOpen = false;
            _setPanel.Visibility = Visibility.Collapsed;
            _mainPanel.Visibility = Visibility.Visible;

            if (_wasMiniBeforeSet)
            {
                _settings.Mini = true;
                ApplyMini();
            }
            if (resume && _wasRunningBeforeSet) Start();
            UpdateUi();
        }

        private void CancelSet()
        {
            CloseSetPanel(true);
        }

        private void ApplySet()
        {
            int hours = ParseBox(_hourBox, 99);
            int minutes = ParseBox(_minBox, 59);
            int seconds = ParseBox(_secBox, 59);
            int total = hours * 3600 + minutes * 60 + seconds;

            if (total <= 0)
            {
                _setHint.Text = "请设置大于 0 的时长";
                _setHint.Foreground = _alarmBrush;
                return;
            }

            SetDuration(total);
            _wasRunningBeforeSet = false;
            CloseSetPanel(false);
            SaveSettings();
        }

        private static void Step(TextBox box, int delta, int max)
        {
            int value = ParseBox(box, max) + delta;
            if (value < 0) value = max;
            if (value > max) value = 0;
            box.Text = value.ToString("D2");
        }

        private static int ParseBox(TextBox box, int max)
        {
            int value;
            if (!int.TryParse(box.Text, out value)) value = 0;
            if (value < 0) value = 0;
            if (value > max) value = max;
            return value;
        }

        private static bool IsDigits(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text)
            {
                if (c < '0' || c > '9') return false;
            }
            return true;
        }

        private static string KeepDigits(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c >= '0' && c <= '9') sb.Append(c);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // 显示选项
        // ------------------------------------------------------------------

        private void ToggleMini()
        {
            if (_setPanelOpen) CancelSet();
            _settings.Mini = !_settings.Mini;
            ApplyMini();
            SaveSettings();
        }

        private void ApplyMini()
        {
            bool mini = _settings.Mini;
            Visibility shown = mini ? Visibility.Collapsed : Visibility.Visible;

            _titleBar.Visibility = shown;
            _progressBar.Visibility = shown;
            _statusText.Visibility = shown;
            _buttonRow.Visibility = shown;

            _timeText.FontSize = mini ? 46 : 62;
            _timeText.Margin = mini ? new Thickness(0) : new Thickness(0, 0, 0, 8);
            _mainPanel.Margin = mini ? new Thickness(22, 8, 22, 10) : new Thickness(22, 0, 22, 18);
            _btnMini.Foreground = mini ? _accent : _textSecondary;

            RefreshMenu();
        }

        private void SetTopmost(bool value)
        {
            _settings.Topmost = value;
            ApplyTopmost();
            SaveSettings();
        }

        private void ApplyTopmost()
        {
            Topmost = _settings.Topmost;
            _btnPin.Foreground = _settings.Topmost ? _accent : _textSecondary;
            if (_settings.Topmost) _topmostTimer.Start();
            else _topmostTimer.Stop();
            RefreshMenu();
        }

        private void SetOpacity(double value)
        {
            _settings.Opacity = value;
            ApplyBackground();
            RefreshMenu();
            SaveSettings();
        }

        private void SetScale(double value)
        {
            _settings.Scale = value;
            ApplyScale();
            SaveSettings();
        }

        private void ApplyScale()
        {
            double scale = _settings.Scale;
            _root.LayoutTransform = Math.Abs(scale - 1.0) < 0.001 ? null : new ScaleTransform(scale, scale);
            RefreshMenu();
        }

        private void SaveSettings()
        {
            _settings.Left = _lastLeft;
            _settings.Top = _lastTop;
            _settings.Save();
        }

        // ------------------------------------------------------------------
        // 右键菜单
        // ------------------------------------------------------------------

        private void BuildContextMenu()
        {
            var menu = new ContextMenu { Style = (Style)_root.FindResource("DarkContextMenu") };

            _menuStart = AddMenuItem(menu, "开始", "空格", delegate { ToggleStartPause(); });
            AddMenuItem(menu, "重置", "R", delegate { if (!_setPanelOpen) Reset(); });
            AddMenuItem(menu, "设置时间…", "T", delegate { OpenSetPanel(); });
            AddSeparator(menu);

            _menuPin = AddCheckItem(menu, "置顶显示", delegate { SetTopmost(_menuPin.IsChecked); });
            _menuMini = AddCheckItem(menu, "迷你模式", delegate
            {
                _settings.Mini = _menuMini.IsChecked;
                ApplyMini();
                SaveSettings();
            });
            _menuSound = AddCheckItem(menu, "声音提醒", delegate
            {
                _settings.Sound = _menuSound.IsChecked;
                SaveSettings();
            });

            MenuItem opacityMenu = AddMenuItem(menu, "背景不透明度", null, null);
            foreach (double level in OpacityLevels)
            {
                MenuItem item = AddCheckItem(opacityMenu, ((int)Math.Round(level * 100)).ToString() + "%",
                    delegate { SetOpacity(level); });
                item.Tag = level;
                _menuOpacityItems.Add(item);
            }

            MenuItem sizeMenu = AddMenuItem(menu, "显示大小", null, null);
            foreach (double level in ScaleLevels)
            {
                MenuItem item = AddCheckItem(sizeMenu, ((int)Math.Round(level * 100)).ToString() + "%",
                    delegate { SetScale(level); });
                item.Tag = level;
                _menuScaleItems.Add(item);
            }

            AddSeparator(menu);
            AddMenuItem(menu, "退出", null, delegate { Close(); });

            menu.Opened += delegate { RefreshMenu(); };
            _root.ContextMenu = menu;
            RefreshMenu();
        }

        private MenuItem AddMenuItem(ItemsControl parent, string header, string gesture, RoutedEventHandler click)
        {
            var item = new MenuItem
            {
                Header = header,
                Style = (Style)_root.FindResource("DarkMenuItem")
            };
            if (gesture != null) item.InputGestureText = gesture;
            if (click != null) item.Click += click;
            parent.Items.Add(item);
            return item;
        }

        private MenuItem AddCheckItem(ItemsControl parent, string header, RoutedEventHandler click)
        {
            MenuItem item = AddMenuItem(parent, header, null, click);
            item.IsCheckable = true;
            return item;
        }

        private void AddSeparator(ItemsControl parent)
        {
            var separator = new Separator { Style = (Style)_root.FindResource("DarkSeparator") };
            parent.Items.Add(separator);
        }

        private void RefreshMenu()
        {
            if (_menuStart == null) return;

            switch (_state)
            {
                case CountdownState.Running: _menuStart.Header = "暂停"; break;
                case CountdownState.Paused: _menuStart.Header = "继续"; break;
                case CountdownState.Finished: _menuStart.Header = "停止提醒"; break;
                default: _menuStart.Header = "开始"; break;
            }

            _menuPin.IsChecked = _settings.Topmost;
            _menuMini.IsChecked = _settings.Mini;
            _menuSound.IsChecked = _settings.Sound;

            foreach (MenuItem item in _menuOpacityItems)
            {
                item.IsChecked = Math.Abs((double)item.Tag - _settings.Opacity) < 0.001;
            }
            foreach (MenuItem item in _menuScaleItems)
            {
                item.IsChecked = Math.Abs((double)item.Tag - _settings.Scale) < 0.001;
            }
        }

        // ------------------------------------------------------------------
        // 窗口事件
        // ------------------------------------------------------------------

        private void OnRootMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (IsInteractive(e.OriginalSource as DependencyObject)) return;

            if (e.ClickCount == 2)
            {
                ToggleMini();
                e.Handled = true;
                return;
            }

            try
            {
                Activate();
                DragMove();
            }
            catch (Exception) { }
            e.Handled = true;
        }

        private static bool IsInteractive(DependencyObject source)
        {
            while (source != null)
            {
                if (source is ButtonBase || source is TextBox) return true;
                source = source is Visual
                    ? VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }
            return false;
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool typing = e.OriginalSource is TextBox;
            switch (e.Key)
            {
                case Key.Space:
                    if (!typing) { ToggleStartPause(); e.Handled = true; }
                    break;
                case Key.R:
                    if (!typing && !_setPanelOpen) { Reset(); e.Handled = true; }
                    break;
                case Key.T:
                    if (!typing) { OpenSetPanel(); e.Handled = true; }
                    break;
                case Key.M:
                    if (!typing) { ToggleMini(); e.Handled = true; }
                    break;
                case Key.Escape:
                    if (_setPanelOpen) { CancelSet(); e.Handled = true; }
                    else if (_state == CountdownState.Finished) { Reset(); e.Handled = true; }
                    break;
                case Key.F4:
                    if (Keyboard.Modifiers == ModifierKeys.Alt) { Close(); e.Handled = true; }
                    break;
            }
        }

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.OriginalSource is TextBox) return;

            int index = 0;
            double best = double.MaxValue;
            for (int i = 0; i < ScaleLevels.Length; i++)
            {
                double diff = Math.Abs(ScaleLevels[i] - _settings.Scale);
                if (diff < best) { best = diff; index = i; }
            }

            index += e.Delta > 0 ? 1 : -1;
            if (index < 0) index = 0;
            if (index >= ScaleLevels.Length) index = ScaleLevels.Length - 1;

            SetScale(ScaleLevels[index]);
            e.Handled = true;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _positionApplied = true;
            ClampIntoScreen();
        }

        private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_positionApplied) ClampIntoScreen();
        }

        private void OnLocationChanged(object sender, EventArgs e)
        {
            if (_positionApplied && WindowState == WindowState.Normal
                && !double.IsNaN(Left) && !double.IsNaN(Top))
            {
                _lastLeft = Left;
                _lastTop = Top;
            }
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            _tickTimer.Stop();
            _alarmTimer.Stop();
            _flashTimer.Stop();
            _topmostTimer.Stop();
            _chime.Stop();
            SaveSettings();
        }

        private void OnTopmostTick(object sender, EventArgs e)
        {
            if (!_settings.Topmost || WindowState != WindowState.Normal) return;
            if (Mouse.LeftButton == MouseButtonState.Pressed) return;
            NativeMethods.EnsureTopmost(new WindowInteropHelper(this).Handle);
        }

        /// <summary>窗口尺寸变化后（展开设置、切换大小等）保证它仍然留在屏幕内。</summary>
        private void ClampIntoScreen()
        {
            if (_skipScreenClamp || double.IsNaN(Left) || double.IsNaN(Top)) return;

            double left = SystemParameters.VirtualScreenLeft;
            double top = SystemParameters.VirtualScreenTop;
            double right = left + SystemParameters.VirtualScreenWidth;
            double bottom = top + SystemParameters.VirtualScreenHeight;

            double x = Left;
            double y = Top;
            if (x + ActualWidth > right) x = right - ActualWidth;
            if (x < left) x = left;
            if (y + ActualHeight > bottom) y = bottom - ActualHeight;
            if (y < top) y = top;

            if (Math.Abs(x - Left) > 0.5) Left = x;
            if (Math.Abs(y - Top) > 0.5) Top = y;
        }
    }
}
