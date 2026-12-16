using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.WinForms
{
    public enum ThemeMode
    {
        System,
        Light,
        Dark
    }

    public sealed class ThemePalette
    {
        public bool IsDark { get; init; }
        public Color Background { get; init; }
        public Color Panel { get; init; }
        public Color Input { get; init; }
        public Color Text { get; init; }
        public Color Muted { get; init; }
        public Color Accent { get; init; }
        public Color Border { get; init; }
        public Color Selection { get; init; }
        public Color Button { get; init; }
        public Color ButtonHover { get; init; }
        public Color ButtonPressed { get; init; }
        public Color AccentText { get; init; }
        public Color Success { get; init; }
        public Color Error { get; init; }
        public Color Warning { get; init; }
    }

    /// <summary>
    /// Applies the application theme (System / Light / Dark) to WinForms controls.
    /// Styling is tracked per control so the same control is not re-styled twice for one theme generation.
    /// </summary>
    public static class ThemeManager
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
        private const string PersonalizeRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string AppsUseLightThemeValueName = "AppsUseLightTheme";

        private static readonly Color DarkPaletteError = Color.FromArgb(0xF8, 0x71, 0x71);
        private static readonly Color LightPaletteError = Color.FromArgb(0xB4, 0x23, 0x18);

        private static readonly ThemePalette SystemDefaultPalette = new()
        {
            IsDark = false,
            Background = SystemColors.Control,
            Panel = SystemColors.Control,
            Input = SystemColors.Window,
            Text = SystemColors.ControlText,
            Muted = SystemColors.GrayText,
            Accent = Color.FromArgb(0x91, 0x46, 0xFF),
            Border = SystemColors.ControlDark,
            Selection = SystemColors.Highlight,
            Button = SystemColors.Control,
            ButtonHover = SystemColors.ControlLight,
            ButtonPressed = SystemColors.ControlDark,
            AccentText = Color.White,
            Success = Color.ForestGreen,
            Error = Color.Firebrick,
            Warning = Color.DarkOrange
        };

        private static readonly ConditionalWeakTable<object, AppliedInfo> AppliedControls = new();
        private static int _generation;
        private static ThemePalette _currentPalette = CreateLightPalette();

        public static ThemeMode CurrentMode { get; private set; } = ThemeMode.System;

        public static ThemePalette CurrentPalette => _currentPalette;

        public static bool CurrentIsDark => _currentPalette.IsDark;

        public static Color TextColor => _currentPalette.Text;

        public static Color MutedColor => _currentPalette.Muted;

        public static Color ErrorColor => _currentPalette.Error;

        public static Color SuccessColor => _currentPalette.Success;

        public static Color WarningColor => _currentPalette.Warning;

        public static ThemeMode ParseMode(string? value)
        {
            return SettingsDraftMapper.NormalizeTheme(value) switch
            {
                "Dark" => ThemeMode.Dark,
                "Light" => ThemeMode.Light,
                _ => ThemeMode.System
            };
        }

        public static bool ResolveIsDark(ThemeMode mode)
        {
            if (mode == ThemeMode.Dark)
            {
                return true;
            }

            if (mode == ThemeMode.Light)
            {
                return false;
            }

            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(PersonalizeRegistryPath, writable: false);
                var value = key?.GetValue(AppsUseLightThemeValueName);
                if (value is int intValue)
                {
                    return intValue == 0;
                }

                if (value is long longValue)
                {
                    return longValue == 0;
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        public static void ApplyTheme(ThemeMode mode)
        {
            CurrentMode = mode;
            _generation++;
            _currentPalette = ResolveIsDark(mode) ? CreateDarkPalette() : CreateLightPalette();
        }

        public static void ApplyToOpenForms(ThemeMode mode)
        {
            ApplyTheme(mode);
            var forms = new List<Form>();
            try
            {
                foreach (Form form in Application.OpenForms)
                {
                    if (form != null && !form.IsDisposed)
                    {
                        forms.Add(form);
                    }
                }
            }
            catch
            {
            }

            foreach (var form in forms)
            {
                try
                {
                    Apply(form);
                }
                catch
                {
                }
            }
        }

        public static void Apply(Form? form)
        {
            if (form == null || form.IsDisposed || form.Disposing)
            {
                return;
            }

            try
            {
                ApplyControlTree(form);
            }
            catch
            {
            }

            ApplyTitleBar(form, _currentPalette.IsDark);
        }

        public static void ApplyControlTree(Control? root)
        {
            if (root == null || root.IsDisposed || root.Disposing)
            {
                return;
            }

            StyleControl(root);
            if (root is UpDownBase)
            {
                // NumericUpDown owns an internal text box; UpDownBase propagates colors itself.
                return;
            }

            var children = new List<Control>();
            try
            {
                foreach (Control child in root.Controls)
                {
                    children.Add(child);
                }
            }
            catch
            {
            }

            foreach (var child in children)
            {
                ApplyControlTree(child);
            }
        }

        public static void ApplyToolStrip(ToolStrip? strip)
        {
            if (strip == null || strip.IsDisposed || strip.Disposing)
            {
                return;
            }

            try
            {
                StyleToolStrip(strip, _currentPalette);
            }
            catch
            {
            }
        }

        public static void SetAccent(Button? button)
        {
            if (button == null || button.IsDisposed || button.Disposing)
            {
                return;
            }

            try
            {
                AppliedControls.TryGetValue(button, out var existing);
                var updated = new AppliedInfo
                {
                    Generation = existing?.Generation ?? -1,
                    Palette = existing?.Palette,
                    Accent = true,
                    Danger = existing?.Danger ?? false
                };
                AppliedControls.Remove(button);
                AppliedControls.Add(button, updated);

                if (existing != null && existing.Generation == _generation)
                {
                    StyleButton(button, _currentPalette, accent: true, danger: updated.Danger);
                }
            }
            catch
            {
            }
        }

        public static void SetDanger(Button? button)
        {
            if (button == null || button.IsDisposed || button.Disposing)
            {
                return;
            }

            try
            {
                AppliedControls.TryGetValue(button, out var existing);
                var updated = new AppliedInfo
                {
                    Generation = existing?.Generation ?? -1,
                    Palette = existing?.Palette,
                    Accent = existing?.Accent ?? false,
                    Danger = true
                };
                AppliedControls.Remove(button);
                AppliedControls.Add(button, updated);

                if (existing != null && existing.Generation == _generation)
                {
                    StyleButton(button, _currentPalette, accent: updated.Accent, danger: true);
                }
            }
            catch
            {
            }
        }

        private static void StyleControl(Control control)
        {
            try
            {
                if (control == null || control.IsDisposed || control.Disposing)
                {
                    return;
                }

                AppliedControls.TryGetValue(control, out var info);
                if (info != null && info.Generation == _generation)
                {
                    return;
                }

                var from = info?.Palette ?? SystemDefaultPalette;
                var to = _currentPalette;
                var accent = info?.Accent ?? false;
                var danger = info?.Danger ?? false;

                switch (control)
                {
                    case Form form:
                        form.BackColor = to.Background;
                        form.ForeColor = to.Text;
                        break;
                    case TabControl tabControl:
                        tabControl.BackColor = to.Background;
                        tabControl.ForeColor = to.Text;
                        break;
                    case TabPage tabPage:
                        tabPage.UseVisualStyleBackColor = false;
                        tabPage.BackColor = to.Panel;
                        tabPage.ForeColor = to.Text;
                        break;
                    case ToolStrip strip:
                        StyleToolStrip(strip, to);
                        break;
                    case GroupBox groupBox:
                        groupBox.BackColor = to.Panel;
                        groupBox.ForeColor = to.Text;
                        break;
                    case TreeView treeView:
                        treeView.BackColor = to.Panel;
                        treeView.ForeColor = to.Text;
                        treeView.LineColor = to.Border;
                        break;
                    case ListView listView:
                        listView.BackColor = to.Panel;
                        listView.ForeColor = to.Text;
                        break;
                    case DataGridView dataGridView:
                        StyleDataGridView(dataGridView, to);
                        break;
                    case TextBoxBase textBoxBase:
                        textBoxBase.BackColor = to.Input;
                        textBoxBase.ForeColor = to.Text;
                        textBoxBase.BorderStyle = BorderStyle.FixedSingle;
                        break;
                    case UpDownBase upDownBase:
                        upDownBase.BackColor = to.Input;
                        upDownBase.ForeColor = to.Text;
                        upDownBase.BorderStyle = BorderStyle.FixedSingle;
                        break;
                    case ListBox listBox:
                        listBox.BackColor = to.Input;
                        listBox.ForeColor = to.Text;
                        break;
                    case ComboBox comboBox:
                        comboBox.BackColor = to.Input;
                        comboBox.ForeColor = to.Text;
                        comboBox.FlatStyle = FlatStyle.Flat;
                        break;
                    case LinkLabel linkLabel:
                        linkLabel.BackColor = ParentBackground(linkLabel, to);
                        linkLabel.ForeColor = MapColor(linkLabel.ForeColor, from, to, to.Text);
                        linkLabel.LinkColor = to.Accent;
                        linkLabel.ActiveLinkColor = to.Accent;
                        linkLabel.VisitedLinkColor = to.Accent;
                        linkLabel.DisabledLinkColor = to.Muted;
                        break;
                    case Button button:
                        StyleButton(button, to, accent, danger);
                        break;
                    case CheckBox checkBox:
                        checkBox.UseVisualStyleBackColor = false;
                        checkBox.FlatStyle = FlatStyle.Flat;
                        checkBox.BackColor = ParentBackground(checkBox, to);
                        checkBox.ForeColor = MapColor(checkBox.ForeColor, from, to, to.Text);
                        break;
                    case RadioButton radioButton:
                        radioButton.UseVisualStyleBackColor = false;
                        radioButton.FlatStyle = FlatStyle.Flat;
                        radioButton.BackColor = ParentBackground(radioButton, to);
                        radioButton.ForeColor = MapColor(radioButton.ForeColor, from, to, to.Text);
                        break;
                    case Label label:
                        label.BackColor = ParentBackground(label, to);
                        label.ForeColor = MapColor(label.ForeColor, from, to, to.Text);
                        break;
                    case FlowLayoutPanel flowPanel:
                        flowPanel.BackColor = to.Panel;
                        flowPanel.ForeColor = to.Text;
                        break;
                    case TableLayoutPanel tablePanel:
                        tablePanel.BackColor = to.Panel;
                        tablePanel.ForeColor = to.Text;
                        break;
                    case SplitContainer splitContainer:
                        splitContainer.BackColor = to.Border;
                        splitContainer.ForeColor = to.Text;
                        break;
                    case Panel panel:
                        panel.BackColor = panel.Parent is Form ? to.Background : to.Panel;
                        panel.ForeColor = to.Text;
                        break;
                    default:
                        control.ForeColor = MapColor(control.ForeColor, from, to, to.Text);
                        break;
                }

                AppliedControls.Remove(control);
                AppliedControls.Add(control, new AppliedInfo
                {
                    Generation = _generation,
                    Palette = to,
                    Accent = accent,
                    Danger = danger
                });
            }
            catch
            {
                // Styling must never break the dialog.
            }
        }

        private static void StyleButton(Button button, ThemePalette to, bool accent, bool danger = false)
        {
            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            var appearance = button.FlatAppearance;
            appearance.BorderSize = 1;
            if (danger)
            {
                button.BackColor = to.Error;
                button.ForeColor = to.IsDark ? Color.Black : Color.White;
                appearance.BorderColor = Darken(to.Error, 0.2f);
                appearance.MouseOverBackColor = Lighten(to.Error, 0.12f);
                appearance.MouseDownBackColor = Darken(to.Error, 0.12f);
            }
            else if (accent)
            {
                button.BackColor = to.Accent;
                button.ForeColor = to.AccentText;
                appearance.BorderColor = to.Accent;
                appearance.MouseOverBackColor = Lighten(to.Accent, 0.12f);
                appearance.MouseDownBackColor = Darken(to.Accent, 0.12f);
            }
            else
            {
                button.BackColor = to.Button;
                button.ForeColor = to.Text;
                appearance.BorderColor = to.Border;
                appearance.MouseOverBackColor = to.ButtonHover;
                appearance.MouseDownBackColor = to.ButtonPressed;
            }
        }

        private static void StyleDataGridView(DataGridView grid, ThemePalette to)
        {
            grid.EnableHeadersVisualStyles = false;
            grid.BackgroundColor = to.Background;
            grid.GridColor = to.Border;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.DefaultCellStyle.BackColor = to.Panel;
            grid.DefaultCellStyle.ForeColor = to.Text;
            grid.DefaultCellStyle.SelectionBackColor = to.Selection;
            grid.DefaultCellStyle.SelectionForeColor = to.Text;
            grid.AlternatingRowsDefaultCellStyle.BackColor = to.Input;
            grid.AlternatingRowsDefaultCellStyle.ForeColor = to.Text;
            grid.ColumnHeadersDefaultCellStyle.BackColor = to.Panel;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = to.Text;
            grid.RowHeadersDefaultCellStyle.BackColor = to.Panel;
            grid.RowHeadersDefaultCellStyle.ForeColor = to.Text;
        }

        private static void StyleToolStrip(ToolStrip strip, ThemePalette to)
        {
            strip.Renderer = new ToolStripProfessionalRenderer(new ThemeColorTable(to));
            strip.BackColor = to.Panel;
            strip.ForeColor = to.Text;
            foreach (ToolStripItem item in strip.Items)
            {
                StyleToolStripItem(item, to);
            }
        }

        private static void StyleToolStripItem(ToolStripItem? item, ThemePalette to)
        {
            if (item == null)
            {
                return;
            }

            try
            {
                if (item is ToolStripSeparator)
                {
                    return;
                }

                if (item is ToolStripStatusLabel statusLabel)
                {
                    statusLabel.BackColor = Color.Transparent;
                    var isError = string.Equals(statusLabel.Name, "statusErrorLabel", StringComparison.Ordinal)
                        || statusLabel.ForeColor == Color.Firebrick
                        || statusLabel.ForeColor == DarkPaletteError
                        || statusLabel.ForeColor == LightPaletteError;
                    statusLabel.ForeColor = isError ? to.Error : to.Text;
                }
                else
                {
                    item.ForeColor = to.Text;
                    item.BackColor = to.Panel;
                }

                if (item is ToolStripDropDownItem dropDownItem)
                {
                    foreach (ToolStripItem child in dropDownItem.DropDownItems)
                    {
                        StyleToolStripItem(child, to);
                    }
                }
            }
            catch
            {
            }
        }

        private static Color ParentBackground(Control control, ThemePalette to)
        {
            try
            {
                var parent = control.Parent;
                if (parent != null && parent.BackColor.A == 255 && parent.BackColor != Color.Transparent)
                {
                    return parent.BackColor;
                }
            }
            catch
            {
            }

            return to.Background;
        }

        private static Color MapColor(Color current, ThemePalette from, ThemePalette to, Color fallback)
        {
            if (current.A == 0)
            {
                return fallback;
            }

            if (current == to.Text)
            {
                return to.Text;
            }

            if (current == to.Muted)
            {
                return to.Muted;
            }

            if (current == to.Error)
            {
                return to.Error;
            }

            if (current == to.Success)
            {
                return to.Success;
            }

            if (current == to.Warning)
            {
                return to.Warning;
            }

            if (current == to.Accent)
            {
                return to.Accent;
            }

            if (current == from.Text || current == SystemColors.ControlText)
            {
                return to.Text;
            }

            if (current == from.Muted || current == SystemColors.GrayText)
            {
                return to.Muted;
            }

            if (current == from.Error || current == Color.Firebrick)
            {
                return to.Error;
            }

            if (current == from.Success || current == Color.ForestGreen)
            {
                return to.Success;
            }

            if (current == from.Warning || current == Color.DarkOrange)
            {
                return to.Warning;
            }

            if (current == from.Accent)
            {
                return to.Accent;
            }

            return fallback;
        }

        private static Color Lighten(Color color, float amount)
        {
            return Color.FromArgb(
                color.A,
                (int)Math.Min(255, color.R + (255 - color.R) * amount),
                (int)Math.Min(255, color.G + (255 - color.G) * amount),
                (int)Math.Min(255, color.B + (255 - color.B) * amount));
        }

        private static Color Darken(Color color, float amount)
        {
            return Color.FromArgb(
                color.A,
                (int)Math.Max(0, color.R * (1f - amount)),
                (int)Math.Max(0, color.G * (1f - amount)),
                (int)Math.Max(0, color.B * (1f - amount)));
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private static void ApplyTitleBar(Form form, bool dark)
        {
            try
            {
                if (!form.IsHandleCreated)
                {
                    return;
                }

                var handle = form.Handle;
                if (handle == IntPtr.Zero)
                {
                    return;
                }

                var value = dark ? 1 : 0;
                var result = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref value, sizeof(int));
                if (result != 0)
                {
                    DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeBefore20H1, ref value, sizeof(int));
                }
            }
            catch
            {
                // Older Windows versions or non-DWM sessions fall back to the default title bar.
            }
        }

        private static ThemePalette CreateLightPalette()
        {
            return new ThemePalette
            {
                IsDark = false,
                Background = Color.FromArgb(0xF2, 0xF5, 0xFB),
                Panel = Color.FromArgb(0xFF, 0xFF, 0xFF),
                Input = Color.FromArgb(0xF7, 0xF9, 0xFE),
                Text = Color.FromArgb(0x12, 0x17, 0x26),
                Muted = Color.FromArgb(0x5A, 0x64, 0x79),
                Accent = Color.FromArgb(0x7B, 0x3F, 0xE4),
                Border = Color.FromArgb(0xDC, 0xE2, 0xEF),
                Selection = Color.FromArgb(0xEA, 0xE2, 0xFC),
                Button = Color.FromArgb(0xFF, 0xFF, 0xFF),
                ButtonHover = Color.FromArgb(0xF7, 0xF9, 0xFE),
                ButtonPressed = Color.FromArgb(0xE4, 0xD9, 0xFA),
                AccentText = Color.White,
                Success = Color.FromArgb(0x12, 0x86, 0x5C),
                Error = Color.FromArgb(0xCF, 0x35, 0x49),
                Warning = Color.FromArgb(0xA9, 0x60, 0x0A)
            };
        }

        private static ThemePalette CreateDarkPalette()
        {
            return new ThemePalette
            {
                IsDark = true,
                Background = Color.FromArgb(0x0A, 0x0E, 0x17),
                Panel = Color.FromArgb(0x0F, 0x14, 0x22),
                Input = Color.FromArgb(0x0C, 0x11, 0x1C),
                Text = Color.FromArgb(0xEE, 0xF1, 0xF9),
                Muted = Color.FromArgb(0xA0, 0xA9, 0xC0),
                Accent = Color.FromArgb(0x91, 0x46, 0xFF),
                Border = Color.FromArgb(0x26, 0x2E, 0x45),
                Selection = Color.FromArgb(0x36, 0x24, 0x5A),
                Button = Color.FromArgb(0x15, 0x1B, 0x2B),
                ButtonHover = Color.FromArgb(0x1B, 0x22, 0x36),
                ButtonPressed = Color.FromArgb(0x26, 0x2E, 0x45),
                AccentText = Color.White,
                Success = Color.FromArgb(0x3D, 0xDC, 0x97),
                Error = Color.FromArgb(0xFF, 0x6B, 0x7A),
                Warning = Color.FromArgb(0xF6, 0xB2, 0x4A)
            };
        }

        private sealed class AppliedInfo
        {
            public int Generation { get; init; }
            public ThemePalette? Palette { get; init; }
            public bool Accent { get; init; }
            public bool Danger { get; init; }
        }

        private sealed class ThemeColorTable : ProfessionalColorTable
        {
            private readonly ThemePalette _palette;

            public ThemeColorTable(ThemePalette palette)
            {
                _palette = palette;
                UseSystemColors = false;
            }

            public override Color ToolStripDropDownBackground => _palette.Panel;
            public override Color ImageMarginGradientBegin => _palette.Panel;
            public override Color ImageMarginGradientMiddle => _palette.Panel;
            public override Color ImageMarginGradientEnd => _palette.Panel;
            public override Color MenuBorder => _palette.Border;
            public override Color MenuItemBorder => _palette.Border;
            public override Color MenuItemSelected => _palette.Selection;
            public override Color MenuItemSelectedGradientBegin => _palette.Selection;
            public override Color MenuItemSelectedGradientEnd => _palette.Selection;
            public override Color MenuItemPressedGradientBegin => _palette.Selection;
            public override Color MenuItemPressedGradientMiddle => _palette.Selection;
            public override Color MenuItemPressedGradientEnd => _palette.Selection;
            public override Color StatusStripBorder => _palette.Border;
            public override Color StatusStripGradientBegin => _palette.Panel;
            public override Color StatusStripGradientEnd => _palette.Panel;
            public override Color ToolStripBorder => _palette.Border;
            public override Color ToolStripGradientBegin => _palette.Panel;
            public override Color ToolStripGradientMiddle => _palette.Panel;
            public override Color ToolStripGradientEnd => _palette.Panel;
            public override Color ToolStripContentPanelGradientBegin => _palette.Panel;
            public override Color ToolStripContentPanelGradientEnd => _palette.Panel;
            public override Color ToolStripPanelGradientBegin => _palette.Background;
            public override Color ToolStripPanelGradientEnd => _palette.Background;
            public override Color ButtonSelectedHighlight => _palette.ButtonHover;
            public override Color ButtonSelectedHighlightBorder => _palette.Border;
            public override Color ButtonSelectedGradientBegin => _palette.ButtonHover;
            public override Color ButtonSelectedGradientMiddle => _palette.ButtonHover;
            public override Color ButtonSelectedGradientEnd => _palette.ButtonHover;
            public override Color ButtonPressedHighlight => _palette.ButtonPressed;
            public override Color ButtonPressedHighlightBorder => _palette.Border;
            public override Color ButtonPressedGradientBegin => _palette.ButtonPressed;
            public override Color ButtonPressedGradientMiddle => _palette.ButtonPressed;
            public override Color ButtonPressedGradientEnd => _palette.ButtonPressed;
            public override Color ButtonCheckedHighlight => _palette.ButtonPressed;
            public override Color ButtonCheckedHighlightBorder => _palette.Border;
            public override Color ButtonCheckedGradientBegin => _palette.ButtonPressed;
            public override Color ButtonCheckedGradientMiddle => _palette.ButtonPressed;
            public override Color ButtonCheckedGradientEnd => _palette.ButtonPressed;
            public override Color SeparatorDark => _palette.Border;
            public override Color SeparatorLight => _palette.Border;
            public override Color OverflowButtonGradientBegin => _palette.Panel;
            public override Color OverflowButtonGradientMiddle => _palette.Panel;
            public override Color OverflowButtonGradientEnd => _palette.Panel;
            public override Color GripDark => _palette.Border;
            public override Color GripLight => _palette.Panel;
            public override Color CheckBackground => _palette.Selection;
            public override Color CheckSelectedBackground => _palette.Selection;
            public override Color CheckPressedBackground => _palette.Selection;
            public override Color RaftingContainerGradientBegin => _palette.Panel;
            public override Color RaftingContainerGradientEnd => _palette.Panel;
            public override Color MenuStripGradientBegin => _palette.Panel;
            public override Color MenuStripGradientEnd => _palette.Panel;
        }
    }
}
