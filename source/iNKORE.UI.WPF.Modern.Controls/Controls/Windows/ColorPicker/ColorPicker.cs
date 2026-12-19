using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using iNKORE.UI.WPF.Modern.Common;

namespace iNKORE.UI.WPF.Modern.Controls
{
    [TemplatePart(Name = PartPopup, Type = typeof(Popup))]
    [TemplatePart(Name = PartToggleButton, Type = typeof(ToggleButton))]
    [TemplatePart(Name = PartSpectrum, Type = typeof(ColorSpectrum))]
    [TemplatePart(Name = PartHueSlider, Type = typeof(Slider))]
    [TemplatePart(Name = PartRedTextBox, Type = typeof(TextBox))]
    [TemplatePart(Name = PartGreenTextBox, Type = typeof(TextBox))]
    [TemplatePart(Name = PartBlueTextBox, Type = typeof(TextBox))]
    [TemplatePart(Name = PartAlphaSlider, Type = typeof(Slider))]
    [TemplatePart(Name = PartHexTextBox, Type = typeof(TextBox))]
    public class ColorPicker : Control
    {
        private const string PartPopup = "PART_Popup";
        private const string PartToggleButton = "PART_ToggleButton";
        private const string PartSpectrum = "PART_Spectrum";
        private const string PartHueSlider = "PART_HueSlider";
        private const string PartRedTextBox = "PART_RedTextBox";
        private const string PartGreenTextBox = "PART_GreenTextBox";
        private const string PartBlueTextBox = "PART_BlueTextBox";
        private const string PartAlphaSlider = "PART_AlphaSlider";
        private const string PartHexTextBox = "PART_HexTextBox";

        private Popup _popup;
        private ToggleButton _toggleButton;
        private ColorSpectrum _spectrum;
        private Slider _hueSlider;
        private Slider _alphaSlider;
        private TextBox _hexTextBox;
        private TextBox _redTextBox;
        private TextBox _greenTextBox;
        private TextBox _blueTextBox;
        private ItemsControl _presetColorsItems;
        private bool _syncingInputs;
        private ItemsControl _recentColorsItems;
        private bool _updatingTemplate;
        private Color _colorWhenOpened;
        private Window _ownerWindow;
        private static readonly ControlStrings StringResources = new ControlStrings(typeof(ColorPicker), ModernControlCategory.Windows);

        public string ColorLabel => StringResources.GetLocalizedStringResource("ColorPickerColorLabel");
        public string OpacityLabel => StringResources.GetLocalizedStringResource("ColorPickerOpacityLabel");
        public string HexLabel => StringResources.GetLocalizedStringResource("ColorPickerHexLabel");
        public string PresetsLabel => StringResources.GetLocalizedStringResource("ColorPickerPresetsLabel");
        public string RecentColorsLabel => StringResources.GetLocalizedStringResource("ColorPickerRecentColorsLabel");
        public string RedLabel => StringResources.GetLocalizedStringResource("ColorPickerRedLabel");
        public string GreenLabel => StringResources.GetLocalizedStringResource("ColorPickerGreenLabel");
        public string BlueLabel => StringResources.GetLocalizedStringResource("ColorPickerBlueLabel");
        public string SpectrumAutomationName => StringResources.GetLocalizedStringResource("ColorPickerSpectrumAutomationName");
        public string HueAutomationName => StringResources.GetLocalizedStringResource("ColorPickerHueAutomationName");
        public string OpacityAutomationName => StringResources.GetLocalizedStringResource("ColorPickerOpacityAutomationName");
        public string HexAutomationName => StringResources.GetLocalizedStringResource("ColorPickerHexAutomationName");
        public string RedAutomationName => StringResources.GetLocalizedStringResource("ColorPickerRedAutomationName");
        public string GreenAutomationName => StringResources.GetLocalizedStringResource("ColorPickerGreenAutomationName");
        public string BlueAutomationName => StringResources.GetLocalizedStringResource("ColorPickerBlueAutomationName");
        public string PresetAutomationName => StringResources.GetLocalizedStringResource("ColorPickerPresetAutomationName");
        public string RecentAutomationName => StringResources.GetLocalizedStringResource("ColorPickerRecentAutomationName");

        private static readonly DependencyPropertyKey IsHighContrastPropertyKey =
            DependencyProperty.RegisterReadOnly(nameof(IsHighContrast), typeof(bool), typeof(ColorPicker),
                new FrameworkPropertyMetadata(SystemParameters.HighContrast));

