using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace iNKORE.UI.WPF.Modern.Controls.Primitives
{
    /// <summary>
    /// Represents the visual elements of a DataGridCell.
    /// </summary>
    public class DataGridCellPresenter : ContentPresenter
    {
        /// <summary>
        /// Initializes a new instance of the DataGridCellPresenter class.
        /// </summary>
        #region Background

        public static readonly DependencyProperty BackgroundProperty =
            Panel.BackgroundProperty.AddOwner(typeof(DataGridCellPresenter),
                new FrameworkPropertyMetadata(
                    null,
                    FrameworkPropertyMetadataOptions.AffectsRender |
                    FrameworkPropertyMetadataOptions.SubPropertiesDoNotAffectRender));

        public Brush Background
        {
            get { return (Brush)GetValue(BackgroundProperty); }
            set { SetValue(BackgroundProperty, value); }
        }

        #endregion

        #region CurrencyVisualBrush

        public static readonly DependencyProperty CurrencyVisualBrushProperty =
            DependencyProperty.Register(
                nameof(CurrencyVisualBrush),
                typeof(Brush),
                typeof(DataGridCellPresenter),
                new FrameworkPropertyMetadata(
                    null,
                    FrameworkPropertyMetadataOptions.AffectsRender,
                    OnCurrencyVisualBrushChanged));

        public Brush CurrencyVisualBrush
        {
            get => (Brush)GetValue(CurrencyVisualBrushProperty);
            set => SetValue(CurrencyVisualBrushProperty, value);
        }

        private static void OnCurrencyVisualBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((DataGridCellPresenter)d)._currencyVisualPen = null;
        }

        #endregion

        #region CurrencyVisualThickness

        public static readonly DependencyProperty CurrencyVisualThicknessProperty =
            DependencyProperty.Register(
                nameof(CurrencyVisualThickness),
                typeof(double),
                typeof(DataGridCellPresenter),
                new FrameworkPropertyMetadata(
                    0.0,
                    FrameworkPropertyMetadataOptions.AffectsRender,
                    OnCurrencyVisualThicknessChanged));

        public double CurrencyVisualThickness
        {
            get => (double)GetValue(CurrencyVisualThicknessProperty);
            set => SetValue(CurrencyVisualThicknessProperty, value);
        }

        private static void OnCurrencyVisualThicknessChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((DataGridCellPresenter)d)._currencyVisualPen = null;
        }

        #endregion

        #region FocusVisualPrimaryBrush

        public static readonly DependencyProperty FocusVisualPrimaryBrushProperty =
            DependencyProperty.Register(
                nameof(FocusVisualPrimaryBrush),
                typeof(Brush),
                typeof(DataGridCellPresenter),
                new FrameworkPropertyMetadata(
                    null,
                    FrameworkPropertyMetadataOptions.AffectsRender,
                    OnFocusVisualPrimaryBrushChanged));

        public Brush FocusVisualPrimaryBrush
        {
            get => (Brush)GetValue(FocusVisualPrimaryBrushProperty);
            set => SetValue(FocusVisualPrimaryBrushProperty, value);
        }

        private static void OnFocusVisualPrimaryBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((DataGridCellPresenter)d)._focusVisualPrimaryPen = null;
        }

        #endregion

        #region FocusVisualPrimaryThickness

        public static readonly DependencyProperty FocusVisualPrimaryThicknessProperty =
            DependencyProperty.Register(
                nameof(FocusVisualPrimaryThickness),
                typeof(double),
                typeof(DataGridCellPresenter),
                new FrameworkPropertyMetadata(
                    0.0,
                    FrameworkPropertyMetadataOptions.AffectsRender,
                    OnFocusVisualPrimaryThicknessChanged));

        public double FocusVisualPrimaryThickness
        {
            get => (double)GetValue(FocusVisualPrimaryThicknessProperty);
            set => SetValue(FocusVisualPrimaryThicknessProperty, value);
        }

        private static void OnFocusVisualPrimaryThicknessChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((DataGridCellPresenter)d)._focusVisualPrimaryPen = null;
        }

        #endregion

        #region FocusVisualSecondaryBrush

        public static readonly DependencyProperty FocusVisualSecondaryBrushProperty =
            DependencyProperty.Register(
                nameof(FocusVisualSecondaryBrush),
                typeof(Brush),
                typeof(DataGridCellPresenter),
                new FrameworkPropertyMetadata(
                    null,
                    FrameworkPropertyMetadataOptions.AffectsRender,
                    OnFocusVisualSecondaryBrushChanged));

        public Brush FocusVisualSecondaryBrush
        {
            get => (Brush)GetValue(FocusVisualSecondaryBrushProperty);
            set => SetValue(FocusVisualSecondaryBrushProperty, value);
        }

        private static void OnFocusVisualSecondaryBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((DataGridCellPresenter)d)._focusVisualSecondaryPen = null;
        }

        #endregion

        #region FocusVisualSecondaryThickness

        public static readonly DependencyProperty FocusVisualSecondaryThicknessProperty =
            DependencyProperty.Register(
                nameof(FocusVisualSecondaryThickness),
                typeof(double),
                typeof(DataGridCellPresenter),
                new FrameworkPropertyMetadata(
                    0.0,
                    FrameworkPropertyMetadataOptions.AffectsRender,
                    OnFocusVisualSecondaryThicknessChanged));

        public double FocusVisualSecondaryThickness
        {
            get => (double)GetValue(FocusVisualSecondaryThicknessProperty);
            set => SetValue(FocusVisualSecondaryThicknessProperty, value);
        }

        private static void OnFocusVisualSecondaryThicknessChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((DataGridCellPresenter)d)._focusVisualSecondaryPen = null;
        }

        #endregion

        #region IsCurrencyVisualVisible

        public static readonly DependencyProperty IsCurrencyVisualVisibleProperty =
            DependencyProperty.Register(
                nameof(IsCurrencyVisualVisible),
                typeof(bool),
                typeof(DataGridCellPresenter),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool IsCurrencyVisualVisible
        {
            get => (bool)GetValue(IsCurrencyVisualVisibleProperty);
            set => SetValue(IsCurrencyVisualVisibleProperty, value);
        }

        #endregion

        #region IsFocusVisualVisible

        public static readonly DependencyProperty IsFocusVisualVisibleProperty =
            DependencyProperty.Register(
                nameof(IsFocusVisualVisible),
                typeof(bool),
                typeof(DataGridCellPresenter),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool IsFocusVisualVisible
        {
            get => (bool)GetValue(IsFocusVisualVisibleProperty);
            set => SetValue(IsFocusVisualVisibleProperty, value);
        }

        #endregion

        protected override void OnRender(DrawingContext dc)
        {
            Brush background = Background;
            if (background != null)
            {
                dc.DrawRectangle(background, null, new Rect(RenderSize));
            }

            base.OnRender(dc);

            if (IsCurrencyVisualVisible)
            {
                DrawBorder(dc, CurrencyVisualBrush, CurrencyVisualThickness, ref _currencyVisualPen);
            }

            if (IsFocusVisualVisible)
            {
                double primaryThickness = FocusVisualPrimaryThickness;
                DrawBorder(dc, FocusVisualPrimaryBrush, primaryThickness, ref _focusVisualPrimaryPen);
                DrawBorder(dc, FocusVisualSecondaryBrush, FocusVisualSecondaryThickness, ref _focusVisualSecondaryPen, primaryThickness);
            }
        }

        private void DrawBorder(
            DrawingContext dc,
            Brush brush,
            double thickness,
            ref Pen penCache,
            double margin = 0)
        {
            if (thickness <= 0 || brush == null)
            {
                return;
            }

            Pen pen = penCache;
            if (pen == null)
            {
                pen = new Pen(brush, thickness);
                if (brush.IsFrozen)
                {
                    pen.Freeze();
                }

                penCache = pen;
            }

            double halfThickness = thickness * 0.5;
            Rect rect = new Rect(
                new Point(margin + halfThickness, margin + halfThickness),
                new Point(RenderSize.Width - margin - halfThickness, RenderSize.Height - margin - halfThickness));

            dc.DrawRectangle(null, pen, rect);
        }

        private Pen _currencyVisualPen;
        private Pen _focusVisualPrimaryPen;
        private Pen _focusVisualSecondaryPen;
    }
}
