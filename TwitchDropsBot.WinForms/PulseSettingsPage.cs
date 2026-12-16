using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using TwitchDropsBot.Core;

namespace TwitchDropsBot.WinForms
{
    internal sealed class PulseSettingsData
    {
        public string Language { get; init; } = "en";
        public bool LaunchOnStartup { get; init; }
        public bool MinimizeInTray { get; init; }
        public bool CloseToTray { get; init; }
        public bool OnlyFavouriteGames { get; init; }
        public bool CheckForUpdatesOnStartup { get; init; }
        public bool HotkeysEnabled { get; init; }
        public bool ShowDebugLogs { get; init; }
        public string WebhookUrl { get; init; } = string.Empty;
        public string TelegramBotToken { get; init; } = string.Empty;
        public string TelegramChatId { get; init; } = string.Empty;
        public string GenericWebhookUrl { get; init; } = string.Empty;
        public bool CondensedNotifications { get; init; }
        public bool ScheduleEnabled { get; init; }
        public string ScheduleStart { get; init; } = "00:00";
        public string ScheduleEnd { get; init; } = "23:59";
        public IReadOnlyList<string> AvoidGames { get; init; } = Array.Empty<string>();
    }

    internal sealed class PulseSettingsPage : ScrollableControl
    {
        private enum ElemKind
        {
            Section, Toggle, Language, Field, ActionRow, Note, AvoidInput, AvoidRow, InfoRow, StatusText
        }

        private sealed class Elem
        {
            public ElemKind Kind;
            public RectangleF Rect;
            public RectangleF ActionRect;
            public RectangleF SwitchRect;
            public string Key = string.Empty;
            public string TitleKey = string.Empty;
            public string DescKey = string.Empty;
            public string ActionKey = string.Empty;
            public string ActionLabelKey = string.Empty;
            public string Value = string.Empty;
            public string BoxKey = string.Empty;
            public bool ToggleValue;
            public bool Primary;
        }

        private readonly Dictionary<string, TextBox> _boxes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, RectangleF> _boxRects = new(StringComparer.Ordinal);
        private readonly System.Windows.Forms.Timer _textSaveTimer;
        private string? _pendingTextKey;
        private readonly List<Elem> _elements = new();
        private readonly List<(string Key, string LabelKey, PulseIcon Icon, RectangleF Rect)> _navItems = new();
        private PulseSettingsData _data = new();
        private string _section = "general";
        private RectangleF _navRect;
        private RectangleF _cardRect;
        private RectangleF _langRuRect;
        private RectangleF _langEnRect;
        private RectangleF _langSysRect;
        private RectangleF _footerRect;
        private float _contentHeight;
        private string _hoverKey = string.Empty;
        private string _updateStatus = string.Empty;
        private string? _updateNotes;
        private bool _loading;
        private bool _updatingLayout;

        public event Action<string, bool>? ToggleRequested;
        public event Action<string>? LanguageChanged;
        public event Action<string, string>? TextSettingChanged;
        public event Action<string, string?>? ActionRequested;

        public PulseSettingsPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = PulseTheme.P.Window;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = PulseTheme.Body;
            _textSaveTimer = new System.Windows.Forms.Timer { Interval = 650 };
            _textSaveTimer.Tick += (_, _) =>
            {
                _textSaveTimer.Stop();
                var key = _pendingTextKey;
                _pendingTextKey = null;
                if (!string.IsNullOrEmpty(key) && _boxes.ContainsKey(key))
                    RaiseTextChanged(key);
            };

