using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Toolbox.Core
{
    public enum ToastLevel
    {
        Info,
        Success,
        Warning,
        Error
    }

    public enum FieldValidationState
    {
        Normal,
        Error,
        Missing,
        Warning,
        AiPrefill,
        Success
    }

    public enum DialogActionResult
    {
        None,
        Confirm,
        Secondary,
        Cancel
    }

    public sealed class DialogOptions
    {
        public string Title { get; set; }
        public string Message { get; set; }
        public string Detail { get; set; }
        public ToastLevel Level { get; set; }
        public string ConfirmText { get; set; }
        public string CancelText { get; set; }
        public string SecondaryText { get; set; }
        public bool IsDanger { get; set; }
        public bool ShowCancel { get; set; }
        public FrameworkElement CustomContent { get; set; }
        public double MinWidth { get; set; }
        public double MaxWidth { get; set; }

        public DialogOptions()
        {
            Title = "提示";
            Message = "";
            Detail = "";
            Level = ToastLevel.Info;
            ConfirmText = "确认";
            CancelText = "取消";
            SecondaryText = "";
            IsDanger = false;
            ShowCancel = true;
            MinWidth = 360;
            MaxWidth = 480;
        }
    }

    /// <summary>
    /// Non-blocking inline contextual banner (7.0 R=16 soft pill surface, semantic icon + message + optional action).
    /// Used for "校验条件已更改 重新校验", unsaved change notices, and AI prefill/missing hints.
    /// </summary>
    public sealed class InlineBanner : Border
    {
        private readonly Border _iconSlot;
        private readonly TextBlock _messageText;
        private readonly Button _actionBtn;
        private readonly Button _closeBtn;
        private Action _currentAction;

        public bool IsBannerVisible
        {
            get { return Visibility == Visibility.Visible; }
        }

        public InlineBanner()
        {
            UiTheme.EnsureLoaded();
            CornerRadius = new CornerRadius(14);
            BorderThickness = new Thickness(1);
            Padding = new Thickness(12, 8, 10, 8);
            Visibility = Visibility.Collapsed;
            SnapsToDevicePixels = true;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _iconSlot = new Border();
            _iconSlot.Width = 16;
            _iconSlot.Height = 16;
            _iconSlot.Margin = new Thickness(0, 0, 8, 0);
            _iconSlot.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_iconSlot, 0);
            grid.Children.Add(_iconSlot);

            _messageText = new TextBlock();
            _messageText.FontSize = 12.5;
            _messageText.TextWrapping = TextWrapping.Wrap;
            _messageText.VerticalAlignment = VerticalAlignment.Center;
            _messageText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            Grid.SetColumn(_messageText, 1);
            grid.Children.Add(_messageText);

            _actionBtn = new Button();
            _actionBtn.Visibility = Visibility.Collapsed;
            _actionBtn.Margin = new Thickness(10, 0, 0, 0);
            _actionBtn.Height = 28;
            _actionBtn.Padding = new Thickness(12, 0, 12, 0);
            _actionBtn.FontSize = 12;
            Style secCompact = UiTheme.StyleOf("SecondaryButtonCompact");
            if (secCompact != null) _actionBtn.Style = secCompact;
            _actionBtn.Click += delegate
            {
                Action cb = _currentAction;
                if (cb != null) cb();
            };
            Grid.SetColumn(_actionBtn, 2);
            grid.Children.Add(_actionBtn);

            _closeBtn = new Button();
            _closeBtn.Visibility = Visibility.Collapsed;
            _closeBtn.Margin = new Thickness(6, 0, 0, 0);
            Style iconCompact = UiTheme.StyleOf("IconButtonCompact");
            if (iconCompact != null) _closeBtn.Style = iconCompact;
            UiTheme.ConfigureIconButton(_closeBtn, "IconGeoClose", 12, "关闭提示", null, "IconDefaultBrush");
            _closeBtn.Click += delegate { Hide(); };
            Grid.SetColumn(_closeBtn, 3);
            grid.Children.Add(_closeBtn);

            Child = grid;
        }

        public void Show(string message, ToastLevel level, string actionText, Action onAction, bool dismissible)
        {
            string bgKey;
            string borderKey;
            string iconBrushKey;
            string iconGeoKey;
            UiFeedback.GetSemanticVisuals(level, out bgKey, out borderKey, out iconBrushKey, out iconGeoKey);

            SetResourceReference(Border.BackgroundProperty, bgKey);
            SetResourceReference(Border.BorderBrushProperty, borderKey);
            _iconSlot.Child = UiTheme.BuildStrokeIcon(iconGeoKey, 16, iconBrushKey);
            _messageText.Text = message ?? "";
            AutomationProperties.SetName(this, message ?? "");

            _currentAction = onAction;
            if (!string.IsNullOrEmpty(actionText) && onAction != null)
            {
                _actionBtn.Content = actionText;
                _actionBtn.Visibility = Visibility.Visible;
            }
            else
            {
                _actionBtn.Visibility = Visibility.Collapsed;
            }

            _closeBtn.Visibility = dismissible ? Visibility.Visible : Visibility.Collapsed;

            if (Visibility != Visibility.Visible)
            {
                UiMotion.SlideFadeIn(this, 0, -4, UiMotion.ToggleTabMs);
            }
        }

        public void Show(string message, ToastLevel level, string actionText, Action onAction)
        {
            Show(message, level, actionText, onAction, false);
        }

        public void Show(string message, ToastLevel level)
        {
            Show(message, level, null, null, false);
        }

        public void Hide()
        {
            if (Visibility != Visibility.Visible) return;
            UiMotion.SlideFadeOut(this, 0, -4, UiMotion.ToggleTabMs, true);
        }
    }

    /// <summary>
    /// Unified panel/global loading overlay (7.0 R=16 neutral card + real progress bar + optional cancel).
    /// </summary>
    public sealed class LoadingOverlay : Border
    {
        private readonly TextBlock _statusText;
        private readonly ProgressBar _progressBar;
        private readonly Button _cancelBtn;
        private Action _onCancel;

        public LoadingOverlay()
        {
            UiTheme.EnsureLoaded();
            SetResourceReference(Border.BackgroundProperty, "OverlayBackdropBrush");
            CornerRadius = new CornerRadius(16);
            Visibility = Visibility.Collapsed;
            IsHitTestVisible = true;
            Panel.SetZIndex(this, 900);

            var card = new Border();
            card.CornerRadius = new CornerRadius(16);
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(24, 18, 24, 18);
            card.MinWidth = 220;
            card.MaxWidth = 340;
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceElevatedBg");
            card.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            card.Effect = new DropShadowEffect
            {
                BlurRadius = 18,
                ShadowDepth = 4,
                Direction = 270,
                Opacity = 0.24,
                Color = UiTheme.ColorOf("ShadowColor")
            };

            var stack = new StackPanel();
            stack.Orientation = Orientation.Vertical;
            stack.HorizontalAlignment = HorizontalAlignment.Center;

            FrameworkElement spinner = UiFeedback.CreateSpinner(22, "TextPrimaryBrush", 2.0);
            spinner.HorizontalAlignment = HorizontalAlignment.Center;
            spinner.Margin = new Thickness(0, 0, 0, 12);
            stack.Children.Add(spinner);

            _statusText = new TextBlock();
            _statusText.Text = "正在处理…";
            _statusText.FontSize = 13;
            _statusText.FontWeight = FontWeights.Normal;
            _statusText.TextAlignment = TextAlignment.Center;
            _statusText.TextWrapping = TextWrapping.Wrap;
            _statusText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            stack.Children.Add(_statusText);

            _progressBar = new ProgressBar();
            _progressBar.Minimum = 0.0;
            _progressBar.Maximum = 1.0;
            _progressBar.Value = 0.0;
            _progressBar.Height = 4;
            _progressBar.Width = 180;
            _progressBar.Margin = new Thickness(0, 10, 0, 0);
            _progressBar.Visibility = Visibility.Collapsed;
            stack.Children.Add(_progressBar);

            _cancelBtn = new Button();
            _cancelBtn.Content = "停止";
            _cancelBtn.Margin = new Thickness(0, 14, 0, 0);
            _cancelBtn.HorizontalAlignment = HorizontalAlignment.Center;
            _cancelBtn.Visibility = Visibility.Collapsed;
            Style secCompact = UiTheme.StyleOf("SecondaryButtonCompact");
            if (secCompact != null) _cancelBtn.Style = secCompact;
            _cancelBtn.Click += delegate
            {
                Action cb = _onCancel;
                if (cb != null) cb();
            };
            stack.Children.Add(_cancelBtn);

            card.Child = stack;
            Child = card;
        }

        public void Show(string message, bool showCancel, Action onCancel)
        {
            _statusText.Text = string.IsNullOrEmpty(message) ? "正在处理…" : message;
            _progressBar.Visibility = Visibility.Collapsed;
            _onCancel = onCancel;
            _cancelBtn.Visibility = (showCancel && onCancel != null) ? Visibility.Visible : Visibility.Collapsed;
            if (Visibility != Visibility.Visible)
            {
                UiMotion.FadeIn(this, UiMotion.ToggleTabMs);
            }
        }

        public void Show(string message)
        {
            Show(message, false, null);
        }

        public void UpdateMessage(string message, double? progress01)
        {
            if (!string.IsNullOrEmpty(message))
            {
                _statusText.Text = message;
            }
            if (progress01.HasValue)
            {
                double val = progress01.Value;
                if (val < 0.0) val = 0.0;
                if (val > 1.0) val = 1.0;
                _progressBar.IsIndeterminate = false;
                _progressBar.Value = val;
                _progressBar.Visibility = Visibility.Visible;
            }
        }

        public void Hide()
        {
            _onCancel = null;
            if (Visibility != Visibility.Visible) return;
            UiMotion.FadeOut(this, UiMotion.ToggleTabMs, true);
        }
    }

    /// <summary>
    /// 7.0 Unified Feedback Library:
    /// - Top-center non-blocking toast stack below the title bar (never overlaps sidebars, composer, or bottom CTA),
    ///   max 2 concurrent, coalescing updates for the same task, clean auto-dismiss for all normal toasts
    ///   (Success/Info 2.5s, Warning 3.5s, Error 4.5s; pauses while hovered and resumes ~1.5s on leave).
    /// - Unified neutral R=16 dialogs with diagnostic details &amp; copy action.
    /// - InlineBanner, LoadingOverlay, Button loading guard, Input validation &amp; AI prefill markers.
    /// </summary>
    public static class UiFeedback
    {
        public const int MaxVisibleToasts = 2;
        public const int DefaultSuccessDurationMs = 2500;
        public const int DefaultInfoDurationMs = 2500;
        public const int DefaultWarningDurationMs = 3500;
        public const int DefaultErrorDurationMs = 4500;

        private sealed class ButtonLoadingSnapshot
        {
            public object OriginalContent;
            public object OriginalTag;
            public bool OriginalIsEnabled;
            public bool OriginalIsHitTestVisible;
            public bool IsLoading;
        }

        private sealed class ToastEntry
        {
            public string CoalesceKey;
            public Border Card;
            public Action StopTimer;
        }

        private sealed class WindowToastHostState
        {
            public StackPanel Stack;
            public readonly List<ToastEntry> Entries = new List<ToastEntry>();
        }

        private static readonly ConditionalWeakTable<Button, ButtonLoadingSnapshot> ButtonStates =
            new ConditionalWeakTable<Button, ButtonLoadingSnapshot>();

        private static readonly ConditionalWeakTable<Window, WindowToastHostState> WindowToastHosts =
            new ConditionalWeakTable<Window, WindowToastHostState>();

        public static ToastLevel ParseToastLevel(string level)
        {
            if (string.IsNullOrWhiteSpace(level)) return ToastLevel.Info;
            string s = level.Trim().ToLowerInvariant();
            if (s == "success" || s == "ok" || s == "done") return ToastLevel.Success;
            if (s == "warning" || s == "warn") return ToastLevel.Warning;
            if (s == "error" || s == "danger" || s == "fail" || s == "failed") return ToastLevel.Error;
            return ToastLevel.Info;
        }

        internal static void GetSemanticVisuals(
            ToastLevel level,
            out string softBgKey,
            out string borderKey,
            out string iconBrushKey,
            out string iconGeoKey)
        {
            switch (level)
            {
                case ToastLevel.Success:
                    softBgKey = "SuccessSoftBrush";
                    borderKey = "SuccessBorderBrush";
                    iconBrushKey = "SuccessBrush";
                    iconGeoKey = "IconGeoCheckCircle";
                    break;
                case ToastLevel.Warning:
                    softBgKey = "WarningSoftBrush";
                    borderKey = "WarningBorderBrush";
                    iconBrushKey = "WarningBrush";
                    iconGeoKey = "IconGeoAlert";
                    break;
                case ToastLevel.Error:
                    softBgKey = "DangerSoftBrush";
                    borderKey = "DangerBorderBrush";
                    iconBrushKey = "DangerBrush";
                    iconGeoKey = "IconGeoErrorCircle";
                    break;
                default:
                    softBgKey = "InfoSoftBrush";
                    borderKey = "InfoBorderBrush";
                    iconBrushKey = "InfoBrush";
                    iconGeoKey = "IconGeoInfoCircle";
                    break;
            }
        }

        private static Window ResolveOwnerWindow(Window explicitOwner)
        {
            if (explicitOwner != null && explicitOwner.IsLoaded) return explicitOwner;
            if (Application.Current != null)
            {
                for (int i = 0; i < Application.Current.Windows.Count; i++)
                {
                    Window w = Application.Current.Windows[i];
                    if (w != null && w.IsActive && w.IsLoaded) return w;
                }
                if (Application.Current.MainWindow != null && Application.Current.MainWindow.IsLoaded)
                    return Application.Current.MainWindow;
            }
            return explicitOwner;
        }

        private static Grid FindRootGrid(Window window)
        {
            if (window == null) return null;
            Grid direct = window.Content as Grid;
            if (direct != null) return direct;
            Border b = window.Content as Border;
            if (b != null)
            {
                Grid inner = b.Child as Grid;
                if (inner != null) return inner;
            }
            return null;
        }

        // ==================== Toast Host & Coalesced Queue (Max 2, Top-Center, Hover-Pause Auto-Dismiss) ====================

        public static void AttachToastHost(Window window, Panel overlayLayer)
        {
            if (window == null) return;
            UiTheme.EnsureLoaded();

            WindowToastHostState existing;
            if (WindowToastHosts.TryGetValue(window, out existing) && existing != null && existing.Stack != null)
                return;

            Panel hostPanel = overlayLayer ?? FindRootGrid(window);
            if (hostPanel == null) return;

            // Top-center anchor cleanly below the 42-44px title bar so toasts never overlap
            // sidebars, bottom CTA buttons, or the AI composer.
            var stack = new StackPanel();
            stack.Orientation = Orientation.Vertical;
            stack.HorizontalAlignment = HorizontalAlignment.Center;
            stack.VerticalAlignment = VerticalAlignment.Top;
            stack.Margin = new Thickness(16, 50, 16, 16);
            stack.MaxWidth = 420;
            stack.IsHitTestVisible = true;
            Panel.SetZIndex(stack, 9999);

            if (hostPanel is Grid)
            {
                Grid.SetRow(stack, 0);
                Grid.SetColumn(stack, 0);
                Grid.SetRowSpan(stack, 99);
                Grid.SetColumnSpan(stack, 99);
            }

            hostPanel.Children.Add(stack);
            var state = new WindowToastHostState { Stack = stack };
            WindowToastHosts.Add(window, state);
        }

        public static void AttachToastHost(Window window)
        {
            AttachToastHost(window, null);
        }

        /// <summary>
        /// Allows ShellLayoutController or active tool views to fine-tune the toast anchor margin
        /// (e.g., compact mode above bottom composer vs workspace mode avoiding bottom-right CTA).
        /// </summary>
        public static void SetToastHostMargin(Window window, Thickness margin)
        {
            Window target = ResolveOwnerWindow(window);
            if (target == null) return;
            WindowToastHostState state;
            if (WindowToastHosts.TryGetValue(target, out state) && state != null && state.Stack != null)
            {
                state.Stack.Margin = margin;
            }
        }

        private static string ComputeCoalesceKey(string explicitKey, string message, ToastLevel level)
        {
            if (!string.IsNullOrWhiteSpace(explicitKey))
            {
                return explicitKey.Trim().ToLowerInvariant();
            }
            string raw = (message ?? "").Trim();
            int colon = raw.IndexOf('：');
            if (colon < 0) colon = raw.IndexOf(':');
            if (colon >= 2 && colon <= 24)
            {
                return level.ToString() + ":" + raw.Substring(0, colon).Trim();
            }
            return level.ToString() + ":" + raw;
        }

        private static int ResolveDefaultDurationMs(ToastLevel level, bool hasAction)
        {
            switch (level)
            {
                case ToastLevel.Error:
                    return hasAction ? 5000 : DefaultErrorDurationMs;
                case ToastLevel.Warning:
                    return hasAction ? 4500 : DefaultWarningDurationMs;
                default:
                    return hasAction ? 3200 : DefaultSuccessDurationMs;
            }
        }

        public static void ShowToast(
            string message,
            ToastLevel level,
            int durationMs,
            string actionText,
            Action onAction,
            Window owner,
            string coalesceKey)
        {
            if (string.IsNullOrEmpty(message)) return;

            Dispatcher dispatcher = (owner != null ? owner.Dispatcher : null)
                ?? (Application.Current != null ? Application.Current.Dispatcher : null);

            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(delegate
                {
                    ShowToast(message, level, durationMs, actionText, onAction, owner, coalesceKey);
                }));
                return;
            }

            UiTheme.EnsureLoaded();
            Window targetWindow = ResolveOwnerWindow(owner);
            WindowToastHostState state = null;
            if (targetWindow != null)
            {
                if (!WindowToastHosts.TryGetValue(targetWindow, out state))
                {
                    AttachToastHost(targetWindow, null);
                    WindowToastHosts.TryGetValue(targetWindow, out state);
                }
            }

            // All normal toasts auto-dismiss cleanly unless caller explicitly requests sticky via durationMs < 0.
            // Hovering pauses the timer so users can read or click comfortably.
            bool hasAction = !string.IsNullOrEmpty(actionText) && onAction != null;
            bool isSticky = (durationMs < 0);
            int effectiveDuration = isSticky
                ? 0
                : (durationMs > 0 ? durationMs : ResolveDefaultDurationMs(level, hasAction));

            if (state == null || state.Stack == null)
            {
                ShowFloatingToastFallback(message, level, effectiveDuration, actionText, onAction);
                return;
            }

            // Adapt MaxWidth gracefully across narrow 360px AI mode, SettingsWindow, and wide Workspace
            double avail = targetWindow != null && targetWindow.ActualWidth > 120
                ? Math.Max(220.0, Math.Min(420.0, targetWindow.ActualWidth - 72.0))
                : 340.0;
            state.Stack.MaxWidth = avail;

            string key = ComputeCoalesceKey(coalesceKey, message, level);

            // Coalesce existing toast for the same task/key
            for (int i = state.Entries.Count - 1; i >= 0; i--)
            {
                ToastEntry existing = state.Entries[i];
                if (string.Equals(existing.CoalesceKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    if (existing.StopTimer != null) existing.StopTimer();
                    state.Entries.RemoveAt(i);
                    state.Stack.Children.Remove(existing.Card);
                }
            }

            // Enforce max 2 visible concurrent toasts (evict oldest)
            while (state.Entries.Count >= MaxVisibleToasts)
            {
                int removeIdx = 0;
                ToastEntry oldest = state.Entries[removeIdx];
                if (oldest.StopTimer != null) oldest.StopTimer();
                state.Entries.RemoveAt(removeIdx);
                state.Stack.Children.Remove(oldest.Card);
            }

            ToastEntry entry = new ToastEntry();
            entry.CoalesceKey = key;

            Action stopTimer;
            Border toastCard = BuildToastCard(
                message,
                level,
                effectiveDuration,
                actionText,
                onAction,
                delegate(Border card)
                {
                    state.Entries.Remove(entry);
                    UiMotion.SlideFadeOut(card, 0, -8, UiMotion.ToggleTabMs, false, delegate
                    {
                        state.Stack.Children.Remove(card);
                    });
                },
                out stopTimer);

            entry.Card = toastCard;
            entry.StopTimer = stopTimer;
            state.Entries.Add(entry);
            state.Stack.Children.Add(toastCard);
            UiMotion.SlideFadeIn(toastCard, 0, -8, UiMotion.ToggleTabMs);
        }

        public static void ShowToast(
            string message,
            ToastLevel level,
            int durationMs,
            string actionText,
            Action onAction,
            Window owner)
        {
            ShowToast(message, level, durationMs, actionText, onAction, owner, null);
        }

        public static void ShowToast(string message, ToastLevel level)
        {
            ShowToast(message, level, 0, null, null, null, null);
        }

        public static void ShowToast(string message, string level)
        {
            ShowToast(message, ParseToastLevel(level), 0, null, null, null, null);
        }

        public static void ShowToast(string message, string level, int durationMs, string actionText, Action onAction, Window owner)
        {
            ShowToast(message, ParseToastLevel(level), durationMs, actionText, onAction, owner, null);
        }

        public static void ToastInfo(string message, Window owner) { ShowToast(message, ToastLevel.Info, DefaultInfoDurationMs, null, null, owner, null); }
        public static void ToastInfo(string message) { ShowToast(message, ToastLevel.Info, DefaultInfoDurationMs, null, null, null, null); }
        public static void ToastSuccess(string message, Window owner) { ShowToast(message, ToastLevel.Success, DefaultSuccessDurationMs, null, null, owner, null); }
        public static void ToastSuccess(string message) { ShowToast(message, ToastLevel.Success, DefaultSuccessDurationMs, null, null, null, null); }
        public static void ToastWarning(string message, Window owner) { ShowToast(message, ToastLevel.Warning, DefaultWarningDurationMs, null, null, owner, null); }
        public static void ToastWarning(string message) { ShowToast(message, ToastLevel.Warning, DefaultWarningDurationMs, null, null, null, null); }
        public static void ToastError(string message, Window owner) { ShowToast(message, ToastLevel.Error, DefaultErrorDurationMs, null, null, owner, null); }
        public static void ToastError(string message) { ShowToast(message, ToastLevel.Error, DefaultErrorDurationMs, null, null, null, null); }

        private static Border BuildToastCard(
            string message,
            ToastLevel level,
            int durationMs,
            string actionText,
            Action onAction,
            Action<Border> onDismiss,
            out Action stopTimer)
        {
            stopTimer = null;
            string softBgKey;
            string borderKey;
            string iconBrushKey;
            string iconGeoKey;
            GetSemanticVisuals(level, out softBgKey, out borderKey, out iconBrushKey, out iconGeoKey);

            var card = new Border();
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.CornerRadius = new CornerRadius(12);
            card.BorderThickness = new Thickness(1);
            card.Margin = new Thickness(6, 4, 6, 6);
            card.ClipToBounds = false;
            card.SnapsToDevicePixels = true;
            card.SetResourceReference(Border.BackgroundProperty, "ToastBg");
            card.SetResourceReference(Border.BorderBrushProperty, level == ToastLevel.Error || level == ToastLevel.Warning ? borderKey : "MenuBorderBrush");
            card.Effect = new DropShadowEffect
            {
                BlurRadius = 12,
                ShadowDepth = 2,
                Direction = 270,
                Opacity = 0.16,
                Color = UiTheme.ColorOf("ShadowColor")
            };
            AutomationProperties.SetName(card, message ?? "");

            var contentRow = new Grid();
            contentRow.Margin = new Thickness(12, 10, 8, 10);
            contentRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            contentRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            contentRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            contentRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement icon = UiTheme.BuildStrokeIcon(iconGeoKey, 16, iconBrushKey);
            icon.Margin = new Thickness(0, 1, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(icon, 0);
            contentRow.Children.Add(icon);

            var text = new TextBlock();
            text.Text = message ?? "";
            text.FontSize = 13;
            text.TextWrapping = TextWrapping.Wrap;
            text.VerticalAlignment = VerticalAlignment.Center;
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            Grid.SetColumn(text, 1);
            contentRow.Children.Add(text);

            bool dismissed = false;
            DispatcherTimer timer = null;

            Action closeNow = delegate
            {
                if (dismissed) return;
                dismissed = true;
                if (timer != null) timer.Stop();
                if (onDismiss != null) onDismiss(card);
            };

            if (!string.IsNullOrEmpty(actionText) && onAction != null)
            {
                var actionBtn = new Button();
                actionBtn.Content = actionText;
                actionBtn.Margin = new Thickness(8, 0, 2, 0);
                actionBtn.Height = 26;
                actionBtn.Padding = new Thickness(10, 0, 10, 0);
                actionBtn.FontSize = 12;
                Style secCompact = UiTheme.StyleOf("SecondaryButtonCompact");
                if (secCompact != null) actionBtn.Style = secCompact;
                actionBtn.Click += delegate
                {
                    closeNow();
                    onAction();
                };
                Grid.SetColumn(actionBtn, 2);
                contentRow.Children.Add(actionBtn);
            }

            var closeBtn = new Button();
            closeBtn.Margin = new Thickness(4, 0, 0, 0);
            closeBtn.VerticalAlignment = VerticalAlignment.Top;
            Style iconCompact = UiTheme.StyleOf("IconButtonCompact");
            if (iconCompact != null) closeBtn.Style = iconCompact;
            UiTheme.ConfigureIconButton(closeBtn, "IconGeoClose", 11, "关闭通知", null, "IconMutedBrush");
            closeBtn.Click += delegate { closeNow(); };
            Grid.SetColumn(closeBtn, 3);
            contentRow.Children.Add(closeBtn);

            card.Child = contentRow;

            if (durationMs > 0)
            {
                timer = new DispatcherTimer();
                timer.Interval = TimeSpan.FromMilliseconds(durationMs);
                timer.Tick += delegate { closeNow(); };
                timer.Start();

                stopTimer = delegate
                {
                    dismissed = true;
                    if (timer != null) timer.Stop();
                };

                card.MouseEnter += delegate
                {
                    if (timer != null) timer.Stop();
                };
                card.MouseLeave += delegate
                {
                    if (dismissed || timer == null) return;
                    timer.Interval = TimeSpan.FromMilliseconds(1500);
                    timer.Start();
                };
            }
            else
            {
                stopTimer = delegate { dismissed = true; };
            }

            return card;
        }

        private static void ShowFloatingToastFallback(string message, ToastLevel level, int durationMs, string actionText, Action onAction)
        {
            var win = new Window();
            win.WindowStyle = WindowStyle.None;
            win.AllowsTransparency = true;
            win.Background = Brushes.Transparent;
            win.ShowInTaskbar = false;
            win.ShowActivated = false;
            win.Topmost = true;
            win.SizeToContent = SizeToContent.WidthAndHeight;
            win.ResizeMode = ResizeMode.NoResize;
            UiTheme.AttachDictionary(win.Resources);

            Action fallbackStop;
            Border card = BuildToastCard(message, level, durationMs, actionText, onAction, delegate
            {
                try { win.Close(); } catch { }
            }, out fallbackStop);
            card.Width = 320;
            card.Margin = new Thickness(12);
            win.Content = card;

            Rect work = SystemParameters.WorkArea;
            win.Loaded += delegate
            {
                win.Left = work.Left + Math.Round((work.Width - win.ActualWidth) * 0.5);
                win.Top = work.Top + 18;
                UiMotion.SlideFadeIn(card, 0, -8, UiMotion.ToggleTabMs);
            };
            win.Show();
        }

        // ==================== Custom Modal Dialog / Confirm / Alert / Prompt (7.0 Neutral Grayscale + Copy Diagnostics) ====================

        public static DialogActionResult ShowDialog(Window owner, DialogOptions options)
        {
            if (options == null) options = new DialogOptions();
            UiTheme.EnsureLoaded();
            Window targetOwner = ResolveOwnerWindow(owner);

            Border ownerDimmer = null;
            Grid ownerGrid = FindRootGrid(targetOwner);
            if (ownerGrid != null)
            {
                ownerDimmer = new Border();
                ownerDimmer.SetResourceReference(Border.BackgroundProperty, "OverlayBackdropBrush");
                ownerDimmer.Opacity = 0.0;
                ownerDimmer.IsHitTestVisible = true;
                Panel.SetZIndex(ownerDimmer, 9500);
                Grid.SetRow(ownerDimmer, 0);
                Grid.SetColumn(ownerDimmer, 0);
                Grid.SetRowSpan(ownerDimmer, 99);
                Grid.SetColumnSpan(ownerDimmer, 99);
                ownerGrid.Children.Add(ownerDimmer);
                UiMotion.FadeIn(ownerDimmer, UiMotion.ToggleTabMs);
            }

            DialogActionResult result = DialogActionResult.None;

            var dlg = new Window();
            dlg.Title = options.Title ?? "提示";
            dlg.WindowStyle = WindowStyle.None;
            dlg.AllowsTransparency = true;
            dlg.Background = Brushes.Transparent;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.SizeToContent = SizeToContent.WidthAndHeight;
            dlg.ShowInTaskbar = (targetOwner == null);
            dlg.FontFamily = UiTheme.ResolveUiFontFamily();
            dlg.FontSize = 13.5;
            dlg.UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(dlg, TextFormattingMode.Display);

            if (targetOwner != null)
            {
                dlg.Owner = targetOwner;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            UiTheme.AttachDictionary(dlg.Resources);

            string softBgKey;
            string borderKey;
            string iconBrushKey;
            string iconGeoKey;
            GetSemanticVisuals(options.IsDanger ? ToastLevel.Error : options.Level,
                out softBgKey, out borderKey, out iconBrushKey, out iconGeoKey);

            var card = new Border();
            card.Margin = new Thickness(18);
            card.MinWidth = options.MinWidth > 0 ? options.MinWidth : 360;
            card.MaxWidth = options.MaxWidth > 0 ? options.MaxWidth : 480;
            card.CornerRadius = new CornerRadius(16);
            card.BorderThickness = new Thickness(1);
            card.ClipToBounds = false;
            card.SnapsToDevicePixels = true;
            card.SetResourceReference(Border.BackgroundProperty, "SurfaceElevatedBg");
            card.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            card.Effect = new DropShadowEffect
            {
                BlurRadius = 26,
                ShadowDepth = 8,
                Direction = 270,
                Opacity = 0.28,
                Color = UiTheme.ColorOf("ShadowColor")
            };

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Body
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // Header (Unified neutral background, no heavy divider)
            var header = new Grid();
            header.Margin = new Thickness(20, 18, 14, 6);
            header.Background = Brushes.Transparent;
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { dlg.DragMove(); } catch { }
                }
            };

            FrameworkElement headerIcon = UiTheme.BuildStrokeIcon(iconGeoKey, 18, iconBrushKey);
            headerIcon.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(headerIcon, 0);
            header.Children.Add(headerIcon);

            var titleText = new TextBlock();
            titleText.Text = options.Title ?? "提示";
            titleText.FontSize = 15;
            titleText.FontWeight = FontWeights.Medium;
            titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            Grid.SetColumn(titleText, 1);
            header.Children.Add(titleText);

            var closeBtn = new Button();
            Style iconCompact = UiTheme.StyleOf("IconButtonCompact");
            if (iconCompact != null) closeBtn.Style = iconCompact;
            UiTheme.ConfigureIconButton(closeBtn, "IconGeoClose", 12, "关闭对话框", "Esc", "IconDefaultBrush");
            closeBtn.Click += delegate
            {
                result = DialogActionResult.Cancel;
                dlg.DialogResult = false;
            };
            Grid.SetColumn(closeBtn, 2);
            header.Children.Add(closeBtn);

            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Body
            var body = new StackPanel();
            body.Margin = new Thickness(20, 8, 20, 16);

            if (!string.IsNullOrEmpty(options.Message))
            {
                var msgText = new TextBlock();
                msgText.Text = options.Message;
                msgText.FontSize = 13.5;
                msgText.LineHeight = 21;
                msgText.TextWrapping = TextWrapping.Wrap;
                msgText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                body.Children.Add(msgText);
            }

            if (!string.IsNullOrEmpty(options.Detail))
            {
                var detailBox = new Border();
                detailBox.CornerRadius = new CornerRadius(12);
                detailBox.BorderThickness = new Thickness(0);
                detailBox.Padding = new Thickness(12, 10, 10, 10);
                detailBox.Margin = new Thickness(0, 12, 0, 0);
                detailBox.SetResourceReference(Border.BackgroundProperty, "InputBg");

                var detailGrid = new Grid();
                detailGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                detailGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var detailTop = new Grid();
                detailTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                detailTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var detailLabel = new TextBlock();
                detailLabel.Text = "诊断详情";
                detailLabel.FontSize = 11.5;
                detailLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                Grid.SetColumn(detailLabel, 0);
                detailTop.Children.Add(detailLabel);

                var copyBtn = new Button();
                copyBtn.Content = "复制详情";
                copyBtn.Height = 24;
                copyBtn.FontSize = 11.5;
                copyBtn.Padding = new Thickness(8, 0, 8, 0);
                Style ghostCompact = UiTheme.StyleOf("GhostButtonCompact");
                if (ghostCompact != null) copyBtn.Style = ghostCompact;
                string detailPayload = options.Detail;
                copyBtn.Click += delegate
                {
                    try
                    {
                        Clipboard.SetText(detailPayload ?? "");
                        copyBtn.Content = "已复制";
                    }
                    catch { }
                };
                Grid.SetColumn(copyBtn, 1);
                detailTop.Children.Add(copyBtn);

                Grid.SetRow(detailTop, 0);
                detailGrid.Children.Add(detailTop);

                var detailScroll = new ScrollViewer();
                detailScroll.MaxHeight = 140;
                detailScroll.Margin = new Thickness(0, 6, 0, 0);
                detailScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                detailScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

                var detailText = new TextBlock();
                detailText.Text = options.Detail;
                detailText.FontSize = 12;
                detailText.FontFamily = new FontFamily("Consolas, Segoe UI, Microsoft YaHei UI");
                detailText.TextWrapping = TextWrapping.Wrap;
                detailText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                detailScroll.Content = detailText;

                Grid.SetRow(detailScroll, 1);
                detailGrid.Children.Add(detailScroll);

                detailBox.Child = detailGrid;
                body.Children.Add(detailBox);
            }

            if (options.CustomContent != null)
            {
                if (body.Children.Count > 0)
                {
                    options.CustomContent.Margin = new Thickness(0, 12, 0, 0);
                }
                body.Children.Add(options.CustomContent);
            }

            Grid.SetRow(body, 1);
            root.Children.Add(body);

            // Footer
            var footerWrap = new Border();
            footerWrap.Padding = new Thickness(20, 4, 20, 18);

            var buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;

            Button cancelBtn = null;
            if (options.ShowCancel)
            {
                cancelBtn = new Button();
                cancelBtn.Content = string.IsNullOrEmpty(options.CancelText) ? "取消" : options.CancelText;
                cancelBtn.MinWidth = 76;
                cancelBtn.IsCancel = true;
                Style secStyle = UiTheme.StyleOf("SecondaryButton");
                if (secStyle != null) cancelBtn.Style = secStyle;
                cancelBtn.Click += delegate
                {
                    result = DialogActionResult.Cancel;
                    dlg.DialogResult = false;
                };
                buttons.Children.Add(cancelBtn);
            }

            if (!string.IsNullOrEmpty(options.SecondaryText))
            {
                var secBtn = new Button();
                secBtn.Content = options.SecondaryText;
                secBtn.MinWidth = 76;
                secBtn.Margin = new Thickness(8, 0, 0, 0);
                Style secStyle = UiTheme.StyleOf("SecondaryButton");
                if (secStyle != null) secBtn.Style = secStyle;
                secBtn.Click += delegate
                {
                    result = DialogActionResult.Secondary;
                    dlg.DialogResult = true;
                };
                buttons.Children.Add(secBtn);
            }

            var confirmBtn = new Button();
            confirmBtn.Content = string.IsNullOrEmpty(options.ConfirmText) ? "确认" : options.ConfirmText;
            confirmBtn.MinWidth = 84;
            confirmBtn.Margin = new Thickness(8, 0, 0, 0);
            confirmBtn.IsDefault = !options.IsDanger;
            Style confirmStyle = UiTheme.StyleOf(options.IsDanger ? "DangerButton" : "PrimaryButtonRegular");
            if (confirmStyle != null) confirmBtn.Style = confirmStyle;
            confirmBtn.Click += delegate
            {
                result = DialogActionResult.Confirm;
                dlg.DialogResult = true;
            };
            buttons.Children.Add(confirmBtn);

            footerWrap.Child = buttons;
            Grid.SetRow(footerWrap, 2);
            root.Children.Add(footerWrap);

            card.Child = root;
            dlg.Content = card;

            dlg.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    result = DialogActionResult.Cancel;
                    dlg.DialogResult = false;
                    e.Handled = true;
                }
            };

            dlg.Loaded += delegate
            {
                UiMotion.SlideFadeIn(card, 0, -6, UiMotion.MenuDropdownMs);
                if (options.IsDanger && cancelBtn != null)
                    cancelBtn.Focus();
                else if (options.CustomContent == null)
                    confirmBtn.Focus();
            };

            bool? dialogResult = null;
            try
            {
                dialogResult = dlg.ShowDialog();
            }
            finally
            {
                if (ownerGrid != null && ownerDimmer != null)
                {
                    ownerGrid.Children.Remove(ownerDimmer);
                }
            }

            if (result == DialogActionResult.None)
            {
                result = dialogResult == true ? DialogActionResult.Confirm : DialogActionResult.Cancel;
            }

            return result;
        }

        public static bool Confirm(Window owner, string title, string message, string confirmText, string cancelText, bool isDanger)
        {
            var opts = new DialogOptions
            {
                Title = string.IsNullOrEmpty(title) ? "请确认" : title,
                Message = message ?? "",
                Level = isDanger ? ToastLevel.Warning : ToastLevel.Info,
                ConfirmText = string.IsNullOrEmpty(confirmText) ? "确认" : confirmText,
                CancelText = string.IsNullOrEmpty(cancelText) ? "取消" : cancelText,
                IsDanger = isDanger,
                ShowCancel = true
            };
            return ShowDialog(owner, opts) == DialogActionResult.Confirm;
        }

        public static bool Confirm(Window owner, string title, string message)
        {
            return Confirm(owner, title, message, "确认", "取消", false);
        }

        public static void Alert(Window owner, string title, string message, ToastLevel level, string okText)
        {
            var opts = new DialogOptions
            {
                Title = string.IsNullOrEmpty(title) ? "提示" : title,
                Message = message ?? "",
                Level = level,
                ConfirmText = string.IsNullOrEmpty(okText) ? "知道了" : okText,
                ShowCancel = false
            };
            ShowDialog(owner, opts);
        }

        public static void Alert(Window owner, string title, string message)
        {
            Alert(owner, title, message, ToastLevel.Info, "知道了");
        }

        public static void AlertWithDetail(Window owner, string title, string message, string diagnosticDetail, ToastLevel level)
        {
            var opts = new DialogOptions
            {
                Title = string.IsNullOrEmpty(title) ? "提示" : title,
                Message = message ?? "",
                Detail = diagnosticDetail ?? "",
                Level = level,
                ConfirmText = "知道了",
                ShowCancel = false
            };
            ShowDialog(owner, opts);
        }

        public static string Prompt(
            Window owner,
            string title,
            string message,
            string defaultValue,
            string placeholder,
            Func<string, string> validator)
        {
            UiTheme.EnsureLoaded();
            Window targetOwner = ResolveOwnerWindow(owner);

            var panel = new StackPanel();
            var input = new TextBox();
            input.Text = defaultValue ?? "";
            input.Height = 32;
            if (!string.IsNullOrEmpty(placeholder))
            {
                AutomationProperties.SetHelpText(input, placeholder);
            }
            panel.Children.Add(input);

            var errorLabel = new TextBlock();
            errorLabel.FontSize = 12;
            errorLabel.Margin = new Thickness(0, 6, 0, 0);
            errorLabel.Visibility = Visibility.Collapsed;
            errorLabel.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            panel.Children.Add(errorLabel);

            input.TextChanged += delegate { ClearFieldState(input, errorLabel); };

            while (true)
            {
                var opts = new DialogOptions
                {
                    Title = string.IsNullOrEmpty(title) ? "输入" : title,
                    Message = message ?? "",
                    ConfirmText = "确认",
                    CancelText = "取消",
                    ShowCancel = true,
                    CustomContent = panel
                };

                input.Loaded += delegate
                {
                    input.Focus();
                    input.SelectAll();
                };

                DialogActionResult res = ShowDialog(targetOwner, opts);
                if (res != DialogActionResult.Confirm)
                    return null;

                string text = input.Text ?? "";
                if (validator != null)
                {
                    string err = validator(text);
                    if (!string.IsNullOrEmpty(err))
                    {
                        SetFieldState(input, FieldValidationState.Error, err, errorLabel);
                        UiMotion.Shake(input);
                        continue;
                    }
                }
                return text;
            }
        }

        // ==================== InlineBanner, Spinner, LoadingOverlay & Static Skeleton ====================

        public static InlineBanner CreateBanner()
        {
            return new InlineBanner();
        }

        public static LoadingOverlay CreateLoadingOverlay()
        {
            return new LoadingOverlay();
        }

        /// <summary>
        /// Creates a crisp monochrome ring activity indicator (respects reduced motion).
        /// </summary>
        public static FrameworkElement CreateSpinner(double size, string brushKey, double strokeThickness)
        {
            if (size <= 0) size = 18.0;
            if (strokeThickness <= 0) strokeThickness = Math.Max(1.6, Math.Round(size * 0.11, 2));
            string targetBrush = string.IsNullOrEmpty(brushKey) ? "TextPrimaryBrush" : brushKey;
            UiTheme.EnsureLoaded();

            var host = new Grid();
            host.Width = size;
            host.Height = size;
            host.UseLayoutRounding = true;
            host.SnapsToDevicePixels = true;

            double r = (size - strokeThickness) / 2.0;
            double cx = size / 2.0;
            double cy = size / 2.0;

            var track = new Ellipse();
            track.Width = size;
            track.Height = size;
            track.StrokeThickness = strokeThickness;
            track.Opacity = 0.20;
            track.SetResourceReference(Shape.StrokeProperty, targetBrush);
            host.Children.Add(track);

            var arcGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = arcGeo.Open())
            {
                Point start = new Point(cx, cy - r);
                Point end = new Point(cx - r, cy);
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(r, r), 0, true, SweepDirection.Clockwise, true, false);
            }
            arcGeo.Freeze();

            var arc = new System.Windows.Shapes.Path();
            arc.Data = arcGeo;
            arc.StrokeThickness = strokeThickness;
            arc.StrokeStartLineCap = PenLineCap.Round;
            arc.StrokeEndLineCap = PenLineCap.Round;
            arc.SetResourceReference(Shape.StrokeProperty, targetBrush);
            arc.RenderTransformOrigin = new Point(0.5, 0.5);
            var rot = new RotateTransform(0.0);
            arc.RenderTransform = rot;
            host.Children.Add(arc);

            host.Loaded += delegate
            {
                if (UiMotion.IsReducedMotion) return;
                var anim = new DoubleAnimation(0.0, 360.0, new Duration(TimeSpan.FromMilliseconds(850)));
                anim.RepeatBehavior = RepeatBehavior.Forever;
                rot.BeginAnimation(RotateTransform.AngleProperty, anim);
            };
            host.Unloaded += delegate
            {
                rot.BeginAnimation(RotateTransform.AngleProperty, null);
            };

            return host;
        }

        public static FrameworkElement CreateSpinner(double size, string brushKey)
        {
            return CreateSpinner(size, brushKey, 0.0);
        }

        public static FrameworkElement CreateSpinner()
        {
            return CreateSpinner(18.0, "TextPrimaryBrush", 2.0);
        }

        /// <summary>
        /// Creates a clean static neutral placeholder block (7.0 spec: NO breathing/pulsing/shimmer loops).
        /// </summary>
        public static Border CreateSkeleton(double width, double height, double cornerRadius)
        {
            UiTheme.EnsureLoaded();
            var box = new Border();
            if (!double.IsNaN(width) && width > 0) box.Width = width;
            if (!double.IsNaN(height) && height > 0) box.Height = height;
            box.CornerRadius = new CornerRadius(cornerRadius >= 0 ? cornerRadius : 12.0);
            box.SetResourceReference(Border.BackgroundProperty, "HoverBg");
            box.SnapsToDevicePixels = true;
            return box;
        }

        public static Border CreateSkeleton(double width, double height)
        {
            return CreateSkeleton(width, height, 12.0);
        }

        // ==================== Button Loading State (Prevents Duplicate Clicks) ====================

        public static void SetButtonLoading(Button button, bool isLoading, string loadingText)
        {
            if (button == null) return;
            UiTheme.EnsureLoaded();

            ButtonLoadingSnapshot snap;
            if (isLoading)
            {
                if (!ButtonStates.TryGetValue(button, out snap))
                {
                    snap = new ButtonLoadingSnapshot();
                    ButtonStates.Add(button, snap);
                }

                if (!snap.IsLoading)
                {
                    snap.OriginalContent = button.Content;
                    snap.OriginalTag = button.Tag;
                    snap.OriginalIsEnabled = button.IsEnabled;
                    snap.OriginalIsHitTestVisible = button.IsHitTestVisible;
                    snap.IsLoading = true;
                }

                button.Tag = "Loading";
                button.IsEnabled = false;
                button.IsHitTestVisible = false;

                string spinnerBrush = "TextPrimaryBrush";
                if (button.Style != null)
                {
                    Style primary = UiTheme.StyleOf("PrimaryButton");
                    Style primaryReg = UiTheme.StyleOf("PrimaryButtonRegular");
                    Style primaryCmp = UiTheme.StyleOf("PrimaryButtonCompact");
                    Style danger = UiTheme.StyleOf("DangerButton");
                    Style dangerLg = UiTheme.StyleOf("DangerButtonLarge");
                    if (ReferenceEquals(button.Style, primary) ||
                        ReferenceEquals(button.Style, primaryReg) ||
                        ReferenceEquals(button.Style, primaryCmp))
                    {
                        spinnerBrush = "PrimaryBtnFg";
                    }
                    else if (ReferenceEquals(button.Style, danger) ||
                             ReferenceEquals(button.Style, dangerLg))
                    {
                        spinnerBrush = "TextOnDangerBrush";
                    }
                }

                var row = new StackPanel();
                row.Orientation = Orientation.Horizontal;
                row.VerticalAlignment = VerticalAlignment.Center;
                row.HorizontalAlignment = HorizontalAlignment.Center;

                FrameworkElement spinner = CreateSpinner(14, spinnerBrush, 1.8);
                row.Children.Add(spinner);

                string labelText = loadingText;
                if (labelText == null && snap.OriginalContent is string)
                {
                    labelText = (string)snap.OriginalContent;
                }

                if (!string.IsNullOrEmpty(labelText))
                {
                    var txt = new TextBlock();
                    txt.Text = labelText;
                    txt.Margin = new Thickness(7, 0, 0, 0);
                    txt.VerticalAlignment = VerticalAlignment.Center;
                    row.Children.Add(txt);
                }

                button.Content = row;
            }
            else
            {
                if (ButtonStates.TryGetValue(button, out snap) && snap.IsLoading)
                {
                    snap.IsLoading = false;
                    button.Content = snap.OriginalContent;
                    button.Tag = snap.OriginalTag;
                    button.IsEnabled = snap.OriginalIsEnabled;
                    button.IsHitTestVisible = snap.OriginalIsHitTestVisible;
                }
            }
        }

        public static void SetButtonLoading(Button button, bool isLoading)
        {
            SetButtonLoading(button, isLoading, null);
        }

        // ==================== Input Validation, AI Prefill & Missing Field Focus/Shake ====================

        public static void SetFieldState(Control field, FieldValidationState state, string message, TextBlock messageTarget)
        {
            if (field != null)
            {
                switch (state)
                {
                    case FieldValidationState.Error:
                        field.Tag = "Error";
                        break;
                    case FieldValidationState.Missing:
                        field.Tag = "Missing";
                        break;
                    case FieldValidationState.Warning:
                        field.Tag = "Warning";
                        break;
                    case FieldValidationState.AiPrefill:
                        field.Tag = "AiPrefill";
                        break;
                    case FieldValidationState.Success:
                        field.Tag = "Success";
                        break;
                    default:
                        field.Tag = null;
                        break;
                }
                AutomationProperties.SetHelpText(field, message ?? "");
            }

            if (messageTarget != null)
            {
                if (state == FieldValidationState.Normal || string.IsNullOrEmpty(message))
                {
                    messageTarget.Text = "";
                    messageTarget.Visibility = Visibility.Collapsed;
                }
                else
                {
                    string brushKey = "TextSecondaryBrush";
                    if (state == FieldValidationState.Error || state == FieldValidationState.Missing)
                        brushKey = "DangerBrush";
                    else if (state == FieldValidationState.Warning)
                        brushKey = "WarningBrush";
                    else if (state == FieldValidationState.AiPrefill)
                        brushKey = "AiPrefillText";
                    else if (state == FieldValidationState.Success)
                        brushKey = "SuccessBrush";

                    messageTarget.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
                    messageTarget.Text = message;
                    messageTarget.Visibility = Visibility.Visible;
                }
            }
        }

        public static void SetFieldState(Control field, FieldValidationState state)
        {
            SetFieldState(field, state, null, null);
        }

        public static void ClearFieldState(Control field, TextBlock messageTarget)
        {
            SetFieldState(field, FieldValidationState.Normal, null, messageTarget);
        }

        public static void ClearFieldState(Control field)
        {
            SetFieldState(field, FieldValidationState.Normal, null, null);
        }

        public static void HighlightMissingFields(
            IEnumerable<Control> fields,
            string message,
            TextBlock messageTarget,
            bool focusFirst)
        {
            if (fields == null) return;
            Control first = null;
            foreach (Control ctrl in fields)
            {
                if (ctrl == null) continue;
                if (first == null) first = ctrl;
                SetFieldState(ctrl, FieldValidationState.Missing, message, first == ctrl ? messageTarget : null);
            }

            if (first != null && focusFirst)
            {
                first.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
                {
                    first.Focus();
                    Keyboard.Focus(first);
                    TextBox tb = first as TextBox;
                    if (tb != null) tb.SelectAll();
                    UiMotion.Shake(first);
                }));
            }
        }

        public static void HighlightMissingFields(IEnumerable<Control> fields, string message)
        {
            HighlightMissingFields(fields, message, null, true);
        }

        /// <summary>
        /// Marks an input as AI-prefilled (inline monochrome sparkle + source hint tooltip/badge).
        /// </summary>
        public static void MarkAiPrefill(Control field, TextBlock badgeTarget, string badgeText)
        {
            string label = string.IsNullOrEmpty(badgeText) ? "AI 预填" : badgeText;
            SetFieldState(field, FieldValidationState.AiPrefill, label, null);
            if (field != null && field.ToolTip == null)
            {
                field.ToolTip = UiTheme.BuildShortcutTooltip(label, null, "由 AI 根据指令填入，编辑后自动取消标记");
            }
            if (badgeTarget != null)
            {
                badgeTarget.Text = label;
                badgeTarget.SetResourceReference(TextBlock.ForegroundProperty, "AiPrefillText");
                badgeTarget.Visibility = Visibility.Visible;
            }
        }

        public static void MarkAiPrefill(Control field, TextBlock badgeTarget)
        {
            MarkAiPrefill(field, badgeTarget, "AI 预填");
        }

        public static ToolTip BuildShortcutTooltip(string title, string shortcut, string description)
        {
            return UiTheme.BuildShortcutTooltip(title, shortcut, description);
        }

        public static ToolTip BuildShortcutTooltip(string title, string shortcut)
        {
            return UiTheme.BuildShortcutTooltip(title, shortcut, null);
        }
    }
}
