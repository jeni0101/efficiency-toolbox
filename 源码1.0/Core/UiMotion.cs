using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Toolbox.Core
{
    /// <summary>
    /// GPU-smooth Antigravity-style multi-stop luminous aurora border glow controller.
    /// Wraps or overlays a Border (such as the AI composer capsule) with two synchronized layers:
    /// - Outer soft diffused bloom (BlurEffect Radius=10)
    /// - Inner razor-sharp 1.5px core luminous rim
    /// Smoothly rotates 360deg (~2.8s/rev) with graceful fade-in (220ms), fade-out (320ms),
    /// brief completion pulse, Dark/Light theme adaptation, and reduced-motion static rim support.
    /// </summary>
    public sealed class AuroraGlowController
    {
        private readonly Border _hostBorder;
        private readonly Grid _overlayHost;
        private readonly Border _outerBloom;
        private readonly Border _coreRim;
        private readonly RotateTransform _outerRotate;
        private readonly RotateTransform _coreRotate;
        private readonly LinearGradientBrush _outerBrush;
        private readonly LinearGradientBrush _coreBrush;

        private bool _isActive;
        private bool _isSpinning;
        private bool _disposed;

        public bool IsActive { get { return _isActive; } }
        public FrameworkElement OverlayElement { get { return _overlayHost; } }

        internal AuroraGlowController(Border hostBorder, double cornerRadius, double rimThickness, double bloomBlurRadius)
        {
            _hostBorder = hostBorder;
            double r = cornerRadius > 0 ? cornerRadius : 19.0;
            double thick = rimThickness > 0 ? rimThickness : 1.5;
            double blur = bloomBlurRadius > 0 ? bloomBlurRadius : 10.0;

            _outerRotate = new RotateTransform(0.0, 0.5, 0.5);
            _coreRotate = new RotateTransform(0.0, 0.5, 0.5);

            _outerBrush = CreateAuroraGradientBrush(UiTheme.IsDark, true, _outerRotate);
            _coreBrush = CreateAuroraGradientBrush(UiTheme.IsDark, false, _coreRotate);

            _outerBloom = new Border();
            _outerBloom.CornerRadius = new CornerRadius(r + 1.0);
            _outerBloom.BorderThickness = new Thickness(thick + 1.4);
            _outerBloom.BorderBrush = _outerBrush;
            _outerBloom.Background = Brushes.Transparent;
            _outerBloom.Margin = new Thickness(-1.5);
            _outerBloom.IsHitTestVisible = false;
            _outerBloom.SnapsToDevicePixels = false;
            _outerBloom.Opacity = UiTheme.IsDark ? 0.72 : 0.48;
            _outerBloom.Effect = new BlurEffect
            {
                Radius = blur,
                KernelType = KernelType.Gaussian,
                RenderingBias = RenderingBias.Performance
            };

            _coreRim = new Border();
            _coreRim.CornerRadius = new CornerRadius(r);
            _coreRim.BorderThickness = new Thickness(thick);
            _coreRim.BorderBrush = _coreBrush;
            _coreRim.Background = Brushes.Transparent;
            _coreRim.Margin = new Thickness(-0.5);
            _coreRim.IsHitTestVisible = false;
            _coreRim.SnapsToDevicePixels = true;

            _overlayHost = new Grid();
            _overlayHost.IsHitTestVisible = false;
            _overlayHost.Opacity = 0.0;
            _overlayHost.Visibility = Visibility.Collapsed;
            _overlayHost.ClipToBounds = false;
            _overlayHost.Children.Add(_outerBloom);
            _overlayHost.Children.Add(_coreRim);

            UiTheme.ThemeChanged += OnThemeChanged;
            UiMotion.ReducedMotionChanged += OnReducedMotionChanged;

            if (_hostBorder != null)
            {
                _hostBorder.Unloaded += OnHostUnloaded;
            }
        }

        private static LinearGradientBrush CreateAuroraGradientBrush(bool isDark, bool isBloom, RotateTransform rotate)
        {
            // Antigravity luminous aurora spectrum: cyan -> indigo -> violet -> rose -> amber -> emerald -> cyan
            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0.0, 0.0);
            grad.EndPoint = new Point(1.0, 1.0);
            grad.RelativeTransform = rotate;

            if (isDark)
            {
                grad.GradientStops.Add(new GradientStop(ColorFromHex("#38BDF8"), 0.00));
                grad.GradientStops.Add(new GradientStop(ColorFromHex("#818CF8"), 0.18));
                grad.GradientStops.Add(new GradientStop(ColorFromHex("#C084FC"), 0.36));
                grad.GradientStops.Add(new GradientStop(ColorFromHex("#F472B6"), 0.54));
                grad.GradientStops.Add(new GradientStop(ColorFromHex("#F59E0B"), 0.72));
                grad.GradientStops.Add(new GradientStop(ColorFromHex("#34D399"), 0.88));
                grad.GradientStops.Add(new GradientStop(ColorFromHex("#38BDF8"), 1.00));
            }
            else
            {
                // Tuned higher-saturation clean jewel stops for Daylight Light (never muddy or washed out)
                grad.GradientStops.Add(new GradientStop(ColorFromHex(isBloom ? "#38BDF8" : "#0284C7"), 0.00));
                grad.GradientStops.Add(new GradientStop(ColorFromHex(isBloom ? "#818CF8" : "#4F46E5"), 0.18));
                grad.GradientStops.Add(new GradientStop(ColorFromHex(isBloom ? "#C084FC" : "#9333EA"), 0.36));
                grad.GradientStops.Add(new GradientStop(ColorFromHex(isBloom ? "#F472B6" : "#DB2777"), 0.54));
                grad.GradientStops.Add(new GradientStop(ColorFromHex(isBloom ? "#F59E0B" : "#D97706"), 0.72));
                grad.GradientStops.Add(new GradientStop(ColorFromHex(isBloom ? "#34D399" : "#059669"), 0.88));
                grad.GradientStops.Add(new GradientStop(ColorFromHex(isBloom ? "#38BDF8" : "#0284C7"), 1.00));
            }
            return grad;
        }

        private static Color ColorFromHex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        public void UpdateCornerRadius(double cornerRadius)
        {
            if (_disposed || cornerRadius <= 0) return;
            _coreRim.CornerRadius = new CornerRadius(cornerRadius);
            _outerBloom.CornerRadius = new CornerRadius(cornerRadius + 1.0);
        }

        public void SetActive(bool running)
        {
            if (_disposed) return;
            if (_isActive == running && (running == (_overlayHost.Visibility == Visibility.Visible)))
                return;

            _isActive = running;
            if (running)
            {
                _overlayHost.Visibility = Visibility.Visible;
                StartRotationIfAllowed();
                if (UiMotion.IsReducedMotion)
                {
                    _overlayHost.BeginAnimation(UIElement.OpacityProperty, null);
                    _overlayHost.Opacity = 1.0;
                }
                else
                {
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    ease.Freeze();
                    var fadeIn = new DoubleAnimation(1.0, new Duration(TimeSpan.FromMilliseconds(220)));
                    fadeIn.EasingFunction = ease;
                    _overlayHost.BeginAnimation(UIElement.OpacityProperty, fadeIn, HandoffBehavior.SnapshotAndReplace);
                }
            }
            else
            {
                if (UiMotion.IsReducedMotion)
                {
                    StopRotation();
                    _overlayHost.BeginAnimation(UIElement.OpacityProperty, null);
                    _overlayHost.Opacity = 0.0;
                    _overlayHost.Visibility = Visibility.Collapsed;
                }
                else
                {
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    ease.Freeze();
                    var fadeOut = new DoubleAnimation(0.0, new Duration(TimeSpan.FromMilliseconds(320)));
                    fadeOut.EasingFunction = ease;
                    fadeOut.Completed += delegate
                    {
                        if (!_isActive)
                        {
                            StopRotation();
                            _overlayHost.Visibility = Visibility.Collapsed;
                        }
                    };
                    _overlayHost.BeginAnimation(UIElement.OpacityProperty, fadeOut, HandoffBehavior.SnapshotAndReplace);
                }
            }
        }

        /// <summary>
        /// Plays a graceful brief completion radiance pulse (~420ms) and fades out cleanly.
        /// Skips motion under reduced-motion settings.
        /// </summary>
        public void PulseComplete()
        {
            if (_disposed) return;
            _isActive = false;

            if (UiMotion.IsReducedMotion)
            {
                StopRotation();
                _overlayHost.BeginAnimation(UIElement.OpacityProperty, null);
                _overlayHost.Opacity = 0.0;
                _overlayHost.Visibility = Visibility.Collapsed;
                return;
            }

            _overlayHost.Visibility = Visibility.Visible;
            var kf = new DoubleAnimationUsingKeyFrames();
            kf.Duration = new Duration(TimeSpan.FromMilliseconds(460));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromPercent(0.0)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromPercent(0.28)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromPercent(1.0)));
            kf.Completed += delegate
            {
                if (!_isActive)
                {
                    StopRotation();
                    _overlayHost.Visibility = Visibility.Collapsed;
                }
            };
            _overlayHost.BeginAnimation(UIElement.OpacityProperty, kf, HandoffBehavior.SnapshotAndReplace);
        }

        private void StartRotationIfAllowed()
        {
            if (UiMotion.IsReducedMotion)
            {
                StopRotation();
                return;
            }
            if (_isSpinning) return;
            _isSpinning = true;

            var spin = new DoubleAnimation(0.0, 360.0, new Duration(TimeSpan.FromMilliseconds(2800)));
            spin.RepeatBehavior = RepeatBehavior.Forever;
            _outerRotate.BeginAnimation(RotateTransform.AngleProperty, spin, HandoffBehavior.SnapshotAndReplace);
            _coreRotate.BeginAnimation(RotateTransform.AngleProperty, spin, HandoffBehavior.SnapshotAndReplace);
        }

        private void StopRotation()
        {
            _isSpinning = false;
            _outerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            _coreRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            _outerRotate.Angle = 0.0;
            _coreRotate.Angle = 0.0;
        }

        private void OnThemeChanged(bool isDark)
        {
            if (_disposed) return;
            Action refresh = delegate
            {
                if (_disposed) return;
                _outerBloom.BorderBrush = CreateAuroraGradientBrush(isDark, true, _outerRotate);
                _coreRim.BorderBrush = CreateAuroraGradientBrush(isDark, false, _coreRotate);
                _outerBloom.Opacity = isDark ? 0.72 : 0.48;
            };
            if (_overlayHost.Dispatcher != null && !_overlayHost.Dispatcher.CheckAccess())
            {
                _overlayHost.Dispatcher.BeginInvoke(refresh);
            }
            else
            {
                refresh();
            }
        }

        private void OnReducedMotionChanged(bool reduced)
        {
            if (_disposed) return;
            Action sync = delegate
            {
                if (_disposed) return;
                if (!_isActive) return;
                if (reduced) StopRotation();
                else StartRotationIfAllowed();
            };
            if (_overlayHost.Dispatcher != null && !_overlayHost.Dispatcher.CheckAccess())
            {
                _overlayHost.Dispatcher.BeginInvoke(sync);
            }
            else
            {
                sync();
            }
        }

        private void OnHostUnloaded(object sender, RoutedEventArgs e)
        {
            StopRotation();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopRotation();
            UiTheme.ThemeChanged -= OnThemeChanged;
            UiMotion.ReducedMotionChanged -= OnReducedMotionChanged;
            if (_hostBorder != null)
            {
                _hostBorder.Unloaded -= OnHostUnloaded;
            }
        }
    }

    /// <summary>
    /// 7.0 Unified Motion Engine.
    /// Timing tiers: 90ms hover/press, 120ms switch/tab/segment, 140ms menu/dropdown/modal,
    /// 160ms panel collapse, 220ms drawer slide-out; 0ms direct drag.
    /// Strictly respects SystemParameters.ClientAreaAnimation + user ReduceMotion setting.
    /// Provides GPU-smooth Antigravity Aurora Border Glow (AuroraGlowController) and Drawer slide transitions.
    /// </summary>
    public static class UiMotion
    {
        public const int HoverPressMs = 90;
        public const int ToggleTabMs = 120;
        public const int MenuDropdownMs = 140;
        public const int PanelCollapseMs = 160;
        public const int WindowExpandMs = 160;
        public const int DrawerSlideMs = 220;

        private static bool _userReducedMotion;
        private static readonly Dictionary<ColumnDefinition, EventHandler> ActiveColumnAnimations =
            new Dictionary<ColumnDefinition, EventHandler>();

        static UiMotion()
        {
            UiTheme.IsReducedMotionProvider = delegate { return IsReducedMotion; };
        }

        public static event Action<bool> ReducedMotionChanged;

        public static bool UserReducedMotion
        {
            get { return _userReducedMotion; }
            set
            {
                if (_userReducedMotion == value) return;
                _userReducedMotion = value;
                Action<bool> handler = ReducedMotionChanged;
                if (handler != null) handler(IsReducedMotion);
            }
        }

        public static bool IsReducedMotion
        {
            get
            {
                try
                {
                    return _userReducedMotion || !SystemParameters.ClientAreaAnimation;
                }
                catch
                {
                    return _userReducedMotion;
                }
            }
        }

        /// <summary>
        /// Concise alias for IsReducedMotion.
        /// </summary>
        public static bool IsReduced
        {
            get { return IsReducedMotion; }
        }

        public static Duration ResolveDuration(int milliseconds)
        {
            if (milliseconds <= 0 || IsReducedMotion)
                return new Duration(TimeSpan.Zero);
            return new Duration(TimeSpan.FromMilliseconds(milliseconds));
        }

        public static Duration DurationHoverPress { get { return ResolveDuration(HoverPressMs); } }
        public static Duration DurationToggleTab { get { return ResolveDuration(ToggleTabMs); } }
        public static Duration DurationMenuDropdown { get { return ResolveDuration(MenuDropdownMs); } }
        public static Duration DurationPanelCollapse { get { return ResolveDuration(PanelCollapseMs); } }
        public static Duration DurationWindowExpand { get { return ResolveDuration(WindowExpandMs); } }
        public static Duration DurationDrawerSlide { get { return ResolveDuration(DrawerSlideMs); } }

        private static IEasingFunction EaseOutCubic()
        {
            var ease = new CubicEase();
            ease.EasingMode = EasingMode.EaseOut;
            ease.Freeze();
            return ease;
        }

        private static TranslateTransform EnsureTranslateTransform(FrameworkElement target)
        {
            TranslateTransform tt = target.RenderTransform as TranslateTransform;
            if (tt != null && !tt.IsFrozen)
                return tt;

            TransformGroup tg = target.RenderTransform as TransformGroup;
            if (tg != null && !tg.IsFrozen)
            {
                for (int i = 0; i < tg.Children.Count; i++)
                {
                    TranslateTransform existing = tg.Children[i] as TranslateTransform;
                    if (existing != null && !existing.IsFrozen)
                        return existing;
                }
                TranslateTransform added = new TranslateTransform();
                tg.Children.Add(added);
                return added;
            }

            TranslateTransform created = new TranslateTransform();
            target.RenderTransform = created;
            return created;
        }

        // ==================== Antigravity Aurora Border Glow & Drawer Slide Helpers ====================

        /// <summary>
        /// Creates an Antigravity-style rotating aurora border glow attached inside an overlay Panel
        /// (or directly wrapped around hostBorder's Child if overlayContainer is null).
        /// Call controller.SetActive(true/false) or controller.PulseComplete().
        /// </summary>
        public static AuroraGlowController AttachAuroraGlow(
            Border hostBorder,
            Panel overlayContainer,
            double cornerRadius,
            double rimThickness,
            double bloomBlurRadius)
        {
            double r = cornerRadius > 0
                ? cornerRadius
                : (hostBorder != null && hostBorder.CornerRadius.TopLeft > 0 ? hostBorder.CornerRadius.TopLeft : 19.0);
            var controller = new AuroraGlowController(hostBorder, r, rimThickness, bloomBlurRadius);

            if (overlayContainer != null)
            {
                Panel.SetZIndex(controller.OverlayElement, 50);
                overlayContainer.Children.Add(controller.OverlayElement);
                return controller;
            }

            if (hostBorder != null)
            {
                UIElement existingChild = hostBorder.Child;
                Grid wrapper = existingChild as Grid;
                if (wrapper != null)
                {
                    Grid.SetRow(controller.OverlayElement, 0);
                    Grid.SetColumn(controller.OverlayElement, 0);
                    if (wrapper.RowDefinitions.Count > 1) Grid.SetRowSpan(controller.OverlayElement, wrapper.RowDefinitions.Count);
                    if (wrapper.ColumnDefinitions.Count > 1) Grid.SetColumnSpan(controller.OverlayElement, wrapper.ColumnDefinitions.Count);
                    Panel.SetZIndex(controller.OverlayElement, 50);
                    // Compensate for hostBorder Padding so the rim aligns tightly with the outer edge
                    Thickness pad = hostBorder.Padding;
                    controller.OverlayElement.Margin = new Thickness(-pad.Left - hostBorder.BorderThickness.Left,
                        -pad.Top - hostBorder.BorderThickness.Top,
                        -pad.Right - hostBorder.BorderThickness.Right,
                        -pad.Bottom - hostBorder.BorderThickness.Bottom);
                    wrapper.Children.Add(controller.OverlayElement);
                }
                else
                {
                    hostBorder.Child = null;
                    Grid newWrap = new Grid();
                    if (existingChild != null) newWrap.Children.Add(existingChild);
                    Thickness pad = hostBorder.Padding;
                    controller.OverlayElement.Margin = new Thickness(-pad.Left - hostBorder.BorderThickness.Left,
                        -pad.Top - hostBorder.BorderThickness.Top,
                        -pad.Right - hostBorder.BorderThickness.Right,
                        -pad.Bottom - hostBorder.BorderThickness.Bottom);
                    Panel.SetZIndex(controller.OverlayElement, 50);
                    newWrap.Children.Add(controller.OverlayElement);
                    hostBorder.Child = newWrap;
                }
            }

            return controller;
        }

        public static AuroraGlowController AttachAuroraGlow(Border hostBorder, double cornerRadius)
        {
            return AttachAuroraGlow(hostBorder, null, cornerRadius, 1.5, 10.0);
        }

        public static AuroraGlowController AttachAuroraGlow(Border hostBorder)
        {
            return AttachAuroraGlow(hostBorder, null, 0.0, 1.5, 10.0);
        }

        /// <summary>
        /// Builds a razor-thin (2px) animated aurora top progress shimmer strip for the AI dock header.
        /// Returns a Border whose Visibility/Opacity can be toggled (or animated via SetActive).
        /// </summary>
        public static Border CreateAuroraShimmerBar(out Action<bool> setActive)
        {
            var translate = new TranslateTransform(0.0, 0.0);
            var grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0, 0.5);
            grad.EndPoint = new Point(1, 0.5);
            grad.SpreadMethod = GradientSpreadMethod.Repeat;
            grad.RelativeTransform = translate;
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#38BDF8"), 0.00));
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#818CF8"), 0.25));
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#C084FC"), 0.50));
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#F472B6"), 0.72));
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#F59E0B"), 0.88));
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#38BDF8"), 1.00));

            var bar = new Border();
            bar.Height = 2.0;
            bar.CornerRadius = new CornerRadius(1.0);
            bar.Background = grad;
            bar.Opacity = 0.0;
            bar.Visibility = Visibility.Collapsed;
            bar.IsHitTestVisible = false;

            bool active = false;
            setActive = delegate(bool running)
            {
                active = running;
                if (running)
                {
                    bar.Visibility = Visibility.Visible;
                    if (IsReducedMotion)
                    {
                        translate.BeginAnimation(TranslateTransform.XProperty, null);
                        bar.BeginAnimation(UIElement.OpacityProperty, null);
                        bar.Opacity = 0.9;
                    }
                    else
                    {
                        var fade = new DoubleAnimation(0.92, new Duration(TimeSpan.FromMilliseconds(200)));
                        fade.EasingFunction = EaseOutCubic();
                        bar.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);

                        var sweep = new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(1800)));
                        sweep.RepeatBehavior = RepeatBehavior.Forever;
                        translate.BeginAnimation(TranslateTransform.XProperty, sweep, HandoffBehavior.SnapshotAndReplace);
                    }
                }
                else
                {
                    if (IsReducedMotion)
                    {
                        translate.BeginAnimation(TranslateTransform.XProperty, null);
                        bar.BeginAnimation(UIElement.OpacityProperty, null);
                        bar.Opacity = 0.0;
                        bar.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        var fadeOut = new DoubleAnimation(0.0, new Duration(TimeSpan.FromMilliseconds(260)));
                        fadeOut.EasingFunction = EaseOutCubic();
                        fadeOut.Completed += delegate
                        {
                            if (!active)
                            {
                                translate.BeginAnimation(TranslateTransform.XProperty, null);
                                bar.Visibility = Visibility.Collapsed;
                            }
                        };
                        bar.BeginAnimation(UIElement.OpacityProperty, fadeOut, HandoffBehavior.SnapshotAndReplace);
                    }
                }
            };

            return bar;
        }

        /// <summary>
        /// Smooth GPU-composited drawer pull-out animation (default 180ms CubicEase Out).
        /// For a leftward tool drawer emerging from behind the right-docked AI pane, pass a positive offsetX
        /// (e.g. +18 DIP) so the drawer glides smoothly right-to-left into place without blanking or HWND resize churn.
        /// Uses FillBehavior.Stop over clean final base values so animation clocks release automatically.
        /// Snaps instantaneously under reduced motion.
        /// </summary>
        public static void AnimateDrawerSlideIn(UIElement drawer, double offsetX, int durationMs, Action onCompleted)
        {
            AnimateWorkspaceReveal(drawer, offsetX, durationMs, 1.0, onCompleted);
        }

        public static void AnimateWorkspaceReveal(UIElement drawer, double offsetX, int durationMs, double fromOpacity, Action onCompleted)
        {
            if (drawer == null)
            {
                if (onCompleted != null) onCompleted();
                return;
            }

            drawer.Visibility = Visibility.Visible;
            FrameworkElement fe = drawer as FrameworkElement;
            TranslateTransform tt = fe != null ? EnsureTranslateTransform(fe) : null;

            drawer.Opacity = 1.0;
            if (tt != null) tt.X = 0.0;

            if (IsReducedMotion || durationMs <= 0)
            {
                drawer.BeginAnimation(UIElement.OpacityProperty, null);
                if (tt != null) tt.BeginAnimation(TranslateTransform.XProperty, null);
                if (onCompleted != null) onCompleted();
                return;
            }

            Duration dur = new Duration(TimeSpan.FromMilliseconds(durationMs));
            IEasingFunction ease = EaseOutCubic();
            double startOp = fromOpacity < 0.0 ? 0.0 : (fromOpacity > 1.0 ? 1.0 : fromOpacity);

            DoubleAnimation fade = new DoubleAnimation(startOp, 1.0, dur);
            fade.EasingFunction = ease;
            fade.FillBehavior = FillBehavior.Stop;
            if (onCompleted != null)
            {
                fade.Completed += delegate { onCompleted(); };
            }
            drawer.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);

            if (tt != null && Math.Abs(offsetX) > 0.01)
            {
                DoubleAnimation slide = new DoubleAnimation(offsetX, 0.0, dur);
                slide.EasingFunction = ease;
                slide.FillBehavior = FillBehavior.Stop;
                tt.BeginAnimation(TranslateTransform.XProperty, slide, HandoffBehavior.SnapshotAndReplace);
            }
        }

        public static void AnimateDrawerSlideIn(UIElement drawer, double offsetX, int durationMs)
        {
            AnimateDrawerSlideIn(drawer, offsetX, durationMs, null);
        }

        public static void AnimateDrawerSlideIn(UIElement drawer, double offsetX)
        {
            AnimateDrawerSlideIn(drawer, offsetX, 180, null);
        }

        /// <summary>
        /// Ultra-crisp GPU-only micro-transition when switching between tool tabs inside the workspace card.
        /// Keeps fromOpacity high (0.72) so content never flashes empty, and releases animation clocks on completion.
        /// </summary>
        public static void AnimateTabContentEnter(FrameworkElement content, int durationMs = 110)
        {
            if (content == null) return;
            content.Visibility = Visibility.Visible;
            content.Opacity = 1.0;
            TranslateTransform tt = EnsureTranslateTransform(content);
            tt.Y = 0.0;

            if (IsReducedMotion || durationMs <= 0)
            {
                content.BeginAnimation(UIElement.OpacityProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                return;
            }

            Duration dur = new Duration(TimeSpan.FromMilliseconds(durationMs));
            IEasingFunction ease = EaseOutCubic();

            DoubleAnimation fade = new DoubleAnimation(0.72, 1.0, dur);
            fade.EasingFunction = ease;
            fade.FillBehavior = FillBehavior.Stop;
            content.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);

            DoubleAnimation lift = new DoubleAnimation(4.0, 0.0, dur);
            lift.EasingFunction = ease;
            lift.FillBehavior = FillBehavior.Stop;
            tt.BeginAnimation(TranslateTransform.YProperty, lift, HandoffBehavior.SnapshotAndReplace);
        }

        // ==================== Standard Micro-Transition Helpers ====================

        public static void FadeIn(UIElement target, int durationMs, double fromOpacity, Action onCompleted)
        {
            if (target == null) return;
            target.Visibility = Visibility.Visible;
            if (IsReducedMotion || durationMs <= 0)
            {
                target.BeginAnimation(UIElement.OpacityProperty, null);
                target.Opacity = 1.0;
                if (onCompleted != null) onCompleted();
                return;
            }

            DoubleAnimation anim = new DoubleAnimation();
            anim.From = fromOpacity;
            anim.To = 1.0;
            anim.Duration = new Duration(TimeSpan.FromMilliseconds(durationMs));
            anim.EasingFunction = EaseOutCubic();
            if (onCompleted != null)
            {
                anim.Completed += delegate { onCompleted(); };
            }
            target.BeginAnimation(UIElement.OpacityProperty, anim, HandoffBehavior.SnapshotAndReplace);
        }

        public static void FadeIn(UIElement target, int durationMs)
        {
            FadeIn(target, durationMs, 0.0, null);
        }

        public static void FadeIn(UIElement target)
        {
            FadeIn(target, ToggleTabMs, 0.0, null);
        }

        public static void FadeOut(UIElement target, int durationMs, bool collapseOnComplete, Action onCompleted)
        {
            if (target == null) return;
            if (IsReducedMotion || durationMs <= 0)
            {
                target.BeginAnimation(UIElement.OpacityProperty, null);
                target.Opacity = 0.0;
                if (collapseOnComplete) target.Visibility = Visibility.Collapsed;
                if (onCompleted != null) onCompleted();
                return;
            }

            DoubleAnimation anim = new DoubleAnimation();
            anim.To = 0.0;
            anim.Duration = new Duration(TimeSpan.FromMilliseconds(durationMs));
            anim.EasingFunction = EaseOutCubic();
            anim.Completed += delegate
            {
                if (collapseOnComplete) target.Visibility = Visibility.Collapsed;
                if (onCompleted != null) onCompleted();
            };
            target.BeginAnimation(UIElement.OpacityProperty, anim, HandoffBehavior.SnapshotAndReplace);
        }

        public static void FadeOut(UIElement target, int durationMs, bool collapseOnComplete)
        {
            FadeOut(target, durationMs, collapseOnComplete, null);
        }

        public static void SlideFadeIn(FrameworkElement target, double offsetX, double offsetY, int durationMs, Action onCompleted)
        {
            if (target == null) return;
            target.Visibility = Visibility.Visible;
            TranslateTransform tt = EnsureTranslateTransform(target);

            if (IsReducedMotion || durationMs <= 0)
            {
                target.BeginAnimation(UIElement.OpacityProperty, null);
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                target.Opacity = 1.0;
                tt.X = 0.0;
                tt.Y = 0.0;
                if (onCompleted != null) onCompleted();
                return;
            }

            Duration dur = new Duration(TimeSpan.FromMilliseconds(durationMs));
            IEasingFunction ease = EaseOutCubic();

            DoubleAnimation fade = new DoubleAnimation(0.0, 1.0, dur);
            fade.EasingFunction = ease;
            if (onCompleted != null)
            {
                fade.Completed += delegate { onCompleted(); };
            }
            target.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);

            if (Math.Abs(offsetX) > 0.01)
            {
                DoubleAnimation ax = new DoubleAnimation(offsetX, 0.0, dur);
                ax.EasingFunction = ease;
                tt.BeginAnimation(TranslateTransform.XProperty, ax, HandoffBehavior.SnapshotAndReplace);
            }
            else
            {
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.X = 0.0;
            }

            if (Math.Abs(offsetY) > 0.01)
            {
                DoubleAnimation ay = new DoubleAnimation(offsetY, 0.0, dur);
                ay.EasingFunction = ease;
                tt.BeginAnimation(TranslateTransform.YProperty, ay, HandoffBehavior.SnapshotAndReplace);
            }
            else
            {
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                tt.Y = 0.0;
            }
        }

        public static void SlideFadeIn(FrameworkElement target, double offsetX, double offsetY, int durationMs)
        {
            SlideFadeIn(target, offsetX, offsetY, durationMs, null);
        }

        public static void SlideFadeOut(FrameworkElement target, double offsetX, double offsetY, int durationMs, bool collapseOnComplete, Action onCompleted)
        {
            if (target == null) return;
            TranslateTransform tt = EnsureTranslateTransform(target);

            if (IsReducedMotion || durationMs <= 0)
            {
                target.BeginAnimation(UIElement.OpacityProperty, null);
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                target.Opacity = 0.0;
                tt.X = 0.0;
                tt.Y = 0.0;
                if (collapseOnComplete) target.Visibility = Visibility.Collapsed;
                if (onCompleted != null) onCompleted();
                return;
            }

            Duration dur = new Duration(TimeSpan.FromMilliseconds(durationMs));
            IEasingFunction ease = EaseOutCubic();

            DoubleAnimation fade = new DoubleAnimation(0.0, dur);
            fade.EasingFunction = ease;
            fade.Completed += delegate
            {
                if (collapseOnComplete) target.Visibility = Visibility.Collapsed;
                tt.BeginAnimation(TranslateTransform.XProperty, null);
                tt.BeginAnimation(TranslateTransform.YProperty, null);
                tt.X = 0.0;
                tt.Y = 0.0;
                if (onCompleted != null) onCompleted();
            };
            target.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);

            if (Math.Abs(offsetX) > 0.01)
            {
                DoubleAnimation ax = new DoubleAnimation(offsetX, dur);
                ax.EasingFunction = ease;
                tt.BeginAnimation(TranslateTransform.XProperty, ax, HandoffBehavior.SnapshotAndReplace);
            }
            if (Math.Abs(offsetY) > 0.01)
            {
                DoubleAnimation ay = new DoubleAnimation(offsetY, dur);
                ay.EasingFunction = ease;
                tt.BeginAnimation(TranslateTransform.YProperty, ay, HandoffBehavior.SnapshotAndReplace);
            }
        }

        public static void SlideFadeOut(FrameworkElement target, double offsetX, double offsetY, int durationMs, bool collapseOnComplete)
        {
            SlideFadeOut(target, offsetX, offsetY, durationMs, collapseOnComplete, null);
        }

        public static void AnimateColumnWidth(ColumnDefinition column, double targetWidth, int durationMs, Action onCompleted)
        {
            if (column == null)
            {
                if (onCompleted != null) onCompleted();
                return;
            }

            if (targetWidth < 0.0) targetWidth = 0.0;

            EventHandler prevHandler;
            if (ActiveColumnAnimations.TryGetValue(column, out prevHandler))
            {
                CompositionTarget.Rendering -= prevHandler;
                ActiveColumnAnimations.Remove(column);
            }

            double startWidth = column.ActualWidth > 0.01
                ? column.ActualWidth
                : (column.Width.IsAbsolute ? column.Width.Value : 0.0);

            if (IsReducedMotion || durationMs <= 0 || Math.Abs(targetWidth - startWidth) < 0.5)
            {
                column.Width = new GridLength(targetWidth, GridUnitType.Pixel);
                if (onCompleted != null) onCompleted();
                return;
            }

            long startTicks = DateTime.UtcNow.Ticks;
            double totalMs = durationMs;
            EventHandler tickHandler = null;
            tickHandler = delegate(object sender, EventArgs e)
            {
                double elapsedMs = (DateTime.UtcNow.Ticks - startTicks) / 10000.0;
                double t = elapsedMs / totalMs;
                if (t >= 1.0)
                {
                    CompositionTarget.Rendering -= tickHandler;
                    ActiveColumnAnimations.Remove(column);
                    column.Width = new GridLength(targetWidth, GridUnitType.Pixel);
                    if (onCompleted != null) onCompleted();
                    return;
                }
                if (t < 0.0) t = 0.0;
                double inv = 1.0 - t;
                double eased = 1.0 - inv * inv * inv;
                double w = startWidth + (targetWidth - startWidth) * eased;
                column.Width = new GridLength(Math.Max(0.0, w), GridUnitType.Pixel);
            };

            ActiveColumnAnimations[column] = tickHandler;
            CompositionTarget.Rendering += tickHandler;
        }

        public static void AnimateColumnWidth(ColumnDefinition column, double targetWidth, int durationMs)
        {
            AnimateColumnWidth(column, targetWidth, durationMs, null);
        }

        public static void AnimateColumnWidth(ColumnDefinition column, double targetWidth)
        {
            AnimateColumnWidth(column, targetWidth, PanelCollapseMs, null);
        }

        public static void AnimatePanelWidth(FrameworkElement panel, double targetWidth, bool show, int durationMs, Action onCompleted)
        {
            if (panel == null)
            {
                if (onCompleted != null) onCompleted();
                return;
            }
            if (targetWidth < 0.0) targetWidth = 0.0;

            if (show)
            {
                panel.Visibility = Visibility.Visible;
            }

            if (IsReducedMotion || durationMs <= 0)
            {
                panel.BeginAnimation(FrameworkElement.WidthProperty, null);
                panel.BeginAnimation(UIElement.OpacityProperty, null);
                panel.Width = show ? targetWidth : 0.0;
                panel.Opacity = show ? 1.0 : 0.0;
                if (!show) panel.Visibility = Visibility.Collapsed;
                if (onCompleted != null) onCompleted();
                return;
            }

            double fromW = double.IsNaN(panel.Width) ? panel.ActualWidth : panel.Width;
            if (show && fromW <= 0.1) fromW = 0.0;
            double toW = show ? targetWidth : 0.0;

            Duration dur = new Duration(TimeSpan.FromMilliseconds(durationMs));
            IEasingFunction ease = EaseOutCubic();

            DoubleAnimation widthAnim = new DoubleAnimation(fromW, toW, dur);
            widthAnim.EasingFunction = ease;
            widthAnim.Completed += delegate
            {
                if (!show) panel.Visibility = Visibility.Collapsed;
                if (onCompleted != null) onCompleted();
            };
            panel.BeginAnimation(FrameworkElement.WidthProperty, widthAnim, HandoffBehavior.SnapshotAndReplace);

            DoubleAnimation opacityAnim = new DoubleAnimation(show ? 1.0 : 0.0, dur);
            opacityAnim.EasingFunction = ease;
            panel.BeginAnimation(UIElement.OpacityProperty, opacityAnim, HandoffBehavior.SnapshotAndReplace);
        }

        public static void AnimatePanelToggle(FrameworkElement panel, ColumnDefinition column, double expandedWidth, bool expand, int durationMs, Action onCompleted)
        {
            if (column == null)
            {
                AnimatePanelWidth(panel, expandedWidth, expand, durationMs, onCompleted);
                return;
            }

            if (expand)
            {
                if (panel != null)
                {
                    panel.Visibility = Visibility.Visible;
                    FadeIn(panel, Math.Min(durationMs, ToggleTabMs), Math.Min(panel.Opacity, 0.35), null);
                }
                AnimateColumnWidth(column, expandedWidth, durationMs, onCompleted);
            }
            else
            {
                if (panel != null)
                {
                    FadeOut(panel, Math.Min(durationMs, HoverPressMs + 30), false, null);
                }
                AnimateColumnWidth(column, 0.0, durationMs, delegate
                {
                    if (panel != null) panel.Visibility = Visibility.Collapsed;
                    if (onCompleted != null) onCompleted();
                });
            }
        }

        public static void AnimatePanelToggle(FrameworkElement panel, ColumnDefinition column, double expandedWidth, bool expand)
        {
            AnimatePanelToggle(panel, column, expandedWidth, expand, PanelCollapseMs, null);
        }

        public static void AttachSegmentedSlider(Border trackBorder, Panel itemsPanel)
        {
            if (trackBorder == null || itemsPanel == null) return;
            if (!ReferenceEquals(trackBorder.Child, itemsPanel)) return;

            var hostGrid = new Grid();
            hostGrid.SnapsToDevicePixels = true;

            var slider = new Border();
            slider.CornerRadius = new CornerRadius(14);
            slider.BorderThickness = new Thickness(0);
            slider.HorizontalAlignment = HorizontalAlignment.Left;
            slider.VerticalAlignment = VerticalAlignment.Stretch;
            slider.IsHitTestVisible = false;
            slider.Opacity = 0.0;
            slider.SetResourceReference(Border.BackgroundProperty, "SegmentActiveBg");

            var shift = new TranslateTransform(0.0, 0.0);
            slider.RenderTransform = shift;

            Style sliderItemStyle = UiTheme.StyleOf("SegmentedSliderItem");
            if (sliderItemStyle != null)
            {
                for (int i = 0; i < itemsPanel.Children.Count; i++)
                {
                    RadioButton rb = itemsPanel.Children[i] as RadioButton;
                    if (rb != null)
                    {
                        rb.Style = sliderItemStyle;
                    }
                }
            }

            trackBorder.Child = null;
            hostGrid.Children.Add(slider);
            hostGrid.Children.Add(itemsPanel);
            trackBorder.Child = hostGrid;

            bool initialized = false;

            Action<bool> syncSlider = delegate(bool animate)
            {
                RadioButton active = null;
                for (int i = 0; i < itemsPanel.Children.Count; i++)
                {
                    RadioButton rb = itemsPanel.Children[i] as RadioButton;
                    if (rb != null && rb.IsChecked == true && rb.Visibility == Visibility.Visible)
                    {
                        active = rb;
                        break;
                    }
                }

                if (active == null || active.ActualWidth <= 0.5 || itemsPanel.ActualWidth <= 0.5)
                {
                    slider.Opacity = 0.0;
                    return;
                }

                Point pos;
                try
                {
                    pos = active.TranslatePoint(new Point(0, 0), hostGrid);
                }
                catch
                {
                    return;
                }

                double targetX = pos.X;
                double targetW = active.ActualWidth;
                slider.Opacity = 1.0;

                if (!animate || !initialized || IsReducedMotion)
                {
                    shift.BeginAnimation(TranslateTransform.XProperty, null);
                    slider.BeginAnimation(FrameworkElement.WidthProperty, null);
                    shift.X = targetX;
                    slider.Width = targetW;
                    initialized = true;
                    return;
                }

                Duration dur = new Duration(TimeSpan.FromMilliseconds(ToggleTabMs));
                IEasingFunction ease = EaseOutCubic();

                DoubleAnimation moveAnim = new DoubleAnimation(targetX, dur);
                moveAnim.EasingFunction = ease;
                shift.BeginAnimation(TranslateTransform.XProperty, moveAnim, HandoffBehavior.SnapshotAndReplace);

                DoubleAnimation widthAnim = new DoubleAnimation(targetW, dur);
                widthAnim.EasingFunction = ease;
                slider.BeginAnimation(FrameworkElement.WidthProperty, widthAnim, HandoffBehavior.SnapshotAndReplace);
                initialized = true;
            };

            itemsPanel.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(delegate
            {
                syncSlider(true);
            }));

            itemsPanel.Loaded += delegate { syncSlider(false); };
            itemsPanel.SizeChanged += delegate { syncSlider(false); };
        }

        public static void Shake(FrameworkElement target, double amplitude, int durationMs)
        {
            if (target == null || IsReducedMotion || durationMs <= 0) return;
            TranslateTransform tt = EnsureTranslateTransform(target);

            var kf = new DoubleAnimationUsingKeyFrames();
            kf.Duration = new Duration(TimeSpan.FromMilliseconds(durationMs));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromPercent(0.0)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(-amplitude, KeyTime.FromPercent(0.20)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(amplitude * 0.8, KeyTime.FromPercent(0.45)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(-amplitude * 0.45, KeyTime.FromPercent(0.72)));
            kf.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromPercent(1.0)));

            tt.BeginAnimation(TranslateTransform.XProperty, kf, HandoffBehavior.SnapshotAndReplace);
        }

        public static void Shake(FrameworkElement target)
        {
            Shake(target, 4.5, PanelCollapseMs);
        }

        public static void PulseHighlight(UIElement target, int durationMs)
        {
            if (target == null || IsReducedMotion || durationMs <= 0) return;
            int clamped = durationMs > ToggleTabMs ? ToggleTabMs : durationMs;
            DoubleAnimation anim = new DoubleAnimation(0.78, 1.0, new Duration(TimeSpan.FromMilliseconds(clamped)));
            anim.EasingFunction = EaseOutCubic();
            anim.FillBehavior = FillBehavior.Stop;
            target.BeginAnimation(UIElement.OpacityProperty, anim, HandoffBehavior.SnapshotAndReplace);
        }

        public static void PulseHighlight(UIElement target)
        {
            PulseHighlight(target, ToggleTabMs);
        }
    }
}