            CreateBox("webhook", PulseText.T("settings.notif.webhook"));
            CreateBox("telegramToken", PulseText.T("settings.notif.tgToken"));
            CreateBox("telegramChatId", PulseText.T("settings.notif.tgChat"));
            CreateBox("genericWebhook", PulseText.T("settings.notif.generic"));
            CreateBox("scheduleStart", "08:00");
            CreateBox("scheduleEnd", "23:00");
            var avoidBox = CreateBox("avoidInput", PulseText.T("settings.avoid.placeholder"));
            avoidBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                    AddAvoidFromInput();
                }
            };
        }

        private static PulsePalette P => PulseTheme.P;

        private TextBox CreateBox(string key, string placeholder)
        {
            var p = P;
            var box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                AutoSize = false,
                Height = 24,
                Font = PulseTheme.Text(9.2f),
                ForeColor = p.Text,
                BackColor = p.InputBg,
                PlaceholderText = placeholder,
                Visible = false
            };
            box.TextChanged += (_, _) =>
            {
                if (_loading || key == "avoidInput") return;
                _pendingTextKey = key;
                _textSaveTimer.Stop();
                _textSaveTimer.Start();
            };
            box.Leave += (_, _) =>
            {
                if (_loading || key == "avoidInput") return;
                _textSaveTimer.Stop();
                if (string.Equals(_pendingTextKey, key, StringComparison.Ordinal))
                    _pendingTextKey = null;
                RaiseTextChanged(key);
            };
            box.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                    if (key == "avoidInput")
                    {
                        AddAvoidFromInput();
                    }
                    else
                    {
                        _textSaveTimer.Stop();
                        if (string.Equals(_pendingTextKey, key, StringComparison.Ordinal))
                            _pendingTextKey = null;
                        RaiseTextChanged(key);
                    }
                }
            };
            Controls.Add(box);
            _boxes[key] = box;
            return box;
        }

        private void RaiseTextChanged(string key)
        {
            if (!_boxes.TryGetValue(key, out var box)) return;
            TextSettingChanged?.Invoke(key, box.Text ?? string.Empty);
        }

        private void AddAvoidFromInput()
        {
            if (!_boxes.TryGetValue("avoidInput", out var box)) return;
            var text = box.Text?.Trim() ?? string.Empty;
            if (text.Length == 0) return;
            box.Clear();
            ActionRequested?.Invoke("avoid:add", text);
        }

        public void ApplyTheme()
        {
            var p = P;
            foreach (var box in _boxes.Values)
            {
                box.BorderStyle = BorderStyle.None;
                box.BackColor = p.InputBg;
                box.ForeColor = p.Text;
                box.Font = PulseTheme.Text(9.2f);
            }
            if (_boxes.TryGetValue("webhook", out var wb)) wb.PlaceholderText = PulseText.T("settings.notif.webhook");
            if (_boxes.TryGetValue("telegramToken", out var tb)) tb.PlaceholderText = PulseText.T("settings.notif.tgToken");
            if (_boxes.TryGetValue("telegramChatId", out var cb)) cb.PlaceholderText = PulseText.T("settings.notif.tgChat");
            if (_boxes.TryGetValue("genericWebhook", out var gb)) gb.PlaceholderText = PulseText.T("settings.notif.generic");
            if (_boxes.TryGetValue("avoidInput", out var ab)) ab.PlaceholderText = PulseText.T("settings.avoid.placeholder");
            RebuildLayout();
        }

        public void SetData(PulseSettingsData data)
        {
            _data = data ?? new PulseSettingsData();
            _loading = true;
            try
            {
                SetBox("webhook", _data.WebhookUrl);
                SetBox("telegramToken", _data.TelegramBotToken);
                SetBox("telegramChatId", _data.TelegramChatId);
                SetBox("genericWebhook", _data.GenericWebhookUrl);
                SetBox("scheduleStart", _data.ScheduleStart);
                SetBox("scheduleEnd", _data.ScheduleEnd);
            }
            finally
            {
                _loading = false;
            }
            RebuildLayout();
        }

        private void SetBox(string key, string? value)
        {
            if (!_boxes.TryGetValue(key, out var box)) return;
            var text = value ?? string.Empty;
            if (!string.Equals(box.Text, text, StringComparison.Ordinal))
                box.Text = text;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _textSaveTimer.Stop(); _textSaveTimer.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        public void SetUpdateStatus(string status, string? notes = null)
        {
            _updateStatus = status ?? string.Empty;
            _updateNotes = notes;
            RebuildLayout();
        }

        public string ActiveSection => _section;

        public void SelectSection(string section)
        {
            var key = string.IsNullOrWhiteSpace(section) ? "general" : section.Trim().ToLowerInvariant();
            if (key is not ("general" or "notifications" or "schedule" or "avoid" or "backup" or "updates"))
                key = "general";
            _section = key;
            AutoScrollPosition = new Point(0, 0);
            _hoverKey = string.Empty;
            RebuildLayout();
        }

        private static float MeasureWrapped(Graphics g, string text, Font font, float width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return g.MeasureString(text, font, (int)Math.Max(1, width)).Height;
        }

        private void RebuildLayout()
        {
            if (IsDisposed || Disposing || Width <= 0 || Height <= 0 || _updatingLayout) return;
            _updatingLayout = true;
            try
            {
                using var g = CreateGraphics();
                BuildLayout(g);
                PositionBoxes();
                Invalidate();
            }
            catch
            {
            }
            finally
            {
                _updatingLayout = false;
            }
        }

        private void BuildLayout(Graphics g)
        {
            var p = P;
            float left = 20f, right = Math.Max(420f, ClientSize.Width - 22f), w = right - left;
            float top = 72f;
            _elements.Clear();
            _boxRects.Clear();
            _navItems.Clear();

            float navW = w >= 880 ? 220f : 0f;
            float cardX;
            float cardW;
            if (navW > 0)
            {
                _navRect = new RectangleF(left, top, navW, 304f);
                float ny = top + 10f;
                foreach (var (key, labelKey, icon) in new[]
                {
                    ("general", "settings.nav.general", PulseIcon.Grid),
                    ("notifications", "settings.nav.notifications", PulseIcon.Bell),
                    ("schedule", "settings.nav.schedule", PulseIcon.Calendar),
                    ("avoid", "settings.nav.avoid", PulseIcon.Ban),
                    ("backup", "settings.nav.backup", PulseIcon.Archive),
                    ("updates", "settings.nav.updates", PulseIcon.Refresh)
                })
                {
                    _navItems.Add((key, labelKey, icon, new RectangleF(left + 8f, ny, navW - 16f, 44f)));
                    ny += 48f;
                }
                cardX = left + navW + 12f;
                cardW = w - navW - 12f;
            }
            else
            {
                _navRect = RectangleF.Empty;
                cardX = left;
                cardW = w;
            }

            float cx = cardX + 16f;
            float cw = cardW - 32f;
            float cy = top + 8f;
            _langRuRect = RectangleF.Empty;
            _langEnRect = RectangleF.Empty;
            _langSysRect = RectangleF.Empty;

            if (_section == "general")
            {
                AddSection(cx, cw, ref cy, "settings.section.main");
                AddLanguageRow(g, cx, cw, ref cy);
                AddSection(cx, cw, ref cy, "settings.section.launch");
                AddToggle(g, cx, cw, ref cy, "startup", "settings.startup", "settings.startup.desc", _data.LaunchOnStartup);
                AddToggle(g, cx, cw, ref cy, "minimize", "settings.minimize", "settings.minimize.desc", _data.MinimizeInTray);
                AddToggle(g, cx, cw, ref cy, "closetotray", "settings.closetotray", "settings.closetotray.desc", _data.CloseToTray);
                AddSection(cx, cw, ref cy, "settings.section.farm");
                AddToggle(g, cx, cw, ref cy, "favourites", "settings.favourites", "settings.favourites.desc", _data.OnlyFavouriteGames, "favorites:edit", "settings.choosegames");
                AddToggle(g, cx, cw, ref cy, "updates", "settings.updates.startup", "settings.updates.startup.desc", _data.CheckForUpdatesOnStartup);
                AddSection(cx, cw, ref cy, "settings.section.extra");
                AddToggle(g, cx, cw, ref cy, "hotkeys", "settings.hotkeys", "settings.hotkeys.desc", _data.HotkeysEnabled);
                AddToggle(g, cx, cw, ref cy, "debug", "settings.debug", "settings.debug.desc", _data.ShowDebugLogs);
            }
            else if (_section == "notifications")
            {
                AddNote(g, cx, cw, ref cy, PulseText.T("settings.notif.intro"));
                AddField(g, cx, cw, ref cy, "webhook", "settings.notif.webhook", "settings.notif.webhook.desc");
                AddField(g, cx, cw, ref cy, "telegramToken", "settings.notif.tgToken", "settings.notif.tgToken.desc");
                AddField(g, cx, cw, ref cy, "telegramChatId", "settings.notif.tgChat", "settings.notif.tgChat.desc");
                AddField(g, cx, cw, ref cy, "genericWebhook", "settings.notif.generic", "settings.notif.generic.desc");
                AddToggle(g, cx, cw, ref cy, "condensed", "settings.notif.condensed", "settings.notif.condensed.desc", _data.CondensedNotifications);
                AddActionRow(g, cx, cw, ref cy, "settings.notif.test", "settings.notif.test.desc", "testNotifications", "settings.notif.test", primary: true);
            }
            else if (_section == "schedule")
            {
                AddToggle(g, cx, cw, ref cy, "schedule", "settings.sched.enable", "settings.sched.enable.desc", _data.ScheduleEnabled);
                AddField(g, cx, cw, ref cy, "scheduleStart", "settings.sched.start", "settings.sched.start.desc");
                AddField(g, cx, cw, ref cy, "scheduleEnd", "settings.sched.end", "settings.sched.end.desc");
                AddNote(g, cx, cw, ref cy, PulseText.T("settings.sched.note"));
            }
            else if (_section == "avoid")
            {
                AddNote(g, cx, cw, ref cy, PulseText.T("settings.avoid.note"));
                AddAvoidInput(g, cx, cw, ref cy);
                var games = _data.AvoidGames ?? Array.Empty<string>();
                if (games.Count == 0)
                {
                    AddNote(g, cx, cw, ref cy, PulseText.T("settings.avoid.empty"));
                }
                else
                {
                    foreach (var game in games)
                        AddAvoidRow(g, cx, cw, ref cy, game);
                }
            }
            else if (_section == "backup")
            {
                AddNote(g, cx, cw, ref cy, PulseText.T("settings.backup.note"));
                AddActionRow(g, cx, cw, ref cy, "settings.backup.exportProfile", "settings.backup.exportProfile.desc", "backup:exportProfile", "settings.backup.exportProfile");
                AddActionRow(g, cx, cw, ref cy, "settings.backup.importProfile", "settings.backup.importProfile.desc", "backup:importProfile", "settings.backup.importProfile");
                AddActionRow(g, cx, cw, ref cy, "settings.backup.full", "settings.backup.full.desc", "backup:full", "settings.backup.full");
                AddActionRow(g, cx, cw, ref cy, "settings.backup.restore", "settings.backup.restore.desc", "backup:restoreFull", "settings.backup.restore");
                AddActionRow(g, cx, cw, ref cy, "settings.backup.openFolder", "settings.backup.openFolder.desc", "backup:openFolder", "settings.backup.openFolder");
            }
            else if (_section == "updates")
            {
                var currentVersion = VersionHelper.GetUIVersion(typeof(PulseSettingsPage).Assembly) + " · Core " + VersionHelper.GetCoreVersion();
                AddInfoRow(g, cx, cw, ref cy, "settings.updates.current", currentVersion);
                AddActionRow(g, cx, cw, ref cy, "settings.updates.check", "settings.updates.check.desc", "updates:check", "settings.updates.check", primary: true);
                AddActionRow(g, cx, cw, ref cy, "settings.updates.openRelease", "settings.updates.openRelease.desc", "updates:openRelease", "settings.updates.openRelease");
                var status = string.IsNullOrWhiteSpace(_updateStatus) ? PulseText.T("settings.updates.idle") : _updateStatus;
                AddStatus(g, cx, cw, ref cy, status);
                if (!string.IsNullOrWhiteSpace(_updateNotes))
                    AddNote(g, cx, cw, ref cy, PulseText.T("settings.updates.notes") + " " + _updateNotes);
            }

            _footerRect = new RectangleF(cardX + 16f, cy + 4f, cw, 38f);
            float cardBottom = _footerRect.Bottom + 10f;
            _cardRect = new RectangleF(cardX, top, cardW, cardBottom - top);
            _contentHeight = Math.Max(Height - 4f, cardBottom + 4f);
            var min = new Size(0, (int)Math.Ceiling(_contentHeight));
            if (AutoScrollMinSize != min)
                AutoScrollMinSize = min;
        }

        private void AddSection(float x, float w, ref float cy, string titleKey)
        {
            _elements.Add(new Elem { Kind = ElemKind.Section, Rect = new RectangleF(x, cy, w, 36f), TitleKey = titleKey });
            cy += 36f;
        }

        private void AddLanguageRow(Graphics g, float x, float w, ref float cy)
        {
            var row = new RectangleF(x, cy, w, 58f);
            var segW = 336f;
            var seg = segW / 3f;
            _langRuRect = new RectangleF(row.Right - segW, row.Y + 10f, seg, 34f);
            _langEnRect = new RectangleF(row.Right - segW + seg, row.Y + 10f, seg, 34f);
            _langSysRect = new RectangleF(row.Right - segW + seg * 2f, row.Y + 10f, seg, 34f);
            _elements.Add(new Elem
            {
                Kind = ElemKind.Language,
                Rect = row,
                TitleKey = "settings.lang",
                DescKey = "settings.lang.desc"
            });
            cy += 60f;
        }

        private string CurrentLanguageMode()
        {
            var raw = (_data.Language ?? string.Empty).Trim().ToLowerInvariant();
            if (raw is "ru" or "en") return raw;
            return "system";
        }

        private void AddToggle(Graphics g, float x, float w, ref float cy, string key, string titleKey, string descKey, bool value,
            string? actionKey = null, string? actionLabelKey = null)
        {
            var row = new RectangleF(x, cy, w, 54f);
            var elem = new Elem
            {
                Kind = ElemKind.Toggle,
                Rect = row,
                Key = key,
                TitleKey = titleKey,
                DescKey = descKey,
                ToggleValue = value,
                SwitchRect = new RectangleF(row.Right - 42f, row.Y + 16f, 42f, 22f)
            };
            if (!string.IsNullOrEmpty(actionKey))
            {
                var label = PulseText.T(actionLabelKey ?? string.Empty);
                float aw = Math.Max(126f, g.MeasureString(label, PulseTheme.SmallBold).Width + 32f);
                elem.ActionRect = new RectangleF(elem.SwitchRect.X - 10f - aw, row.Y + 10f, aw, 34f);
                elem.ActionKey = actionKey!;
                elem.ActionLabelKey = actionLabelKey ?? string.Empty;
            }
            _elements.Add(elem);
            cy += 56f;
        }

        private void AddField(Graphics g, float x, float w, ref float cy, string boxKey, string titleKey, string descKey)
        {
            var row = new RectangleF(x, cy, w, 68f);
            float inputW = Math.Min(390f, Math.Max(220f, w - 290f));
            var inputRect = new RectangleF(row.Right - inputW, row.Y + 15f, inputW, 38f);
            _boxRects[boxKey] = inputRect;
            _elements.Add(new Elem
            {
                Kind = ElemKind.Field,
                Rect = row,
                BoxKey = boxKey,
                TitleKey = titleKey,
                DescKey = descKey,
                ActionRect = inputRect
            });
            cy += 70f;
        }

        private void AddActionRow(Graphics g, float x, float w, ref float cy, string titleKey, string descKey, string actionKey, string buttonLabelKey, bool primary = false)
        {
            var row = new RectangleF(x, cy, w, 60f);
            var label = PulseText.T(buttonLabelKey);
            float bw = Math.Max(150f, g.MeasureString(label, PulseTheme.SmallBold).Width + 36f);
            var elem = new Elem
            {
                Kind = ElemKind.ActionRow,
                Rect = row,
                TitleKey = titleKey,
                DescKey = descKey,
                ActionKey = actionKey,
                ActionLabelKey = buttonLabelKey,
                Primary = primary,
                ActionRect = new RectangleF(row.Right - bw, row.Y + 12f, bw, 36f)
            };
            _elements.Add(elem);
            cy += 64f;
        }

        private void AddAvoidInput(Graphics g, float x, float w, ref float cy)
        {
            var row = new RectangleF(x, cy, w, 54f);
            var addLabel = PulseText.T("settings.avoid.add");
            float bw = Math.Max(120f, g.MeasureString(addLabel, PulseTheme.SmallBold).Width + 34f);
            var inputRect = new RectangleF(row.X, row.Y + 8f, row.Width - bw - 10f, 38f);
            _boxRects["avoidInput"] = inputRect;
            _elements.Add(new Elem
            {
                Kind = ElemKind.AvoidInput,
                Rect = row,
                BoxKey = "avoidInput",
                ActionKey = "avoid:add",
                ActionRect = new RectangleF(inputRect.Right + 10f, row.Y + 8f, bw, 38f),
                ActionLabelKey = "settings.avoid.add"
            });
            cy += 58f;
        }

        private void AddAvoidRow(Graphics g, float x, float w, ref float cy, string game)
        {
            var row = new RectangleF(x, cy, w, 46f);
            var label = PulseText.T("settings.avoid.remove");
            float bw = Math.Max(96f, g.MeasureString(label, PulseTheme.Text(8.4f, FontStyle.Bold)).Width + 24f);
            _elements.Add(new Elem
            {
                Kind = ElemKind.AvoidRow,
                Rect = row,
                Value = game,
                ActionKey = "avoid:remove",
                ActionRect = new RectangleF(row.Right - bw, row.Y + 6f, bw, 34f),
                ActionLabelKey = "settings.avoid.remove"
            });
            cy += 50f;
        }

        private void AddNote(Graphics g, float x, float w, ref float cy, string text)
        {
            float textW = w - 46f;
            float textH = MeasureWrapped(g, text, PulseTheme.Text(8.6f), textW);
            float h = Math.Max(46f, textH + 22f);
            _elements.Add(new Elem
            {
                Kind = ElemKind.Note,
                Rect = new RectangleF(x, cy, w, h),
                Value = text
            });
            cy += h + 8f;
        }

        private void AddInfoRow(Graphics g, float x, float w, ref float cy, string titleKey, string value)
        {
            _elements.Add(new Elem
            {
                Kind = ElemKind.InfoRow,
                Rect = new RectangleF(x, cy, w, 48f),
                TitleKey = titleKey,
                Value = value
            });
            cy += 52f;
        }

        private void AddStatus(Graphics g, float x, float w, ref float cy, string text)
        {
            float textH = MeasureWrapped(g, text, PulseTheme.Text(8.8f), w - 4f);
            float h = Math.Max(30f, textH + 8f);
            _elements.Add(new Elem { Kind = ElemKind.StatusText, Rect = new RectangleF(x, cy, w, h), Value = text });
            cy += h + 4f;
        }

        private void PositionBoxes()
        {
            var scrollY = AutoScrollPosition.Y;
            foreach (var pair in _boxes)
            {
                var box = pair.Value;
                if (!_boxRects.TryGetValue(pair.Key, out var rect) || !IsSectionActiveForBox(pair.Key))
                {
                    if (box.Visible) box.Visible = false;
                    continue;
                }
                int x = (int)Math.Round(rect.X + 11f);
                int y = (int)Math.Round(rect.Y + (rect.Height - 24f) / 2f + scrollY);
                int bw = Math.Max(40, (int)Math.Round(rect.Width - 22f));
                if (!box.Visible) box.Visible = true;
                if (box.Bounds != new Rectangle(x, y, bw, 24))
                    box.SetBounds(x, y, bw, 24);
                box.BringToFront();
            }
        }

        private bool IsSectionActiveForBox(string key)
        {
            return _section switch
            {
                "notifications" => key is "webhook" or "telegramToken" or "telegramChatId" or "genericWebhook",
                "schedule" => key is "scheduleStart" or "scheduleEnd",
                "avoid" => key == "avoidInput",
                _ => false
            };
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            PositionBoxes();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RebuildLayout();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = P;
            var g = e.Graphics;
            PulseDraw.Setup(g);
            using (var bg = new SolidBrush(p.Window))
                g.FillRectangle(bg, ClientRectangle);
            if (_contentHeight <= 0)
                BuildLayout(g);
            var state = g.Save();
            g.TranslateTransform(0, AutoScrollPosition.Y);
            g.SetClip(new RectangleF(0, -AutoScrollPosition.Y, ClientSize.Width, ClientSize.Height), CombineMode.Replace);

            float left = 20f, right = Math.Max(420f, ClientSize.Width - 22f), w = right - left;
            PulseDraw.Text(g, PulseText.T("settings.title"), PulseTheme.H1, p.Text, new RectangleF(left, 12, 360, 32), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T("settings.sub"), PulseTheme.Text(9.2f), p.Text2, new RectangleF(left, 39, 760, 22), StringAlignment.Near);

            var savedLabel = PulseText.T("settings.saved");
            float sw = g.MeasureString(savedLabel, PulseTheme.SmallBold).Width + 34f;
            var savedRect = new RectangleF(right - sw, 14f, sw, 36f);
            PulseDraw.Chip(g, savedRect, savedLabel, p.Success, p.Success, false);

            if (_navItems.Count > 0)
            {
                PulseDraw.FillRound(g, _navRect, 14f, p.Card);
                PulseDraw.StrokeRound(g, _navRect, 14f, p.Border);
                foreach (var (key, labelKey, icon, rect) in _navItems)
                {
                    bool active = key == _section;
                    bool hover = _hoverKey == "nav:" + key;
                    if (active)
                        PulseDraw.FillRound(g, rect, 10f, PulseTheme.Soft(p.Brand, p.IsDark ? 34 : 22));
                    else if (hover)
                        PulseDraw.FillRound(g, rect, 10f, PulseTheme.Soft(p.Text, p.IsDark ? 12 : 8));
                    var fg = active ? p.BrandText : (hover ? p.Text : p.Text2);
                    PulseIcons.Draw(g, icon, new RectangleF(rect.X + 12, rect.Y + 13, 18, 18), fg, 1.7f);
                    PulseDraw.Text(g, PulseText.T(labelKey), PulseTheme.SmallBold, fg, new RectangleF(rect.X + 40, rect.Y, rect.Width - 46, rect.Height), StringAlignment.Near);
                }
            }

            PulseDraw.FillRound(g, _cardRect, 14f, p.Card);
            PulseDraw.StrokeRound(g, _cardRect, 14f, p.Border);

            for (int i = 0; i < _elements.Count; i++)
                DrawElement(g, i, _elements[i]);

            // footer inside card
            using (var sep = new Pen(p.Border))
                g.DrawLine(sep, _footerRect.X, _footerRect.Y, _footerRect.Right, _footerRect.Y);
            var savedW = g.MeasureString(savedLabel, PulseTheme.SmallBold).Width + 30f;
            var footChip = new RectangleF(_footerRect.Right - savedW, _footerRect.Y + 8f, savedW, 28f);
            PulseDraw.Chip(g, footChip, savedLabel, p.Success, p.Success, false);
            PulseDraw.Text(g, PulseText.T("settings.foot"), PulseTheme.Text(8.2f), p.Muted,
                new RectangleF(_footerRect.X, _footerRect.Y + 8f, Math.Max(60, _footerRect.Width - savedW - 12f), 28f), StringAlignment.Near);

            g.Restore(state);
        }

        private void DrawElement(Graphics g, int index, Elem e)
        {
            var p = P;
            if (e.Kind == ElemKind.Section)
            {
                PulseDraw.Text(g, PulseText.T(e.TitleKey), PulseTheme.Micro, p.Muted, new RectangleF(e.Rect.X, e.Rect.Y + 10, e.Rect.Width, 22), StringAlignment.Near);
                return;
            }
            if (e.Kind == ElemKind.Note)
            {
                PulseDraw.FillStrokeRound(g, e.Rect, 12f, p.IsDark ? PulseTheme.Soft(Color.White, 8) : PulseTheme.Soft(p.Blue, 10), p.Border);
                PulseIcons.Draw(g, PulseIcon.Info, new RectangleF(e.Rect.X + 13, e.Rect.Y + 15, 16, 16), p.BrandText, 1.7f);
                PulseDraw.Text(g, e.Value, PulseTheme.Text(8.6f), p.Text2, new RectangleF(e.Rect.X + 38, e.Rect.Y + 9, e.Rect.Width - 52, e.Rect.Height - 16), StringAlignment.Near, wrap: true);
                return;
            }
            if (e.Kind == ElemKind.AvoidRow)
            {
                PulseDraw.FillStrokeRound(g, e.Rect, 11f, p.IsDark ? PulseTheme.Soft(Color.White, 8) : p.InputBg, p.Border);
                PulseDraw.Text(g, e.Value, PulseTheme.Text(9.4f, FontStyle.Bold), p.Text, new RectangleF(e.Rect.X + 14, e.Rect.Y, e.Rect.Width - e.ActionRect.Width - 28, e.Rect.Height), StringAlignment.Near);
                bool hover = _hoverKey == "act:" + index;
                PulseDraw.FillStrokeRound(g, e.ActionRect, 10f, hover ? PulseTheme.Soft(p.Error, p.IsDark ? 32 : 22) : Color.Transparent, hover ? PulseTheme.Soft(p.Error, 76) : p.Border);
                PulseDraw.Text(g, PulseText.T(e.ActionLabelKey), PulseTheme.Text(8.4f, FontStyle.Bold), hover ? p.Error : p.Text2, e.ActionRect, StringAlignment.Center);
                return;
            }
            if (e.Kind == ElemKind.AvoidInput)
            {
                bool addHover = _hoverKey == "act:" + index;
                PulseDraw.FillRound(g, e.ActionRect, 10f, addHover ? PulseTheme.Mix(p.Amber, Color.White, p.IsDark ? 0.08f : 0.05f) : p.Amber);
                PulseDraw.Text(g, PulseText.T(e.ActionLabelKey), PulseTheme.SmallBold, Color.FromArgb(0x1A, 0x12, 0x06), e.ActionRect, StringAlignment.Center);
                return;
            }
            if (e.Kind == ElemKind.InfoRow)
            {
                PulseDraw.Text(g, PulseText.T(e.TitleKey), PulseTheme.Text(9.6f, FontStyle.Bold), p.Text, new RectangleF(e.Rect.X, e.Rect.Y, e.Rect.Width - 220, e.Rect.Height), StringAlignment.Near);
                PulseDraw.Text(g, e.Value, PulseTheme.SmallBold, p.Text2, new RectangleF(e.Rect.Right - 220, e.Rect.Y, 220, e.Rect.Height), StringAlignment.Far);
                using var sep = new Pen(p.Border);
                g.DrawLine(sep, e.Rect.X, e.Rect.Bottom, e.Rect.Right, e.Rect.Bottom);
                return;
            }
            if (e.Kind == ElemKind.StatusText)
            {
                PulseDraw.Text(g, e.Value, PulseTheme.Text(8.8f), p.Text2, e.Rect, StringAlignment.Near, wrap: true);
                return;
            }

            // rows with title/description
            float textLimit = e.Kind == ElemKind.Field || e.Kind == ElemKind.Toggle
                ? (e.ActionRect.IsEmpty ? (e.SwitchRect.IsEmpty ? e.Rect.Right : e.SwitchRect.X - 14f) : e.ActionRect.X - 12f)
                : e.ActionRect.IsEmpty ? e.Rect.Right : e.ActionRect.X - 12f;
            if (e.Kind == ElemKind.Field)
                textLimit = e.ActionRect.X - 12f;
            float textW = Math.Max(100f, textLimit - e.Rect.X);
            PulseDraw.Text(g, PulseText.T(e.TitleKey), PulseTheme.Text(9.6f, FontStyle.Bold), p.Text, new RectangleF(e.Rect.X, e.Rect.Y + 4, textW, 22), StringAlignment.Near);
            PulseDraw.Text(g, PulseText.T(e.DescKey), PulseTheme.Text(8.3f), p.Muted, new RectangleF(e.Rect.X, e.Rect.Y + 27, textW, 20), StringAlignment.Near);

            if (e.Kind == ElemKind.Language)
            {
                var seg = new RectangleF(_langRuRect.X - 4, _langRuRect.Y - 4, _langSysRect.Right - _langRuRect.X + 8, 42);
                PulseDraw.FillStrokeRound(g, seg, 11f, p.InputBg, p.Border);
                var mode = CurrentLanguageMode();
                bool ruActive = mode == "ru";
                bool enActive = mode == "en";
                bool sysActive = mode == "system";
                if (ruActive) PulseDraw.FillRound(g, _langRuRect, 8f, PulseTheme.Soft(p.Brand, p.IsDark ? 34 : 22));
                if (enActive) PulseDraw.FillRound(g, _langEnRect, 8f, PulseTheme.Soft(p.Brand, p.IsDark ? 34 : 22));
                if (sysActive) PulseDraw.FillRound(g, _langSysRect, 8f, PulseTheme.Soft(p.Brand, p.IsDark ? 34 : 22));
                PulseDraw.Text(g, PulseText.T("settings.lang.ru"), PulseTheme.SmallBold, ruActive ? p.BrandText : p.Text2, _langRuRect, StringAlignment.Center);
                PulseDraw.Text(g, PulseText.T("settings.lang.en"), PulseTheme.SmallBold, enActive ? p.BrandText : p.Text2, _langEnRect, StringAlignment.Center);
                PulseDraw.Text(g, PulseText.T("settings.lang.system"), PulseTheme.SmallBold, sysActive ? p.BrandText : p.Text2, _langSysRect, StringAlignment.Center);
            }
            else if (e.Kind == ElemKind.Toggle)
            {
                DrawSwitch(g, e.SwitchRect, e.ToggleValue, _hoverKey == "tog:" + index);
            }

            if (!e.ActionRect.IsEmpty && e.Kind is ElemKind.Toggle or ElemKind.ActionRow)
            {
                bool hover = _hoverKey == "act:" + index;
                if (e.Kind == ElemKind.Field)
                {
                }
                else if (e.Primary)
                {
                    PulseDraw.FillRound(g, e.ActionRect, 11f, hover ? PulseTheme.Mix(p.Amber, Color.White, p.IsDark ? 0.08f : 0.05f) : p.Amber);
                    PulseDraw.Text(g, PulseText.T(e.ActionLabelKey), PulseTheme.SmallBold, Color.FromArgb(0x1A, 0x12, 0x06), e.ActionRect, StringAlignment.Center);
                }
                else
                {
                    PulseDraw.FillStrokeRound(g, e.ActionRect, 10f, hover ? p.CardHover : (p.IsDark ? PulseTheme.Soft(Color.White, 8) : Color.Transparent), hover ? p.BorderStrong : p.Border);
                    PulseDraw.Text(g, PulseText.T(e.ActionLabelKey), PulseTheme.SmallBold, hover ? p.Text : p.Text2, e.ActionRect, StringAlignment.Center);
                }
            }

            if (e.Kind == ElemKind.Field)
            {
                bool focused = _boxes.TryGetValue(e.BoxKey, out var box) && box.Focused;
                bool hover = _hoverKey == "field:" + index;
                PulseDraw.FillStrokeRound(g, e.ActionRect, 11f, p.InputBg, focused || hover ? PulseTheme.Soft(p.Brand, p.IsDark ? 88 : 70) : p.Border);
            }
            else if (e.Kind == ElemKind.AvoidInput)
            {
                bool focused = _boxes.TryGetValue(e.BoxKey, out var box) && box.Focused;
                bool hover = _hoverKey == "field:" + index;
                PulseDraw.FillStrokeRound(g, new RectangleF(e.Rect.X, e.Rect.Y + 8, e.Rect.Width - e.ActionRect.Width - 10, 38), 11f, p.InputBg, focused || hover ? PulseTheme.Soft(p.Brand, p.IsDark ? 88 : 70) : p.Border);
            }
        }

        private void DrawSwitch(Graphics g, RectangleF rect, bool on, bool hover)
        {
            var p = P;
            PulseDraw.FillStrokeRound(g, rect, 11f, on ? PulseTheme.Soft(p.Brand, p.IsDark ? 46 : 26) : p.Track, on ? PulseTheme.Soft(p.Brand, p.IsDark ? 90 : 66) : (hover ? p.BorderStrong : p.Border));
            float knob = 16f;
            float kx = on ? rect.Right - knob - 3f : rect.X + 3f;
            using var brush = new SolidBrush(on ? p.BrandText : p.Text2);
            g.FillEllipse(brush, kx, rect.Y + 3f, knob, knob);
        }

        private string? HitTest(Point pt)
        {
            foreach (var (key, _, _, rect) in _navItems)
                if (rect.Contains(pt)) return "nav:" + key;
            if (!_langRuRect.IsEmpty && _langRuRect.Contains(pt)) return "lang:ru";
            if (!_langEnRect.IsEmpty && _langEnRect.Contains(pt)) return "lang:en";
            if (!_langSysRect.IsEmpty && _langSysRect.Contains(pt)) return "lang:system";
            for (int i = 0; i < _elements.Count; i++)
            {
                var e = _elements[i];
                if (!e.ActionRect.IsEmpty && e.ActionRect.Contains(pt) && e.Kind is ElemKind.Toggle or ElemKind.ActionRow or ElemKind.AvoidInput or ElemKind.AvoidRow)
                    return "act:" + i;
                if (e.Kind == ElemKind.Toggle && e.Rect.Contains(pt))
                    return "tog:" + i;
                if (e.Kind == ElemKind.Field && e.ActionRect.Contains(pt))
                    return "field:" + i;
                if (e.Kind == ElemKind.AvoidInput)
                {
                    var inputRect = new RectangleF(e.Rect.X, e.Rect.Y + 8, e.Rect.Width - e.ActionRect.Width - 10, 38);
                    if (inputRect.Contains(pt)) return "field:" + i;
                }
            }
            return null;
        }

        private Point ToContent(Point client)
        {
            return new Point(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var hit = HitTest(ToContent(e.Location));
            if (!string.Equals(hit, _hoverKey, StringComparison.Ordinal))
            {
                _hoverKey = hit ?? string.Empty;
                Cursor = hit != null && !hit.StartsWith("field:", StringComparison.Ordinal) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoverKey.Length > 0)
            {
                _hoverKey = string.Empty;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                var hit = HitTest(ToContent(e.Location));
                if (hit == null) { base.OnMouseClick(e); return; }
                if (hit.StartsWith("nav:", StringComparison.Ordinal))
                {
                    SelectSection(hit[4..]);
                    return;
                }
                if (hit == "lang:ru") { LanguageChanged?.Invoke("ru"); return; }
                if (hit == "lang:en") { LanguageChanged?.Invoke("en"); return; }
                if (hit == "lang:system") { LanguageChanged?.Invoke("system"); return; }
                if (hit.StartsWith("tog:", StringComparison.Ordinal) && int.TryParse(hit[4..], out var ti) && ti >= 0 && ti < _elements.Count)
                {
                    var elem = _elements[ti];
                    ToggleRequested?.Invoke(elem.Key, !elem.ToggleValue);
                    return;
                }
                if (hit.StartsWith("field:", StringComparison.Ordinal) && int.TryParse(hit[6..], out var fi) && fi >= 0 && fi < _elements.Count)
                {
                    var elem = _elements[fi];
                    var key = elem.Kind == ElemKind.AvoidInput ? "avoidInput" : elem.BoxKey;
                    if (_boxes.TryGetValue(key, out var box)) box.Focus();
                    return;
                }
                if (hit.StartsWith("act:", StringComparison.Ordinal) && int.TryParse(hit[4..], out var ai) && ai >= 0 && ai < _elements.Count)
                {
                    var elem = _elements[ai];
                    if (elem.Kind == ElemKind.AvoidInput)
                    {
                        AddAvoidFromInput();
                        return;
                    }
                    ActionRequested?.Invoke(elem.ActionKey, elem.Value);
                    return;
                }
            }
            base.OnMouseClick(e);
        }
    }
}
