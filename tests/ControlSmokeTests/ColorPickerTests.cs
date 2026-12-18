using System;
using System.Globalization;
using System.Threading;
using System.Linq;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using iNKORE.UI.WPF.Modern.Controls;
using Xunit;

namespace iNKORE.UI.WPF.Modern.ControlSmokeTests;

public sealed class ColorPickerTests
{
    [Fact]
    public void ColorPicker_template_dictionary_loads_its_textbox_theme_resources()
    {
        RunOnSta(() =>
        {
            var dictionary = new ResourceDictionary
            {
                Source = new Uri(
                    "/iNKORE.UI.WPF.Modern.Controls;component/Controls/Windows/ColorPicker/ColorPicker.xaml",
                    UriKind.Relative)
            };

            Assert.Contains(typeof(ColorPicker), dictionary.Keys.Cast<object>()
                .OfType<Style>().Select(style => style.TargetType));
            Assert.Contains(dictionary.MergedDictionaries,
                merged => merged.Contains("DefaultTextBoxStyle"));
        });
    }

    [Fact]
    public void SelectedColor_is_two_way_bindable_and_raises_change_event()
    {
        RunOnSta(() =>
        {
            var picker = new global::iNKORE.UI.WPF.Modern.Controls.ColorPicker();
            var expected = Color.FromArgb(128, 12, 34, 56);
            var eventRaised = false;
            picker.SelectedColorChanged += (_, args) =>
            {
                eventRaised = true;
                Assert.Equal(Colors.DodgerBlue, args.OldValue);
                Assert.Equal(expected, args.NewValue);
            };

            picker.SelectedColor = expected;

            Assert.Equal(expected, picker.SelectedColor);
            Assert.True(eventRaised);
        });
    }

    [Fact]
    public void Alpha_can_be_disabled_without_changing_selected_color()
    {
        RunOnSta(() =>
        {
            var picker = new global::iNKORE.UI.WPF.Modern.Controls.ColorPicker
            {
                SelectedColor = Color.FromArgb(90, 10, 20, 30),
                IsAlphaEnabled = false
            };

            Assert.Equal((byte)90, picker.SelectedColor.A);
            Assert.False(picker.IsAlphaEnabled);
        });
    }

    [Fact]
    public void Recent_colors_collection_is_available_and_defaults_to_ten_entries()
    {
        RunOnSta(() =>
        {
            var picker = new global::iNKORE.UI.WPF.Modern.Controls.ColorPicker();
            var recent = Color.FromRgb(12, 34, 56);

            picker.RecentColors.Add(recent);

            Assert.Equal(10, picker.MaxRecentColors);
            Assert.Single(picker.RecentColors);
            Assert.Equal(recent, picker.RecentColors[0]);
        });
    }

    [Fact]
    public void Preset_palette_contains_the_expected_color_groups()
    {
        RunOnSta(() =>
        {
            var picker = new global::iNKORE.UI.WPF.Modern.Controls.ColorPicker();

            Assert.Equal(35, picker.PresetColors.Count);
            Assert.Contains(Colors.White, picker.PresetColors);
            Assert.Contains(Colors.Black, picker.PresetColors);
            Assert.Contains(Color.FromRgb(0x21, 0x96, 0xF3), picker.PresetColors);
        });
    }

    [Theory]
    [InlineData("en-US", "Color", "Recent colors")]
    [InlineData("zh-Hans", "颜色", "最近使用的颜色")]
    [InlineData("zh-Hant", "色彩", "最近使用的色彩")]
    [InlineData("ja", "色", "最近使用した色")]
    public void Labels_follow_the_current_ui_culture(string cultureName, string expectedColor, string expectedRecent)
    {
        RunOnSta(() =>
        {
            var originalCulture = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);
                var picker = new global::iNKORE.UI.WPF.Modern.Controls.ColorPicker();

                Assert.Equal(expectedColor, picker.ColorLabel);
                Assert.Equal(expectedRecent, picker.RecentColorsLabel);
                Assert.All(new[]
                {
                    picker.OpacityLabel, picker.HexLabel, picker.PresetsLabel,
                    picker.RedLabel, picker.GreenLabel, picker.BlueLabel,
                    picker.SpectrumAutomationName, picker.HueAutomationName,
                    picker.OpacityAutomationName, picker.HexAutomationName,
                    picker.RedAutomationName, picker.GreenAutomationName,
                    picker.BlueAutomationName, picker.PresetAutomationName,
                    picker.RecentAutomationName
                }, value => Assert.False(string.IsNullOrWhiteSpace(value)));
            }
            finally
            {
                CultureInfo.CurrentUICulture = originalCulture;
            }
        });
    }

    [Fact]
    public void High_contrast_state_exposes_the_current_system_setting()
    {
        RunOnSta(() =>
        {
            var picker = new global::iNKORE.UI.WPF.Modern.Controls.ColorPicker();

            Assert.Equal(SystemParameters.HighContrast, picker.IsHighContrast);
            Assert.True(global::iNKORE.UI.WPF.Modern.Controls.ColorPicker.IsHighContrastProperty.ReadOnly);
        });
    }

    [Fact]
    public void Spectrum_exposes_bounded_hsv_selection_values()
    {
        RunOnSta(() =>
        {
            var spectrum = new ColorSpectrum
            {
                Hue = 180,
                Saturation = 0.5,
                Brightness = 0.75
            };

            Assert.Equal(180, spectrum.Hue);
            Assert.Equal(0.5, spectrum.Saturation);
            Assert.Equal(0.75, spectrum.Brightness);
        });
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw failure;
    }
}