        public static readonly DependencyProperty IsHighContrastProperty = IsHighContrastPropertyKey.DependencyProperty;

        public bool IsHighContrast => (bool)GetValue(IsHighContrastProperty);

        public ObservableCollection<Color> RecentColors { get; } = new ObservableCollection<Color>();
        public int MaxRecentColors { get; set; } = 10;
        public ObservableCollection<Color> PresetColors { get; } = CreatePresetColors();

        static ColorPicker()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(ColorPicker),
                new FrameworkPropertyMetadata(typeof(ColorPicker)));
        }

        public ColorPicker()
        {
            SelectedColor = Colors.DodgerBlue;
            Loaded += OnPickerLoaded;
            Unloaded += OnPickerUnloaded;
        }

        public static readonly DependencyProperty SelectedColorProperty =
            DependencyProperty.Register(nameof(SelectedColor), typeof(Color), typeof(ColorPicker),
                new FrameworkPropertyMetadata(Colors.DodgerBlue, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                    OnSelectedColorChanged));

        public Color SelectedColor
        {
            get => (Color)GetValue(SelectedColorProperty);
            set => SetValue(SelectedColorProperty, value);
        }

        public static readonly DependencyProperty IsDropDownOpenProperty =
            DependencyProperty.Register(nameof(IsDropDownOpen), typeof(bool), typeof(ColorPicker),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                    OnIsDropDownOpenChanged));

        public bool IsDropDownOpen
        {
            get => (bool)GetValue(IsDropDownOpenProperty);
            set => SetValue(IsDropDownOpenProperty, value);
        }

        public static readonly DependencyProperty IsAlphaEnabledProperty =
            DependencyProperty.Register(nameof(IsAlphaEnabled), typeof(bool), typeof(ColorPicker),
                new FrameworkPropertyMetadata(true, OnIsAlphaEnabledChanged));

        public bool IsAlphaEnabled
        {
            get => (bool)GetValue(IsAlphaEnabledProperty);
            set => SetValue(IsAlphaEnabledProperty, value);
        }

        public static readonly RoutedEvent SelectedColorChangedEvent =
            EventManager.RegisterRoutedEvent(nameof(SelectedColorChanged), RoutingStrategy.Bubble,
                typeof(RoutedPropertyChangedEventHandler<Color>), typeof(ColorPicker));

        public event RoutedPropertyChangedEventHandler<Color> SelectedColorChanged
        {
            add => AddHandler(SelectedColorChangedEvent, value);
            remove => RemoveHandler(SelectedColorChangedEvent, value);
        }

        public override void OnApplyTemplate()
        {
            if (_popup != null) _popup.Closed -= OnPopupClosed;
            if (_recentColorsItems != null) _recentColorsItems.RemoveHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnRecentColorClick));
            if (_presetColorsItems != null) _presetColorsItems.RemoveHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnPresetColorClick));
            if (_hueSlider != null) _hueSlider.ValueChanged -= OnHueChanged;
            if (_alphaSlider != null) _alphaSlider.ValueChanged -= OnAlphaChanged;
            if (_spectrum != null) _spectrum.SelectionChanged -= OnSpectrumSelectionChanged;
            if (_hexTextBox != null)
            {
                _hexTextBox.LostKeyboardFocus -= OnHexLostFocus;
                _hexTextBox.KeyDown -= OnHexKeyDown;
            }
            DetachRgbHandlers();

            base.OnApplyTemplate();

            _popup = GetTemplateChild(PartPopup) as Popup;
            _toggleButton = GetTemplateChild(PartToggleButton) as ToggleButton;
            _spectrum = GetTemplateChild(PartSpectrum) as ColorSpectrum;
            _hueSlider = GetTemplateChild(PartHueSlider) as Slider;
            _alphaSlider = GetTemplateChild(PartAlphaSlider) as Slider;
            _hexTextBox = GetTemplateChild(PartHexTextBox) as TextBox;
            _redTextBox = GetTemplateChild(PartRedTextBox) as TextBox;
            _greenTextBox = GetTemplateChild(PartGreenTextBox) as TextBox;
            _blueTextBox = GetTemplateChild(PartBlueTextBox) as TextBox;
            _presetColorsItems = GetTemplateChild("PART_PresetColors") as ItemsControl;
            _recentColorsItems = GetTemplateChild("PART_RecentColors") as ItemsControl;

            if (_popup != null) _popup.Closed += OnPopupClosed;
            if (_recentColorsItems != null)
            {
                _recentColorsItems.ItemsSource = RecentColors;
                _recentColorsItems.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnRecentColorClick), true);
            }
            if (_presetColorsItems != null)
                _presetColorsItems.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnPresetColorClick), true);

            if (_hueSlider != null) _hueSlider.ValueChanged += OnHueChanged;
            if (_alphaSlider != null) _alphaSlider.ValueChanged += OnAlphaChanged;
            if (_spectrum != null) _spectrum.SelectionChanged += OnSpectrumSelectionChanged;
            if (_hexTextBox != null)
            {
                _hexTextBox.LostKeyboardFocus += OnHexLostFocus;
                _hexTextBox.KeyDown += OnHexKeyDown;
            }
            AttachRgbHandlers();

            UpdateTemplateFromColor();
            UpdateAlphaVisibility();
        }

        private static void OnSelectedColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var picker = (ColorPicker)d;
            picker.UpdateTemplateFromColor();
            picker.RaiseEvent(new RoutedPropertyChangedEventArgs<Color>((Color)e.OldValue,
                (Color)e.NewValue, SelectedColorChangedEvent));
        }

        private static void OnIsDropDownOpenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var picker = (ColorPicker)d;
            var isOpen = (bool)e.NewValue;
            if (isOpen)
            {
                picker._colorWhenOpened = picker.SelectedColor;
                picker.AttachOwnerWindowHandlers();
            }
            else
            {
                picker.DetachOwnerWindowHandlers();
            }
            if (picker._popup != null && picker._popup.IsOpen != isOpen)
                picker._popup.IsOpen = isOpen;
        }

        private static void OnIsAlphaEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
            => ((ColorPicker)d).UpdateAlphaVisibility();

        private void OnPopupClosed(object sender, EventArgs e)
        {
            if (IsDropDownOpen) IsDropDownOpen = false;
            RememberRecentColor(_colorWhenOpened);
        }

        private void OnPickerLoaded(object sender, RoutedEventArgs e)
        {
            SetValue(IsHighContrastPropertyKey, SystemParameters.HighContrast);
            SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
            if (IsDropDownOpen) AttachOwnerWindowHandlers();
        }

        private void OnPickerUnloaded(object sender, RoutedEventArgs e)
        {
            SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
            DetachOwnerWindowHandlers();
        }

        private void OnSystemParametersChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SystemParameters.HighContrast))
            {
                Dispatcher.BeginInvoke(new Action(() =>
                    SetValue(IsHighContrastPropertyKey, SystemParameters.HighContrast)));
            }
        }

        private void AttachOwnerWindowHandlers()
        {
            var window = Window.GetWindow(this);
            if (window == null || ReferenceEquals(window, _ownerWindow)) return;
            DetachOwnerWindowHandlers();
            _ownerWindow = window;
            _ownerWindow.PreviewMouseDown += OnOwnerWindowPreviewMouseDown;
            _ownerWindow.Deactivated += OnOwnerWindowDeactivated;
        }

        private void DetachOwnerWindowHandlers()
        {
            if (_ownerWindow == null) return;
            _ownerWindow.PreviewMouseDown -= OnOwnerWindowPreviewMouseDown;
            _ownerWindow.Deactivated -= OnOwnerWindowDeactivated;
            _ownerWindow = null;
        }

        private void OnOwnerWindowPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!IsDropDownOpen) return;

            var source = e.OriginalSource as DependencyObject;
            // Popup content lives in a separate presentation source, so it is not
            // a visual descendant of this ColorPicker. Treat it as part of the
            // control; otherwise every spectrum/slider/text-box click dismisses
            // the popup before the input control can process the mouse event.
            if (source != null &&
                (FindAncestor<ColorPicker>(source) == this || IsInPopupPresentationSource(source)))
                return;

            IsDropDownOpen = false;
        }

        private bool IsInPopupPresentationSource(DependencyObject source)
        {
            if (_popup?.Child is not Visual popupVisual || source is not Visual sourceVisual) return false;
            var popupSource = PresentationSource.FromVisual(popupVisual);
            return popupSource != null && ReferenceEquals(popupSource, PresentationSource.FromVisual(sourceVisual));
        }

        private void OnOwnerWindowDeactivated(object sender, EventArgs e)
        {
            if (IsDropDownOpen) IsDropDownOpen = false;
        }

        private void RememberRecentColor(Color color)
        {
            if (color == SelectedColor) return;
            for (var i = RecentColors.Count - 1; i >= 0; i--)
                if (RecentColors[i] == SelectedColor) RecentColors.RemoveAt(i);
            RecentColors.Insert(0, SelectedColor);
            while (RecentColors.Count > Math.Max(1, MaxRecentColors))
                RecentColors.RemoveAt(RecentColors.Count - 1);
        }

        private void OnRecentColorClick(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source)
            {
                var button = FindAncestor<Button>(source);
                if (button?.Tag is Color color)
                {
                    SelectedColor = color;
                    IsDropDownOpen = false;
                    e.Handled = true;
                }
            }
        }

        private static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            while (current != null)
            {
                if (current is T match) return match;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private void OnHueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updatingTemplate) return;
            if (_spectrum != null) _spectrum.Hue = e.NewValue;
            UpdateColorFromSpectrum();
        }

        private void OnAlphaChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updatingTemplate) return;
            SelectedColor = Color.FromArgb((byte)Math.Round(e.NewValue), SelectedColor.R, SelectedColor.G, SelectedColor.B);
        }

        private void OnSpectrumSelectionChanged(object sender, RoutedEventArgs e) => UpdateColorFromSpectrum();

        private void OnHexLostFocus(object sender, KeyboardFocusChangedEventArgs e) => ApplyHexText();
        private void OnHexKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ApplyHexText();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                UpdateTemplateFromColor();
                e.Handled = true;
            }
        }

        private void ApplyHexText()
        {
            if (_hexTextBox == null) return;
            var value = _hexTextBox.Text?.Trim();
            if (string.IsNullOrEmpty(value)) return;
            try
            {
                if (!TryParseHexColor(value, out var parsed))
                {
                    UpdateTemplateFromColor();
                    return;
                }

                if (!IsAlphaEnabled || value.TrimStart('#').Length != 8)
                    parsed = Color.FromArgb(SelectedColor.A, parsed.R, parsed.G, parsed.B);
                SelectedColor = parsed;
            }
            catch (FormatException)
            {
                UpdateTemplateFromColor();
            }
            catch (NotSupportedException)
            {
                UpdateTemplateFromColor();
            }
        }

        private static bool TryParseHexColor(string text, out Color color)
        {
            color = Colors.White;
            var value = text?.Trim();
            if (string.IsNullOrEmpty(value)) return false;
            if (value.StartsWith("#", StringComparison.Ordinal)) value = value.Substring(1);

            if (value.Length == 3)
            {
                if (!byte.TryParse(value.Substring(0, 1), System.Globalization.NumberStyles.HexNumber, null, out var r) ||
                    !byte.TryParse(value.Substring(1, 1), System.Globalization.NumberStyles.HexNumber, null, out var g) ||
                    !byte.TryParse(value.Substring(2, 1), System.Globalization.NumberStyles.HexNumber, null, out var b))
                    return false;
                color = Color.FromRgb((byte)(r * 17), (byte)(g * 17), (byte)(b * 17));
                return true;
            }

            if (value.Length == 6 || value.Length == 8)
            {
                var offset = value.Length == 8 ? 2 : 0;
                if (!byte.TryParse(value.Substring(offset, 2), System.Globalization.NumberStyles.HexNumber, null, out var red) ||
                    !byte.TryParse(value.Substring(offset + 2, 2), System.Globalization.NumberStyles.HexNumber, null, out var green) ||
                    !byte.TryParse(value.Substring(offset + 4, 2), System.Globalization.NumberStyles.HexNumber, null, out var blue))
                    return false;

                var alpha = (byte)255;
                if (value.Length == 8 &&
                    !byte.TryParse(value.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, null, out alpha))
                    return false;

                color = Color.FromArgb(alpha, red, green, blue);
                return true;
            }

            return false;
        }

        private void AttachRgbHandlers()
        {
            foreach (var box in new[] { _redTextBox, _greenTextBox, _blueTextBox })
            {
                if (box == null) continue;
                box.LostKeyboardFocus += OnRgbLostFocus;
                box.KeyDown += OnRgbKeyDown;
            }
        }

        private void DetachRgbHandlers()
        {
            foreach (var box in new[] { _redTextBox, _greenTextBox, _blueTextBox })
            {
                if (box == null) continue;
                box.LostKeyboardFocus -= OnRgbLostFocus;
                box.KeyDown -= OnRgbKeyDown;
            }
        }

        private void OnRgbLostFocus(object sender, KeyboardFocusChangedEventArgs e) => ApplyRgbInputs();
        private void OnRgbKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { ApplyRgbInputs(); e.Handled = true; }
            else if (e.Key == Key.Escape) { UpdateTemplateFromColor(); e.Handled = true; }
        }

        private void ApplyRgbInputs()
        {
            if (_syncingInputs || _redTextBox == null || _greenTextBox == null || _blueTextBox == null) return;
            if (byte.TryParse(_redTextBox.Text, out var r) &&
                byte.TryParse(_greenTextBox.Text, out var g) &&
                byte.TryParse(_blueTextBox.Text, out var b))
                SelectedColor = Color.FromArgb(SelectedColor.A, r, g, b);
            else SyncRgbInputs();
        }

        private void SyncRgbInputs()
        {
            if (_redTextBox == null || _greenTextBox == null || _blueTextBox == null) return;
            _syncingInputs = true;
            try
            {
                _redTextBox.Text = SelectedColor.R.ToString();
                _greenTextBox.Text = SelectedColor.G.ToString();
                _blueTextBox.Text = SelectedColor.B.ToString();
            }
            finally { _syncingInputs = false; }
        }

        private void OnPresetColorClick(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source)
            {
                var button = FindAncestor<Button>(source);
                if (button?.Tag is Color color)
                    SelectedColor = Color.FromArgb(SelectedColor.A, color.R, color.G, color.B);
            }
        }

        private static ObservableCollection<Color> CreatePresetColors()
        {
            var values = new[]
            {
                "#FFFFFF", "#F5F5F5", "#E0E0E0", "#CCCCCC", "#A6A6A6", "#808080", "#666666", "#4D4D4D", "#333333", "#1A1A1A", "#000000",
                "#F44336", "#D32F2F", "#B71C1C", "#FF9800", "#FF5722", "#FFC107",
                "#4CAF50", "#2E7D32", "#8BC34A", "#CDDC39", "#009688", "#00BFA5",
                "#2196F3", "#1976D2", "#0D47A1", "#03A9F4", "#00BCD4", "#29B6F6",
                "#9C27B0", "#673AB7", "#7B1FA2", "#E91E63", "#EC407A", "#C2185B"
            };
            var colors = new ObservableCollection<Color>();
            foreach (var value in values) colors.Add((Color)ColorConverter.ConvertFromString(value));
            return colors;
        }

        private void UpdateColorFromSpectrum()
        {
            if (_spectrum == null) return;
            var rgb = HsvToRgb(_spectrum.Hue, _spectrum.Saturation, _spectrum.Brightness);
            SelectedColor = Color.FromArgb(SelectedColor.A, rgb.R, rgb.G, rgb.B);
        }

        private void UpdateTemplateFromColor()
        {
            if (_spectrum == null && _hueSlider == null && _alphaSlider == null && _hexTextBox == null) return;
            _updatingTemplate = true;
            try
            {
                RgbToHsv(SelectedColor, out var h, out var s, out var v);
                if (_hueSlider != null) _hueSlider.Value = h;
                if (_spectrum != null)
                {
                    _spectrum.Hue = h;
                    _spectrum.Saturation = s;
                    _spectrum.Brightness = v;
                }
                if (_alphaSlider != null) _alphaSlider.Value = SelectedColor.A;
                if (_hexTextBox != null)
                    _hexTextBox.Text = IsAlphaEnabled
                        ? $"#{SelectedColor.A:X2}{SelectedColor.R:X2}{SelectedColor.G:X2}{SelectedColor.B:X2}"
                        : $"#{SelectedColor.R:X2}{SelectedColor.G:X2}{SelectedColor.B:X2}";
                SyncRgbInputs();
            }
            finally { _updatingTemplate = false; }
        }

        private void UpdateAlphaVisibility()
        {
            if (GetTemplateChild("PART_AlphaPanel") is UIElement panel)
                panel.Visibility = IsAlphaEnabled ? Visibility.Visible : Visibility.Collapsed;
            UpdateTemplateFromColor();
        }

        internal static Color HsvToRgb(double hue, double saturation, double value)
        {
            hue = (hue % 360 + 360) % 360;
            var c = value * saturation;
            var x = c * (1 - Math.Abs((hue / 60) % 2 - 1));
            var m = value - c;
            double r = 0, g = 0, b = 0;
            if (hue < 60) { r = c; g = x; }
            else if (hue < 120) { r = x; g = c; }
            else if (hue < 180) { g = c; b = x; }
            else if (hue < 240) { g = x; b = c; }
            else if (hue < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromRgb(ToByte((r + m) * 255), ToByte((g + m) * 255), ToByte((b + m) * 255));
        }

        private static void RgbToHsv(Color color, out double hue, out double saturation, out double value)
        {
            var r = color.R / 255d; var g = color.G / 255d; var b = color.B / 255d;
            var max = Math.Max(r, Math.Max(g, b)); var min = Math.Min(r, Math.Min(g, b));
            var delta = max - min;
            hue = delta == 0 ? 0 : max == r ? 60 * (((g - b) / delta) % 6) :
                max == g ? 60 * (((b - r) / delta) + 2) : 60 * (((r - g) / delta) + 4);
            if (hue < 0) hue += 360;
            saturation = max == 0 ? 0 : delta / max;
            value = max;
        }

        private static byte ToByte(double value) => (byte)Math.Max(0, Math.Min(255, Math.Round(value)));
    }

    public class ColorSpectrum : FrameworkElement
    {
        public static readonly DependencyProperty HueProperty =
            DependencyProperty.Register(nameof(Hue), typeof(double), typeof(ColorSpectrum),
                new FrameworkPropertyMetadata(210d, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty SaturationProperty =
            DependencyProperty.Register(nameof(Saturation), typeof(double), typeof(ColorSpectrum),
                new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty BrightnessProperty =
            DependencyProperty.Register(nameof(Brightness), typeof(double), typeof(ColorSpectrum),
                new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Hue { get => (double)GetValue(HueProperty); set => SetValue(HueProperty, value); }
        public double Saturation { get => (double)GetValue(SaturationProperty); set => SetValue(SaturationProperty, value); }
        public double Brightness { get => (double)GetValue(BrightnessProperty); set => SetValue(BrightnessProperty, value); }

        public event RoutedEventHandler SelectionChanged;

        public ColorSpectrum()
        {
            Focusable = true;
            MinHeight = 120;
            MinWidth = 180;
            MouseLeftButtonDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseUp;
            KeyDown += OnKeyDown;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var rect = new Rect(RenderSize);
            if (rect.Width <= 0 || rect.Height <= 0) return;

            var hueColor = ColorPicker.HsvToRgb(Hue, 1, 1);
            dc.DrawRectangle(new SolidColorBrush(hueColor), null, rect);
            dc.DrawRectangle(new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0), null, rect);
            dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90), null, rect);

            var x = Saturation * rect.Width;
            var y = (1 - Brightness) * rect.Height;
            var pen = new Pen(Brushes.White, 2);
            dc.DrawEllipse(null, pen, new Point(x, y), 6, 6);
            dc.DrawEllipse(null, new Pen(Brushes.Black, 1), new Point(x, y), 7, 7);
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            Focus();
            CaptureMouse();
            UpdateSelection(e.GetPosition(this));
            e.Handled = true;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                UpdateSelection(e.GetPosition(this));
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.01;
            if (e.Key == Key.Left) Saturation = Math.Max(0, Saturation - step);
            else if (e.Key == Key.Right) Saturation = Math.Min(1, Saturation + step);
            else if (e.Key == Key.Up) Brightness = Math.Min(1, Brightness + step);
            else if (e.Key == Key.Down) Brightness = Math.Max(0, Brightness - step);
            else return;
            SelectionChanged?.Invoke(this, new RoutedEventArgs());
            e.Handled = true;
        }

        private void UpdateSelection(Point point)
        {
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            Saturation = Math.Max(0, Math.Min(1, point.X / ActualWidth));
            Brightness = 1 - Math.Max(0, Math.Min(1, point.Y / ActualHeight));
            SelectionChanged?.Invoke(this, new RoutedEventArgs());
        }
    }
}
