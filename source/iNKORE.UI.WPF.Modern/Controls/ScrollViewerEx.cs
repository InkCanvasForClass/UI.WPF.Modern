using iNKORE.UI.WPF.Modern.Controls.Helpers;
using iNKORE.UI.WPF.Modern.Controls.Primitives;
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace iNKORE.UI.WPF.Modern.Controls
{
    public class ScrollViewerEx : ScrollViewer
    {
        private double LastVerticalLocation = 0;
        private double LastHorizontalLocation = 0;
        private bool _isVerticalAnimationActive;
        private bool _isHorizontalAnimationActive;
        private DoubleAnimation _verticalScrollAnimation;
        private DoubleAnimation _horizontalScrollAnimation;
        private readonly EventHandler _verticalScrollAnimationCompletedHandler;
        private readonly EventHandler _horizontalScrollAnimationCompletedHandler;
        private readonly Action _applyPendingWheelTargetsAction;
        private DispatcherOperation? _pendingWheelOperation;
        private double? _pendingVerticalWheelTarget;
        private double? _pendingHorizontalWheelTarget;
        private static bool s_isGlobalScrollAnimationEnabled = true;

        // CubicEase is immutable after freezing and can be shared by every scroll animation.
        // This avoids allocating a new Freezable for every mouse-wheel retarget.
        private static readonly CubicEase s_scrollEasingFunction = CreateScrollEasingFunction();

        private static CubicEase CreateScrollEasingFunction()
        {
            var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
            easing.Freeze();
            return easing;
        }

        public ScrollViewerEx()
        {
            _verticalScrollAnimationCompletedHandler = OnVerticalScrollAnimationCompleted;
            _horizontalScrollAnimationCompletedHandler = OnHorizontalScrollAnimationCompleted;
            _applyPendingWheelTargetsAction = ApplyPendingWheelTargets;
            Loaded += OnLoaded;
            var valueSource = DependencyPropertyHelper.GetValueSource(this, AutoPanningMode.IsEnabledProperty).BaseValueSource;
            if (valueSource == BaseValueSource.Default)
            {
                AutoPanningMode.SetIsEnabled(this, true);
            }
        }

        /// <summary>
        /// Gets or sets the process-wide switch that enables or disables animations for subsequent scroll requests.
        /// An animation that is already running is allowed to finish. A local IsScrollAnimationEnabled value can
        /// additionally disable animation for an individual viewer.
        /// </summary>
        public static bool IsGlobalScrollAnimationEnabled
        {
            get => s_isGlobalScrollAnimationEnabled;
            set => s_isGlobalScrollAnimationEnabled = value;
        }

        private bool CanAnimateScroll => IsScrollAnimationEnabled && IsGlobalScrollAnimationEnabled;

        #region Orientation

        public static readonly DependencyProperty OrientationProperty =
            DependencyProperty.Register(
                nameof(Orientation),
                typeof(Orientation),
                typeof(ScrollViewerEx),
                new PropertyMetadata(Orientation.Vertical));

        public Orientation Orientation
        {
            get => (Orientation)GetValue(OrientationProperty);
            set => SetValue(OrientationProperty, value);
        }

        #endregion

        #region AutoHideScrollBars

        public static readonly DependencyProperty AutoHideScrollBarsProperty =
            ScrollViewerHelper.AutoHideScrollBarsProperty
            .AddOwner(
                typeof(ScrollViewerEx),
                new PropertyMetadata(true, OnAutoHideScrollBarsChanged));

        public bool AutoHideScrollBars
        {
            get => (bool)GetValue(AutoHideScrollBarsProperty);
            set => SetValue(AutoHideScrollBarsProperty, value);
        }

        private static void OnAutoHideScrollBarsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is ScrollViewerEx sv)
            {
                sv.UpdateVisualState();
            }
        }

        #endregion

        #region RewriteWheelChange

        public static readonly DependencyProperty RewriteWheelChangeProperty =
            DependencyProperty.Register(
                nameof(RewriteWheelChange),
                typeof(bool),
                typeof(ScrollViewerEx),
                new PropertyMetadata(false));

        public bool RewriteWheelChange
        {
            get => (bool)GetValue(RewriteWheelChangeProperty);
            set => SetValue(RewriteWheelChangeProperty, value);
        }

        #endregion

        #region ForceUseSmoothScroll

        public static readonly DependencyProperty ForceUseSmoothScrollProperty =
            DependencyProperty.Register(
                nameof(ForceUseSmoothScroll),
                typeof(bool),
                typeof(ScrollViewerEx),
                new PropertyMetadata(true));

        public bool ForceUseSmoothScroll
        {
            get => (bool)GetValue(ForceUseSmoothScrollProperty);
            set => SetValue(ForceUseSmoothScrollProperty, value);
        }

        #endregion

        #region Wheel Sensitivity

        public static readonly DependencyProperty WheelSensitivityProperty =
            DependencyProperty.Register(
                nameof(WheelSensitivity),
                typeof(double),
                typeof(ScrollViewerEx),
                new PropertyMetadata(1.0));

        public double WheelSensitivity
        {
            get => (double)GetValue(WheelSensitivityProperty);
            set => SetValue(WheelSensitivityProperty, value);
        }

        #endregion

        #region IsScrollAnimationEnabled

        public static readonly DependencyProperty IsScrollAnimationEnabledProperty =
            DependencyProperty.Register(
                nameof(IsScrollAnimationEnabled),
                typeof(bool),
                typeof(ScrollViewerEx),
                new PropertyMetadata(true, OnIsScrollAnimationEnabledChanged));

        private static void OnIsScrollAnimationEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if ((bool)e.NewValue)
            {
                return;
            }

            var viewer = (ScrollViewerEx)d;
            viewer.FlushPendingWheelTargets();
            viewer.FinishActiveAnimations();
        }

        public bool IsScrollAnimationEnabled
        {
            get => (bool)GetValue(IsScrollAnimationEnabledProperty);
            set => SetValue(IsScrollAnimationEnabledProperty, value);
        }

        #endregion

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            LastVerticalLocation = VerticalOffset;
            LastHorizontalLocation = HorizontalOffset;
            /*if (ScrollInfo != null)
            {
                ScrollInfo = new ScrollInfoAdapter(ScrollInfo);
                ((ScrollInfoAdapter)ScrollInfo).UpdateOffsets();
                BindingOperations.SetBinding((ScrollInfoAdapter)ScrollInfo, ScrollInfoAdapter.ForceUseSmoothScrollProperty, new Binding
                {
                    Source = this,
                    Path = new PropertyPath(nameof(ForceUseSmoothScroll))
                });
            }*/
            UpdateVisualState(false);
        }

        /// <inheritdoc/>
        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);

            if (Style == null && ReadLocalValue(StyleProperty) == DependencyProperty.UnsetValue)
            {
                SetResourceReference(StyleProperty, typeof(ScrollViewer));
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            HandleWheelInput(e, GetDirection());
        }

        private void HandleWheelInput(MouseWheelEventArgs e, Orientation direction)
        {
            bool isVertical = direction == Orientation.Vertical;
            double wheelChange = isVertical
                ? (RewriteWheelChange && ActualHeight > 0
                    ? e.Delta * (ViewportHeight / 1.5) * WheelSensitivity / ActualHeight
                    : e.Delta * WheelSensitivity)
                : (RewriteWheelChange && ActualWidth > 0
                    ? e.Delta * (ViewportWidth / 1.5) * WheelSensitivity / ActualWidth
                    : e.Delta * WheelSensitivity);

            if (wheelChange == 0 || double.IsNaN(wheelChange) || double.IsInfinity(wheelChange))
            {
                return;
            }

            double scrollableExtent = isVertical ? ScrollableHeight : ScrollableWidth;
            double currentTarget = isVertical
                ? (_pendingVerticalWheelTarget ?? (_isVerticalAnimationActive ? LastVerticalLocation : VerticalOffset))
                : (_pendingHorizontalWheelTarget ?? (_isHorizontalAnimationActive ? LastHorizontalLocation : HorizontalOffset));
            currentTarget = Math.Max(0, Math.Min(scrollableExtent, currentTarget));

            double newTarget = Math.Max(0, Math.Min(scrollableExtent, currentTarget - wheelChange));

            // Allow the event to bubble when this viewer has reached the requested boundary.
            if (newTarget == currentTarget)
            {
                return;
            }

            e.Handled = true;

            // Coalesce wheel events delivered in the same dispatcher frame. This keeps a burst
            // of input from repeatedly replacing the animation clock and allocating animations.
            if (isVertical)
            {
                _pendingVerticalWheelTarget = newTarget;
            }
            else
            {
                _pendingHorizontalWheelTarget = newTarget;
            }

            SchedulePendingWheelUpdate();
        }

        protected override void OnScrollChanged(ScrollChangedEventArgs e)
        {
            base.OnScrollChanged(e);

            if (!_isVerticalAnimationActive)
            {
                LastVerticalLocation = VerticalOffset;
            }

            if (!_isHorizontalAnimationActive)
            {
                LastHorizontalLocation = HorizontalOffset;
            }
        }

        private Orientation GetDirection()
        {
            var isShiftDown = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

            if (Orientation == Orientation.Horizontal)
            {
                return isShiftDown ? Orientation.Vertical : Orientation.Horizontal;
            }
            else
            {
                return isShiftDown ? Orientation.Horizontal : Orientation.Vertical;
            }
        }

        /// <summary>
        /// Causes the <see cref="ScrollViewerEx"/> to load a new view into the viewport using the specified offsets and zoom factor.
        /// </summary>
        /// <param name="horizontalOffset">A value between 0 and <see cref="ScrollViewer.ScrollableWidth"/> that specifies the distance the content should be scrolled horizontally.</param>
        /// <param name="verticalOffset">A value between 0 and <see cref="ScrollViewer.ScrollableHeight"/> that specifies the distance the content should be scrolled vertically.</param>
        /// <param name="zoomFactor">A value between MinZoomFactor and MaxZoomFactor that specifies the required target ZoomFactor.</param>
        /// <returns><see langword="true"/> if the view is changed; otherwise, <see langword="false"/>.</returns>
        public bool ChangeView(double? horizontalOffset, double? verticalOffset, float? zoomFactor)
        {
            return ChangeView(horizontalOffset, verticalOffset, zoomFactor, false);
        }

        /// <summary>
        /// Causes the <see cref="ScrollViewerEx"/> to load a new view into the viewport using the specified offsets and zoom factor, and optionally disables scrolling animation.
        /// </summary>
        /// <param name="horizontalOffset">A value between 0 and <see cref="ScrollViewer.ScrollableWidth"/> that specifies the distance the content should be scrolled horizontally.</param>
        /// <param name="verticalOffset">A value between 0 and <see cref="ScrollViewer.ScrollableHeight"/> that specifies the distance the content should be scrolled vertically.</param>
        /// <param name="zoomFactor">A value between MinZoomFactor and MaxZoomFactor that specifies the required target ZoomFactor.</param>
        /// <param name="disableAnimation"><see langword="true"/> to disable zoom/pan animations while changing the view; otherwise, <see langword="false"/>. The default is false.</param>
        /// <returns><see langword="true"/> if the view is changed; otherwise, <see langword="false"/>.</returns>
        public bool ChangeView(double? horizontalOffset, double? verticalOffset, float? zoomFactor, bool disableAnimation)
        {
            FlushPendingWheelTargets();
            bool animate = CanAnimateScroll && !disableAnimation;

            if (horizontalOffset.HasValue)
            {
                double target = horizontalOffset.Value;
                if (!double.IsNaN(target) && !double.IsInfinity(target))
                {
                    target = Math.Max(0, Math.Min(ScrollableWidth, target));
                    double currentTarget = _isHorizontalAnimationActive ? LastHorizontalLocation : HorizontalOffset;
                    bool mustFinishActiveAnimation = _isHorizontalAnimationActive && disableAnimation;

                    // Repeated requests for the same destination must not restart the animation clock.
                    if (target != currentTarget || mustFinishActiveAnimation)
                    {
                        if (animate)
                        {
                            LastHorizontalLocation = target;
                            AnimateScroll(target, Orientation.Horizontal, 1);
                        }
                        else
                        {
                            Scroll(target, Orientation.Horizontal);
                        }
                    }
                }
            }

            if (verticalOffset.HasValue)
            {
                double target = verticalOffset.Value;
                if (!double.IsNaN(target) && !double.IsInfinity(target))
                {
                    target = Math.Max(0, Math.Min(ScrollableHeight, target));
                    double currentTarget = _isVerticalAnimationActive ? LastVerticalLocation : VerticalOffset;
                    bool mustFinishActiveAnimation = _isVerticalAnimationActive && disableAnimation;

                    // Keep an already-running animation when its destination is unchanged.
                    if (target != currentTarget || mustFinishActiveAnimation)
                    {
                        if (animate)
                        {
                            LastVerticalLocation = target;
                            AnimateScroll(target, Orientation.Vertical, 1);
                        }
                        else
                        {
                            Scroll(target, Orientation.Vertical);
                        }
                    }
                }
            }

            // Preserve the existing API contract: valid ChangeView requests return true.
            return true;
        }

        private void SchedulePendingWheelUpdate()
        {
            if (_pendingWheelOperation is null)
            {
                _pendingWheelOperation = Dispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    _applyPendingWheelTargetsAction);
            }
        }

        private void FlushPendingWheelTargets()
        {
            var operation = _pendingWheelOperation;
            _pendingWheelOperation = null;
            if (operation?.Status == DispatcherOperationStatus.Pending)
            {
                operation.Abort();
            }

            ApplyPendingWheelTargets();
        }

        private void ApplyPendingWheelTargets()
        {
            _pendingWheelOperation = null;

            double? verticalTarget = _pendingVerticalWheelTarget;
            double? horizontalTarget = _pendingHorizontalWheelTarget;
            _pendingVerticalWheelTarget = null;
            _pendingHorizontalWheelTarget = null;

            if (verticalTarget.HasValue)
            {
                ApplyWheelTarget(verticalTarget.Value, Orientation.Vertical);
            }

            if (horizontalTarget.HasValue)
            {
                ApplyWheelTarget(horizontalTarget.Value, Orientation.Horizontal);
            }
        }

        private void ApplyWheelTarget(double targetOffset, Orientation direction)
        {
            bool isVertical = direction == Orientation.Vertical;
            double extent = isVertical ? ScrollableHeight : ScrollableWidth;
            targetOffset = Math.Max(0, Math.Min(extent, targetOffset));

            double currentTarget = isVertical
                ? (_isVerticalAnimationActive ? LastVerticalLocation : VerticalOffset)
                : (_isHorizontalAnimationActive ? LastHorizontalLocation : HorizontalOffset);
            if (targetOffset == currentTarget)
            {
                return;
            }

            if (CanAnimateScroll)
            {
                if (isVertical)
                {
                    LastVerticalLocation = targetOffset;
                }
                else
                {
                    LastHorizontalLocation = targetOffset;
                }

                double distance = Math.Abs(currentTarget - targetOffset);
                double scale = Math.Max(0.2, Math.Min(1, distance / Math.Max(1, WheelSensitivity * 120)));
                AnimateScroll(targetOffset, direction, scale);
            }
            else
            {
                Scroll(targetOffset, direction);
            }
        }

        private void AnimateScroll(double targetOffset, Orientation direction, double scale)
        {
            double durationScale = Math.Max(0.2, Math.Min(1, scale));
            var animation = new DoubleAnimation
            {
                EasingFunction = s_scrollEasingFunction,
                Duration = TimeSpan.FromMilliseconds(400 * durationScale)
            };

            if (direction == Orientation.Vertical)
            {
                // Retarget from the current in-flight offset instead of snapping to the previous target.
                animation.From = VerticalOffset;
                animation.To = Math.Max(0, Math.Min(ScrollableHeight, targetOffset));
                _verticalScrollAnimation = animation;
                _isVerticalAnimationActive = true;
                animation.Completed += _verticalScrollAnimationCompletedHandler;
                UpdateAnimationState();
                BeginAnimation(ScrollViewerBehavior.VerticalOffsetProperty, animation);
            }
            else
            {
                animation.From = HorizontalOffset;
                animation.To = Math.Max(0, Math.Min(ScrollableWidth, targetOffset));
                _horizontalScrollAnimation = animation;
                _isHorizontalAnimationActive = true;
                animation.Completed += _horizontalScrollAnimationCompletedHandler;
                UpdateAnimationState();
                BeginAnimation(ScrollViewerBehavior.HorizontalOffsetProperty, animation);
            }
        }

        private void OnVerticalScrollAnimationCompleted(object sender, EventArgs e)
        {
            // WPF may raise Timeline.Completed with its generated Clock as sender.
            // The cached handler is axis-specific, so complete the current vertical clock.
            if (_verticalScrollAnimation is DoubleAnimation animation)
            {
                CompleteVerticalScrollAnimation(animation);
            }
        }

        private void OnHorizontalScrollAnimationCompleted(object sender, EventArgs e)
        {
            if (_horizontalScrollAnimation is DoubleAnimation animation)
            {
                CompleteHorizontalScrollAnimation(animation);
            }
        }

        private void CompleteVerticalScrollAnimation(DoubleAnimation animation)
        {
            if (!ReferenceEquals(animation, _verticalScrollAnimation))
            {
                return;
            }

            double finalOffset = animation.To ?? VerticalOffset;
            BeginAnimation(ScrollViewerBehavior.VerticalOffsetProperty, null);
            ScrollViewerBehavior.SetVerticalOffset(this, finalOffset);
            ScrollToVerticalOffset(finalOffset);
            _verticalScrollAnimation = null;
            _isVerticalAnimationActive = false;
            LastVerticalLocation = VerticalOffset;
            UpdateAnimationState();
        }

        private void CompleteHorizontalScrollAnimation(DoubleAnimation animation)
        {
            if (!ReferenceEquals(animation, _horizontalScrollAnimation))
            {
                return;
            }

            double finalOffset = animation.To ?? HorizontalOffset;
            BeginAnimation(ScrollViewerBehavior.HorizontalOffsetProperty, null);
            ScrollViewerBehavior.SetHorizontalOffset(this, finalOffset);
            ScrollToHorizontalOffset(finalOffset);
            _horizontalScrollAnimation = null;
            _isHorizontalAnimationActive = false;
            LastHorizontalLocation = HorizontalOffset;
            UpdateAnimationState();
        }

        private void Scroll(double targetOffset, Orientation direction)
        {
            if (direction == Orientation.Vertical)
            {
                targetOffset = Math.Max(0, Math.Min(ScrollableHeight, targetOffset));
                // Keep the active flag set while removing the animation. OnScrollChanged runs
                // during that removal and must not overwrite the intended final target.
                BeginAnimation(ScrollViewerBehavior.VerticalOffsetProperty, null);
                ScrollViewerBehavior.SetVerticalOffset(this, targetOffset);
                ScrollToVerticalOffset(targetOffset);
                _verticalScrollAnimation = null;
                _isVerticalAnimationActive = false;
                LastVerticalLocation = VerticalOffset;
            }
            else
            {
                targetOffset = Math.Max(0, Math.Min(ScrollableWidth, targetOffset));
                BeginAnimation(ScrollViewerBehavior.HorizontalOffsetProperty, null);
                ScrollViewerBehavior.SetHorizontalOffset(this, targetOffset);
                ScrollToHorizontalOffset(targetOffset);
                _horizontalScrollAnimation = null;
                _isHorizontalAnimationActive = false;
                LastHorizontalLocation = HorizontalOffset;
            }

            UpdateAnimationState();
        }

        private void UpdateAnimationState()
        {
            ScrollViewerBehavior.SetIsAnimating(
                this,
                _isVerticalAnimationActive || _isHorizontalAnimationActive);
        }

        private void FinishActiveAnimations()
        {
            if (_isVerticalAnimationActive)
            {
                Scroll(LastVerticalLocation, Orientation.Vertical);
            }

            if (_isHorizontalAnimationActive)
            {
                Scroll(LastHorizontalLocation, Orientation.Horizontal);
            }
        }

        private void UpdateVisualState(bool useTransitions = true)
        {
            string stateName = AutoHideScrollBars ? "NoIndicator" : "MouseIndicator";
            VisualStateManager.GoToState(this, stateName, useTransitions);
        }
    }
}
