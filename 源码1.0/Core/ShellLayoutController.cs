using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Toolbox.Core
{
    public enum ShellWindowMode
    {
        Compact = 0,
        Workspace = 1
    }

    public enum ShellDockSide
    {
        Right = 0,
        Left = 1
    }

    /// <summary>
    /// 7.0 Native Floating Companion &amp; Leftward Drawer Layout Controller:
    /// - Launches directly at right-docked 360 DIP Compact width with a UNIFIED balanced height shared
    ///   across BOTH AI Home (Compact) and Tool Workspace so switching NEVER changes window height or Top!
    /// - Eliminates Win32 DWM frame-by-frame SetWindowPos resize flicker by performing a single atomic
    ///   right-anchored SetWindowPos (with SWP_NOCOPYBITS + theme-matched CompositionTarget background)
    ///   while keeping the right AI dock &amp; icon rail pixel-locked, letting GPU-composited animations
    ///   reveal the left tool workspace smoothly at full refresh rate.
    /// - Handles multi-monitor negative coordinates, taskbar on any edge, 100%/125%/150% DPI scaling,
    ///   constrained screen fallback, display/taskbar changes, and Windows 11 native DWM rounded corners.
    /// - Completely independent of SettingsStore.SidebarCollapsed.
    /// </summary>
    public sealed class ShellLayoutController
    {
        public const double DefaultCompactWidth = 360.0;
        public const double StandardCompactWidth = 380.0;
        public const double WideCompactWidth = 580.0;
        public const double CompactWideThreshold = 480.0;
        public const double MinCompactWidth = 320.0;
        public const double MaxCompactWidth = 760.0;
        public const double MinCompactHeight = 460.0;

        public const double DefaultWorkspaceWidth = 1380.0;
        public const double MinWorkspaceWidth = 930.0;
        public const double MinWorkspaceHeight = 620.0;

        public const double DefaultRightMargin = 16.0;
        public const double DefaultLeftMargin = 16.0;
        public const double DefaultOuterMargin = 16.0;
        public const double MinOuterMargin = 4.0;
        public const int ExpandSlideDurationMs = 230;
        public const int CollapseSlideDurationMs = 210;
        public const int CompactResizeSlideDurationMs = 185;
        public const int DockSideGlideDurationMs = 340;
        public const int TransitionDurationMs = ExpandSlideDurationMs;

        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int WM_ERASEBKGND = 0x0014;
        private const int WM_GETMINMAXINFO = 0x0024;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private const int WM_SETTINGCHANGE = 0x001A;
        private const int WM_DPICHANGED = 0x02E0;
        private const int SPI_SETWORKAREA = 0x002F;

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_NOOWNERZORDER = 0x0200;

        private const uint GW_HWNDPREV = 3;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private static readonly IntPtr HWND_TOP = IntPtr.Zero;

        private const int DWMWA_CLOAK = 13;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWCP_DONOTROUND = 1;
        private const int DWMWCP_ROUND = 2;
        private const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

        private const int LOGPIXELSX = 88;
        private const int LOGPIXELSY = 90;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref uint attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();

        private sealed class MonitorDescriptor
        {
            public IntPtr Handle;
            public RECT WorkPx;
            public RECT MonitorPx;
            public string DeviceName;
            public bool IsPrimary;
        }

        private readonly Window _window;
        private readonly SettingsStore _settings;
        private readonly DispatcherTimer _saveDebounce;
        private readonly DispatcherTimer _cloakSafetyTimer;

        private ShellWindowMode _mode = ShellWindowMode.Compact;
        private ShellDockSide _dockSide = ShellDockSide.Right;
        private bool _isTransitioning;
        private bool _isDockSideTransitionActive;
        private bool _isApplyingBounds;
        private bool _isCloaked;
        private bool _isStageCloaked;
        private int _transitionSeq;
        private EventHandler _pendingRenderCallback;

        // Reusable fixed-size transparent animation stage (sliding drawer + zero-flicker DWM cloak handoff)
        private Window _animStage;
        private Grid _stageRoot;
        private Grid _stageContentClipHost;
        private RectangleGeometry _stageOuterClipGeo;
        private Border _stageOpaqueBackdrop;
        private Image _stageDrawerImage;
        private TranslateTransform _stageDrawerTranslate;
        private Border _stageSeamShadow;
        private TranslateTransform _stageSeamTranslate;
        private Image _stageRightWsImage;
        private TranslateTransform _stageRightWsTranslate;
        private Image _stageRightCompactImage;
        private TranslateTransform _stageRightCompactTranslate;
        private Border _stageRimOverlay;
        private TranslateTransform _stageRimTranslate;
        private bool _dwmRoundedSupported = true;
        private bool _usesNativeDwmBorder;

        private double _compactWidth = DefaultCompactWidth;
        private double _compactHeight = 0.0; // Unified height across Compact & Workspace (0 = auto unified ~660-760 DIP)
        private double _lastWorkspaceWidth = DefaultWorkspaceWidth;
        private double _lastWorkspaceHeight = 0.0; // Unified height synced with _compactHeight
        private double _targetWidth = DefaultCompactWidth;
        private double _targetHeight = 760.0;
        private string _lastMonitorDevice = "";
        private Rect _initialPlacedRect = Rect.Empty;
        private bool _initialPlaced;
        private bool _hookAttached;
        private bool _isDarkTheme = true;
        private bool _lastTransitionAnimated;
        private bool _lastDockSideSwitchAnimated;
        private HwndSource _hwndSource;

        public event Action<ShellWindowMode> ModeChanged;
        public event Action<ShellWindowMode> TransitionCompleted;
        public event Action<double> CompactWidthChanged;
        public event Action<ShellDockSide> DockSideChanged;
        public event Action<ShellDockSide> DockSideTransitionCompleted;

        /// <summary>
        /// Optional provider returning the current total width (in DIP) of the docked AI panel + icon rail
        /// in Workspace mode so the fixed-size sliding drawer splits cleanly at the card seam even when
        /// the user has widened or dragged the AI dock independently of CompactWidth.
        /// Works for both Right-docked (default) and Left-docked (mirrored) modes.
        /// </summary>
        public Func<double> WorkspaceRightDockTotalWidthProvider { get; set; }

        public ShellWindowMode Mode { get { return _mode; } }
        public ShellDockSide DockSide { get { return _dockSide; } }
        public bool IsMirrored { get { return _dockSide == ShellDockSide.Left; } }
        public bool IsCompact { get { return _mode == ShellWindowMode.Compact; } }
        public bool IsWorkspace { get { return _mode == ShellWindowMode.Workspace; } }
        public bool IsCompactWide { get { return (_mode == ShellWindowMode.Compact ? GetCurrentWidth() : _compactWidth) >= CompactWideThreshold; } }
        public bool IsTransitioning { get { return _isTransitioning; } }
        public bool IsApplyingBounds { get { return _isApplyingBounds; } }
        public bool UsesNativeDwmBorder { get { return _usesNativeDwmBorder; } }
        public bool LastTransitionAnimated { get { return _lastTransitionAnimated; } }
        public bool LastDockSideSwitchAnimated { get { return _lastDockSideSwitchAnimated; } }
        public double TargetWidth { get { return _targetWidth > 1.0 ? _targetWidth : GetCurrentWidth(); } }
        public double TargetHeight { get { return _targetHeight > 1.0 ? _targetHeight : GetCurrentHeight(); } }

        public static ShellDockSide ParseDockSide(string value)
        {
            return string.Equals(
                SettingsStore.NormalizeLayoutDockSide(value),
                SettingsStore.DockSideLeft,
                StringComparison.OrdinalIgnoreCase)
                ? ShellDockSide.Left
                : ShellDockSide.Right;
        }

        public static string FormatDockSide(ShellDockSide side)
        {
            return side == ShellDockSide.Left ? SettingsStore.DockSideLeft : SettingsStore.DockSideRight;
        }

        public double CompactWidth
        {
            get { return _compactWidth; }
            set { _compactWidth = Clamp(value, MinCompactWidth, MaxCompactWidth); }
        }

        public double CompactHeight
        {
            get { return _compactHeight; }
            set
            {
                double h = value > 0 ? Clamp(value, 540.0, 960.0) : 0.0;
                _compactHeight = h;
                _lastWorkspaceHeight = h;
            }
        }

        public double LastWorkspaceWidth
        {
            get { return _lastWorkspaceWidth; }
            set { _lastWorkspaceWidth = value > 0 ? value : DefaultWorkspaceWidth; }
        }

        public double LastWorkspaceHeight
        {
            get { return _lastWorkspaceHeight; }
            set
            {
                double h = value > 0 ? value : 0.0;
                _lastWorkspaceHeight = h;
                _compactHeight = h > 0 ? Clamp(h, 540.0, 960.0) : 0.0;
            }
        }

        /// <summary>
        /// Optional synthetic work-area override for deterministic multi-monitor / negative-coord / constrained-screen tests.
        /// </summary>
        public Rect? DebugWorkAreaOverride { get; set; }

        public ShellLayoutController(Window window, SettingsStore settings)
        {
            if (window == null) throw new ArgumentNullException("window");
            _window = window;
            _settings = settings;

            if (_settings != null)
            {
                _compactWidth = _settings.CompactWidth > 0 ? Clamp(_settings.CompactWidth, MinCompactWidth, MaxCompactWidth) : DefaultCompactWidth;
                // Unify saved height across Compact & Workspace so old configs never reintroduce a vertical height jump
                double savedCompactH = _settings.CompactHeight > 0 ? Clamp(_settings.CompactHeight, 540.0, 960.0) : 0.0;
                double savedWsH = _settings.LastWorkspaceHeight > 0 ? Clamp(_settings.LastWorkspaceHeight, 540.0, 960.0) : 0.0;
                double unifiedH = 0.0;
                if (savedWsH > 0.0 && savedCompactH > 0.0)
                    unifiedH = Math.Max(savedCompactH, savedWsH);
                else if (savedWsH > 0.0)
                    unifiedH = savedWsH;
                else if (savedCompactH > 0.0)
                    unifiedH = savedCompactH;

                _compactHeight = unifiedH;
                _lastWorkspaceHeight = unifiedH;

                // Upgrade legacy 1240 default smoothly to 1380 so left tool workspace + right AI dock both breathe cleanly
                double savedWsW = _settings.LastWorkspaceWidth;
                _lastWorkspaceWidth = savedWsW > 0 ? (Math.Abs(savedWsW - 1240.0) < 1.0 ? DefaultWorkspaceWidth : savedWsW) : DefaultWorkspaceWidth;
                _lastMonitorDevice = _settings.LastMonitorDeviceName ?? "";
                _dockSide = _settings.GetShellDockSide();
            }

            _saveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
            _saveDebounce.Tick += delegate
            {
                _saveDebounce.Stop();
                PersistWindowLayout(false);
            };

            _cloakSafetyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(950) };
            _cloakSafetyTimer.Tick += delegate
            {
                _cloakSafetyTimer.Stop();
                bool wasTransitioning = _isTransitioning || _isCloaked;
                bool wasDockSide = _isDockSideTransitionActive;
                ForceRestoreFromCloak();
                if (wasTransitioning)
                {
                    if (wasDockSide)
                        RaiseDockSideTransitionCompleted(_dockSide);
                    else
                        RaiseTransitionCompleted(_mode);
                }
            };

            _window.SourceInitialized += OnWindowSourceInitialized;
            _window.SizeChanged += OnWindowSizeChanged;
            _window.LocationChanged += OnWindowLocationChanged;
            _window.StateChanged += OnWindowStateChanged;
            _window.Closed += OnWindowClosed;
        }

        /// <summary>
        /// Computes and applies exact right-docked balanced floating Compact dimensions BEFORE Window.Show()
        /// so 930/1240/full-screen height NEVER flashes on the first rendered frame.
        /// </summary>
        public void InitializeCompactBeforeShow()
        {
            _mode = ShellWindowMode.Compact;
            Rect workArea = ResolveStartupWorkArea();

            double minW, maxW, minH;
            Rect target = ComputeCompactBounds(workArea, _compactWidth, _compactHeight, _dockSide, out minW, out maxW, out minH);

            _isApplyingBounds = true;
            try
            {
                _window.WindowStartupLocation = WindowStartupLocation.Manual;
                _window.WindowState = WindowState.Normal;
                _window.MinWidth = minW;
                _window.MaxWidth = maxW;
                _window.MinHeight = minH;
                _window.MaxHeight = double.PositiveInfinity;
                _window.Width = target.Width;
                _window.Height = target.Height;
                _window.Left = target.Left;
                _window.Top = target.Top;
                _targetWidth = target.Width;
                _targetHeight = target.Height;
                _initialPlacedRect = target;
                _initialPlaced = true;
            }
            finally
            {
                _isApplyingBounds = false;
            }
        }

        private void OnWindowSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(_window).Handle;
            if (hwnd == IntPtr.Zero) return;

            if (!_hookAttached)
            {
                _hwndSource = HwndSource.FromHwnd(hwnd);
                if (_hwndSource != null)
                {
                    _hwndSource.AddHook(WndProc);
                    _hookAttached = true;
                }
            }

            ApplyDwmWindowChrome(_isDarkTheme);

            if (_initialPlaced && _mode == ShellWindowMode.Compact && !DebugWorkAreaOverride.HasValue)
            {
                bool untouched = Math.Abs(_window.Left - _initialPlacedRect.Left) < 2.0
                    && Math.Abs(_window.Top - _initialPlacedRect.Top) < 2.0
                    && Math.Abs(_window.Width - _initialPlacedRect.Width) < 2.0;
                if (untouched)
                {
                    Rect exactWork = GetCurrentMonitorWorkArea();
                    double minW, maxW, minH;
                    Rect exactTarget = ComputeCompactBounds(exactWork, _compactWidth, _compactHeight, _dockSide, out minW, out maxW, out minH);
                    if (Math.Abs(exactTarget.Left - _window.Left) > 1.5
                        || Math.Abs(exactTarget.Top - _window.Top) > 1.5
                        || Math.Abs(exactTarget.Width - _window.Width) > 1.5
                        || Math.Abs(exactTarget.Height - _window.Height) > 1.5)
                    {
                        _isApplyingBounds = true;
                        try
                        {
                            _window.MinWidth = minW;
                            _window.MaxWidth = maxW;
                            _window.MinHeight = minH;
                            _targetWidth = exactTarget.Width;
                            _targetHeight = exactTarget.Height;
                            ApplyAtomicWindowRect(exactTarget, true);
                            _initialPlacedRect = exactTarget;
                        }
                        finally
                        {
                            _isApplyingBounds = false;
                        }
                    }
                }
            }
        }

        public void ApplyDwmWindowChrome(bool isDark)
        {
            _isDarkTheme = isDark;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(_window).Handle;
                if (hwnd == IntPtr.Zero) return;

                int darkVal = isDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));

                bool isMaximized = (_window.WindowState == WindowState.Maximized);
                int cornerPref = isMaximized ? DWMWCP_DONOTROUND : DWMWCP_ROUND;
                int hrCorner = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));
                if (!isMaximized)
                    _dwmRoundedSupported = (hrCorner == 0);

                if (isMaximized)
                {
                    uint noBorder = DWMWA_COLOR_NONE;
                    DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(uint));
                }
                else
                {
                    // Use Win11's native hardware-antialiased rounded 1px border (Win32 COLORREF 0x00BBGGRR)
                    // so corners curve seamlessly without any sheared-off square WPF border!
                    Color rimColor = ResolveWindowRimColor(isDark);
                    uint colorRef = (uint)(rimColor.R | (rimColor.G << 8) | (rimColor.B << 16));
                    int hrBorder = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(uint));
                    _usesNativeDwmBorder = (hrBorder == 0 && _dwmRoundedSupported);
                }

                // Sync WindowFrameRoot border: 0 on Win11 (native DWM border) & Maximized; 1 on Win10 Normal fallback
                Border frameRoot = _window.FindName("WindowFrameRoot") as Border;
                if (frameRoot != null)
                {
                    frameRoot.BorderThickness = (isMaximized || _usesNativeDwmBorder)
                        ? new Thickness(0)
                        : new Thickness(1);
                }

                // Keep HwndTarget composition background matched to AppBg so atomic resizes never flash white/black
                if (_hwndSource != null && _hwndSource.CompositionTarget != null)
                {
                    Color bgColor = isDark ? Color.FromRgb(0x20, 0x20, 0x22) : Color.FromRgb(0xF5, 0xF6, 0xF8);
                    SolidColorBrush appBg = _window.Background as SolidColorBrush;
                    if (appBg != null)
                        bgColor = appBg.Color;
                    _hwndSource.CompositionTarget.BackgroundColor = bgColor;
                }
            }
            catch
            {
            }
        }

        public void ToggleDockSide(bool animate = true)
        {
            ShellDockSide next = (_dockSide == ShellDockSide.Left) ? ShellDockSide.Right : ShellDockSide.Left;
            SetDockSide(next, animate);
        }

        /// <summary>
        /// Switches between Right-docked (default) and Left-docked (mirrored) layout.
        /// - In Compact narrow AI mode: glides smoothly across the screen work area between right and left
        ///   edges using a DWM-cloaked fixed-size stage (SWP_NOSIZE GPU moves + synchronized internal layout morph).
        /// - In Expanded Workspace mode: keeps outer window bounds steady and triggers DockSideChanged so
        ///   the shell executes GPU-composited directional mirror choreography via UiMotion.
        /// </summary>
        public void SetDockSide(ShellDockSide targetSide, bool animate = true)
        {
            if (_dockSide == targetSide && !_isTransitioning)
                return;

            // If a prior animation/cloak is still in flight (e.g. rapid toggle clicks), settle it cleanly first
            if (_isTransitioning || _isCloaked)
                ForceRestoreFromCloak();

            bool reduced = UiMotion.IsReducedMotion || (_settings != null && _settings.ShouldReduceMotion());

            if (_mode == ShellWindowMode.Workspace)
            {
                _dockSide = targetSide;
                _lastDockSideSwitchAnimated = animate && !reduced && _window.IsVisible;
                PersistDockSide(targetSide);
                RaiseDockSideChanged(targetSide);
                RaiseDockSideTransitionCompleted(targetSide);
                return;
            }

            // Compact narrow AI-only mode: glide between work-area Left and Right edges
            Rect workArea = GetCurrentMonitorWorkArea();
            double curW = GetCurrentWidth();
            double curH = GetCurrentHeight();
            double curLeft = SafeDouble(_window.Left, 0.0);
            double curTop = SafeDouble(_window.Top, workArea.Top + ComputeAdaptiveMargin(workArea));

            double minW, maxW, minH;
            Rect compactBase = ComputeCompactBounds(workArea, curW, curH, targetSide, out minW, out maxW, out minH);
            double margin = ComputeAdaptiveMargin(workArea);
            double targetW = Clamp(curW, minW, maxW);
            double availH = Math.Max(minH, workArea.Height - 2.0 * margin);
            double targetH = Clamp(curH, minH, availH);
            double minTop = workArea.Top + margin;
            double maxTop = Math.Max(minTop, workArea.Bottom - margin - targetH);
            double targetTop = Math.Round(Clamp(curTop, minTop, maxTop));
            double targetLeft = compactBase.Left;

            Rect target = new Rect(Math.Round(targetLeft), targetTop, Math.Round(targetW), Math.Round(targetH));
            _targetWidth = target.Width;
            _targetHeight = target.Height;

            IntPtr hwnd = new WindowInteropHelper(_window).Handle;
            bool canAnimate = animate
                && !reduced
                && hwnd != IntPtr.Zero
                && _window.IsVisible
                && _window.ShowInTaskbar
                && !DebugWorkAreaOverride.HasValue
                && _window.WindowState == WindowState.Normal;
            _lastDockSideSwitchAnimated = canAnimate;

            if (!canAnimate)
            {
                _dockSide = targetSide;
                _isApplyingBounds = true;
                try
                {
                    _window.MinWidth = minW;
                    _window.MaxWidth = maxW;
                    _window.MinHeight = minH;
                    RaiseDockSideChanged(targetSide);
                    ApplyAtomicWindowRect(target, false);
                    if (_window.IsVisible)
                        _window.UpdateLayout();
                }
                finally
                {
                    _isApplyingBounds = false;
                }
                ApplyDwmWindowChrome(_isDarkTheme);
                PersistDockSide(targetSide);
                RaiseDockSideTransitionCompleted(targetSide);
                return;
            }

            double sx, sy;
            GetDpiScale(out sx, out sy);
            RECT curPx;
            if (!GetWindowRect(hwnd, out curPx))
            {
                curPx.Left = (int)Math.Round(curLeft * sx);
                curPx.Top = (int)Math.Round(curTop * sy);
                curPx.Right = curPx.Left + Math.Max(1, (int)Math.Round(curW * sx));
                curPx.Bottom = curPx.Top + Math.Max(1, (int)Math.Round(curH * sy));
            }

            int targetPxW = Math.Abs(target.Width - curW) <= 1.5
                ? Math.Max(1, curPx.Right - curPx.Left)
                : Math.Max(1, (int)Math.Round(target.Width * sx));
            int targetPxH = Math.Abs(target.Height - curH) <= 1.5
                ? Math.Max(1, curPx.Bottom - curPx.Top)
                : Math.Max(1, (int)Math.Round(target.Height * sy));
            int targetPxL = (int)Math.Round(target.Left * sx);
            int targetPxT = Math.Abs(target.Top - curTop) <= 1.5
                ? curPx.Top
                : (int)Math.Round(target.Top * sy);

            RECT targetPx = new RECT
            {
                Left = targetPxL,
                Top = targetPxT,
                Right = targetPxL + targetPxW,
                Bottom = targetPxT + targetPxH
            };

            BitmapSource beforeBmp = CaptureFullWindowSnapshot(curPx, sx, sy);
            _dockSide = targetSide;

            if (beforeBmp == null)
            {
                _isApplyingBounds = true;
                try
                {
                    _window.MinWidth = minW;
                    _window.MaxWidth = maxW;
                    _window.MinHeight = minH;
                    RaiseDockSideChanged(targetSide);
                    ApplyExactPhysicalRect(hwnd, targetPx);
                    if (_window.IsVisible)
                        _window.UpdateLayout();
                }
                finally
                {
                    _isApplyingBounds = false;
                }
                ApplyDwmWindowChrome(_isDarkTheme);
                PersistDockSide(targetSide);
                RaiseDockSideTransitionCompleted(targetSide);
                return;
            }

            Action applyMirroredCompactCloaked = delegate
            {
                _window.MinWidth = minW;
                _window.MaxWidth = maxW;
                _window.MinHeight = minH;
                RaiseDockSideChanged(targetSide);
                ApplyExactPhysicalRect(hwnd, targetPx);
                if (_window.IsVisible)
                    _window.UpdateLayout();
            };

            ExecuteCompactDockSideGlideTransition(
                hwnd,
                targetSide,
                beforeBmp,
                curPx,
                targetPx,
                sx,
                sy,
                applyMirroredCompactCloaked);
        }

        public void EnterWorkspaceMode(bool animate)
        {
            if (_mode == ShellWindowMode.Workspace && !_isTransitioning)
                return;

            bool alreadyCloaked = _isCloaked;
            CancelPendingRenderCallback();

            double curW = GetCurrentWidth();
            double curH = GetCurrentHeight();
            double curLeft = SafeDouble(_window.Left, 0.0);
            double curTop = SafeDouble(_window.Top, 0.0);

            if (_mode == ShellWindowMode.Compact && !_isTransitioning && _window.WindowState == WindowState.Normal)
            {
                if (curW >= MinCompactWidth - 1.0 && curW <= MaxCompactWidth + 1.0)
                    _compactWidth = Clamp(curW, MinCompactWidth, MaxCompactWidth);
                if (curH >= MinCompactHeight - 1.0)
                {
                    _compactHeight = Clamp(curH, 540.0, 960.0);
                    _lastWorkspaceHeight = curH;
                }
            }

            bool isLeft = (_dockSide == ShellDockSide.Left);
            double anchorEdge = isLeft ? curLeft : (curLeft + curW);
            Rect workArea = GetCurrentMonitorWorkArea();

            // Preserve the EXACT current height & Top across Compact -> Workspace (zero vertical stretch!)
            double minWsW, minWsH;
            Rect target = ComputeWorkspaceBounds(
                workArea,
                anchorEdge,
                _dockSide,
                _lastWorkspaceWidth,
                curH,
                curTop,
                curH,
                out minWsW,
                out minWsH);

            bool reduced = UiMotion.IsReducedMotion || (_settings != null && _settings.ShouldReduceMotion());
            _lastTransitionAnimated = animate && !reduced && _window.IsVisible && _window.WindowState == WindowState.Normal;
            _targetWidth = target.Width;
            _targetHeight = target.Height;

            IntPtr hwnd = new WindowInteropHelper(_window).Handle;
            bool needResize = Math.Abs(target.Width - curW) > 1.5
                || Math.Abs(target.Left - curLeft) > 1.5
                || Math.Abs(target.Height - curH) > 1.5
                || Math.Abs(target.Top - curTop) > 1.5;

            bool useCloakBridge = hwnd != IntPtr.Zero
                && _window.IsVisible
                && _window.ShowInTaskbar
                && !DebugWorkAreaOverride.HasValue
                && _window.WindowState == WindowState.Normal
                && (needResize || alreadyCloaked);

            bool modeChanged = _mode != ShellWindowMode.Workspace;

            if (!useCloakBridge)
            {
                ForceRestoreFromCloak();
                _mode = ShellWindowMode.Workspace;
                _isApplyingBounds = true;
                try
                {
                    _window.MaxWidth = double.PositiveInfinity;
                    _window.MaxHeight = double.PositiveInfinity;
                    _window.MinWidth = minWsW;
                    _window.MinHeight = minWsH;

                    if (modeChanged)
                        RaiseModeChanged(_mode);

                    ApplyAtomicWindowRect(target, false);
                    if (_window.IsVisible)
                        _window.UpdateLayout();
                }
                finally
                {
                    _isApplyingBounds = false;
                }
                ApplyDwmWindowChrome(_isDarkTheme);
                RaiseTransitionCompleted(ShellWindowMode.Workspace);
                return;
            }

            double sx, sy;
            GetDpiScale(out sx, out sy);
            RECT curPx;
            if (!GetWindowRect(hwnd, out curPx))
            {
                curPx.Left = (int)Math.Round(curLeft * sx);
                curPx.Top = (int)Math.Round(curTop * sy);
                curPx.Right = curPx.Left + Math.Max(1, (int)Math.Round(curW * sx));
                curPx.Bottom = curPx.Top + Math.Max(1, (int)Math.Round(curH * sy));
            }

            // Lock exact physical docked edge & Top/Height to eliminate even 1px fractional DPI drift
            int targetPxW = Math.Max(1, (int)Math.Round(target.Width * sx));
            int targetPxH = Math.Abs(target.Height - curH) <= 1.5
                ? Math.Max(1, curPx.Bottom - curPx.Top)
                : Math.Max(1, (int)Math.Round(target.Height * sy));
            int targetPxL = isLeft
                ? (Math.Abs(target.Left - anchorEdge) <= 1.5 ? curPx.Left : (int)Math.Round(target.Left * sx))
                : (Math.Abs((target.Left + target.Width) - anchorEdge) <= 1.5 ? (curPx.Right - targetPxW) : (int)Math.Round(target.Left * sx));
            int targetPxT = Math.Abs(target.Top - curTop) <= 1.5
                ? curPx.Top
                : (int)Math.Round(target.Top * sy);

            RECT targetPx = new RECT
            {
                Left = targetPxL,
                Top = targetPxT,
                Right = targetPxL + targetPxW,
                Bottom = targetPxT + targetPxH
            };

            // Capture freeze-frame of current Compact window BEFORE changing _mode or visual tree
            BitmapSource compactBmp = null;
            if (!alreadyCloaked)
                compactBmp = CaptureFullWindowSnapshot(curPx, sx, sy);

            _mode = ShellWindowMode.Workspace;

            Action applyWorkspaceCloaked = delegate
            {
                _window.MaxWidth = double.PositiveInfinity;
                _window.MaxHeight = double.PositiveInfinity;
                _window.MinWidth = minWsW;
                _window.MinHeight = minWsH;

                if (modeChanged)
                    RaiseModeChanged(ShellWindowMode.Workspace);

                ApplyExactPhysicalRect(hwnd, targetPx);
                if (_window.IsVisible)
                    _window.UpdateLayout();
            };

            int curPxH = Math.Max(1, curPx.Bottom - curPx.Top);
            int targetPxH2 = Math.Max(1, targetPx.Bottom - targetPx.Top);
            bool canSlideAnchored = _lastTransitionAnimated
                && !alreadyCloaked
                && compactBmp != null
                && Math.Abs(curPx.Top - targetPx.Top) <= 2
                && Math.Abs(curPxH - targetPxH2) <= 2
                && (isLeft
                    ? (Math.Abs(curPx.Left - targetPx.Left) <= 2 && targetPx.Right > curPx.Right + 8)
                    : (Math.Abs(curPx.Right - targetPx.Right) <= 2 && targetPx.Left < curPx.Left - 8));

            if (canSlideAnchored)
            {
                ExecuteExpandSlideTransition(
                    hwnd,
                    compactBmp,
                    curPx,
                    targetPx,
                    isLeft,
                    sx,
                    sy,
                    applyWorkspaceCloaked);
            }
            else
            {
                ExecuteCloakedSwapFallback(
                    hwnd,
                    ShellWindowMode.Workspace,
                    alreadyCloaked,
                    compactBmp,
                    curPx,
                    false,
                    sx,
                    sy,
                    applyWorkspaceCloaked,
                    null);
            }
        }

        public void EnterCompactMode(bool animate)
        {
            if (_mode == ShellWindowMode.Compact && !_isTransitioning)
                return;

            bool alreadyCloaked = _isCloaked;
            CancelPendingRenderCallback();

            Rect workArea = GetCurrentMonitorWorkArea();
            bool wasMaximized = _window.WindowState == WindowState.Maximized;
            bool isLeft = (_dockSide == ShellDockSide.Left);

            double curW = GetCurrentWidth();
            double curH = GetCurrentHeight();
            double curLeft = SafeDouble(_window.Left, isLeft ? (workArea.Left + DefaultLeftMargin) : (workArea.Right - curW - DefaultRightMargin));
            double curTop = SafeDouble(_window.Top, workArea.Top + DefaultOuterMargin);

            if (wasMaximized)
            {
                Rect restore = _window.RestoreBounds;
                if (!restore.IsEmpty && restore.Width >= 320 && restore.Height >= 320)
                {
                    _lastWorkspaceWidth = restore.Width;
                    _lastWorkspaceHeight = restore.Height;
                    _compactHeight = Clamp(restore.Height, 540.0, 960.0);
                }
            }
            else if (_mode == ShellWindowMode.Workspace && !_isTransitioning && _window.WindowState == WindowState.Normal)
            {
                if (curW >= 420) _lastWorkspaceWidth = curW;
                if (curH >= 320)
                {
                    _lastWorkspaceHeight = curH;
                    _compactHeight = Clamp(curH, 540.0, 960.0);
                }
            }

            double minCompactW, maxCompactW, minCompactH;
            double desiredCompactH = wasMaximized ? _compactHeight : curH;
            Rect compactBase = ComputeCompactBounds(workArea, _compactWidth, desiredCompactH, _dockSide, out minCompactW, out maxCompactW, out minCompactH);

            double margin = ComputeAdaptiveMargin(workArea);
            double availH = Math.Max(260.0, workArea.Height - 2.0 * margin);
            double anchorEdge = isLeft
                ? (wasMaximized ? (workArea.Left + margin) : curLeft)
                : (wasMaximized ? (workArea.Right - margin) : (curLeft + curW));
            double targetW = compactBase.Width;
            // Preserve the EXACT current height & Top when retracting from Normal Workspace (zero vertical jump!)
            double targetH = wasMaximized ? compactBase.Height : Clamp(curH, minCompactH, availH);

            double targetLeft = isLeft ? anchorEdge : (anchorEdge - targetW);
            double minLeft = workArea.Left + margin;
            double maxLeft = workArea.Right - margin - targetW;
            if (maxLeft < minLeft)
                targetLeft = workArea.Left + Math.Max(0.0, (workArea.Width - targetW) * 0.5);
            else
                targetLeft = Clamp(targetLeft, minLeft, maxLeft);

            double targetTop = compactBase.Top;
            if (!wasMaximized && curH > 10.0)
            {
                double minTop = workArea.Top + margin;
                double maxTop = Math.Max(minTop, workArea.Bottom - margin - targetH);
                if (Math.Abs(targetH - curH) <= 1.5)
                    targetTop = Math.Round(Clamp(curTop, minTop, maxTop));
                else
                    targetTop = Math.Round(Clamp(curTop + (curH - targetH) * 0.5, minTop, maxTop));
            }

            Rect target = new Rect(Math.Round(targetLeft), Math.Round(targetTop), Math.Round(targetW), Math.Round(targetH));

            bool reduced = UiMotion.IsReducedMotion || (_settings != null && _settings.ShouldReduceMotion());
            _lastTransitionAnimated = animate && !reduced && _window.IsVisible;
            _targetWidth = target.Width;
            _targetHeight = target.Height;

            IntPtr hwnd = new WindowInteropHelper(_window).Handle;
            bool needResize = wasMaximized
                || Math.Abs(target.Width - curW) > 1.5
                || Math.Abs(target.Left - curLeft) > 1.5
                || Math.Abs(target.Height - curH) > 1.5
                || Math.Abs(target.Top - curTop) > 1.5;

            bool useCloakBridge = hwnd != IntPtr.Zero
                && _window.IsVisible
                && _window.ShowInTaskbar
                && _window.WindowState != WindowState.Minimized
                && !DebugWorkAreaOverride.HasValue
                && (needResize || alreadyCloaked);

            bool modeChanged = _mode != ShellWindowMode.Compact;

            if (!useCloakBridge)
            {
                ForceRestoreFromCloak();
                _mode = ShellWindowMode.Compact;
                _isApplyingBounds = true;
                try
                {
                    _window.MinWidth = minCompactW;
                    _window.MinHeight = minCompactH;
                    _window.MaxWidth = double.PositiveInfinity;
                    _window.MaxHeight = double.PositiveInfinity;

                    if (wasMaximized)
                        _window.WindowState = WindowState.Normal;

                    if (modeChanged)
                        RaiseModeChanged(_mode);

                    ApplyAtomicWindowRect(target, false);

                    _window.MinWidth = minCompactW;
                    _window.MaxWidth = maxCompactW;
                    _window.MinHeight = minCompactH;
                    _window.MaxHeight = double.PositiveInfinity;

                    if (_window.IsVisible)
                        _window.UpdateLayout();
                }
                finally
                {
                    _isApplyingBounds = false;
                }

                ApplyDwmWindowChrome(_isDarkTheme);
                PersistWindowLayout(false);
                RaiseTransitionCompleted(ShellWindowMode.Compact);
                return;
            }

            double sx, sy;
            GetDpiScale(out sx, out sy);
            RECT curPx;
            if (!GetWindowRect(hwnd, out curPx))
            {
                curPx.Left = (int)Math.Round(curLeft * sx);
                curPx.Top = (int)Math.Round(curTop * sy);
                curPx.Right = curPx.Left + Math.Max(1, (int)Math.Round(curW * sx));
                curPx.Bottom = curPx.Top + Math.Max(1, (int)Math.Round(curH * sy));
            }

            int targetPxW = Math.Max(1, (int)Math.Round(target.Width * sx));
            int targetPxH = (!wasMaximized && Math.Abs(target.Height - curH) <= 1.5)
                ? Math.Max(1, curPx.Bottom - curPx.Top)
                : Math.Max(1, (int)Math.Round(target.Height * sy));
            int targetPxL = isLeft
                ? ((!wasMaximized && Math.Abs(target.Left - anchorEdge) <= 1.5) ? curPx.Left : (int)Math.Round(target.Left * sx))
                : ((!wasMaximized && Math.Abs((target.Left + target.Width) - anchorEdge) <= 1.5) ? (curPx.Right - targetPxW) : (int)Math.Round(target.Left * sx));
            int targetPxT = (!wasMaximized && Math.Abs(target.Top - curTop) <= 1.5)
                ? curPx.Top
                : (int)Math.Round(target.Top * sy);

            RECT targetPx = new RECT
            {
                Left = targetPxL,
                Top = targetPxT,
                Right = targetPxL + targetPxW,
                Bottom = targetPxT + targetPxH
            };

            // Capture full Workspace snapshot BEFORE cloaking (and BEFORE exiting WindowState.Maximized!)
            BitmapSource wsFullBmp = null;
            if (!alreadyCloaked)
                wsFullBmp = CaptureFullWindowSnapshot(curPx, sx, sy);

            _mode = ShellWindowMode.Compact;

            Action applyCompactCloaked = delegate
            {
                _window.MinWidth = minCompactW;
                _window.MinHeight = minCompactH;
                _window.MaxWidth = double.PositiveInfinity;
                _window.MaxHeight = double.PositiveInfinity;

                if (wasMaximized)
                    _window.WindowState = WindowState.Normal;

                if (modeChanged)
                    RaiseModeChanged(ShellWindowMode.Compact);

                ApplyExactPhysicalRect(hwnd, targetPx);

                _window.MinWidth = minCompactW;
                _window.MaxWidth = maxCompactW;
                _window.MinHeight = minCompactH;
                _window.MaxHeight = double.PositiveInfinity;

                if (_window.IsVisible)
                    _window.UpdateLayout();
            };

            Action postCompactHook = delegate
            {
                PersistWindowLayout(false);
            };

            int curPxH = Math.Max(1, curPx.Bottom - curPx.Top);
            int targetPxH2 = Math.Max(1, targetPx.Bottom - targetPx.Top);
            bool canSlideAnchored = _lastTransitionAnimated
                && !alreadyCloaked
                && !wasMaximized
                && wsFullBmp != null
                && Math.Abs(curPx.Top - targetPx.Top) <= 2
                && Math.Abs(curPxH - targetPxH2) <= 2
                && (isLeft
                    ? (Math.Abs(curPx.Left - targetPx.Left) <= 2 && curPx.Right > targetPx.Right + 8)
                    : (Math.Abs(curPx.Right - targetPx.Right) <= 2 && curPx.Left < targetPx.Left - 8));

            bool canSlideFromMaximized = _lastTransitionAnimated
                && !alreadyCloaked
                && wasMaximized
                && wsFullBmp != null;

            if (canSlideAnchored)
            {
                ExecuteCollapseSlideTransition(
                    hwnd,
                    wsFullBmp,
                    curPx,
                    targetPx,
                    isLeft,
                    sx,
                    sy,
                    applyCompactCloaked,
                    postCompactHook);
            }
            else if (canSlideFromMaximized)
            {
                ExecuteCollapseFromMaximizedTransition(
                    hwnd,
                    wsFullBmp,
                    curPx,
                    targetPx,
                    isLeft,
                    sx,
                    sy,
                    applyCompactCloaked,
                    postCompactHook);
            }
            else
            {
                BitmapSource sliceBmp = (!alreadyCloaked && wsFullBmp != null)
                    ? SliceBitmap(wsFullBmp, curPx, targetPx)
                    : null;
                ExecuteCloakedSwapFallback(
                    hwnd,
                    ShellWindowMode.Compact,
                    alreadyCloaked,
                    sliceBmp,
                    targetPx,
                    wasMaximized,
                    sx,
                    sy,
                    applyCompactCloaked,
                    postCompactHook);
            }
        }

        public void ToggleCompactWideWidth(bool animate = true)
        {
            double target = IsCompactWide ? StandardCompactWidth : WideCompactWidth;
            SetCompactWidth(target, animate);
        }

        public void SetCompactWidth(double targetWidth, bool animate = true)
        {
            Rect workArea = GetCurrentMonitorWorkArea();
            bool isLeft = (_dockSide == ShellDockSide.Left);
            double minW, maxW, minH;
            Rect bounds = ComputeCompactBounds(workArea, targetWidth, _compactHeight, _dockSide, out minW, out maxW, out minH);
            double clampedW = Clamp(targetWidth, minW, maxW);

            if (_mode != ShellWindowMode.Compact)
            {
                _compactWidth = clampedW;
                PersistWindowLayout(false);
                RaiseCompactWidthChanged(_compactWidth);
                return;
            }

            bool alreadyCloaked = _isCloaked;
            CancelPendingRenderCallback();

            double curW = GetCurrentWidth();
            double curH = GetCurrentHeight();
            double curLeft = SafeDouble(_window.Left, bounds.Left);
            double curTop = SafeDouble(_window.Top, bounds.Top);
            double margin = ComputeAdaptiveMargin(workArea);

            double anchorEdge = isLeft ? curLeft : (curLeft + curW);
            double newLeft = isLeft ? anchorEdge : (anchorEdge - clampedW);
            double minLeft = workArea.Left + margin;
            double maxLeft = workArea.Right - margin - clampedW;
            if (maxLeft < minLeft)
                newLeft = workArea.Left + Math.Max(0.0, (workArea.Width - clampedW) * 0.5);
            else
                newLeft = Clamp(newLeft, minLeft, maxLeft);

            Rect target = new Rect(Math.Round(newLeft), Math.Round(curTop), Math.Round(clampedW), Math.Round(curH));
            _compactWidth = target.Width;
            _targetWidth = target.Width;
            _targetHeight = target.Height;

            if (Math.Abs(target.Width - curW) <= 1.5 && Math.Abs(target.Left - curLeft) <= 1.5)
            {
                PersistWindowLayout(false);
                RaiseCompactWidthChanged(_compactWidth);
                return;
            }

            bool reduced = UiMotion.IsReducedMotion || (_settings != null && _settings.ShouldReduceMotion());
            bool canAnimate = animate && !reduced && _window.IsVisible && _window.ShowInTaskbar
                && !DebugWorkAreaOverride.HasValue && _window.WindowState == WindowState.Normal;
            IntPtr hwnd = new WindowInteropHelper(_window).Handle;

            if (!canAnimate || hwnd == IntPtr.Zero || alreadyCloaked)
            {
                ForceRestoreFromCloak();
                _isApplyingBounds = true;
                try
                {
                    _window.MinWidth = minW;
                    _window.MaxWidth = maxW;
                    _window.MinHeight = minH;
                    ApplyAtomicWindowRect(target, false);
                    if (_window.IsVisible)
                        _window.UpdateLayout();
                }
                finally
                {
                    _isApplyingBounds = false;
                }
                ApplyDwmWindowChrome(_isDarkTheme);
                PersistWindowLayout(false);
                RaiseCompactWidthChanged(_compactWidth);
                RaiseTransitionCompleted(ShellWindowMode.Compact);
                return;
            }

            double sx, sy;
            GetDpiScale(out sx, out sy);
            RECT curPx;
            if (!GetWindowRect(hwnd, out curPx))
            {
                curPx.Left = (int)Math.Round(curLeft * sx);
                curPx.Top = (int)Math.Round(curTop * sy);
                curPx.Right = curPx.Left + Math.Max(1, (int)Math.Round(curW * sx));
                curPx.Bottom = curPx.Top + Math.Max(1, (int)Math.Round(curH * sy));
            }

            int targetPxW = Math.Max(1, (int)Math.Round(target.Width * sx));
            int targetPxH = Math.Max(1, curPx.Bottom - curPx.Top);
            int targetPxL = isLeft
                ? (Math.Abs(target.Left - anchorEdge) <= 1.5 ? curPx.Left : (int)Math.Round(target.Left * sx))
                : (Math.Abs((target.Left + target.Width) - anchorEdge) <= 1.5 ? (curPx.Right - targetPxW) : (int)Math.Round(target.Left * sx));
            RECT targetPx = new RECT
            {
                Left = targetPxL,
                Top = curPx.Top,
                Right = targetPxL + targetPxW,
                Bottom = curPx.Top + targetPxH
            };

            BitmapSource beforeBmp = CaptureFullWindowSnapshot(curPx, sx, sy);
            bool anchorLocked = isLeft
                ? (Math.Abs(curPx.Left - targetPx.Left) <= 3)
                : (Math.Abs(curPx.Right - targetPx.Right) <= 3);
            if (beforeBmp == null || !anchorLocked)
            {
                _isApplyingBounds = true;
                try
                {
                    _window.MinWidth = minW;
                    _window.MaxWidth = maxW;
                    _window.MinHeight = minH;
                    ApplyExactPhysicalRect(hwnd, targetPx);
                    if (_window.IsVisible)
                        _window.UpdateLayout();
                }
                finally
                {
                    _isApplyingBounds = false;
                }
                ApplyDwmWindowChrome(_isDarkTheme);
                PersistWindowLayout(false);
                RaiseCompactWidthChanged(_compactWidth);
                RaiseTransitionCompleted(ShellWindowMode.Compact);
                return;
            }

            Action applyCompactResizeCloaked = delegate
            {
                _window.MinWidth = minW;
                _window.MaxWidth = maxW;
                _window.MinHeight = minH;
                ApplyExactPhysicalRect(hwnd, targetPx);
                if (_window.IsVisible)
                    _window.UpdateLayout();
            };

            Action postHook = delegate
            {
                PersistWindowLayout(false);
                RaiseCompactWidthChanged(_compactWidth);
            };

            ExecuteCompactWidthSlideTransition(hwnd, beforeBmp, curPx, targetPx, isLeft, sx, sy, applyCompactResizeCloaked, postHook);
        }

        public void EnsureVisibleInWorkArea()
        {
            if (_isTransitioning || _window.WindowState == WindowState.Minimized)
                return;

            Rect workArea = GetCurrentMonitorWorkArea();
            if (workArea.Width < 100 || workArea.Height < 100)
                return;

            double margin = ComputeAdaptiveMargin(workArea);
            _isApplyingBounds = true;
            try
            {
                if (_window.WindowState == WindowState.Maximized)
                {
                    ApplyDwmWindowChrome(_isDarkTheme);
                    return;
                }

                if (_mode == ShellWindowMode.Compact)
                {
                    double minW, maxW, minH;
                    Rect ideal = ComputeCompactBounds(workArea, _compactWidth, _compactHeight, _dockSide, out minW, out maxW, out minH);
                    _window.MinWidth = minW;
                    _window.MaxWidth = maxW;
                    _window.MinHeight = minH;

                    double w = Clamp(GetCurrentWidth(), minW, maxW);
                    double h = Clamp(GetCurrentHeight(), minH, Math.Max(minH, workArea.Height - 2.0 * margin));
                    double l = SafeDouble(_window.Left, ideal.Left);
                    double t = SafeDouble(_window.Top, ideal.Top);

                    bool outOfBounds = (l < workArea.Left - 2.0)
                        || (l + w > workArea.Right + 2.0)
                        || (t < workArea.Top - 2.0)
                        || (t + h > workArea.Bottom + 2.0);

                    if (outOfBounds)
                    {
                        ApplyAtomicWindowRect(ideal, false);
                    }
                    else
                    {
                        Rect clamped = new Rect(
                            Clamp(l, workArea.Left + margin, Math.Max(workArea.Left + margin, workArea.Right - margin - w)),
                            Clamp(t, workArea.Top + margin, Math.Max(workArea.Top + margin, workArea.Bottom - margin - h)),
                            w,
                            h);
                        if (Math.Abs(clamped.Left - l) > 1.0 || Math.Abs(clamped.Top - t) > 1.0
                            || Math.Abs(clamped.Width - GetCurrentWidth()) > 1.0 || Math.Abs(clamped.Height - GetCurrentHeight()) > 1.0)
                        {
                            ApplyAtomicWindowRect(clamped, false);
                        }
                    }
                }
                else
                {
                    double availW = Math.Max(320.0, workArea.Width - 2.0 * margin);
                    double availH = Math.Max(320.0, workArea.Height - 2.0 * margin);
                    double minWsW = Math.Min(MinWorkspaceWidth, availW);
                    double minWsH = Math.Min(MinWorkspaceHeight, availH);

                    _window.MinWidth = minWsW;
                    _window.MaxWidth = double.PositiveInfinity;
                    _window.MinHeight = minWsH;

                    double w = Clamp(GetCurrentWidth(), minWsW, workArea.Width);
                    double h = Clamp(GetCurrentHeight(), minWsH, workArea.Height);
                    double defaultL = (_dockSide == ShellDockSide.Left) ? (workArea.Left + margin) : (workArea.Right - margin - w);
                    double l = SafeDouble(_window.Left, defaultL);
                    double t = SafeDouble(_window.Top, workArea.Top + margin);

                    double clampedL = Clamp(l, workArea.Left, Math.Max(workArea.Left, workArea.Right - w));
                    double clampedT = Clamp(t, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - h));
                    if (Math.Abs(clampedL - l) > 1.0 || Math.Abs(clampedT - t) > 1.0
                        || Math.Abs(w - GetCurrentWidth()) > 1.0 || Math.Abs(h - GetCurrentHeight()) > 1.0)
                    {
                        ApplyAtomicWindowRect(new Rect(clampedL, clampedT, w, h), false);
                    }
                }
            }
            finally
            {
                _isApplyingBounds = false;
            }
        }

        public static double ComputeAdaptiveMargin(Rect workArea)
        {
            if (workArea.Width < 460.0 || workArea.Height < 500.0)
                return 0.0;
            if (workArea.Width < 720.0 || workArea.Height < 660.0)
                return MinOuterMargin;
            return DefaultOuterMargin;
        }

        /// <summary>
        /// Unified balanced height shared across BOTH AI Home (Compact) and Tool Workspace
        /// so switching between AI and tools never stretches the window vertically.
        /// </summary>
        public static double ComputeDefaultUnifiedHeight(Rect workArea)
        {
            double margin = ComputeAdaptiveMargin(workArea);
            double maxAvail = Math.Max(360.0, workArea.Height - 2.0 * margin);
            double preferred = Math.Round(workArea.Height * 0.76);
            double balanced = Clamp(preferred, 660.0, 760.0);
            return Math.Round(Math.Min(maxAvail, balanced));
        }

        public static double ComputeDefaultCompactHeight(Rect workArea)
        {
            return ComputeDefaultUnifiedHeight(workArea);
        }

        public static double ComputeDefaultWorkspaceHeight(Rect workArea)
        {
            return ComputeDefaultUnifiedHeight(workArea);
        }

        public static Rect ComputeCompactBounds(
            Rect workArea,
            double desiredWidth,
            out double minWidth,
            out double maxWidth,
            out double minHeight)
        {
            return ComputeCompactBounds(workArea, desiredWidth, 0.0, out minWidth, out maxWidth, out minHeight);
        }

        public static double ComputeMaxCompactWidth(Rect workArea)
        {
            double margin = ComputeAdaptiveMargin(workArea);
            double availW = Math.Max(260.0, workArea.Width - 2.0 * margin);
            double minW = Math.Min(MinCompactWidth, availW);
            double ratioCap = Math.Round(workArea.Width * 0.65);
            double cap = Math.Min(MaxCompactWidth, Math.Min(availW, Math.Max(minW, ratioCap)));
            return Math.Max(minW, cap);
        }

        public static Rect ComputeCompactBounds(
            Rect workArea,
            double desiredWidth,
            double desiredHeight,
            out double minWidth,
            out double maxWidth,
            out double minHeight)
        {
            return ComputeCompactBounds(workArea, desiredWidth, desiredHeight, ShellDockSide.Right, out minWidth, out maxWidth, out minHeight);
        }

        public static Rect ComputeCompactBounds(
            Rect workArea,
            double desiredWidth,
            double desiredHeight,
            ShellDockSide dockSide,
            out double minWidth,
            out double maxWidth,
            out double minHeight)
        {
            double margin = ComputeAdaptiveMargin(workArea);
            double availW = Math.Max(260.0, workArea.Width - 2.0 * margin);
            double availH = Math.Max(260.0, workArea.Height - 2.0 * margin);

            minWidth = Math.Min(MinCompactWidth, availW);
            maxWidth = ComputeMaxCompactWidth(workArea);
            if (maxWidth < minWidth) maxWidth = minWidth;
            minHeight = Math.Min(MinCompactHeight, availH);

            double targetW = Clamp(desiredWidth > 0 ? desiredWidth : DefaultCompactWidth, minWidth, maxWidth);
            double autoH = ComputeDefaultCompactHeight(workArea);
            double reqH = desiredHeight > 0 ? Clamp(desiredHeight, 540.0, 960.0) : autoH;
            double targetH = Clamp(reqH, minHeight, availH);

            double targetLeft = (dockSide == ShellDockSide.Left)
                ? (workArea.Left + margin)
                : (workArea.Right - margin - targetW);
            if (targetLeft < workArea.Left || targetLeft + targetW > workArea.Right)
                targetLeft = workArea.Left + Math.Max(0.0, (workArea.Width - targetW) * 0.5);

            // Vertically centered floating companion (NOT full-height stretched!)
            double targetTop = workArea.Top + Math.Round((workArea.Height - targetH) * 0.5);
            double minTop = workArea.Top + margin;
            double maxTop = Math.Max(minTop, workArea.Bottom - margin - targetH);
            targetTop = Clamp(targetTop, minTop, maxTop);

            return new Rect(Math.Round(targetLeft), Math.Round(targetTop), Math.Round(targetW), Math.Round(targetH));
        }

        public static Rect ComputeWorkspaceBounds(
            Rect workArea,
            double anchorRight,
            double desiredWidth,
            double desiredHeight,
            double currentTop,
            double currentHeight,
            out double minWidth,
            out double minHeight)
        {
            return ComputeWorkspaceBounds(workArea, anchorRight, ShellDockSide.Right, desiredWidth, desiredHeight, currentTop, currentHeight, out minWidth, out minHeight);
        }

        public static Rect ComputeWorkspaceBounds(
            Rect workArea,
            double anchorEdge,
            ShellDockSide dockSide,
            double desiredWidth,
            double desiredHeight,
            double currentTop,
            double currentHeight,
            out double minWidth,
            out double minHeight)
        {
            double margin = ComputeAdaptiveMargin(workArea);
            double availW = Math.Max(320.0, workArea.Width - 2.0 * margin);
            double availH = Math.Max(320.0, workArea.Height - 2.0 * margin);

            minWidth = Math.Min(MinWorkspaceWidth, availW);
            minHeight = Math.Min(MinWorkspaceHeight, availH);

            double reqW = desiredWidth > 0 ? desiredWidth : DefaultWorkspaceWidth;
            double targetW = Clamp(Math.Min(availW, reqW), minWidth, availW);

            double autoWsH = ComputeDefaultUnifiedHeight(workArea);
            double reqH = desiredHeight > 0
                ? desiredHeight
                : (currentHeight > 10.0 ? currentHeight : autoWsH);
            double targetH = Clamp(reqH, minHeight, availH);

            double targetLeft = (dockSide == ShellDockSide.Left)
                ? anchorEdge
                : (anchorEdge - targetW);
            double minLeft = workArea.Left + margin;
            double maxLeft = workArea.Right - margin - targetW;
            if (maxLeft < minLeft)
                targetLeft = workArea.Left + Math.Max(0.0, (workArea.Width - targetW) * 0.5);
            else
                targetLeft = Clamp(targetLeft, minLeft, maxLeft);

            // Preserve exact currentTop when height matches (zero vertical jump!)
            double minTop = workArea.Top + margin;
            double maxTop = Math.Max(minTop, workArea.Bottom - margin - targetH);
            double targetTop;
            if (!double.IsNaN(currentTop) && currentHeight > 10.0)
            {
                if (Math.Abs(targetH - currentHeight) <= 1.5)
                    targetTop = Clamp(Math.Round(currentTop), minTop, maxTop);
                else
                {
                    double curMidY = currentTop + currentHeight * 0.5;
                    targetTop = Clamp(Math.Round(curMidY - targetH * 0.5), minTop, maxTop);
                }
            }
            else
            {
                targetTop = Clamp(workArea.Top + Math.Round((workArea.Height - targetH) * 0.5), minTop, maxTop);
            }

            return new Rect(Math.Round(targetLeft), Math.Round(targetTop), Math.Round(targetW), Math.Round(targetH));
        }

        // ==================== Zero-Flicker Fixed-Size Sliding Drawer Stage + DWM Cloak Engine ====================

        private int ResolveWorkspaceRightSlicePx(int wsPxW, int compactPxW, double sx)
        {
            int fallback = Math.Max(1, Math.Min(wsPxW - 1, compactPxW));
            Func<double> provider = WorkspaceRightDockTotalWidthProvider;
            if (provider == null) return fallback;
            try
            {
                double dipW = provider();
                if (double.IsNaN(dipW) || double.IsInfinity(dipW) || dipW <= 20.0)
                    return fallback;
                int pxW = (int)Math.Round(dipW * sx);
                int minRight = Math.Min(wsPxW - 1, Math.Max(1, (int)Math.Round(48.0 * sx)));
                int maxRight = Math.Max(minRight, wsPxW - Math.Max(16, (int)Math.Round(48.0 * sx)));
                if (pxW < minRight) pxW = minRight;
                if (pxW > maxRight) pxW = maxRight;
                return pxW;
            }
            catch
            {
                return fallback;
            }
        }

        private void ExecuteExpandSlideTransition(
            IntPtr mainHwnd,
            BitmapSource compactBmp,
            RECT curPx,
            RECT wsPx,
            bool isLeft,
            double sx,
            double sy,
            Action applyWorkspaceCloaked)
        {
            int seq = ++_transitionSeq;
            _isTransitioning = true;
            _isDockSideTransitionActive = false;
            _cloakSafetyTimer.Stop();
            _cloakSafetyTimer.Start();

            int wsPxW = Math.Max(1, wsPx.Right - wsPx.Left);
            int wsPxH = Math.Max(1, wsPx.Bottom - wsPx.Top);
            int compactPxW = Math.Max(1, curPx.Right - curPx.Left);

            double wsDipW = wsPxW / sx;
            double wsDipH = wsPxH / sy;
            double compactDipW = compactPxW / sx;
            double compactLeftDip = isLeft ? 0.0 : Math.Max(0.0, wsDipW - compactDipW);
            double cornerR = _dwmRoundedSupported ? 8.0 : 0.0;

            try
            {
                // Step 1: Configure fixed-size _animStage at wsPx WHILE CLOAKED (prevents any stale layered flash!).
                // Initially show ONLY the docked Compact AI window; drawer side is 100% transparent.
                PrepareAnimStageCloaked(mainHwnd, wsPx, wsDipW, wsDipH);
                if (_stageOpaqueBackdrop != null)
                    _stageOpaqueBackdrop.Visibility = Visibility.Collapsed;

                _stageOuterClipGeo.RadiusX = cornerR;
                _stageOuterClipGeo.RadiusY = cornerR;
                _stageOuterClipGeo.Rect = new Rect(compactLeftDip, 0.0, compactDipW, wsDipH);

                _stageDrawerImage.Source = null;
                _stageDrawerImage.Visibility = Visibility.Collapsed;
                _stageDrawerImage.Opacity = 1.0;

                _stageSeamShadow.Visibility = Visibility.Collapsed;
                _stageSeamShadow.Opacity = 0.0;

                _stageRightWsImage.Source = null;
                _stageRightWsImage.Visibility = Visibility.Collapsed;
                _stageRightWsImage.Opacity = 0.0;

                _stageRightCompactImage.Width = compactDipW;
                _stageRightCompactImage.Height = wsDipH;
                _stageRightCompactTranslate.X = compactLeftDip;
                _stageRightCompactTranslate.Y = 0.0;
                _stageRightCompactImage.Source = compactBmp;
                _stageRightCompactImage.Opacity = 1.0;
                _stageRightCompactImage.Visibility = Visibility.Visible;

                ConfigureRimOverlay(compactLeftDip, 0.0, compactDipW, wsDipH, cornerR);
                _animStage.UpdateLayout();

                // Step 2: Wait 2 render ticks so _animStage commits its fresh layered surface while cloaked,
                // THEN uncloak _animStage + DwmFlush() BEFORE cloaking mainHwnd!
                WaitRenderTicks(seq, 2, delegate
                {
                    if (seq != _transitionSeq) return;
                    try
                    {
                        UncloakAnimStageVisible();
                        SafeDwmFlush();

                        SetWindowCloaked(mainHwnd, true);
                        _isCloaked = true;

                        // Step 3: While mainHwnd is cloaked, mount Workspace at Opacity=1.0 and perform ONE exact SetWindowPos
                        _isApplyingBounds = true;
                        try
                        {
                            if (applyWorkspaceCloaked != null)
                                applyWorkspaceCloaked();
                        }
                        finally
                        {
                            _isApplyingBounds = false;
                        }
                        ApplyDwmWindowChrome(_isDarkTheme);

                        // Wait 2 render ticks for newly mounted tool views & rounded clips to settle while cloaked
                        WaitRenderTicks(seq, 2, delegate
                        {
                            if (seq != _transitionSeq) return;
                            try
                            {
                                BitmapSource wsFullBmp = CaptureFullWindowSnapshot(wsPx, sx, sy);
                                if (wsFullBmp == null)
                                {
                                    FinishCloakedHandoff(mainHwnd, ShellWindowMode.Workspace, null);
                                    return;
                                }

                                int wsDockPxW = ResolveWorkspaceRightSlicePx(wsPxW, compactPxW, sx);
                                int wsDrawerPxW = Math.Max(1, wsPxW - wsDockPxW);
                                double wsDockDipW = wsDockPxW / sx;
                                double wsDrawerDipW = wsDrawerPxW / sx;

                                RECT drawerSliceRect;
                                RECT dockSliceRect;
                                if (isLeft)
                                {
                                    dockSliceRect = new RECT
                                    {
                                        Left = wsPx.Left,
                                        Top = wsPx.Top,
                                        Right = wsPx.Left + wsDockPxW,
                                        Bottom = wsPx.Bottom
                                    };
                                    drawerSliceRect = new RECT
                                    {
                                        Left = wsPx.Left + wsDockPxW,
                                        Top = wsPx.Top,
                                        Right = wsPx.Right,
                                        Bottom = wsPx.Bottom
                                    };
                                }
                                else
                                {
                                    drawerSliceRect = new RECT
                                    {
                                        Left = wsPx.Left,
                                        Top = wsPx.Top,
                                        Right = wsPx.Left + wsDrawerPxW,
                                        Bottom = wsPx.Bottom
                                    };
                                    dockSliceRect = new RECT
                                    {
                                        Left = wsPx.Left + wsDrawerPxW,
                                        Top = wsPx.Top,
                                        Right = wsPx.Right,
                                        Bottom = wsPx.Bottom
                                    };
                                }

                                BitmapSource drawerBmp = SliceBitmap(wsFullBmp, wsPx, drawerSliceRect);
                                BitmapSource dockWsBmp = SliceBitmap(wsFullBmp, wsPx, dockSliceRect);

                                // Mount sliding drawer & docked-panel crossfade layers aligned cleanly at card seam
                                _stageDrawerImage.Width = wsDrawerDipW;
                                _stageDrawerImage.Height = wsDipH;
                                _stageDrawerImage.Source = drawerBmp;
                                _stageDrawerImage.Opacity = 1.0;
                                _stageDrawerTranslate.X = isLeft
                                    ? Math.Min(wsDockDipW, compactDipW - wsDrawerDipW)
                                    : Math.Min(wsDrawerDipW, compactLeftDip);
                                _stageDrawerTranslate.Y = 0.0;
                                _stageDrawerImage.Visibility = Visibility.Visible;

                                _stageRightWsImage.Width = wsDockDipW;
                                _stageRightWsImage.Height = wsDipH;
                                _stageRightWsTranslate.X = isLeft ? 0.0 : wsDrawerDipW;
                                _stageRightWsTranslate.Y = 0.0;
                                _stageRightWsImage.Source = dockWsBmp;
                                _stageRightWsImage.Opacity = 1.0;
                                _stageRightWsImage.Visibility = Visibility.Visible;

                                if (isLeft)
                                    ConfigureSeamShadow(wsDockDipW, wsDipH, (compactDipW >= wsDockDipW - 1.0) ? 1.0 : 0.0, true);
                                else
                                    ConfigureSeamShadow(wsDrawerDipW, wsDipH, (compactLeftDip <= wsDrawerDipW + 1.0) ? 1.0 : 0.0, false);

                                // Step 4: VSync-synced silky 230ms slide-out (Zero SetWindowPos during animation!)
                                Stopwatch sw = Stopwatch.StartNew();
                                RunRenderLoop(seq, delegate
                                {
                                    double elapsed = sw.Elapsed.TotalMilliseconds;
                                    double t = Clamp(elapsed / ExpandSlideDurationMs, 0.0, 1.0);
                                    double p = 1.0 - Math.Pow(1.0 - t, 3.5);

                                    if (isLeft)
                                    {
                                        double xRight = (t >= 1.0) ? wsDipW : SnapToDevicePixel(compactDipW + (wsDipW - compactDipW) * p, sx);
                                        double visW = Math.Max(compactDipW, xRight);
                                        _stageOuterClipGeo.Rect = new Rect(0.0, 0.0, visW, wsDipH);
                                        _stageDrawerTranslate.X = Math.Min(wsDockDipW, visW - wsDrawerDipW);
                                        _stageRightCompactImage.Opacity = Math.Max(0.0, 1.0 - (p / 0.45));
                                        _stageSeamShadow.Opacity = (visW > wsDockDipW) ? Math.Max(0.0, 1.0 - p) : 0.0;
                                        _stageRimTranslate.X = 0.0;
                                        _stageRimOverlay.Width = visW;
                                    }
                                    else
                                    {
                                        double xLeft = (t >= 1.0) ? 0.0 : SnapToDevicePixel(compactLeftDip * (1.0 - p), sx);
                                        double visW = Math.Max(compactDipW, wsDipW - xLeft);
                                        _stageOuterClipGeo.Rect = new Rect(xLeft, 0.0, visW, wsDipH);
                                        _stageDrawerTranslate.X = Math.Min(wsDrawerDipW, xLeft);
                                        _stageRightCompactImage.Opacity = Math.Max(0.0, 1.0 - (p / 0.45));
                                        _stageSeamShadow.Opacity = (xLeft < wsDrawerDipW) ? Math.Max(0.0, 1.0 - p) : 0.0;
                                        _stageRimTranslate.X = xLeft;
                                        _stageRimOverlay.Width = visW;
                                    }

                                    if (t >= 1.0)
                                    {
                                        // Step 5: mainHwnd has been fully rendered & cloaked at wsPx -> zero-seam handoff!
                                        FinishCloakedHandoff(mainHwnd, ShellWindowMode.Workspace, null);
                                        return true;
                                    }
                                    return false;
                                });
                            }
                            catch
                            {
                                ForceRestoreFromCloak();
                                RaiseTransitionCompleted(ShellWindowMode.Workspace);
                            }
                        });
                    }
                    catch
                    {
                        ForceRestoreFromCloak();
                        RaiseTransitionCompleted(ShellWindowMode.Workspace);
                    }
                });
            }
            catch
            {
                ForceRestoreFromCloak();
                RaiseTransitionCompleted(ShellWindowMode.Workspace);
            }
        }

        private void ExecuteCollapseSlideTransition(
            IntPtr mainHwnd,
            BitmapSource wsFullBmp,
            RECT wsPx,
            RECT compactPx,
            bool isLeft,
            double sx,
            double sy,
            Action applyCompactCloaked,
            Action postCompleteHook)
        {
            int seq = ++_transitionSeq;
            _isTransitioning = true;
            _isDockSideTransitionActive = false;
            _cloakSafetyTimer.Stop();
            _cloakSafetyTimer.Start();

            int wsPxW = Math.Max(1, wsPx.Right - wsPx.Left);
            int wsPxH = Math.Max(1, wsPx.Bottom - wsPx.Top);
            int compactPxW = Math.Max(1, compactPx.Right - compactPx.Left);
            int wsDockPxW = ResolveWorkspaceRightSlicePx(wsPxW, compactPxW, sx);
            int wsDrawerPxW = Math.Max(1, wsPxW - wsDockPxW);

            double wsDipW = wsPxW / sx;
            double wsDipH = wsPxH / sy;
            double compactDipW = compactPxW / sx;
            double compactLeftDip = isLeft ? 0.0 : Math.Max(0.0, wsDipW - compactDipW);
            double wsDockDipW = wsDockPxW / sx;
            double wsDrawerDipW = wsDrawerPxW / sx;
            double cornerR = _dwmRoundedSupported ? 8.0 : 0.0;

            try
            {
                RECT drawerSliceRect;
                RECT dockSliceRect;
                if (isLeft)
                {
                    dockSliceRect = new RECT
                    {
                        Left = wsPx.Left,
                        Top = wsPx.Top,
                        Right = wsPx.Left + wsDockPxW,
                        Bottom = wsPx.Bottom
                    };
                    drawerSliceRect = new RECT
                    {
                        Left = wsPx.Left + wsDockPxW,
                        Top = wsPx.Top,
                        Right = wsPx.Right,
                        Bottom = wsPx.Bottom
                    };
                }
                else
                {
                    drawerSliceRect = new RECT
                    {
                        Left = wsPx.Left,
                        Top = wsPx.Top,
                        Right = wsPx.Left + wsDrawerPxW,
                        Bottom = wsPx.Bottom
                    };
                    dockSliceRect = new RECT
                    {
                        Left = wsPx.Left + wsDrawerPxW,
                        Top = wsPx.Top,
                        Right = wsPx.Right,
                        Bottom = wsPx.Bottom
                    };
                }

                BitmapSource drawerBmp = SliceBitmap(wsFullBmp, wsPx, drawerSliceRect);
                BitmapSource dockWsBmp = SliceBitmap(wsFullBmp, wsPx, dockSliceRect);

                // Step 1: Configure fixed-size _animStage at wsPx WHILE CLOAKED showing exact live Workspace
                PrepareAnimStageCloaked(mainHwnd, wsPx, wsDipW, wsDipH);
                if (_stageOpaqueBackdrop != null)
                    _stageOpaqueBackdrop.Visibility = Visibility.Collapsed;

                _stageOuterClipGeo.RadiusX = cornerR;
                _stageOuterClipGeo.RadiusY = cornerR;
                _stageOuterClipGeo.Rect = new Rect(0.0, 0.0, wsDipW, wsDipH);

                _stageDrawerImage.Width = wsDrawerDipW;
                _stageDrawerImage.Height = wsDipH;
                _stageDrawerImage.Source = drawerBmp;
                _stageDrawerImage.Opacity = 1.0;
                _stageDrawerTranslate.X = isLeft ? wsDockDipW : 0.0;
                _stageDrawerTranslate.Y = 0.0;
                _stageDrawerImage.Visibility = Visibility.Visible;

                ConfigureSeamShadow(isLeft ? wsDockDipW : wsDrawerDipW, wsDipH, 0.0, isLeft);

                _stageRightWsImage.Width = wsDockDipW;
                _stageRightWsImage.Height = wsDipH;
                _stageRightWsTranslate.X = isLeft ? 0.0 : wsDrawerDipW;
                _stageRightWsTranslate.Y = 0.0;
                _stageRightWsImage.Source = dockWsBmp;
                _stageRightWsImage.Opacity = 1.0;
                _stageRightWsImage.Visibility = Visibility.Visible;

                _stageRightCompactImage.Width = compactDipW;
                _stageRightCompactImage.Height = wsDipH;
                _stageRightCompactTranslate.X = compactLeftDip;
                _stageRightCompactTranslate.Y = 0.0;
                _stageRightCompactImage.Source = null;
                _stageRightCompactImage.Opacity = 0.0;
                _stageRightCompactImage.Visibility = Visibility.Visible;

                ConfigureRimOverlay(0.0, 0.0, wsDipW, wsDipH, cornerR);
                _animStage.UpdateLayout();

                // Step 2: Wait 2 render ticks so _animStage commits its fresh layered surface while cloaked,
                // THEN uncloak _animStage + DwmFlush() BEFORE cloaking mainHwnd!
                WaitRenderTicks(seq, 2, delegate
                {
                    if (seq != _transitionSeq) return;
                    try
                    {
                        UncloakAnimStageVisible();
                        SafeDwmFlush();

                        SetWindowCloaked(mainHwnd, true);
                        _isCloaked = true;

                        // Step 3: While cloaked, switch to Compact and apply exact compactPx
                        _isApplyingBounds = true;
                        try
                        {
                            if (applyCompactCloaked != null)
                                applyCompactCloaked();
                        }
                        finally
                        {
                            _isApplyingBounds = false;
                        }
                        ApplyDwmWindowChrome(_isDarkTheme);

                        // Wait 2 render ticks for Compact AI layout to settle while cloaked
                        WaitRenderTicks(seq, 2, delegate
                        {
                            if (seq != _transitionSeq) return;
                            try
                            {
                                BitmapSource compactBmp = CaptureFullWindowSnapshot(compactPx, sx, sy);
                                _stageRightCompactImage.Source = compactBmp;
                                _stageRightCompactImage.Opacity = 0.0;

                                // Step 4: VSync-synced silky 210ms slide-in (Zero SetWindowPos during animation!)
                                Stopwatch sw = Stopwatch.StartNew();
                                RunRenderLoop(seq, delegate
                                {
                                    double elapsed = sw.Elapsed.TotalMilliseconds;
                                    double t = Clamp(elapsed / CollapseSlideDurationMs, 0.0, 1.0);
                                    double p = 1.0 - Math.Pow(1.0 - t, 3.0);

                                    if (isLeft)
                                    {
                                        double xRight = (t >= 1.0) ? compactDipW : SnapToDevicePixel(wsDipW - (wsDipW - compactDipW) * p, sx);
                                        double visW = Math.Max(compactDipW, xRight);
                                        _stageOuterClipGeo.Rect = new Rect(0.0, 0.0, visW, wsDipH);
                                        _stageDrawerTranslate.X = Math.Min(wsDockDipW, visW - wsDrawerDipW);
                                        _stageRightCompactImage.Opacity = p;
                                        _stageSeamShadow.Opacity = (visW > wsDockDipW)
                                            ? ((p < 0.85) ? Math.Min(1.0, p * 3.0) : Math.Max(0.0, (1.0 - p) / 0.15))
                                            : 0.0;
                                        _stageRimTranslate.X = 0.0;
                                        _stageRimOverlay.Width = visW;
                                    }
                                    else
                                    {
                                        double xLeft = (t >= 1.0) ? compactLeftDip : SnapToDevicePixel(compactLeftDip * p, sx);
                                        double visW = Math.Max(compactDipW, wsDipW - xLeft);
                                        _stageOuterClipGeo.Rect = new Rect(xLeft, 0.0, visW, wsDipH);
                                        _stageDrawerTranslate.X = Math.Min(wsDrawerDipW, xLeft);
                                        _stageRightCompactImage.Opacity = p;
                                        _stageSeamShadow.Opacity = (xLeft < wsDrawerDipW)
                                            ? ((p < 0.85) ? Math.Min(1.0, p * 3.0) : Math.Max(0.0, (1.0 - p) / 0.15))
                                            : 0.0;
                                        _stageRimTranslate.X = xLeft;
                                        _stageRimOverlay.Width = visW;
                                    }

                                    if (t >= 1.0)
                                    {
                                        // Step 5: Uncloak Compact mainHwnd -> DwmFlush -> hide stage!
                                        FinishCloakedHandoff(mainHwnd, ShellWindowMode.Compact, postCompleteHook);
                                        return true;
                                    }
                                    return false;
                                });
                            }
                            catch
                            {
                                ForceRestoreFromCloak();
                                if (postCompleteHook != null) postCompleteHook();
                                RaiseTransitionCompleted(ShellWindowMode.Compact);
                            }
                        });
                    }
                    catch
                    {
                        ForceRestoreFromCloak();
                        if (postCompleteHook != null) postCompleteHook();
                        RaiseTransitionCompleted(ShellWindowMode.Compact);
                    }
                });
            }
            catch
            {
                ForceRestoreFromCloak();
                if (postCompleteHook != null) postCompleteHook();
                RaiseTransitionCompleted(ShellWindowMode.Compact);
            }
        }

        private void ExecuteCompactWidthSlideTransition(
            IntPtr mainHwnd,
            BitmapSource beforeBmp,
            RECT curPx,
            RECT targetPx,
            bool isLeft,
            double sx,
            double sy,
            Action applyResizeCloaked,
            Action postCompleteHook)
        {
            int seq = ++_transitionSeq;
            _isTransitioning = true;
            _isDockSideTransitionActive = false;
            _cloakSafetyTimer.Stop();
            _cloakSafetyTimer.Start();

            RECT stagePx = new RECT
            {
                Left = Math.Min(curPx.Left, targetPx.Left),
                Top = Math.Min(curPx.Top, targetPx.Top),
                Right = Math.Max(curPx.Right, targetPx.Right),
                Bottom = Math.Max(curPx.Bottom, targetPx.Bottom)
            };

            double stageDipW = Math.Max(1, stagePx.Right - stagePx.Left) / sx;
            double stageDipH = Math.Max(1, stagePx.Bottom - stagePx.Top) / sy;
            double curDipW = Math.Max(1, curPx.Right - curPx.Left) / sx;
            double targetDipW = Math.Max(1, targetPx.Right - targetPx.Left) / sx;
            double curLeftInStage = isLeft ? 0.0 : ((curPx.Left - stagePx.Left) / sx);
            double targetLeftInStage = isLeft ? 0.0 : ((targetPx.Left - stagePx.Left) / sx);
            bool widening = targetDipW > curDipW;
            double cornerR = _dwmRoundedSupported ? 8.0 : 0.0;

            try
            {
                PrepareAnimStageCloaked(mainHwnd, stagePx, stageDipW, stageDipH);
                if (_stageOpaqueBackdrop != null)
                    _stageOpaqueBackdrop.Visibility = Visibility.Collapsed;

                _stageOuterClipGeo.RadiusX = cornerR;
                _stageOuterClipGeo.RadiusY = cornerR;
                _stageOuterClipGeo.Rect = new Rect(curLeftInStage, 0.0, curDipW, stageDipH);

                _stageDrawerImage.Source = null;
                _stageDrawerImage.Visibility = Visibility.Collapsed;
                _stageSeamShadow.Visibility = Visibility.Collapsed;

                if (widening)
                {
                    _stageRightWsImage.Source = null;
                    _stageRightWsImage.Visibility = Visibility.Collapsed;
                    _stageRightWsImage.Opacity = 0.0;

                    _stageRightCompactImage.Width = curDipW;
                    _stageRightCompactImage.Height = stageDipH;
                    _stageRightCompactTranslate.X = curLeftInStage;
                    _stageRightCompactTranslate.Y = 0.0;
                    _stageRightCompactImage.Source = beforeBmp;
                    _stageRightCompactImage.Opacity = 1.0;
                    _stageRightCompactImage.Visibility = Visibility.Visible;
                }
                else
                {
                    _stageRightWsImage.Width = curDipW;
                    _stageRightWsImage.Height = stageDipH;
                    _stageRightWsTranslate.X = curLeftInStage;
                    _stageRightWsTranslate.Y = 0.0;
                    _stageRightWsImage.Source = beforeBmp;
                    _stageRightWsImage.Opacity = 1.0;
                    _stageRightWsImage.Visibility = Visibility.Visible;

                    _stageRightCompactImage.Width = targetDipW;
                    _stageRightCompactImage.Height = stageDipH;
                    _stageRightCompactTranslate.X = targetLeftInStage;
                    _stageRightCompactTranslate.Y = 0.0;
                    _stageRightCompactImage.Source = null;
                    _stageRightCompactImage.Opacity = 0.0;
                    _stageRightCompactImage.Visibility = Visibility.Visible;
                }

                ConfigureRimOverlay(curLeftInStage, 0.0, curDipW, stageDipH, cornerR);
                _animStage.UpdateLayout();

                WaitRenderTicks(seq, 2, delegate
                {
                    if (seq != _transitionSeq) return;
                    try
                    {
                        UncloakAnimStageVisible();
                        SafeDwmFlush();

                        SetWindowCloaked(mainHwnd, true);
                        _isCloaked = true;

                        _isApplyingBounds = true;
                        try
                        {
                            if (applyResizeCloaked != null)
                                applyResizeCloaked();
                        }
                        finally
                        {
                            _isApplyingBounds = false;
                        }
                        ApplyDwmWindowChrome(_isDarkTheme);

                        WaitRenderTicks(seq, 2, delegate
                        {
                            if (seq != _transitionSeq) return;
                            try
                            {
                                BitmapSource afterBmp = CaptureFullWindowSnapshot(targetPx, sx, sy);
                                if (afterBmp == null)
                                {
                                    FinishCloakedHandoff(mainHwnd, ShellWindowMode.Compact, postCompleteHook);
                                    return;
                                }

                                if (widening)
                                {
                                    _stageRightWsImage.Width = targetDipW;
                                    _stageRightWsImage.Height = stageDipH;
                                    _stageRightWsTranslate.X = targetLeftInStage;
                                    _stageRightWsTranslate.Y = 0.0;
                                    _stageRightWsImage.Source = afterBmp;
                                    _stageRightWsImage.Opacity = 1.0;
                                    _stageRightWsImage.Visibility = Visibility.Visible;
                                }
                                else
                                {
                                    _stageRightCompactImage.Source = afterBmp;
                                    _stageRightCompactImage.Opacity = 0.0;
                                }

                                double minVisW = Math.Min(curDipW, targetDipW);
                                Stopwatch sw = Stopwatch.StartNew();
                                RunRenderLoop(seq, delegate
                                {
                                    double elapsed = sw.Elapsed.TotalMilliseconds;
                                    double t = Clamp(elapsed / CompactResizeSlideDurationMs, 0.0, 1.0);
                                    double p = 1.0 - Math.Pow(1.0 - t, 3.0);

                                    if (isLeft)
                                    {
                                        double visW = (t >= 1.0)
                                            ? targetDipW
                                            : SnapToDevicePixel(curDipW + (targetDipW - curDipW) * p, sx);
                                        _stageOuterClipGeo.Rect = new Rect(0.0, 0.0, visW, stageDipH);
                                        if (widening)
                                            _stageRightCompactImage.Opacity = Math.Max(0.0, 1.0 - (p / 0.55));
                                        else
                                            _stageRightCompactImage.Opacity = p;
                                        _stageRimTranslate.X = 0.0;
                                        _stageRimOverlay.Width = visW;
                                    }
                                    else
                                    {
                                        double xLeft = (t >= 1.0)
                                            ? targetLeftInStage
                                            : SnapToDevicePixel(curLeftInStage + (targetLeftInStage - curLeftInStage) * p, sx);
                                        double visW = Math.Max(minVisW, stageDipW - xLeft);
                                        _stageOuterClipGeo.Rect = new Rect(xLeft, 0.0, visW, stageDipH);
                                        if (widening)
                                            _stageRightCompactImage.Opacity = Math.Max(0.0, 1.0 - (p / 0.55));
                                        else
                                            _stageRightCompactImage.Opacity = p;
                                        _stageRimTranslate.X = xLeft;
                                        _stageRimOverlay.Width = visW;
                                    }

                                    if (t >= 1.0)
                                    {
                                        FinishCloakedHandoff(mainHwnd, ShellWindowMode.Compact, postCompleteHook);
                                        return true;
                                    }
                                    return false;
                                });
                            }
                            catch
                            {
                                ForceRestoreFromCloak();
                                if (postCompleteHook != null) postCompleteHook();
                                RaiseTransitionCompleted(ShellWindowMode.Compact);
                            }
                        });
                    }
                    catch
                    {
                        ForceRestoreFromCloak();
                        if (postCompleteHook != null) postCompleteHook();
                        RaiseTransitionCompleted(ShellWindowMode.Compact);
                    }
                });
            }
            catch
            {
                ForceRestoreFromCloak();
                if (postCompleteHook != null) postCompleteHook();
                RaiseTransitionCompleted(ShellWindowMode.Compact);
            }
        }

        private void ExecuteCompactDockSideGlideTransition(
            IntPtr mainHwnd,
            ShellDockSide targetSide,
            BitmapSource beforeBmp,
            RECT curPx,
            RECT targetPx,
            double sx,
            double sy,
            Action applyMirroredCompactCloaked)
        {
            int seq = ++_transitionSeq;
            _isTransitioning = true;
            _isDockSideTransitionActive = true;
            _cloakSafetyTimer.Stop();
            _cloakSafetyTimer.Start();

            int pxW = Math.Max(1, curPx.Right - curPx.Left);
            int pxH = Math.Max(1, curPx.Bottom - curPx.Top);
            double dipW = pxW / sx;
            double dipH = pxH / sy;
            double cornerR = _dwmRoundedSupported ? 8.0 : 0.0;
            double travelDir = (targetSide == ShellDockSide.Left) ? -1.0 : 1.0;

            try
            {
                // Stage stays exact Compact window size (fast GPU translation via SWP_NOSIZE; zero resize churn!)
                PrepareAnimStageCloaked(mainHwnd, curPx, dipW, dipH);

                if (_stageOpaqueBackdrop != null)
                {
                    _stageOpaqueBackdrop.Background = ResolveAppBgBrush();
                    _stageOpaqueBackdrop.Visibility = Visibility.Visible;
                }

                _stageOuterClipGeo.RadiusX = cornerR;
                _stageOuterClipGeo.RadiusY = cornerR;
                _stageOuterClipGeo.Rect = new Rect(0.0, 0.0, dipW, dipH);

                _stageDrawerImage.Source = null;
                _stageDrawerImage.Visibility = Visibility.Collapsed;
                _stageSeamShadow.Visibility = Visibility.Collapsed;

                _stageRightWsImage.Source = null;
                _stageRightWsImage.Visibility = Visibility.Collapsed;
                _stageRightWsImage.Opacity = 0.0;

                _stageRightCompactImage.Width = dipW;
                _stageRightCompactImage.Height = dipH;
                _stageRightCompactTranslate.X = 0.0;
                _stageRightCompactTranslate.Y = 0.0;
                _stageRightCompactImage.Source = beforeBmp;
                _stageRightCompactImage.Opacity = 1.0;
                _stageRightCompactImage.Visibility = Visibility.Visible;

                ConfigureRimOverlay(0.0, 0.0, dipW, dipH, cornerR);
                _animStage.UpdateLayout();

                WaitRenderTicks(seq, 2, delegate
                {
                    if (seq != _transitionSeq) return;
                    try
                    {
                        UncloakAnimStageVisible();
                        SafeDwmFlush();

                        SetWindowCloaked(mainHwnd, true);
                        _isCloaked = true;

                        _isApplyingBounds = true;
                        try
                        {
                            if (applyMirroredCompactCloaked != null)
                                applyMirroredCompactCloaked();
                        }
                        finally
                        {
                            _isApplyingBounds = false;
                        }
                        ApplyDwmWindowChrome(_isDarkTheme);

                        WaitRenderTicks(seq, 2, delegate
                        {
                            if (seq != _transitionSeq) return;
                            try
                            {
                                BitmapSource afterBmp = CaptureFullWindowSnapshot(targetPx, sx, sy);
                                if (afterBmp == null)
                                {
                                    FinishDockSideCloakedHandoff(mainHwnd, targetSide);
                                    return;
                                }

                                double targetDipW = Math.Max(1, targetPx.Right - targetPx.Left) / sx;
                                double targetDipH = Math.Max(1, targetPx.Bottom - targetPx.Top) / sy;

                                _stageRightWsImage.Width = targetDipW;
                                _stageRightWsImage.Height = targetDipH;
                                _stageRightWsTranslate.X = -travelDir * 18.0;
                                _stageRightWsTranslate.Y = 0.0;
                                _stageRightWsImage.Source = afterBmp;
                                _stageRightWsImage.Opacity = 0.0;
                                _stageRightWsImage.Visibility = Visibility.Visible;

                                IntPtr stageHwnd = new WindowInteropHelper(_animStage).Handle;
                                Stopwatch sw = Stopwatch.StartNew();
                                RunRenderLoop(seq, delegate
                                {
                                    double elapsed = sw.Elapsed.TotalMilliseconds;
                                    double t = Clamp(elapsed / DockSideGlideDurationMs, 0.0, 1.0);
                                    double p = EvalSilkyGlideBezier(t);

                                    int curX = (t >= 1.0)
                                        ? targetPx.Left
                                        : (int)Math.Round(curPx.Left + (targetPx.Left - curPx.Left) * p);
                                    int curY = (t >= 1.0)
                                        ? targetPx.Top
                                        : (int)Math.Round(curPx.Top + (targetPx.Top - curPx.Top) * p);

                                    if (stageHwnd != IntPtr.Zero)
                                    {
                                        SetWindowPos(stageHwnd, IntPtr.Zero, curX, curY, 0, 0,
                                            SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
                                    }

                                    // Synchronized silky internal layout morph over solid AppBg backdrop
                                    double beforeOp = 1.0 - SmoothStep(0.08, 0.56, p);
                                    double afterOp = SmoothStep(0.04, 0.62, p);

                                    _stageRightCompactImage.Opacity = (t >= 1.0) ? 0.0 : beforeOp;
                                    _stageRightCompactTranslate.X = (t >= 1.0) ? (travelDir * 18.0) : (travelDir * 18.0 * (1.0 - beforeOp));

                                    _stageRightWsImage.Opacity = (t >= 1.0) ? 1.0 : afterOp;
                                    _stageRightWsTranslate.X = (t >= 1.0) ? 0.0 : (-travelDir * 18.0 * (1.0 - afterOp));

                                    if (t >= 1.0)
                                    {
                                        FinishDockSideCloakedHandoff(mainHwnd, targetSide);
                                        return true;
                                    }
                                    return false;
                                });
                            }
                            catch
                            {
                                ForceRestoreFromCloak();
                                PersistDockSide(targetSide);
                                RaiseDockSideTransitionCompleted(targetSide);
                            }
                        });
                    }
                    catch
                    {
                        ForceRestoreFromCloak();
                        PersistDockSide(targetSide);
                        RaiseDockSideTransitionCompleted(targetSide);
                    }
                });
            }
            catch
            {
                ForceRestoreFromCloak();
                PersistDockSide(targetSide);
                RaiseDockSideTransitionCompleted(targetSide);
            }
        }

        private void FinishDockSideCloakedHandoff(IntPtr mainHwnd, ShellDockSide targetSide)
        {
            try
            {
                SafeDwmFlush();
                if (_isCloaked)
                {
                    SetWindowCloaked(mainHwnd, false);
                    _isCloaked = false;
                }
                SafeDwmFlush();
                HideAnimStage();
                _cloakSafetyTimer.Stop();
                _isTransitioning = false;
                _isDockSideTransitionActive = false;

                PersistDockSide(targetSide);
                RaiseDockSideTransitionCompleted(targetSide);
            }
            catch
            {
                ForceRestoreFromCloak();
                PersistDockSide(targetSide);
                RaiseDockSideTransitionCompleted(targetSide);
            }
        }

        private void ExecuteCollapseFromMaximizedTransition(
            IntPtr mainHwnd,
            BitmapSource wsFullBmp,
            RECT maxPx,
            RECT compactPx,
            bool isLeft,
            double sx,
            double sy,
            Action applyCompactCloaked,
            Action postCompleteHook)
        {
            int seq = ++_transitionSeq;
            _isTransitioning = true;
            _isDockSideTransitionActive = false;
            _cloakSafetyTimer.Stop();
            _cloakSafetyTimer.Start();

            int maxPxW = Math.Max(1, maxPx.Right - maxPx.Left);
            int maxPxH = Math.Max(1, maxPx.Bottom - maxPx.Top);
            int compactPxW = Math.Max(1, compactPx.Right - compactPx.Left);
            int compactPxH = Math.Max(1, compactPx.Bottom - compactPx.Top);

            double maxDipW = maxPxW / sx;
            double maxDipH = maxPxH / sy;
            double targetDipL = (compactPx.Left - maxPx.Left) / sx;
            double targetDipT = (compactPx.Top - maxPx.Top) / sy;
            double targetDipW = compactPxW / sx;
            double targetDipH = compactPxH / sy;
            double finalCornerR = _dwmRoundedSupported ? 8.0 : 0.0;

            try
            {
                PrepareAnimStageCloaked(mainHwnd, maxPx, maxDipW, maxDipH);
                if (_stageOpaqueBackdrop != null)
                    _stageOpaqueBackdrop.Visibility = Visibility.Collapsed;

                _stageOuterClipGeo.RadiusX = 0.0;
                _stageOuterClipGeo.RadiusY = 0.0;
                _stageOuterClipGeo.Rect = new Rect(0.0, 0.0, maxDipW, maxDipH);

                _stageDrawerImage.Width = maxDipW;
                _stageDrawerImage.Height = maxDipH;
                _stageDrawerImage.Source = wsFullBmp;
                _stageDrawerImage.Opacity = 1.0;
                _stageDrawerTranslate.X = 0.0;
                _stageDrawerTranslate.Y = 0.0;
                _stageDrawerImage.Visibility = Visibility.Visible;

                _stageSeamShadow.Visibility = Visibility.Collapsed;
                _stageSeamShadow.Opacity = 0.0;

                _stageRightWsImage.Source = null;
                _stageRightWsImage.Visibility = Visibility.Collapsed;
                _stageRightWsImage.Opacity = 0.0;

                _stageRightCompactImage.Width = targetDipW;
                _stageRightCompactImage.Height = targetDipH;
                _stageRightCompactTranslate.X = targetDipL;
                _stageRightCompactTranslate.Y = targetDipT;
                _stageRightCompactImage.Source = null;
                _stageRightCompactImage.Opacity = 0.0;
                _stageRightCompactImage.Visibility = Visibility.Visible;

                ConfigureRimOverlay(0.0, 0.0, maxDipW, maxDipH, 0.0);
                _animStage.UpdateLayout();

                WaitRenderTicks(seq, 2, delegate
                {
                    if (seq != _transitionSeq) return;
                    try
                    {
                        UncloakAnimStageVisible();
                        SafeDwmFlush();

                        SetWindowCloaked(mainHwnd, true);
                        _isCloaked = true;

                        _isApplyingBounds = true;
                        try
                        {
                            if (applyCompactCloaked != null)
                                applyCompactCloaked();
                        }
                        finally
                        {
                            _isApplyingBounds = false;
                        }
                        ApplyDwmWindowChrome(_isDarkTheme);

                        WaitRenderTicks(seq, 2, delegate
                        {
                            if (seq != _transitionSeq) return;
                            try
                            {
                                BitmapSource compactBmp = CaptureFullWindowSnapshot(compactPx, sx, sy);
                                _stageRightCompactImage.Source = compactBmp;
                                _stageRightCompactImage.Opacity = 0.0;

                                Stopwatch sw = Stopwatch.StartNew();
                                RunRenderLoop(seq, delegate
                                {
                                    double elapsed = sw.Elapsed.TotalMilliseconds;
                                    double t = Clamp(elapsed / CollapseSlideDurationMs, 0.0, 1.0);
                                    double p = 1.0 - Math.Pow(1.0 - t, 3.0);

                                    double curL = (t >= 1.0) ? targetDipL : SnapToDevicePixel(targetDipL * p, sx);
                                    double curT = (t >= 1.0) ? targetDipT : SnapToDevicePixel(targetDipT * p, sy);
                                    double curW = (t >= 1.0) ? targetDipW : Math.Max(targetDipW, maxDipW + (targetDipW - maxDipW) * p);
                                    double curH = (t >= 1.0) ? targetDipH : Math.Max(targetDipH, maxDipH + (targetDipH - maxDipH) * p);
                                    double curR = finalCornerR * p;

                                    _stageOuterClipGeo.RadiusX = curR;
                                    _stageOuterClipGeo.RadiusY = curR;
                                    _stageOuterClipGeo.Rect = new Rect(curL, curT, curW, curH);

                                    _stageDrawerTranslate.X = isLeft
                                        ? (-(maxDipW - targetDipW) * p * 0.14)
                                        : (targetDipL * p * 0.4);
                                    _stageDrawerImage.Opacity = Math.Max(0.0, 1.0 - p * 1.35);
                                    _stageRightCompactImage.Opacity = Math.Min(1.0, p * 1.25);

                                    _stageRimTranslate.X = curL;
                                    _stageRimTranslate.Y = curT;
                                    _stageRimOverlay.Width = curW;
                                    _stageRimOverlay.Height = curH;
                                    _stageRimOverlay.CornerRadius = new CornerRadius(curR);

                                    if (t >= 1.0)
                                    {
                                        FinishCloakedHandoff(mainHwnd, ShellWindowMode.Compact, postCompleteHook);
                                        return true;
                                    }
                                    return false;
                                });
                            }
                            catch
                            {
                                ForceRestoreFromCloak();
                                if (postCompleteHook != null) postCompleteHook();
                                RaiseTransitionCompleted(ShellWindowMode.Compact);
                            }
                        });
                    }
                    catch
                    {
                        ForceRestoreFromCloak();
                        if (postCompleteHook != null) postCompleteHook();
                        RaiseTransitionCompleted(ShellWindowMode.Compact);
                    }
                });
            }
            catch
            {
                ForceRestoreFromCloak();
                if (postCompleteHook != null) postCompleteHook();
                RaiseTransitionCompleted(ShellWindowMode.Compact);
            }
        }

        private void ExecuteCloakedSwapFallback(
            IntPtr mainHwnd,
            ShellWindowMode targetMode,
            bool alreadyCloaked,
            BitmapSource bridgeBitmap,
            RECT bridgePx,
            bool skipCornerClip,
            double sx,
            double sy,
            Action applyCloakedWork,
            Action postCompleteHook)
        {
            int seq = ++_transitionSeq;
            _isTransitioning = true;
            _isDockSideTransitionActive = false;
            _cloakSafetyTimer.Stop();
            _cloakSafetyTimer.Start();

            Action runCloakedStep = delegate
            {
                if (seq != _transitionSeq) return;
                try
                {
                    if (!_isCloaked)
                    {
                        UncloakAnimStageVisible();
                        SafeDwmFlush();
                        SetWindowCloaked(mainHwnd, true);
                        _isCloaked = true;
                    }

                    _isApplyingBounds = true;
                    try
                    {
                        if (applyCloakedWork != null)
                            applyCloakedWork();
                    }
                    finally
                    {
                        _isApplyingBounds = false;
                    }

                    ApplyDwmWindowChrome(_isDarkTheme);

                    WaitRenderTicks(seq, 3, delegate
                    {
                        if (seq != _transitionSeq) return;
                        FinishCloakedHandoff(mainHwnd, targetMode, postCompleteHook);
                    });
                }
                catch
                {
                    ForceRestoreFromCloak();
                    if (postCompleteHook != null) postCompleteHook();
                    RaiseTransitionCompleted(targetMode);
                }
            };

            try
            {
                if (!alreadyCloaked && bridgeBitmap != null)
                {
                    double dipW = Math.Max(1, bridgePx.Right - bridgePx.Left) / sx;
                    double dipH = Math.Max(1, bridgePx.Bottom - bridgePx.Top) / sy;
                    double cornerR = (!skipCornerClip && _dwmRoundedSupported) ? 8.0 : 0.0;

                    PrepareAnimStageCloaked(mainHwnd, bridgePx, dipW, dipH);
                    if (_stageOpaqueBackdrop != null)
                        _stageOpaqueBackdrop.Visibility = Visibility.Collapsed;

                    _stageOuterClipGeo.RadiusX = cornerR;
                    _stageOuterClipGeo.RadiusY = cornerR;
                    _stageOuterClipGeo.Rect = new Rect(0.0, 0.0, dipW, dipH);

                    _stageDrawerImage.Source = null;
                    _stageDrawerImage.Visibility = Visibility.Collapsed;
                    _stageSeamShadow.Visibility = Visibility.Collapsed;

                    _stageRightWsImage.Source = null;
                    _stageRightWsImage.Visibility = Visibility.Collapsed;
                    _stageRightWsImage.Opacity = 0.0;

                    _stageRightCompactImage.Width = dipW;
                    _stageRightCompactImage.Height = dipH;
                    _stageRightCompactTranslate.X = 0.0;
                    _stageRightCompactTranslate.Y = 0.0;
                    _stageRightCompactImage.Source = bridgeBitmap;
                    _stageRightCompactImage.Opacity = 1.0;
                    _stageRightCompactImage.Visibility = Visibility.Visible;

                    ConfigureRimOverlay(0.0, 0.0, dipW, dipH, cornerR);
                    _animStage.UpdateLayout();

                    WaitRenderTicks(seq, 2, runCloakedStep);
                }
                else
                {
                    runCloakedStep();
                }
            }
            catch
            {
                ForceRestoreFromCloak();
                if (postCompleteHook != null) postCompleteHook();
                RaiseTransitionCompleted(targetMode);
            }
        }

        private void FinishCloakedHandoff(IntPtr mainHwnd, ShellWindowMode targetMode, Action postCompleteHook)
        {
            try
            {
                SafeDwmFlush();
                if (_isCloaked)
                {
                    SetWindowCloaked(mainHwnd, false);
                    _isCloaked = false;
                }
                SafeDwmFlush();
                HideAnimStage();
                _cloakSafetyTimer.Stop();
                _isTransitioning = false;

                if (postCompleteHook != null)
                    postCompleteHook();
                RaiseTransitionCompleted(targetMode);
            }
            catch
            {
                ForceRestoreFromCloak();
                if (postCompleteHook != null) postCompleteHook();
                RaiseTransitionCompleted(targetMode);
            }
        }

        private void WaitRenderTicks(int seq, int ticks, Action onDone)
        {
            CancelPendingRenderCallback();
            int remaining = Math.Max(1, ticks);
            EventHandler handler = null;
            handler = delegate
            {
                if (seq != _transitionSeq)
                {
                    CompositionTarget.Rendering -= handler;
                    if (_pendingRenderCallback == handler) _pendingRenderCallback = null;
                    return;
                }
                remaining--;
                if (remaining > 0) return;

                CompositionTarget.Rendering -= handler;
                if (_pendingRenderCallback == handler) _pendingRenderCallback = null;
                if (onDone != null) onDone();
            };
            _pendingRenderCallback = handler;
            CompositionTarget.Rendering += handler;
        }

        private void RunRenderLoop(int seq, Func<bool> step)
        {
            CancelPendingRenderCallback();
            EventHandler handler = null;
            handler = delegate
            {
                if (seq != _transitionSeq)
                {
                    CompositionTarget.Rendering -= handler;
                    if (_pendingRenderCallback == handler) _pendingRenderCallback = null;
                    return;
                }
                bool done = true;
                try
                {
                    done = step == null || step();
                }
                catch
                {
                    done = true;
                    ForceRestoreFromCloak();
                }
                if (done)
                {
                    CompositionTarget.Rendering -= handler;
                    if (_pendingRenderCallback == handler) _pendingRenderCallback = null;
                }
            };
            _pendingRenderCallback = handler;
            CompositionTarget.Rendering += handler;
        }

        private void CancelPendingRenderCallback()
        {
            if (_pendingRenderCallback != null)
            {
                CompositionTarget.Rendering -= _pendingRenderCallback;
                _pendingRenderCallback = null;
            }
        }

        private void ForceRestoreFromCloak()
        {
            _transitionSeq++;
            CancelPendingRenderCallback();
            if (_cloakSafetyTimer != null) _cloakSafetyTimer.Stop();
            if (_isCloaked)
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(_window).Handle;
                    if (hwnd != IntPtr.Zero)
                        SetWindowCloaked(hwnd, false);
                }
                catch
                {
                }
                _isCloaked = false;
            }
            HideAnimStage();
            _isTransitioning = false;
            _isDockSideTransitionActive = false;
        }

        private void EnsureAnimStage()
        {
            if (_animStage != null) return;

            _stageOuterClipGeo = new RectangleGeometry(new Rect(0.0, 0.0, 1.0, 1.0), 8.0, 8.0);

            _stageOpaqueBackdrop = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = Brushes.Transparent,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(_stageOpaqueBackdrop, 0);

            _stageDrawerTranslate = new TranslateTransform(0.0, 0.0);
            _stageDrawerImage = new Image
            {
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                SnapsToDevicePixels = true,
                RenderTransform = _stageDrawerTranslate,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_stageDrawerImage, BitmapScalingMode.NearestNeighbor);
            Panel.SetZIndex(_stageDrawerImage, 1);

            _stageSeamTranslate = new TranslateTransform(0.0, 0.0);
            _stageSeamShadow = new Border
            {
                Width = 12.0,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                RenderTransform = _stageSeamTranslate,
                Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(_stageSeamShadow, 2);

            _stageRightWsTranslate = new TranslateTransform(0.0, 0.0);
            _stageRightWsImage = new Image
            {
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                SnapsToDevicePixels = true,
                RenderTransform = _stageRightWsTranslate,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_stageRightWsImage, BitmapScalingMode.NearestNeighbor);
            Panel.SetZIndex(_stageRightWsImage, 3);

            _stageRightCompactTranslate = new TranslateTransform(0.0, 0.0);
            _stageRightCompactImage = new Image
            {
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                SnapsToDevicePixels = true,
                RenderTransform = _stageRightCompactTranslate,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_stageRightCompactImage, BitmapScalingMode.NearestNeighbor);
            Panel.SetZIndex(_stageRightCompactImage, 4);

            _stageContentClipHost = new Grid
            {
                Background = Brushes.Transparent,
                Clip = _stageOuterClipGeo,
                ClipToBounds = true
            };
            _stageContentClipHost.Children.Add(_stageOpaqueBackdrop);
            _stageContentClipHost.Children.Add(_stageDrawerImage);
            _stageContentClipHost.Children.Add(_stageSeamShadow);
            _stageContentClipHost.Children.Add(_stageRightWsImage);
            _stageContentClipHost.Children.Add(_stageRightCompactImage);

            _stageRimTranslate = new TranslateTransform(0.0, 0.0);
            _stageRimOverlay = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(1.0),
                CornerRadius = new CornerRadius(8.0),
                SnapsToDevicePixels = false,
                IsHitTestVisible = false,
                RenderTransform = _stageRimTranslate
            };
            RenderOptions.SetEdgeMode(_stageRimOverlay, EdgeMode.Unspecified);
            Panel.SetZIndex(_stageRimOverlay, 10);

            _stageRoot = new Grid
            {
                Background = Brushes.Transparent,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true,
                ClipToBounds = true
            };
            _stageRoot.Children.Add(_stageContentClipHost);
            _stageRoot.Children.Add(_stageRimOverlay);

            _animStage = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                Focusable = false,
                IsHitTestVisible = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Content = _stageRoot
            };

            _animStage.SourceInitialized += delegate
            {
                try
                {
                    IntPtr sHwnd = new WindowInteropHelper(_animStage).Handle;
                    if (sHwnd != IntPtr.Zero)
                    {
                        long ex = GetWindowLongPtrCompat(sHwnd, GWL_EXSTYLE).ToInt64();
                        ex |= WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE;
                        SetWindowLongPtrCompat(sHwnd, GWL_EXSTYLE, new IntPtr(ex));
                        // Cloak BEFORE initial presentation so even cold first-show never flashes blank
                        SetWindowCloaked(sHwnd, true);
                        _isStageCloaked = true;
                    }
                }
                catch
                {
                }
            };
        }

        private void PrepareAnimStageCloaked(IntPtr mainHwnd, RECT stagePx, double dipW, double dipH)
        {
            EnsureAnimStage();

            int pxW = Math.Max(1, stagePx.Right - stagePx.Left);
            int pxH = Math.Max(1, stagePx.Bottom - stagePx.Top);
            double sx, sy;
            GetDpiScale(out sx, out sy);
            double dipL = stagePx.Left / sx;
            double dipT = stagePx.Top / sy;

            // Keep _animStage DWM-cloaked BEFORE calling Show() so a reused layered surface can NEVER flash!
            IntPtr existingHwnd = new WindowInteropHelper(_animStage).Handle;
            if (existingHwnd != IntPtr.Zero && !_isStageCloaked)
            {
                SetWindowCloaked(existingHwnd, true);
                _isStageCloaked = true;
            }

            _stageRoot.Width = dipW;
            _stageRoot.Height = dipH;
            _stageContentClipHost.Width = dipW;
            _stageContentClipHost.Height = dipH;

            _animStage.Left = dipL;
            _animStage.Top = dipT;
            _animStage.Width = dipW;
            _animStage.Height = dipH;

            if (!_animStage.IsVisible)
                _animStage.Show();

            IntPtr sHwnd = new WindowInteropHelper(_animStage).Handle;
            if (sHwnd != IntPtr.Zero)
            {
                if (!_isStageCloaked)
                {
                    SetWindowCloaked(sHwnd, true);
                    _isStageCloaked = true;
                }

                IntPtr prev = GetWindow(mainHwnd, GW_HWNDPREV);
                if (prev == sHwnd)
                {
                    SetWindowPos(sHwnd, IntPtr.Zero, stagePx.Left, stagePx.Top, pxW, pxH,
                        SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);
                }
                else
                {
                    IntPtr insertAfter = (prev == IntPtr.Zero) ? HWND_TOP : prev;
                    SetWindowPos(sHwnd, insertAfter, stagePx.Left, stagePx.Top, pxW, pxH,
                        SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);
                }
            }
        }

        private void UncloakAnimStageVisible()
        {
            if (_animStage == null) return;
            IntPtr sHwnd = new WindowInteropHelper(_animStage).Handle;
            if (sHwnd != IntPtr.Zero && _isStageCloaked)
            {
                SafeDwmFlush();
                SetWindowCloaked(sHwnd, false);
                _isStageCloaked = false;
            }
        }

        private void HideAnimStage()
        {
            try
            {
                if (_animStage != null)
                {
                    IntPtr sHwnd = new WindowInteropHelper(_animStage).Handle;
                    if (sHwnd != IntPtr.Zero && !_isStageCloaked)
                    {
                        SetWindowCloaked(sHwnd, true);
                        _isStageCloaked = true;
                        SafeDwmFlush();
                    }
                    if (_animStage.IsVisible)
                        _animStage.Hide();
                }
                if (_stageOpaqueBackdrop != null) _stageOpaqueBackdrop.Visibility = Visibility.Collapsed;
                if (_stageDrawerImage != null) _stageDrawerImage.Source = null;
                if (_stageRightWsImage != null) _stageRightWsImage.Source = null;
                if (_stageRightCompactImage != null) _stageRightCompactImage.Source = null;
                if (_stageRightWsTranslate != null) { _stageRightWsTranslate.X = 0.0; _stageRightWsTranslate.Y = 0.0; }
                if (_stageRightCompactTranslate != null) { _stageRightCompactTranslate.X = 0.0; _stageRightCompactTranslate.Y = 0.0; }
            }
            catch
            {
            }
        }

        private void ConfigureRimOverlay(double x, double y, double w, double h, double cornerR)
        {
            if (_stageRimOverlay == null) return;
            _stageRimTranslate.X = x;
            _stageRimTranslate.Y = y;
            _stageRimOverlay.Width = Math.Max(0.0, w);
            _stageRimOverlay.Height = Math.Max(0.0, h);
            _stageRimOverlay.CornerRadius = new CornerRadius(cornerR);
            _stageRimOverlay.BorderBrush = ResolveWindowRimBrush();
        }

        private void ConfigureSeamShadow(double seamX, double height, double initialOpacity, bool dockOnLeft)
        {
            if (_stageSeamShadow == null) return;
            const double shadowW = 12.0;
            byte edgeAlpha = _isDarkTheme ? (byte)64 : (byte)34;
            LinearGradientBrush grad = new LinearGradientBrush
            {
                StartPoint = new Point(0.0, 0.5),
                EndPoint = new Point(1.0, 0.5)
            };
            if (dockOnLeft)
            {
                grad.GradientStops.Add(new GradientStop(Color.FromArgb(edgeAlpha, 0, 0, 0), 0.0));
                grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
            }
            else
            {
                grad.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0));
                grad.GradientStops.Add(new GradientStop(Color.FromArgb(edgeAlpha, 0, 0, 0), 1.0));
            }
            grad.Freeze();

            _stageSeamShadow.Background = grad;
            _stageSeamShadow.Width = shadowW;
            _stageSeamShadow.Height = height;
            _stageSeamTranslate.X = dockOnLeft ? seamX : Math.Max(0.0, seamX - shadowW);
            _stageSeamTranslate.Y = 0.0;
            _stageSeamShadow.Opacity = initialOpacity;
            _stageSeamShadow.Visibility = Visibility.Visible;
        }

        private Brush ResolveAppBgBrush()
        {
            try
            {
                Brush b = _window.TryFindResource("AppBg") as Brush;
                if (b != null) return b;
            }
            catch
            {
            }
            if (_window.Background != null) return _window.Background;
            SolidColorBrush fallback = new SolidColorBrush(_isDarkTheme ? Color.FromRgb(0x20, 0x20, 0x22) : Color.FromRgb(0xF5, 0xF6, 0xF8));
            fallback.Freeze();
            return fallback;
        }

        /// <summary>
        /// Evaluates cubic-bezier(0.22, 1.0, 0.36, 1.0) — immediate responsive departure,
        /// swift effortless travel, and velvety magnetic cushion landing.
        /// </summary>
        private static double EvalSilkyGlideBezier(double t)
        {
            if (t <= 0.0) return 0.0;
            if (t >= 1.0) return 1.0;

            const double x1 = 0.22;
            const double y1 = 1.0;
            const double x2 = 0.36;
            const double y2 = 1.0;

            double u = t;
            for (int i = 0; i < 6; i++)
            {
                double inv = 1.0 - u;
                double bx = 3.0 * inv * inv * u * x1 + 3.0 * inv * u * u * x2 + u * u * u;
                double dbx = 3.0 * inv * inv * x1 + 6.0 * inv * u * (x2 - x1) + 3.0 * u * u * (1.0 - x2);
                if (Math.Abs(dbx) < 1e-6) break;
                u = Clamp(u - (bx - t) / dbx, 0.0, 1.0);
            }

            double iu = 1.0 - u;
            return Clamp(3.0 * iu * iu * u * y1 + 3.0 * iu * u * u * y2 + u * u * u, 0.0, 1.0);
        }

        private static double SmoothStep(double edge0, double edge1, double x)
        {
            if (edge1 <= edge0) return x >= edge1 ? 1.0 : 0.0;
            double t = Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
            return t * t * (3.0 - 2.0 * t);
        }

        private Color ResolveWindowRimColor(bool isDark)
        {
            try
            {
                SolidColorBrush b = _window.TryFindResource("WindowRimBrush") as SolidColorBrush;
                if (b != null) return b.Color;
            }
            catch
            {
            }
            return isDark ? Color.FromRgb(0x36, 0x36, 0x3C) : Color.FromRgb(0xDD, 0xE0, 0xE7);
        }

        private Brush ResolveWindowRimBrush()
        {
            try
            {
                Brush b = _window.TryFindResource("WindowRimBrush") as Brush;
                if (b != null) return b;
            }
            catch
            {
            }
            SolidColorBrush fallback = new SolidColorBrush(ResolveWindowRimColor(_isDarkTheme));
            fallback.Freeze();
            return fallback;
        }

        private static double SnapToDevicePixel(double dip, double scale)
        {
            if (scale <= 0.01) return Math.Round(dip);
            return Math.Round(dip * scale) / scale;
        }

        private BitmapSource CaptureFullWindowSnapshot(RECT curPx, double sx, double sy)
        {
            try
            {
                // Always flush synchronous layout first so newly rebuilt sidebar icon Paths never render 0x0!
                _window.UpdateLayout();
                Visual captureVisual = (_window.Content as Visual) ?? (Visual)_window;
                if (captureVisual == null) return null;
                int pxW = Math.Max(1, curPx.Right - curPx.Left);
                int pxH = Math.Max(1, curPx.Bottom - curPx.Top);
                RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, 96.0 * sx, 96.0 * sy, PixelFormats.Pbgra32);
                rtb.Render(captureVisual);
                rtb.Freeze();
                return rtb;
            }
            catch
            {
                return null;
            }
        }

        private static BitmapSource SliceBitmap(BitmapSource full, RECT fullPx, RECT slicePx)
        {
            if (full == null) return null;
            try
            {
                int fullW = full.PixelWidth;
                int fullH = full.PixelHeight;
                int desiredW = Math.Max(1, slicePx.Right - slicePx.Left);
                int desiredH = Math.Max(1, slicePx.Bottom - slicePx.Top);

                int cropW = Math.Min(desiredW, fullW);
                int cropH = Math.Min(desiredH, fullH);
                int cropX = Math.Max(0, Math.Min(fullW - cropW, slicePx.Left - fullPx.Left));
                int cropY = Math.Max(0, Math.Min(fullH - cropH, slicePx.Top - fullPx.Top));

                if (cropX == 0 && cropY == 0 && cropW == fullW && cropH == fullH)
                    return full;

                CroppedBitmap cropped = new CroppedBitmap(full, new Int32Rect(cropX, cropY, cropW, cropH));
                cropped.Freeze();
                return cropped;
            }
            catch
            {
                return full;
            }
        }

        private static void SetWindowCloaked(IntPtr hwnd, bool cloak)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int val = cloak ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref val, sizeof(int));
            }
            catch
            {
            }
        }

        private static void SafeDwmFlush()
        {
            try { DwmFlush(); }
            catch { }
        }

        private static IntPtr GetWindowLongPtrCompat(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8)
                return GetWindowLongPtr64(hWnd, nIndex);
            return new IntPtr(GetWindowLong32(hWnd, nIndex));
        }

        private static IntPtr SetWindowLongPtrCompat(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            if (IntPtr.Size == 8)
                return SetWindowLongPtr64(hWnd, nIndex, dwNewLong);
            return new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
        }

        private void ApplyExactPhysicalRect(IntPtr hwnd, RECT pxRect)
        {
            int pxW = Math.Max(1, pxRect.Right - pxRect.Left);
            int pxH = Math.Max(1, pxRect.Bottom - pxRect.Top);
            SetWindowPos(hwnd, IntPtr.Zero, pxRect.Left, pxRect.Top, pxW, pxH,
                SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }

        private void ApplyAtomicWindowRect(Rect dipRect, bool syncBeforeShowOnly)
        {
            IntPtr hwnd = new WindowInteropHelper(_window).Handle;
            if (hwnd != IntPtr.Zero)
            {
                double sx, sy;
                GetDpiScale(out sx, out sy);
                int pxL = (int)Math.Round(dipRect.Left * sx);
                int pxT = (int)Math.Round(dipRect.Top * sy);
                int pxW = Math.Max(1, (int)Math.Round(dipRect.Width * sx));
                int pxH = Math.Max(1, (int)Math.Round(dipRect.Height * sy));
                // Single atomic Win32 resize ONLY — never follow up with _window.Left/Width setters which cause 2nd/3rd Win32 moves!
                SetWindowPos(hwnd, IntPtr.Zero, pxL, pxT, pxW, pxH,
                    SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
                return;
            }

            _window.Left = dipRect.Left;
            _window.Top = dipRect.Top;
            _window.Width = dipRect.Width;
            _window.Height = dipRect.Height;
        }

        public Rect GetCurrentMonitorWorkArea()
        {
            if (DebugWorkAreaOverride.HasValue)
                return DebugWorkAreaOverride.Value;

            double sx, sy;
            GetDpiScale(out sx, out sy);

            IntPtr hwnd = new WindowInteropHelper(_window).Handle;
            IntPtr hMon = IntPtr.Zero;
            if (hwnd != IntPtr.Zero)
            {
                hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            }
            else if (_initialPlaced)
            {
                POINT pt;
                pt.X = (int)Math.Round((_window.Left + GetCurrentWidth() * 0.5) * sx);
                pt.Y = (int)Math.Round((_window.Top + GetCurrentHeight() * 0.5) * sy);
                hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
            }

            if (hMon != IntPtr.Zero)
            {
                MONITORINFOEX mi = new MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                if (GetMonitorInfo(hMon, ref mi))
                {
                    _lastMonitorDevice = mi.szDevice ?? "";
                    return PixelsToDipRect(mi.rcWork, sx, sy);
                }
            }

            return SystemParameters.WorkArea;
        }

        private Rect ResolveStartupWorkArea()
        {
            if (DebugWorkAreaOverride.HasValue)
                return DebugWorkAreaOverride.Value;

            double sx, sy;
            GetDpiScale(out sx, out sy);

            if (!string.IsNullOrWhiteSpace(_lastMonitorDevice))
            {
                List<MonitorDescriptor> all = EnumerateMonitors();
                for (int i = 0; i < all.Count; i++)
                {
                    if (string.Equals(all[i].DeviceName, _lastMonitorDevice, StringComparison.OrdinalIgnoreCase))
                        return PixelsToDipRect(all[i].WorkPx, sx, sy);
                }
            }

            POINT cursor;
            if (GetCursorPos(out cursor))
            {
                IntPtr hMon = MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST);
                if (hMon != IntPtr.Zero)
                {
                    MONITORINFOEX mi = new MONITORINFOEX();
                    mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                    if (GetMonitorInfo(hMon, ref mi))
                    {
                        _lastMonitorDevice = mi.szDevice ?? "";
                        return PixelsToDipRect(mi.rcWork, sx, sy);
                    }
                }
            }

            return SystemParameters.WorkArea;
        }

        private static List<MonitorDescriptor> EnumerateMonitors()
        {
            List<MonitorDescriptor> result = new List<MonitorDescriptor>();
            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr hMon, IntPtr hdc, ref RECT rect, IntPtr data)
                {
                    MONITORINFOEX mi = new MONITORINFOEX();
                    mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                    if (GetMonitorInfo(hMon, ref mi))
                    {
                        result.Add(new MonitorDescriptor
                        {
                            Handle = hMon,
                            WorkPx = mi.rcWork,
                            MonitorPx = mi.rcMonitor,
                            DeviceName = mi.szDevice ?? "",
                            IsPrimary = (mi.dwFlags & 1) != 0
                        });
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch
            {
            }
            return result;
        }

        private void GetDpiScale(out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;
            try
            {
                PresentationSource src = PresentationSource.FromVisual(_window);
                if (src != null && src.CompositionTarget != null)
                {
                    Matrix m = src.CompositionTarget.TransformToDevice;
                    if (m.M11 > 0.25 && m.M22 > 0.25)
                    {
                        scaleX = m.M11;
                        scaleY = m.M22;
                        return;
                    }
                }
            }
            catch
            {
            }

            IntPtr hdc = IntPtr.Zero;
            try
            {
                hdc = GetDC(IntPtr.Zero);
                if (hdc != IntPtr.Zero)
                {
                    int dx = GetDeviceCaps(hdc, LOGPIXELSX);
                    int dy = GetDeviceCaps(hdc, LOGPIXELSY);
                    if (dx > 0) scaleX = dx / 96.0;
                    if (dy > 0) scaleY = dy / 96.0;
                }
            }
            catch
            {
            }
            finally
            {
                if (hdc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, hdc);
            }
        }

        private static Rect PixelsToDipRect(RECT r, double scaleX, double scaleY)
        {
            if (scaleX <= 0.01) scaleX = 1.0;
            if (scaleY <= 0.01) scaleY = 1.0;
            double left = r.Left / scaleX;
            double top = r.Top / scaleY;
            double width = Math.Max(0.0, (r.Right - r.Left) / scaleX);
            double height = Math.Max(0.0, (r.Bottom - r.Top) / scaleY);
            return new Rect(left, top, width, height);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_ERASEBKGND)
            {
                handled = true;
                return new IntPtr(1);
            }
            if (msg == WM_GETMINMAXINFO)
            {
                HandleGetMinMaxInfo(hwnd, lParam);
                return IntPtr.Zero;
            }
            if (msg == WM_DISPLAYCHANGE
                || (msg == WM_SETTINGCHANGE && wParam.ToInt32() == SPI_SETWORKAREA)
                || msg == WM_DPICHANGED)
            {
                _window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    EnsureVisibleInWorkArea();
                }));
            }
            return IntPtr.Zero;
        }

        private void HandleGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
        {
            try
            {
                IntPtr hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (hMon == IntPtr.Zero) return;

                MONITORINFOEX mi = new MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                if (!GetMonitorInfo(hMon, ref mi)) return;

                MINMAXINFO mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
                mmi.ptMaxPosition.X = mi.rcWork.Left - mi.rcMonitor.Left;
                mmi.ptMaxPosition.Y = mi.rcWork.Top - mi.rcMonitor.Top;
                mmi.ptMaxSize.X = mi.rcWork.Right - mi.rcWork.Left;
                mmi.ptMaxSize.Y = mi.rcWork.Bottom - mi.rcWork.Top;
                Marshal.StructureToPtr(mmi, lParam, true);
            }
            catch
            {
            }
        }

        private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_isApplyingBounds || _isTransitioning || !_window.IsLoaded || _window.WindowState != WindowState.Normal)
                return;

            if (_mode == ShellWindowMode.Compact)
            {
                bool changed = false;
                if (e.NewSize.Width >= MinCompactWidth - 1.0 && e.NewSize.Width <= MaxCompactWidth + 1.0)
                {
                    _compactWidth = Clamp(e.NewSize.Width, MinCompactWidth, MaxCompactWidth);
                    _targetWidth = _compactWidth;
                    changed = true;
                    RaiseCompactWidthChanged(_compactWidth);
                }
                if (e.NewSize.Height >= 540.0 && e.NewSize.Height <= 960.0)
                {
                    double unifiedH = Clamp(e.NewSize.Height, 540.0, 960.0);
                    _compactHeight = unifiedH;
                    _lastWorkspaceHeight = unifiedH;
                    _targetHeight = unifiedH;
                    changed = true;
                }
                if (changed) ScheduleSave();
            }
            else
            {
                if (e.NewSize.Width >= 420.0 && e.NewSize.Height >= 320.0)
                {
                    _lastWorkspaceWidth = e.NewSize.Width;
                    _lastWorkspaceHeight = e.NewSize.Height;
                    _compactHeight = Clamp(e.NewSize.Height, 540.0, 960.0);
                    _targetWidth = e.NewSize.Width;
                    _targetHeight = e.NewSize.Height;
                    ScheduleSave();
                }
            }
        }

        private void OnWindowLocationChanged(object sender, EventArgs e)
        {
            if (_isApplyingBounds || _isTransitioning || !_window.IsLoaded || _window.WindowState != WindowState.Normal)
                return;

            try
            {
                IntPtr hwnd = new WindowInteropHelper(_window).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    IntPtr hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                    if (hMon != IntPtr.Zero)
                    {
                        MONITORINFOEX mi = new MONITORINFOEX();
                        mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                        if (GetMonitorInfo(hMon, ref mi) && !string.IsNullOrEmpty(mi.szDevice)
                            && !string.Equals(_lastMonitorDevice, mi.szDevice, StringComparison.OrdinalIgnoreCase))
                        {
                            _lastMonitorDevice = mi.szDevice;
                            ScheduleSave();
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            if (_mode == ShellWindowMode.Compact && _window.WindowState == WindowState.Maximized)
            {
                _window.WindowState = WindowState.Normal;
                return;
            }
            ApplyDwmWindowChrome(_isDarkTheme);
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            ForceRestoreFromCloak();
            if (_animStage != null)
            {
                try { _animStage.Close(); } catch { }
                _animStage = null;
                _stageRoot = null;
                _stageContentClipHost = null;
                _stageOuterClipGeo = null;
                _stageOpaqueBackdrop = null;
                _stageDrawerImage = null;
                _stageDrawerTranslate = null;
                _stageSeamShadow = null;
                _stageSeamTranslate = null;
                _stageRightWsImage = null;
                _stageRightWsTranslate = null;
                _stageRightCompactImage = null;
                _stageRightCompactTranslate = null;
                _stageRimOverlay = null;
                _stageRimTranslate = null;
                _isStageCloaked = false;
            }
            _saveDebounce.Stop();
            PersistWindowLayout(true);
            if (_hwndSource != null && _hookAttached)
            {
                try { _hwndSource.RemoveHook(WndProc); } catch { }
                _hookAttached = false;
            }
        }

        private void ScheduleSave()
        {
            _saveDebounce.Stop();
            _saveDebounce.Start();
        }

        public void PersistWindowLayout(bool forceSave)
        {
            if (_settings == null) return;
            if (_settings.HasLoadError || _settings.MigrationFailed || _settings.IsUsingFallbackDefaults)
                return;
            try
            {
                bool changed = Math.Abs(_settings.CompactWidth - _compactWidth) > 0.5
                    || Math.Abs(_settings.CompactHeight - _compactHeight) > 0.5
                    || Math.Abs(_settings.LastWorkspaceWidth - _lastWorkspaceWidth) > 0.5
                    || Math.Abs(_settings.LastWorkspaceHeight - _lastWorkspaceHeight) > 0.5
                    || !string.Equals(_settings.LastMonitorDeviceName ?? "", _lastMonitorDevice ?? "", StringComparison.OrdinalIgnoreCase);

                if (!changed && !forceSave) return;
                _settings.ApplyWindowLayout(_compactWidth, _compactHeight, _lastWorkspaceWidth, _lastWorkspaceHeight, _lastMonitorDevice, true);
            }
            catch
            {
            }
        }

        private double GetCurrentWidth()
        {
            if (_window.ActualWidth > 1.0) return _window.ActualWidth;
            if (!double.IsNaN(_window.Width) && _window.Width > 1.0) return _window.Width;
            return _mode == ShellWindowMode.Compact ? _compactWidth : _lastWorkspaceWidth;
        }

        private double GetCurrentHeight()
        {
            if (_window.ActualHeight > 1.0) return _window.ActualHeight;
            if (!double.IsNaN(_window.Height) && _window.Height > 1.0) return _window.Height;
            return 760.0;
        }

        private static double SafeDouble(double val, double fallback)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return fallback;
            return val;
        }

        private static double Clamp(double val, double min, double max)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return min;
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private void PersistDockSide(ShellDockSide side)
        {
            if (_settings == null) return;
            if (_settings.HasLoadError || _settings.MigrationFailed || _settings.IsUsingFallbackDefaults)
                return;
            try
            {
                string formatted = FormatDockSide(side);
                if (!string.Equals(_settings.LayoutDockSide, formatted, StringComparison.OrdinalIgnoreCase))
                    _settings.ApplyLayoutDockSide(formatted, true);
            }
            catch
            {
            }
        }

        private void RaiseModeChanged(ShellWindowMode mode)
        {
            Action<ShellWindowMode> h = ModeChanged;
            if (h != null) h(mode);
        }

        private void RaiseTransitionCompleted(ShellWindowMode mode)
        {
            Action<ShellWindowMode> h = TransitionCompleted;
            if (h != null) h(mode);
        }

        private void RaiseCompactWidthChanged(double width)
        {
            Action<double> h = CompactWidthChanged;
            if (h != null) h(width);
        }

        private void RaiseDockSideChanged(ShellDockSide side)
        {
            Action<ShellDockSide> h = DockSideChanged;
            if (h != null) h(side);
        }

        private void RaiseDockSideTransitionCompleted(ShellDockSide side)
        {
            Action<ShellDockSide> h = DockSideTransitionCompleted;
            if (h != null) h(side);
        }
    }
}
