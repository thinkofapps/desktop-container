using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopContainer
{
    public class ContainerTheme
    {
        public const string CustomThemeName = "Custom";
        public const int DefaultBackgroundAlpha = 0x96;
        public const int DefaultTitleBarAlpha = 0xC8;
        public const int DefaultBorderAlpha = 0xAA;

        public string Name;
        public int BackgroundArgb;
        public int TitleBarArgb;
        public int BorderArgb;

        public ContainerTheme(string name, int bg, int title, int border)
        {
            Name = name;
            BackgroundArgb = bg;
            TitleBarArgb = title;
            BorderArgb = border;
        }

        public static readonly ContainerTheme[] Presets = new ContainerTheme[]
        {
            new ContainerTheme("Midnight Slate", unchecked((int)0x96141923), unchecked((int)0xC01B2230), unchecked((int)0x88FFFFFF)),
            new ContainerTheme("Ocean Blue", unchecked((int)0x96122036), unchecked((int)0xC8182E4F), unchecked((int)0xAA6CB4FF)),
            new ContainerTheme("Emerald Forest", unchecked((int)0x96112620), unchecked((int)0xC817372D), unchecked((int)0xAA6AE0A8)),
            new ContainerTheme("Amber Gold", unchecked((int)0x96292012), unchecked((int)0xC83B2C16), unchecked((int)0xAAF5C256)),
            new ContainerTheme("Deep Charcoal", unchecked((int)0xA8161618), unchecked((int)0xD2222226), unchecked((int)0x77D0D0D8)),
            new ContainerTheme("Royal Indigo", unchecked((int)0x961D1836), unchecked((int)0xC828214A), unchecked((int)0xAA9D8CFF))
        };

        public static ContainerTheme Default
        {
            get { return Presets[0]; }
        }

        public static int MakeThemeArgb(Color rgb, int alpha)
        {
            int clampedAlpha = Math.Max(0, Math.Min(255, alpha));
            return Color.FromArgb(clampedAlpha, rgb.R, rgb.G, rgb.B).ToArgb();
        }

        public static int[] BuildCustomDialogPalette()
        {
            int[] palette = new int[16];
            int idx = 0;
            for (int i = 0; i < Presets.Length && idx < 16; i++)
            {
                Color t = Color.FromArgb(Presets[i].TitleBarArgb);
                palette[idx++] = t.R | (t.G << 8) | (t.B << 16);
                if (idx < 16)
                {
                    Color b = Color.FromArgb(Presets[i].BorderArgb);
                    palette[idx++] = b.R | (b.G << 8) | (b.B << 16);
                }
            }
            while (idx < 16)
            {
                palette[idx++] = 0x28221C;
            }
            return palette;
        }

        public static ContainerTheme FindMatchingPreset(int bg, int title, int border)
        {
            for (int i = 0; i < Presets.Length; i++)
            {
                ContainerTheme p = Presets[i];
                if (p.BackgroundArgb == bg && p.TitleBarArgb == title && p.BorderArgb == border)
                {
                    return p;
                }
            }
            return null;
        }
    }

    public sealed class RenameContainerDialog : Form
    {
        private readonly TextBox _textBox;
        private readonly CheckBox _fallbackCheck;

        public string ContainerTitle { get { return _textBox.Text.Trim(); } }
        public bool IsFallback { get { return _fallbackCheck.Checked; } }

        public RenameContainerDialog(string currentTitle, bool isFallback, string dialogCaption)
        {
            Text = string.IsNullOrEmpty(dialogCaption) ? "Rename Container Container" : dialogCaption;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ClientSize = new Size(340, 140);
            BackColor = Color.FromArgb(30, 34, 44);
            ForeColor = Color.FromArgb(240, 244, 250);
            Font = new Font("Segoe UI", 9.5f);

            Label lbl = new Label();
            lbl.Text = "Container Title:";
            lbl.Location = new Point(16, 16);
            lbl.AutoSize = true;
            Controls.Add(lbl);

            _textBox = new TextBox();
            _textBox.Text = currentTitle ?? "New Container";
            _textBox.Location = new Point(16, 40);
            _textBox.Width = 308;
            _textBox.BackColor = Color.FromArgb(44, 50, 64);
            _textBox.ForeColor = Color.White;
            _textBox.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(_textBox);

            _fallbackCheck = new CheckBox();
            _fallbackCheck.Text = "Mark as Fallback (receives new desktop icons)";
            _fallbackCheck.Checked = isFallback;
            _fallbackCheck.Location = new Point(16, 72);
            _fallbackCheck.AutoSize = true;
            Controls.Add(_fallbackCheck);

            Button okBtn = new Button();
            okBtn.Text = "OK";
            okBtn.DialogResult = DialogResult.OK;
            okBtn.Location = new Point(164, 102);
            okBtn.Size = new Size(76, 28);
            okBtn.FlatStyle = FlatStyle.Flat;
            okBtn.BackColor = Color.FromArgb(62, 120, 215);
            okBtn.ForeColor = Color.White;
            Controls.Add(okBtn);

            Button cancelBtn = new Button();
            cancelBtn.Text = "Cancel";
            cancelBtn.DialogResult = DialogResult.Cancel;
            cancelBtn.Location = new Point(248, 102);
            cancelBtn.Size = new Size(76, 28);
            cancelBtn.FlatStyle = FlatStyle.Flat;
            cancelBtn.BackColor = Color.FromArgb(56, 62, 76);
            cancelBtn.ForeColor = Color.White;
            Controls.Add(cancelBtn);

            AcceptButton = okBtn;
            CancelButton = cancelBtn;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win32.TryApplyWin11DarkTitleBar(Handle, true);
            Win32.TryApplyWin11RoundedCorners(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _textBox.SelectAll();
            _textBox.Focus();
        }
    }

    public sealed class SettingsDialog : Form
    {
        private readonly ComboBox _themeCombo;
        private readonly Panel _themeSwatch;
        private readonly Button _titleColorBtn;
        private readonly Button _borderColorBtn;
        private readonly Button _bgColorBtn;
        private readonly ComboBox _iconSizeCombo;
        private readonly List<int> _iconSizeValues = new List<int>();
        private readonly TrackBar _iconSpacingTrack;
        private readonly Label _iconSpacingValueLabel;
        private readonly TrackBar _opacityTrack;
        private readonly Label _opacityValueLabel;
        private readonly CheckBox _hideOnHoverCheck;

        private readonly CheckBox _snapCheck;
        private readonly NumericUpDown _snapNumeric;
        private readonly Button _snapDefaultBtn;
        private readonly CheckBox _resizeInIconStepsCheck;
        private readonly CheckBox _autoExpandCheck;
        private readonly CheckBox _lockLayoutCheck;
        private readonly CheckBox _autoDisableGridCheck;
        private readonly CheckBox _startOnLoginCheck;

        private int _customBackgroundArgb;
        private int _customTitleBarArgb;
        private int _customBorderArgb;
        private bool _hasCustomizedColors;
        private int _lastPresetIndex;
        private bool _suppressEvents;

        public Action LivePreviewChanged;

        private int CustomComboIndex
        {
            get { return ContainerTheme.Presets.Length; }
        }

        public bool IsCustomThemeSelected
        {
            get { return _themeCombo.SelectedIndex == CustomComboIndex; }
        }

        public ContainerTheme SelectedTheme
        {
            get
            {
                int idx = _themeCombo.SelectedIndex;
                if (idx == CustomComboIndex)
                {
                    return new ContainerTheme(ContainerTheme.CustomThemeName, _customBackgroundArgb, _customTitleBarArgb, _customBorderArgb);
                }
                if (idx >= 0 && idx < ContainerTheme.Presets.Length)
                {
                    return ContainerTheme.Presets[idx];
                }
                return ContainerTheme.Default;
            }
        }

        public Color ActiveTitleBarColor
        {
            get
            {
                Color c = Color.FromArgb(SelectedTheme.TitleBarArgb);
                return Color.FromArgb(255, c.R, c.G, c.B);
            }
        }

        public Color ActiveBorderColor
        {
            get
            {
                Color c = Color.FromArgb(SelectedTheme.BorderArgb);
                return Color.FromArgb(255, c.R, c.G, c.B);
            }
        }

        public Color ActiveBackgroundColor
        {
            get
            {
                Color c = Color.FromArgb(SelectedTheme.BackgroundArgb);
                return Color.FromArgb(255, c.R, c.G, c.B);
            }
        }

        public int DesktopIconSize
        {
            get
            {
                int idx = _iconSizeCombo.SelectedIndex;
                if (idx >= 0 && idx < _iconSizeValues.Count)
                {
                    return _iconSizeValues[idx];
                }
                return 0;
            }
            set
            {
                int normalized = value <= 0 ? 0 : Math.Max(16, Math.Min(256, value));
                for (int i = 0; i < _iconSizeValues.Count; i++)
                {
                    if (_iconSizeValues[i] == normalized)
                    {
                        _iconSizeCombo.SelectedIndex = i;
                        return;
                    }
                }
                _iconSizeValues.Add(normalized);
                _iconSizeCombo.Items.Add(string.Format("Custom ({0} px)", normalized));
                _iconSizeCombo.SelectedIndex = _iconSizeValues.Count - 1;
            }
        }

        public int IconSpacingPercent
        {
            get { return _iconSpacingTrack.Value; }
            set
            {
                int clamped = Math.Max(60, Math.Min(160, value));
                _iconSpacingTrack.Value = clamped;
                _iconSpacingValueLabel.Text = string.Format("{0}%", clamped);
            }
        }

        public int OverlayOpacityPercent
        {
            get { return _opacityTrack.Value; }
            set
            {
                int clamped = Math.Max(0, Math.Min(100, value));
                _opacityTrack.Value = clamped;
                _opacityValueLabel.Text = string.Format("{0}%", clamped);
            }
        }

        public int OverlayAlpha
        {
            get { return (int)Math.Round(_opacityTrack.Value * 255.0 / 100.0); }
        }

        public bool HideVeilOnHover
        {
            get { return _hideOnHoverCheck.Checked; }
            set { _hideOnHoverCheck.Checked = value; }
        }

        public bool SnapContainers
        {
            get { return _snapCheck.Checked; }
            set
            {
                _snapCheck.Checked = value;
                UpdateSnapControlsEnabled();
            }
        }

        public int SnapDistance
        {
            get { return (int)_snapNumeric.Value; }
            set { _snapNumeric.Value = Math.Max(1, Math.Min(200, value)); }
        }

        public bool ResizeInIconSteps
        {
            get { return _resizeInIconStepsCheck.Checked; }
            set { _resizeInIconStepsCheck.Checked = value; }
        }

        public bool AutoExpandContainers
        {
            get { return _autoExpandCheck.Checked; }
            set { _autoExpandCheck.Checked = value; }
        }

        public bool LockLayout
        {
            get { return _lockLayoutCheck.Checked; }
            set { _lockLayoutCheck.Checked = value; }
        }

        public bool AutoDisableSnapToGrid
        {
            get { return _autoDisableGridCheck.Checked; }
            set { _autoDisableGridCheck.Checked = value; }
        }

        public bool StartOnWindowsLogin
        {
            get { return _startOnLoginCheck.Checked; }
            set { _startOnLoginCheck.Checked = value; }
        }

        public SettingsDialog(AppConfig current)
            : this(current, 0)
        {
        }

        public SettingsDialog(AppConfig current, int liveDesktopIconSize)
        {
            AppConfig cfg = current ?? new AppConfig();

            Text = "Desktop Container — Settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ClientSize = new Size(444, 644);
            BackColor = Color.FromArgb(32, 32, 36);
            ForeColor = Color.FromArgb(242, 244, 248);
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            Color cardBg = Color.FromArgb(43, 45, 52);
            Color cardBorder = Color.FromArgb(64, 68, 78);
            Color inputBg = Color.FromArgb(54, 58, 68);
            Color mutedText = Color.FromArgb(168, 176, 192);

            _suppressEvents = true;

            _customBackgroundArgb = cfg.CustomBackgroundArgb != 0 ? cfg.CustomBackgroundArgb : cfg.BackgroundArgb;
            _customTitleBarArgb = cfg.CustomTitleBarArgb != 0 ? cfg.CustomTitleBarArgb : cfg.TitleBarArgb;
            _customBorderArgb = cfg.CustomBorderArgb != 0 ? cfg.CustomBorderArgb : cfg.BorderArgb;
            if (cfg.UseCustomTheme)
            {
                _customBackgroundArgb = cfg.BackgroundArgb;
                _customTitleBarArgb = cfg.TitleBarArgb;
                _customBorderArgb = cfg.BorderArgb;
                _hasCustomizedColors = true;
            }
            else if (_customBackgroundArgb != ContainerTheme.Default.BackgroundArgb ||
                     _customTitleBarArgb != ContainerTheme.Default.TitleBarArgb ||
                     _customBorderArgb != ContainerTheme.Default.BorderArgb)
            {
                _hasCustomizedColors = true;
            }

            // --- Card 1: Appearance ---
            Panel appearanceCard = CreateCardPanel(new Rectangle(16, 14, 412, 288), cardBg, cardBorder);
            Controls.Add(appearanceCard);

            Label appHeader = new Label();
            appHeader.Text = "Appearance";
            appHeader.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            appHeader.ForeColor = Color.White;
            appHeader.Location = new Point(16, 12);
            appHeader.AutoSize = true;
            appearanceCard.Controls.Add(appHeader);

            Label themeLbl = new Label();
            themeLbl.Text = "Color theme:";
            themeLbl.Location = new Point(16, 45);
            themeLbl.AutoSize = true;
            appearanceCard.Controls.Add(themeLbl);

            _themeCombo = new ComboBox();
            _themeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _themeCombo.FlatStyle = FlatStyle.Flat;
            _themeCombo.BackColor = inputBg;
            _themeCombo.ForeColor = Color.White;
            _themeCombo.Location = new Point(152, 41);
            _themeCombo.Width = 200;
            int selectedPresetIdx = -1;
            ContainerTheme matched = ContainerTheme.FindMatchingPreset(cfg.BackgroundArgb, cfg.TitleBarArgb, cfg.BorderArgb);
            for (int i = 0; i < ContainerTheme.Presets.Length; i++)
            {
                _themeCombo.Items.Add(ContainerTheme.Presets[i].Name);
                if (!cfg.UseCustomTheme && matched != null && string.Equals(matched.Name, ContainerTheme.Presets[i].Name, StringComparison.Ordinal))
                {
                    selectedPresetIdx = i;
                }
            }
            _themeCombo.Items.Add(ContainerTheme.CustomThemeName);

            if (selectedPresetIdx >= 0)
            {
                _lastPresetIndex = selectedPresetIdx;
                _themeCombo.SelectedIndex = selectedPresetIdx;
            }
            else
            {
                _lastPresetIndex = 0;
                _customBackgroundArgb = cfg.BackgroundArgb;
                _customTitleBarArgb = cfg.TitleBarArgb;
                _customBorderArgb = cfg.BorderArgb;
                _hasCustomizedColors = true;
                _themeCombo.SelectedIndex = CustomComboIndex;
            }
            appearanceCard.Controls.Add(_themeCombo);

            _themeSwatch = new Panel();
            _themeSwatch.Bounds = new Rectangle(360, 41, 36, 25);
            _themeSwatch.Paint += OnThemeSwatchPaint;
            appearanceCard.Controls.Add(_themeSwatch);

            Label colorsLbl = new Label();
            colorsLbl.Text = "Theme colors:";
            colorsLbl.Location = new Point(16, 80);
            colorsLbl.AutoSize = true;
            appearanceCard.Controls.Add(colorsLbl);

            _titleColorBtn = CreateColorSwatchButton(
                new Rectangle(116, 75, 88, 27),
                "Title Bar",
                inputBg,
                cardBorder,
                delegate { return ActiveTitleBarColor; },
                delegate { PickCustomColor(0); });
            appearanceCard.Controls.Add(_titleColorBtn);

            _borderColorBtn = CreateColorSwatchButton(
                new Rectangle(210, 75, 82, 27),
                "Border",
                inputBg,
                cardBorder,
                delegate { return ActiveBorderColor; },
                delegate { PickCustomColor(1); });
            appearanceCard.Controls.Add(_borderColorBtn);

            _bgColorBtn = CreateColorSwatchButton(
                new Rectangle(298, 75, 98, 27),
                "Background",
                inputBg,
                cardBorder,
                delegate { return ActiveBackgroundColor; },
                delegate { PickCustomColor(2); });
            appearanceCard.Controls.Add(_bgColorBtn);

            Label iconSizeLbl = new Label();
            iconSizeLbl.Text = "Desktop icon size:";
            iconSizeLbl.Location = new Point(16, 117);
            iconSizeLbl.AutoSize = true;
            appearanceCard.Controls.Add(iconSizeLbl);

            _iconSizeCombo = new ComboBox();
            _iconSizeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _iconSizeCombo.FlatStyle = FlatStyle.Flat;
            _iconSizeCombo.BackColor = inputBg;
            _iconSizeCombo.ForeColor = Color.White;
            _iconSizeCombo.Location = new Point(152, 113);
            _iconSizeCombo.Width = 244;

            string unchangedLabel = liveDesktopIconSize > 0
                ? string.Format("Keep Current Windows Size ({0} px)", liveDesktopIconSize)
                : "Keep Current Windows Size";
            AddIconSizeOption(0, unchangedLabel);
            AddIconSizeOption(24, "Extra Small (24 px)");
            AddIconSizeOption(32, "Small (32 px)");
            AddIconSizeOption(40, "Compact (40 px)");
            AddIconSizeOption(48, "Medium — Default (48 px)");
            AddIconSizeOption(64, "Large (64 px)");
            AddIconSizeOption(96, "Extra Large (96 px)");
            DesktopIconSize = cfg.DesktopIconSize;
            appearanceCard.Controls.Add(_iconSizeCombo);

            Label spacingLbl = new Label();
            spacingLbl.Text = "Icon gap:";
            spacingLbl.Location = new Point(16, 152);
            spacingLbl.AutoSize = true;
            appearanceCard.Controls.Add(spacingLbl);

            int initialSpacingPct = cfg.IconSpacingPercent > 0 ? Math.Max(60, Math.Min(160, cfg.IconSpacingPercent)) : 100;

            _iconSpacingTrack = new TrackBar();
            _iconSpacingTrack.Minimum = 60;
            _iconSpacingTrack.Maximum = 160;
            _iconSpacingTrack.SmallChange = 5;
            _iconSpacingTrack.LargeChange = 15;
            _iconSpacingTrack.TickStyle = TickStyle.None;
            _iconSpacingTrack.AutoSize = false;
            _iconSpacingTrack.BackColor = cardBg;
            _iconSpacingTrack.Bounds = new Rectangle(146, 148, 206, 28);
            _iconSpacingTrack.Value = initialSpacingPct;
            appearanceCard.Controls.Add(_iconSpacingTrack);

            _iconSpacingValueLabel = new Label();
            _iconSpacingValueLabel.Text = string.Format("{0}%", initialSpacingPct);
            _iconSpacingValueLabel.Location = new Point(356, 152);
            _iconSpacingValueLabel.Size = new Size(44, 20);
            _iconSpacingValueLabel.TextAlign = ContentAlignment.MiddleRight;
            appearanceCard.Controls.Add(_iconSpacingValueLabel);

            Label spacingHint = new Label();
            spacingHint.Text = "Scales with icon size (lower = tighter gaps)";
            spacingHint.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
            spacingHint.ForeColor = mutedText;
            spacingHint.Location = new Point(152, 177);
            spacingHint.AutoSize = true;
            appearanceCard.Controls.Add(spacingHint);

            Label opacityLbl = new Label();
            opacityLbl.Text = "Overlay opacity:";
            opacityLbl.Location = new Point(16, 204);
            opacityLbl.AutoSize = true;
            appearanceCard.Controls.Add(opacityLbl);

            int initialPct = (int)Math.Round(cfg.OverlayAlpha * 100.0 / 255.0);
            initialPct = Math.Max(0, Math.Min(100, initialPct));

            _opacityTrack = new TrackBar();
            _opacityTrack.Minimum = 0;
            _opacityTrack.Maximum = 100;
            _opacityTrack.SmallChange = 5;
            _opacityTrack.LargeChange = 15;
            _opacityTrack.TickStyle = TickStyle.None;
            _opacityTrack.AutoSize = false;
            _opacityTrack.BackColor = cardBg;
            _opacityTrack.Bounds = new Rectangle(146, 200, 206, 28);
            _opacityTrack.Value = initialPct;
            appearanceCard.Controls.Add(_opacityTrack);

            _opacityValueLabel = new Label();
            _opacityValueLabel.Text = string.Format("{0}%", initialPct);
            _opacityValueLabel.Location = new Point(356, 204);
            _opacityValueLabel.Size = new Size(44, 20);
            _opacityValueLabel.TextAlign = ContentAlignment.MiddleRight;
            appearanceCard.Controls.Add(_opacityValueLabel);

            Label opacityHint = new Label();
            opacityHint.Text = "0% = full visibility   •   100% = hidden into wallpaper";
            opacityHint.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
            opacityHint.ForeColor = mutedText;
            opacityHint.Location = new Point(152, 229);
            opacityHint.AutoSize = true;
            appearanceCard.Controls.Add(opacityHint);

            _hideOnHoverCheck = new CheckBox();
            _hideOnHoverCheck.Text = "Hide background overlay on hover (smooth reveal)";
            _hideOnHoverCheck.Checked = cfg.HideVeilOnHover;
            _hideOnHoverCheck.Location = new Point(16, 254);
            _hideOnHoverCheck.AutoSize = true;
            appearanceCard.Controls.Add(_hideOnHoverCheck);

            // --- Card 2: Layout & Behavior ---
            Panel behaviorCard = CreateCardPanel(new Rectangle(16, 314, 412, 274), cardBg, cardBorder);
            Controls.Add(behaviorCard);

            Label behHeader = new Label();
            behHeader.Text = "Layout & Desktop Behavior";
            behHeader.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            behHeader.ForeColor = Color.White;
            behHeader.Location = new Point(16, 12);
            behHeader.AutoSize = true;
            behaviorCard.Controls.Add(behHeader);

            behaviorCard.Controls.Add(CreateLayoutFileButton("Import...", new Point(216, 8), inputBg, cardBorder, delegate
            {
                if (ImportLayoutRequested != null) ImportLayoutRequested();
            }));
            behaviorCard.Controls.Add(CreateLayoutFileButton("Export...", new Point(308, 8), inputBg, cardBorder, delegate
            {
                if (ExportLayoutRequested != null) ExportLayoutRequested();
            }));

            _snapCheck = new CheckBox();
            _snapCheck.Text = "Enable container snapping";
            _snapCheck.Checked = cfg.SnapContainers;
            _snapCheck.Location = new Point(16, 42);
            _snapCheck.AutoSize = true;
            behaviorCard.Controls.Add(_snapCheck);

            Label snapDistLbl = new Label();
            snapDistLbl.Text = "Snap distance (px):";
            snapDistLbl.Location = new Point(36, 73);
            snapDistLbl.AutoSize = true;
            behaviorCard.Controls.Add(snapDistLbl);

            _snapNumeric = new NumericUpDown();
            _snapNumeric.Minimum = 1;
            _snapNumeric.Maximum = 200;
            _snapNumeric.Value = Math.Max(1, Math.Min(200, cfg.SnapDistance));
            _snapNumeric.Location = new Point(176, 70);
            _snapNumeric.Width = 78;
            _snapNumeric.BackColor = inputBg;
            _snapNumeric.ForeColor = Color.White;
            behaviorCard.Controls.Add(_snapNumeric);

            _snapDefaultBtn = new Button();
            _snapDefaultBtn.Text = "Default (10)";
            _snapDefaultBtn.Location = new Point(264, 69);
            _snapDefaultBtn.Size = new Size(96, 26);
            _snapDefaultBtn.FlatStyle = FlatStyle.Flat;
            _snapDefaultBtn.FlatAppearance.BorderColor = cardBorder;
            _snapDefaultBtn.BackColor = inputBg;
            _snapDefaultBtn.ForeColor = Color.White;
            _snapDefaultBtn.Click += delegate
            {
                _snapCheck.Checked = true;
                _snapNumeric.Value = 10;
                UpdateSnapControlsEnabled();
                RaiseLivePreview();
            };
            behaviorCard.Controls.Add(_snapDefaultBtn);

            Label gapNote = new Label();
            gapNote.Text = "Minimum 5 px gap between containers is always enforced";
            gapNote.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
            gapNote.ForeColor = mutedText;
            gapNote.Location = new Point(36, 99);
            gapNote.AutoSize = true;
            behaviorCard.Controls.Add(gapNote);

            _resizeInIconStepsCheck = new CheckBox();
            _resizeInIconStepsCheck.Text = "Resize containers in whole icon rows and columns";
            _resizeInIconStepsCheck.Checked = cfg.ResizeInIconSteps;
            _resizeInIconStepsCheck.Location = new Point(16, 124);
            _resizeInIconStepsCheck.AutoSize = true;
            behaviorCard.Controls.Add(_resizeInIconStepsCheck);

            _autoExpandCheck = new CheckBox();
            _autoExpandCheck.Text = "Auto-expand containers (instead of scrolling)";
            _autoExpandCheck.Checked = cfg.AutoExpandContainers;
            _autoExpandCheck.Location = new Point(16, 152);
            _autoExpandCheck.AutoSize = true;
            behaviorCard.Controls.Add(_autoExpandCheck);

            _lockLayoutCheck = new CheckBox();
            _lockLayoutCheck.Text = "Lock container positions and sizes";
            _lockLayoutCheck.Checked = cfg.LockLayout;
            _lockLayoutCheck.Location = new Point(16, 180);
            _lockLayoutCheck.AutoSize = true;
            behaviorCard.Controls.Add(_lockLayoutCheck);

            _autoDisableGridCheck = new CheckBox();
            _autoDisableGridCheck.Text = "Auto-disable Windows desktop snap-to-grid";
            _autoDisableGridCheck.Checked = cfg.AutoDisableSnapToGrid;
            _autoDisableGridCheck.Location = new Point(16, 208);
            _autoDisableGridCheck.AutoSize = true;
            behaviorCard.Controls.Add(_autoDisableGridCheck);

            _startOnLoginCheck = new CheckBox();
            _startOnLoginCheck.Text = "Start Desktop Container when I sign in to Windows";
            _startOnLoginCheck.Checked = cfg.StartOnWindowsLogin;
            _startOnLoginCheck.Location = new Point(16, 236);
            _startOnLoginCheck.AutoSize = true;
            behaviorCard.Controls.Add(_startOnLoginCheck);

            // --- Footer Buttons ---
            Button resetBtn = new Button();
            resetBtn.Text = "Reset Defaults";
            resetBtn.Location = new Point(16, 601);
            resetBtn.Size = new Size(118, 30);
            resetBtn.FlatStyle = FlatStyle.Flat;
            resetBtn.FlatAppearance.BorderColor = cardBorder;
            resetBtn.BackColor = Color.FromArgb(48, 52, 62);
            resetBtn.ForeColor = Color.FromArgb(228, 232, 242);
            resetBtn.Click += delegate { ResetToDefaults(); };
            Controls.Add(resetBtn);

            Button okBtn = new Button();
            okBtn.Text = "Save";
            okBtn.DialogResult = DialogResult.OK;
            okBtn.Location = new Point(250, 601);
            okBtn.Size = new Size(86, 30);
            okBtn.FlatStyle = FlatStyle.Flat;
            okBtn.FlatAppearance.BorderSize = 0;
            okBtn.BackColor = Color.FromArgb(0, 120, 212);
            okBtn.ForeColor = Color.White;
            Controls.Add(okBtn);

            Button cancelBtn = new Button();
            cancelBtn.Text = "Cancel";
            cancelBtn.DialogResult = DialogResult.Cancel;
            cancelBtn.Location = new Point(342, 601);
            cancelBtn.Size = new Size(86, 30);
            cancelBtn.FlatStyle = FlatStyle.Flat;
            cancelBtn.FlatAppearance.BorderColor = cardBorder;
            cancelBtn.BackColor = Color.FromArgb(52, 56, 66);
            cancelBtn.ForeColor = Color.White;
            Controls.Add(cancelBtn);

            AcceptButton = okBtn;
            CancelButton = cancelBtn;

            UpdateSnapControlsEnabled();

            // Wire live change events
            _themeCombo.SelectedIndexChanged += delegate
            {
                if (_themeCombo.SelectedIndex >= 0 && _themeCombo.SelectedIndex < ContainerTheme.Presets.Length)
                {
                    _lastPresetIndex = _themeCombo.SelectedIndex;
                }
                else if (_themeCombo.SelectedIndex == CustomComboIndex && !_hasCustomizedColors)
                {
                    ContainerTheme seed = (_lastPresetIndex >= 0 && _lastPresetIndex < ContainerTheme.Presets.Length)
                        ? ContainerTheme.Presets[_lastPresetIndex]
                        : ContainerTheme.Default;
                    _customBackgroundArgb = seed.BackgroundArgb;
                    _customTitleBarArgb = seed.TitleBarArgb;
                    _customBorderArgb = seed.BorderArgb;
                }
                InvalidateColorSwatches();
                RaiseLivePreview();
            };
            _iconSizeCombo.SelectedIndexChanged += delegate { RaiseLivePreview(); };
            _iconSpacingTrack.ValueChanged += delegate
            {
                _iconSpacingValueLabel.Text = string.Format("{0}%", _iconSpacingTrack.Value);
                RaiseLivePreview();
            };
            _opacityTrack.ValueChanged += delegate
            {
                _opacityValueLabel.Text = string.Format("{0}%", _opacityTrack.Value);
                RaiseLivePreview();
            };
            _hideOnHoverCheck.CheckedChanged += delegate { RaiseLivePreview(); };
            _snapCheck.CheckedChanged += delegate
            {
                UpdateSnapControlsEnabled();
                RaiseLivePreview();
            };
            _snapNumeric.ValueChanged += delegate { RaiseLivePreview(); };
            _resizeInIconStepsCheck.CheckedChanged += delegate { RaiseLivePreview(); };
            _autoExpandCheck.CheckedChanged += delegate { RaiseLivePreview(); };
            _lockLayoutCheck.CheckedChanged += delegate { RaiseLivePreview(); };
            _autoDisableGridCheck.CheckedChanged += delegate { RaiseLivePreview(); };

            _suppressEvents = false;
        }

        internal Action ImportLayoutRequested;
        internal Action ExportLayoutRequested;

        private static Button CreateLayoutFileButton(string text, Point location, Color background, Color border, Action onClick)
        {
            Button button = new Button
            {
                Text = text,
                Location = location,
                Size = new Size(86, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = background,
                ForeColor = Color.White
            };
            button.FlatAppearance.BorderColor = border;
            button.Click += delegate { onClick(); };
            return button;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win32.TryApplyWin11DarkTitleBar(Handle, true);
            Win32.TryApplyWin11RoundedCorners(Handle);
        }

        public void SelectThemeByName(string presetName)
        {
            if (string.Equals(presetName, ContainerTheme.CustomThemeName, StringComparison.OrdinalIgnoreCase))
            {
                _themeCombo.SelectedIndex = CustomComboIndex;
                return;
            }
            for (int i = 0; i < ContainerTheme.Presets.Length; i++)
            {
                if (string.Equals(ContainerTheme.Presets[i].Name, presetName, StringComparison.OrdinalIgnoreCase))
                {
                    _themeCombo.SelectedIndex = i;
                    return;
                }
            }
        }

        public void SetCustomColors(Color titleBarColor, Color borderColor, Color backgroundColor)
        {
            _customTitleBarArgb = ContainerTheme.MakeThemeArgb(titleBarColor, ContainerTheme.DefaultTitleBarAlpha);
            _customBorderArgb = ContainerTheme.MakeThemeArgb(borderColor, ContainerTheme.DefaultBorderAlpha);
            _customBackgroundArgb = ContainerTheme.MakeThemeArgb(backgroundColor, ContainerTheme.DefaultBackgroundAlpha);
            _hasCustomizedColors = true;

            bool wasSuppressing = _suppressEvents;
            _suppressEvents = true;
            _themeCombo.SelectedIndex = CustomComboIndex;
            _suppressEvents = wasSuppressing;

            InvalidateColorSwatches();
            RaiseLivePreview();
        }

        private void PickCustomColor(int targetPart)
        {
            Color currentColor;
            if (targetPart == 0) currentColor = ActiveTitleBarColor;
            else if (targetPart == 1) currentColor = ActiveBorderColor;
            else currentColor = ActiveBackgroundColor;

            using (ColorDialog picker = new ColorDialog())
            {
                picker.AllowFullOpen = true;
                picker.FullOpen = true;
                picker.AnyColor = true;
                picker.Color = currentColor;
                picker.CustomColors = ContainerTheme.BuildCustomDialogPalette();

                if (picker.ShowDialog(this) == DialogResult.OK)
                {
                    if (!IsCustomThemeSelected)
                    {
                        ContainerTheme baseTheme = SelectedTheme;
                        _customBackgroundArgb = baseTheme.BackgroundArgb;
                        _customTitleBarArgb = baseTheme.TitleBarArgb;
                        _customBorderArgb = baseTheme.BorderArgb;
                    }

                    if (targetPart == 0)
                    {
                        _customTitleBarArgb = ContainerTheme.MakeThemeArgb(picker.Color, ContainerTheme.DefaultTitleBarAlpha);
                    }
                    else if (targetPart == 1)
                    {
                        _customBorderArgb = ContainerTheme.MakeThemeArgb(picker.Color, ContainerTheme.DefaultBorderAlpha);
                    }
                    else
                    {
                        _customBackgroundArgb = ContainerTheme.MakeThemeArgb(picker.Color, ContainerTheme.DefaultBackgroundAlpha);
                    }

                    _hasCustomizedColors = true;

                    bool wasSuppressing = _suppressEvents;
                    _suppressEvents = true;
                    _themeCombo.SelectedIndex = CustomComboIndex;
                    _suppressEvents = wasSuppressing;

                    InvalidateColorSwatches();
                    RaiseLivePreview();
                }
            }
        }

        private void InvalidateColorSwatches()
        {
            if (_themeSwatch != null) _themeSwatch.Invalidate();
            if (_titleColorBtn != null) _titleColorBtn.Invalidate();
            if (_borderColorBtn != null) _borderColorBtn.Invalidate();
            if (_bgColorBtn != null) _bgColorBtn.Invalidate();
        }

        private void AddIconSizeOption(int sizePx, string label)
        {
            _iconSizeValues.Add(sizePx);
            _iconSizeCombo.Items.Add(label);
        }

        public void ResetToDefaults()
        {
            _suppressEvents = true;
            _lastPresetIndex = 0;
            _themeCombo.SelectedIndex = 0;
            _iconSizeCombo.SelectedIndex = 0;
            _iconSpacingTrack.Value = 100;
            _iconSpacingValueLabel.Text = "100%";
            _opacityTrack.Value = 60;
            _opacityValueLabel.Text = "60%";
            _hideOnHoverCheck.Checked = true;
            _snapCheck.Checked = true;
            _snapNumeric.Value = 10;
            _resizeInIconStepsCheck.Checked = false;
            _autoExpandCheck.Checked = false;
            _lockLayoutCheck.Checked = false;
            _autoDisableGridCheck.Checked = true;
            _startOnLoginCheck.Checked = false;
            UpdateSnapControlsEnabled();
            InvalidateColorSwatches();
            _suppressEvents = false;
            RaiseLivePreview();
        }

        public void ApplyValuesTo(AppConfig target)
        {
            if (target == null) return;
            ContainerTheme theme = SelectedTheme;
            target.UseCustomTheme = IsCustomThemeSelected;
            target.CustomBackgroundArgb = _customBackgroundArgb;
            target.CustomTitleBarArgb = _customTitleBarArgb;
            target.CustomBorderArgb = _customBorderArgb;
            target.BackgroundArgb = theme.BackgroundArgb;
            target.TitleBarArgb = theme.TitleBarArgb;
            target.BorderArgb = theme.BorderArgb;
            target.DesktopIconSize = DesktopIconSize;
            target.IconSpacingPercent = IconSpacingPercent;
            target.OverlayAlpha = OverlayAlpha;
            target.HideVeilOnHover = HideVeilOnHover;
            target.SnapContainers = SnapContainers;
            target.SnapDistance = SnapDistance;
            target.ResizeInIconSteps = ResizeInIconSteps;
            target.AutoExpandContainers = AutoExpandContainers;
            target.LockLayout = LockLayout;
            target.AutoDisableSnapToGrid = AutoDisableSnapToGrid;
            target.StartOnWindowsLogin = StartOnWindowsLogin;
        }

        private void UpdateSnapControlsEnabled()
        {
            _snapNumeric.Enabled = _snapCheck.Checked;
        }

        private void RaiseLivePreview()
        {
            if (_suppressEvents) return;
            if (LivePreviewChanged != null)
            {
                LivePreviewChanged();
            }
        }

        private void OnThemeSwatchPaint(object sender, PaintEventArgs e)
        {
            ContainerTheme t = SelectedTheme;
            Color rawBg = Color.FromArgb(t.BackgroundArgb);
            Color rawTitle = Color.FromArgb(t.TitleBarArgb);
            Color rawBorder = Color.FromArgb(t.BorderArgb);

            Rectangle r = new Rectangle(0, 0, _themeSwatch.Width - 1, _themeSwatch.Height - 1);
            using (SolidBrush bodyBrush = new SolidBrush(Color.FromArgb(255, rawBg.R, rawBg.G, rawBg.B)))
            using (SolidBrush titleBrush = new SolidBrush(Color.FromArgb(255, rawTitle.R, rawTitle.G, rawTitle.B)))
            using (Pen borderPen = new Pen(Color.FromArgb(255, rawBorder.R, rawBorder.G, rawBorder.B), 1.5f))
            {
                e.Graphics.FillRectangle(bodyBrush, r);
                e.Graphics.FillRectangle(titleBrush, new Rectangle(1, 1, r.Width - 1, 9));
                e.Graphics.DrawRectangle(borderPen, r);
            }
        }

        private static Button CreateColorSwatchButton(
            Rectangle bounds,
            string caption,
            Color bg,
            Color border,
            Func<Color> colorGetter,
            Action onClick)
        {
            Button btn = new Button();
            btn.Bounds = bounds;
            btn.Text = string.Empty;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = bg;
            btn.Cursor = Cursors.Hand;
            bool hovered = false;
            btn.MouseEnter += delegate { hovered = true; btn.Invalidate(); };
            btn.MouseLeave += delegate { hovered = false; btn.Invalidate(); };
            btn.Click += delegate { if (onClick != null) onClick(); };
            btn.Paint += delegate(object sender, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Color fill = hovered ? Color.FromArgb(66, 72, 86) : bg;
                g.Clear(fill);

                Color swatchColor = colorGetter != null ? colorGetter() : Color.Gray;
                Rectangle sw = new Rectangle(6, (btn.Height - 13) / 2, 13, 13);
                using (SolidBrush sb = new SolidBrush(swatchColor))
                using (Pen sp = new Pen(Color.FromArgb(190, 255, 255, 255), 1f))
                {
                    g.FillRectangle(sb, sw);
                    g.DrawRectangle(sp, sw);
                }

                Rectangle textRect = new Rectangle(23, 0, btn.Width - 26, btn.Height);
                using (Font f = new Font("Segoe UI", 8.5f, FontStyle.Regular))
                {
                    TextRenderer.DrawText(
                        g,
                        caption,
                        f,
                        textRect,
                        Color.FromArgb(238, 242, 248),
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }

                using (Pen bp = new Pen(hovered ? Color.FromArgb(100, 145, 215) : border, 1f))
                {
                    g.DrawRectangle(bp, 0, 0, btn.Width - 1, btn.Height - 1);
                }
            };
            return btn;
        }

        private static Panel CreateCardPanel(Rectangle bounds, Color bg, Color border)
        {
            Panel p = new Panel();
            p.Bounds = bounds;
            p.BackColor = bg;
            p.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(border, 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                }
            };
            return p;
        }
    }

    public sealed class AboutDialog : Form
    {
        private readonly string _appName;
        private readonly string _appVersion;
        private readonly string _authorName;
        private readonly string _authorEmail;
        private readonly string _licenseName;
        private readonly string _licenseUrl;

        public string AppName { get { return _appName; } }
        public string AppVersion { get { return _appVersion; } }
        public string AuthorName { get { return _authorName; } }
        public string AuthorEmail { get { return _authorEmail; } }
        public string LicenseName { get { return _licenseName; } }
        public string LicenseUrl { get { return _licenseUrl; } }

        public AboutDialog()
        {
            _appName = ResolveAssemblyTitle();
            _appVersion = ResolveAssemblyVersion();
            _authorName = "Carsten Wilhelm";
            _authorEmail = "support@thinkofapps.de";
            _licenseName = "MIT License";
            _licenseUrl = "https://opensource.org/licenses/MIT";

            Text = "About " + _appName;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ClientSize = new Size(412, 268);
            BackColor = Color.FromArgb(32, 32, 36);
            ForeColor = Color.FromArgb(242, 244, 248);
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            Color cardBg = Color.FromArgb(43, 45, 52);
            Color cardBorder = Color.FromArgb(64, 68, 78);
            Color mutedText = Color.FromArgb(168, 176, 192);
            Color accentLink = Color.FromArgb(96, 205, 255);

            // Header icon + App Name + Version
            Panel logoBox = new Panel();
            logoBox.Bounds = new Rectangle(20, 18, 48, 48);
            logoBox.BackColor = Color.Transparent;
            logoBox.Paint += OnLogoPaint;
            Controls.Add(logoBox);

            Label titleLbl = new Label();
            titleLbl.Text = _appName;
            titleLbl.Font = new Font("Segoe UI", 14f, FontStyle.Bold);
            titleLbl.ForeColor = Color.White;
            titleLbl.Location = new Point(78, 16);
            titleLbl.AutoSize = true;
            Controls.Add(titleLbl);

            Label versionLbl = new Label();
            versionLbl.Text = "Version " + _appVersion;
            versionLbl.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            versionLbl.ForeColor = mutedText;
            versionLbl.Location = new Point(80, 44);
            versionLbl.AutoSize = true;
            Controls.Add(versionLbl);

            // Details card
            Panel infoCard = new Panel();
            infoCard.Bounds = new Rectangle(16, 80, 380, 130);
            infoCard.BackColor = cardBg;
            infoCard.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(cardBorder, 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, infoCard.Width - 1, infoCard.Height - 1);
                }
            };
            Controls.Add(infoCard);

            AddDetailRowLabel(infoCard, "Author:", 16, mutedText);
            Label authorVal = new Label();
            authorVal.Text = _authorName;
            authorVal.ForeColor = Color.White;
            authorVal.Location = new Point(108, 16);
            authorVal.AutoSize = true;
            infoCard.Controls.Add(authorVal);

            AddDetailRowLabel(infoCard, "Email:", 46, mutedText);
            LinkLabel emailLink = new LinkLabel();
            emailLink.Text = _authorEmail;
            emailLink.LinkColor = accentLink;
            emailLink.ActiveLinkColor = Color.White;
            emailLink.VisitedLinkColor = accentLink;
            emailLink.LinkBehavior = LinkBehavior.HoverUnderline;
            emailLink.Location = new Point(108, 46);
            emailLink.AutoSize = true;
            emailLink.LinkClicked += delegate
            {
                try
                {
                    Process.Start("mailto:" + _authorEmail);
                }
                catch
                {
                }
            };
            infoCard.Controls.Add(emailLink);

            AddDetailRowLabel(infoCard, "License:", 76, mutedText);
            LinkLabel licenseLink = new LinkLabel();
            licenseLink.Text = _licenseName;
            licenseLink.LinkColor = accentLink;
            licenseLink.ActiveLinkColor = Color.White;
            licenseLink.VisitedLinkColor = accentLink;
            licenseLink.LinkBehavior = LinkBehavior.HoverUnderline;
            licenseLink.Location = new Point(108, 76);
            licenseLink.AutoSize = true;
            licenseLink.LinkClicked += delegate
            {
                try
                {
                    Process.Start(_licenseUrl);
                }
                catch
                {
                }
            };
            infoCard.Controls.Add(licenseLink);

            Label copyLbl = new Label();
            copyLbl.Text = "Copyright © 2026 " + _authorName;
            copyLbl.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
            copyLbl.ForeColor = mutedText;
            copyLbl.Location = new Point(16, 103);
            copyLbl.AutoSize = true;
            infoCard.Controls.Add(copyLbl);

            Button okBtn = new Button();
            okBtn.Text = "OK";
            okBtn.DialogResult = DialogResult.OK;
            okBtn.Location = new Point(310, 223);
            okBtn.Size = new Size(86, 30);
            okBtn.FlatStyle = FlatStyle.Flat;
            okBtn.FlatAppearance.BorderSize = 0;
            okBtn.BackColor = Color.FromArgb(0, 120, 212);
            okBtn.ForeColor = Color.White;
            Controls.Add(okBtn);

            AcceptButton = okBtn;
            CancelButton = okBtn;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win32.TryApplyWin11DarkTitleBar(Handle, true);
            Win32.TryApplyWin11RoundedCorners(Handle);
        }

        private static void AddDetailRowLabel(Control parent, string caption, int y, Color color)
        {
            Label lbl = new Label();
            lbl.Text = caption;
            lbl.ForeColor = color;
            lbl.Location = new Point(16, y);
            lbl.AutoSize = true;
            parent.Controls.Add(lbl);
        }

        private static string ResolveAssemblyTitle()
        {
            try
            {
                object[] attrs = typeof(AboutDialog).Assembly.GetCustomAttributes(typeof(AssemblyTitleAttribute), false);
                if (attrs != null && attrs.Length > 0)
                {
                    AssemblyTitleAttribute titleAttr = attrs[0] as AssemblyTitleAttribute;
                    if (titleAttr != null && !string.IsNullOrEmpty(titleAttr.Title))
                    {
                        return titleAttr.Title;
                    }
                }
            }
            catch
            {
            }
            return "Desktop Container";
        }

        private static string ResolveAssemblyVersion()
        {
            try
            {
                object[] fileAttrs = typeof(AboutDialog).Assembly.GetCustomAttributes(typeof(AssemblyFileVersionAttribute), false);
                if (fileAttrs != null && fileAttrs.Length > 0)
                {
                    AssemblyFileVersionAttribute fva = fileAttrs[0] as AssemblyFileVersionAttribute;
                    if (fva != null && !string.IsNullOrEmpty(fva.Version))
                    {
                        return fva.Version;
                    }
                }
                Version v = typeof(AboutDialog).Assembly.GetName().Version;
                if (v != null)
                {
                    return v.ToString();
                }
            }
            catch
            {
            }
            return "1.2.0.0";
        }

        private static void OnLogoPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (SolidBrush bg = new SolidBrush(Color.FromArgb(235, 32, 86, 168)))
            using (Pen border = new Pen(Color.FromArgb(255, 160, 205, 255), 2f))
            {
                g.FillRectangle(bg, 4, 6, 40, 36);
                g.DrawRectangle(border, 4, 6, 40, 36);
            }

            using (SolidBrush header = new SolidBrush(Color.FromArgb(255, 84, 152, 245)))
            {
                g.FillRectangle(header, 5, 7, 38, 9);
            }

            using (SolidBrush dot = new SolidBrush(Color.White))
            {
                g.FillRectangle(dot, 10, 22, 7, 7);
                g.FillRectangle(dot, 21, 22, 7, 7);
                g.FillRectangle(dot, 32, 22, 7, 7);
                g.FillRectangle(dot, 10, 32, 7, 6);
                g.FillRectangle(dot, 21, 32, 7, 6);
            }
        }
    }

    public static class TrayIconFactory
    {
        public static Icon CreateTrayIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (SolidBrush bg = new SolidBrush(Color.FromArgb(230, 32, 86, 168)))
                using (Pen border = new Pen(Color.FromArgb(255, 160, 205, 255), 2f))
                {
                    g.FillRectangle(bg, 3, 4, 26, 24);
                    g.DrawRectangle(border, 3, 4, 26, 24);
                }

                using (SolidBrush header = new SolidBrush(Color.FromArgb(255, 84, 152, 245)))
                {
                    g.FillRectangle(header, 4, 5, 24, 6);
                }

                using (SolidBrush dot = new SolidBrush(Color.White))
                {
                    g.FillRectangle(dot, 7, 15, 5, 5);
                    g.FillRectangle(dot, 14, 15, 5, 5);
                    g.FillRectangle(dot, 21, 15, 5, 5);
                    g.FillRectangle(dot, 7, 22, 5, 4);
                    g.FillRectangle(dot, 14, 22, 5, 4);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);
    }

    public struct Win11MenuPalette
    {
        public bool IsLight;
        public Color SurfaceBg;
        public Color HoverFill;
        public Color MenuBorder;
        public Color SeparatorLine;
        public Color TextPrimary;
        public Color TextDisabled;
        public Color CheckAccent;
        public Color ArrowColor;

        public static Win11MenuPalette Create(bool lightMode)
        {
            Win11MenuPalette p = new Win11MenuPalette();
            p.IsLight = lightMode;
            if (lightMode)
            {
                p.SurfaceBg = Color.FromArgb(249, 249, 249);
                p.HoverFill = Color.FromArgb(234, 234, 234);
                p.MenuBorder = Color.FromArgb(216, 216, 216);
                p.SeparatorLine = Color.FromArgb(227, 227, 227);
                p.TextPrimary = Color.FromArgb(26, 26, 26);
                p.TextDisabled = Color.FromArgb(152, 152, 152);
                p.CheckAccent = Color.FromArgb(0, 103, 192);
                p.ArrowColor = Color.FromArgb(96, 96, 96);
            }
            else
            {
                p.SurfaceBg = Color.FromArgb(44, 44, 44);
                p.HoverFill = Color.FromArgb(58, 58, 58);
                p.MenuBorder = Color.FromArgb(66, 66, 66);
                p.SeparatorLine = Color.FromArgb(62, 62, 62);
                p.TextPrimary = Color.FromArgb(245, 245, 245);
                p.TextDisabled = Color.FromArgb(126, 126, 126);
                p.CheckAccent = Color.FromArgb(96, 205, 255);
                p.ArrowColor = Color.FromArgb(196, 196, 196);
            }
            return p;
        }
    }

    public sealed class Win11MenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Win11MenuPalette _palette;

        public Win11MenuPalette Palette { get { return _palette; } }

        public Win11MenuRenderer(Win11MenuPalette palette)
        {
            _palette = palette;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(_palette.SurfaceBg);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // Suppress legacy Windows 7 vertical image gutter
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                RectangleF rect = new RectangleF(0.5f, 0.5f, e.AffectedBounds.Width - 1f, e.AffectedBounds.Height - 1f);
                using (GraphicsPath borderPath = CreateRoundedPath(rect, 7f))
                using (Pen pen = new Pen(_palette.MenuBorder, 1f))
                {
                    g.DrawPath(pen, borderPath);
                }
            }
            finally
            {
                g.SmoothingMode = old;
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled) return;
            if (!e.Item.Selected && !e.Item.Pressed) return;

            Graphics g = e.Graphics;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                RectangleF pill = new RectangleF(4f, 1.5f, Math.Max(8f, e.Item.Width - 8f), Math.Max(8f, e.Item.Height - 3f));
                using (GraphicsPath path = CreateRoundedPath(pill, 4.5f))
                using (SolidBrush fill = new SolidBrush(_palette.HoverFill))
                {
                    g.FillPath(fill, path);
                }
            }
            finally
            {
                g.SmoothingMode = old;
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _palette.TextPrimary : _palette.TextDisabled;
            Rectangle textRect = e.TextRectangle;
            textRect.Y = 0;
            textRect.Height = e.Item.Height;
            e.TextRectangle = textRect;
            e.TextFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                Rectangle r = e.ImageRectangle;
                float cx = r.Left + r.Width / 2f + 2f;
                float cy = e.Item.Height / 2f;
                Color c = e.Item.Enabled ? _palette.CheckAccent : _palette.TextDisabled;
                using (Pen pen = new Pen(c, 1.85f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    PointF[] pts = new PointF[]
                    {
                        new PointF(cx - 4.5f, cy + 0.2f),
                        new PointF(cx - 1.3f, cy + 3.4f),
                        new PointF(cx + 4.8f, cy - 3.2f)
                    };
                    g.DrawLines(pen, pts);
                }
            }
            finally
            {
                g.SmoothingMode = old;
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                Rectangle r = e.ArrowRectangle;
                float cx = r.Left + r.Width / 2f;
                float cy = e.Item.Height / 2f;
                Color c = e.Item.Enabled ? _palette.ArrowColor : _palette.TextDisabled;
                using (Pen pen = new Pen(c, 1.5f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    PointF[] pts = new PointF[]
                    {
                        new PointF(cx - 2f, cy - 4f),
                        new PointF(cx + 2f, cy),
                        new PointF(cx - 2f, cy + 4f)
                    };
                    g.DrawLines(pen, pts);
                }
            }
            finally
            {
                g.SmoothingMode = old;
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            int left = 10;
            int right = Math.Max(left + 4, e.Item.Width - 10);
            using (Pen pen = new Pen(_palette.SeparatorLine, 1f))
            {
                e.Graphics.DrawLine(pen, left, y, right, y);
            }
        }

        private static GraphicsPath CreateRoundedPath(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    public static class Win11MenuStyler
    {
        private static Font _menuFont;

        public static Font GetMenuFont()
        {
            if (_menuFont == null)
            {
                try
                {
                    Font candidate = new Font("Segoe UI Variable Text", 9.5f, FontStyle.Regular);
                    if (candidate.Name.StartsWith("Segoe UI Variable", StringComparison.OrdinalIgnoreCase))
                    {
                        _menuFont = candidate;
                    }
                    else
                    {
                        candidate.Dispose();
                        _menuFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                    }
                }
                catch
                {
                    _menuFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                }
            }
            return _menuFont;
        }

        public static bool IsSystemLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val == null) val = key.GetValue("SystemUsesLightTheme");
                        if (val is int)
                        {
                            return ((int)val) != 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static void Apply(ContextMenuStrip menu)
        {
            if (menu == null) return;
            Win11MenuPalette palette = Win11MenuPalette.Create(IsSystemLightTheme());
            Win11MenuRenderer renderer = new Win11MenuRenderer(palette);
            StyleDropDown(menu, renderer, palette);
        }

        private static void StyleDropDown(ToolStripDropDownMenu dropDown, Win11MenuRenderer renderer, Win11MenuPalette palette)
        {
            if (dropDown == null) return;

            dropDown.Renderer = renderer;
            dropDown.Font = GetMenuFont();
            dropDown.BackColor = palette.SurfaceBg;
            dropDown.ForeColor = palette.TextPrimary;
            dropDown.ShowImageMargin = false;
            dropDown.ShowCheckMargin = true;
            dropDown.Padding = new Padding(5, 6, 5, 6);
            dropDown.DropShadowEnabled = true;

            dropDown.HandleCreated -= OnDropDownHandleReady;
            dropDown.HandleCreated += OnDropDownHandleReady;
            dropDown.Opened -= OnDropDownHandleReady;
            dropDown.Opened += OnDropDownHandleReady;

            if (dropDown.IsHandleCreated)
            {
                Win32.TryApplyWin11RoundedCorners(dropDown.Handle);
            }

            for (int i = 0; i < dropDown.Items.Count; i++)
            {
                ToolStripItem item = dropDown.Items[i];
                ToolStripSeparator sep = item as ToolStripSeparator;
                if (sep != null)
                {
                    sep.AutoSize = false;
                    sep.Height = 9;
                    sep.Margin = new Padding(4, 2, 4, 2);
                    continue;
                }

                item.Padding = new Padding(6, 5, 10, 5);
                item.ForeColor = palette.TextPrimary;

                ToolStripMenuItem menuItem = item as ToolStripMenuItem;
                if (menuItem != null && menuItem.HasDropDownItems)
                {
                    ToolStripDropDownMenu subMenu = menuItem.DropDown as ToolStripDropDownMenu;
                    if (subMenu != null)
                    {
                        StyleDropDown(subMenu, renderer, palette);
                    }
                }
            }
        }

        private static void OnDropDownHandleReady(object sender, EventArgs e)
        {
            ToolStripDropDown dd = sender as ToolStripDropDown;
            if (dd != null && dd.IsHandleCreated)
            {
                Win32.TryApplyWin11RoundedCorners(dd.Handle);
            }
        }
    }
}
