using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PCFishAutoFarmer;

public sealed class FishRow
{
    public string Id { get; set; } = "";
    public string ShortId { get; set; } = "";
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public int TierNum { get; set; }
    public string Tier { get; set; } = "";
    public int StarNum { get; set; }
    public string Stars { get; set; } = "";
    public string Breed { get; set; } = "";
    public int BreedCount { get; set; }
    public int BreedMax { get; set; }
    public string Status { get; set; } = "";
    public string MarketUsd { get; set; } = "N/A";
    public string Protection { get; set; } = "";
    public string Cooldown { get; set; } = "";
    public bool IsRestricted { get; set; }
    public bool IsManualOverride { get; set; }
    public bool IsEligibleBreed { get; set; }
    public bool IsEligibleMerge { get; set; }
    public string SearchText { get; set; } = "";
}

public sealed class PriceRow
{
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public string Stars { get; set; } = "";
    public string PriceUsd { get; set; } = "";
    public string Locked { get; set; } = "";
    public string HashName { get; set; } = "";
    public string PriceText { get; set; } = "";
}

public sealed class SeasonalRow
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Tier { get; set; } = "";
    public int Season { get; set; }
    public string Role { get; set; } = "";
    public string Purpose { get; set; } = "";
}

public sealed class MainForm : Form
{
    private readonly AppSettings _settings;
    private readonly ProtectionService _protection;
    private readonly AutomationEngine _engine;
    private readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 500 };

    private List<FishRow> _allRows = new();
    private bool _initializing = true;
    private readonly ToolTip _tips = new();

    private Label _lblTitle = null!;
    private Button _btnStart = null!, _btnStop = null!, _btnRunNow = null!, _btnFetch = null!, _btnAbout = null!;
    private LinkLabel _lnkProfile = null!;
    private Label _lblStatus = null!, _lblPhase = null!, _lblConnection = null!, _lblCycle = null!, _lblNextRun = null!;
    private Label _lblHearts = null!, _lblCounts = null!, _lblProtected = null!, _lblPrice = null!, _lblLastCycle = null!, _lblDryRun = null!, _lblTasks = null!;
    private StatusStrip _statusStrip = null!;
    private ToolStripStatusLabel _stripStatus = null!, _stripNext = null!, _stripPrice = null!;

    private TextBox _txtSearch = null!;
    private ComboBox _cmbFilter = null!;
    private Label _lblInventorySummary = null!;
    private DataGridView _gridAll = null!, _gridRestricted = null!, _gridPrices = null!, _gridSeasonal = null!;
    private TextBox _txtRecipes = null!;
    private Button _btnUnrestrict = null!, _btnRefreshRestrictions = null!;
    private Label _lblRestrictionOverrides = null!;

    private Button _btnFetchMarket = null!;
    private Label _lblMarketStatus = null!, _lblMarketSummary = null!;

    private TextBox _txtLog = null!;
    private NumericUpDown _numHistoryHours = null!;
    private Button _btnHistory = null!, _btnAllHistory = null!;
    private ComboBox _cmbLanguage = null!, _cmbCycleTasks = null!;
    private NumericUpDown _numRecoveryGrace = null!, _numMaxRestarts = null!;
    private Panel _notifyPanel = null!;
    private Label _lblNotify = null!;
    private bool _switchingLanguage;

    private TextBox _txtWorkerPath = null!, _txtGameExePath = null!, _txtAppId = null!;
    private NumericUpDown _numWorkerPort = null!, _numMinDelay = null!, _numMaxDelay = null!, _numPriceLock = null!;
    private NumericUpDown _numConnectAttempts = null!, _numConnectDelay = null!, _numActionAttempts = null!, _numActionDelay = null!;
    private NumericUpDown _numActionInterval = null!, _numMaxBreeds = null!, _numMaxMerges = null!;
    private CheckBox _chkLaunchSteam = null!, _chkCloseAfter = null!, _chkFetchOnStart = null!, _chkDryRun = null!;
    private CheckBox _chkProtectLegendary = null!, _chkProtectMythic = null!, _chkProtectFiveStar = null!, _chkProtectSeasonal = null!, _chkProtectPrice = null!;
    private CheckBox _chkProtectS1 = null!, _chkProtectS2 = null!, _chkProtectS3 = null!;
    private bool _syncingFactorChecks;
    private bool _priceDisableConfirmed;
    private Label _lblSettingsSave = null!;
    private Label _lblFiles = null!;

    public MainForm()
    {
        _settings = SettingsStore.Load();
        L.SetLanguage(_settings.Language);
        _protection = new ProtectionService(_settings);
        _engine = new AutomationEngine(_settings, _protection);

        Text = "PCFish Auto Farmer";
        Icon = AppIcon.Get();
        MinimumSize = new Size(1080, 680);
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 740);
        Size = new Size(
            Math.Min(1320, Math.Max(1080, work.Width - 30)),
            Math.Min(860, Math.Max(680, work.Height - 20)));
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);
        BackColor = Color.FromArgb(245, 247, 251);

        BuildUi();
        WireEvents();
        ApplyLanguageLayout();
        Logger.Write("=== PCFish Auto Farmer GUI started ===");
        Logger.Write($"SETTINGS: file={AppPaths.SettingsFile} | worker={AppPaths.ResolveWorkerPath(_settings.WorkerPath)} | game={AppPaths.ResolveGameExePath(_settings.GameExePath)}");
        Logger.Write($"SETTINGS: interval={_settings.MinDelayMinutes}-{_settings.MaxDelayMinutes}min | delay range random | currency=USD | priceLock=${_settings.PriceLockUsd:0.00} | dryRun={_settings.DryRun}");
        Logger.Write($"RESTRICTION FACTORS: {_settings.DescribeRestrictionFactors()} | priceProtection={(_settings.ProtectPriceLocked ? "ON" : "OFF")}");

        LoadSeasonalView();
        RefreshMarketGrid();
        RefreshAllData();
        UpdateDashboard();

        Shown += async (_, _) =>
        {
            _initializing = false;
            try { await _engine.InitializeAndMaybeStartAsync(); }
            catch (Exception ex) { Logger.Write("INIT ERROR (UI): " + ex.Message); }
            UpdateDashboard();
        };
        FormClosing += (_, _) =>
        {
            try { _engine.Dispose(); } catch { }
        };
    }

    private void BuildUi()
    {

        var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Color.FromArgb(24, 38, 62), Padding = new Padding(12, 10, 12, 10) };
        _lblTitle = new Label
        {
            Text = "PCFish Auto Farmer",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(14, 16)
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 0),
            BackColor = Color.Transparent
        };
        _btnStart = MakeHeaderButton("Start Auto", Color.FromArgb(46, 160, 67));
        _btnStop = MakeHeaderButton("Stop", Color.FromArgb(190, 60, 60));
        _btnRunNow = MakeHeaderButton("Skip Wait && Run", Color.FromArgb(49, 110, 190));
        _btnFetch = MakeHeaderButton("Fetch Steam Prices", Color.FromArgb(120, 88, 180));
        _btnAbout = MakeHeaderButton("About", Color.FromArgb(70, 86, 106));
        buttons.Controls.AddRange(new Control[] { _btnStart, _btnStop, _btnRunNow, _btnFetch, _btnAbout });
        _tips.SetToolTip(_btnRunNow, "Ignore the current interval wait: start the next cycle right now, then wait a fresh random interval afterwards.");
        _tips.SetToolTip(_btnStart, "Start the auto scheduler. If it is already running and waiting, resets the interval to zero and starts a cycle immediately.");
        _tips.SetToolTip(_btnStop, "Stop the auto scheduler after cancelling any active wait.");
        _tips.SetToolTip(_btnFetch, "Fetch fresh USD prices for the whole PC FISH market and refresh price locks.");
        _tips.SetToolTip(_btnAbout, "About PCFish Auto Farmer and the developer's GitHub profile.");
        header.Controls.Add(buttons);
        header.Controls.Add(_lblTitle);

        _statusStrip = new StatusStrip { BackColor = Color.FromArgb(232, 238, 247) };
        _stripStatus = new ToolStripStatusLabel("Status: starting...") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        _stripNext = new ToolStripStatusLabel("Next run: —");
        _stripPrice = new ToolStripStatusLabel("Prices: —");
        _statusStrip.Items.AddRange(new ToolStripItem[] { _stripStatus, _stripNext, _stripPrice });

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
        tabs.TabPages.Add(BuildDashboardTab());
        tabs.TabPages.Add(BuildInventoryTab());
        tabs.TabPages.Add(BuildRestrictedTab());
        tabs.TabPages.Add(BuildSeasonalTab());
        tabs.TabPages.Add(BuildMarketTab());
        tabs.TabPages.Add(BuildLogsTab());
        tabs.TabPages.Add(BuildSettingsTab());

        _notifyPanel = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Color.FromArgb(255, 243, 224), Visible = false, Padding = new Padding(12, 6, 12, 6) };
        _lblNotify = new Label { Dock = DockStyle.Fill, ForeColor = Color.FromArgb(120, 60, 0), Font = new Font("Segoe UI", 9.3f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        var btnDismissNotify = new Button { Text = "Dismiss", Dock = DockStyle.Right, Width = 84, FlatStyle = FlatStyle.Flat, BackColor = Color.Transparent, ForeColor = Color.FromArgb(70, 60, 50), Cursor = Cursors.Hand };
        btnDismissNotify.Click += (_, _) => { _notifyPanel.Visible = false; };
        _notifyPanel.Controls.Add(_lblNotify);
        _notifyPanel.Controls.Add(btnDismissNotify);

        Controls.Add(tabs);
        Controls.Add(_notifyPanel);
        Controls.Add(header);
        Controls.Add(_statusStrip);
    }

    private void ApplyLanguageLayout()
    {
        if (L.IsFa)
        {
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
        }
        else
        {
            RightToLeft = RightToLeft.No;
            RightToLeftLayout = false;
        }
        L.LocalizeTree(this);
        if (_txtLog != null) _txtLog.RightToLeft = RightToLeft.No;
        if (_txtRecipes != null) _txtRecipes.RightToLeft = RightToLeft.No;
        if (_txtWorkerPath != null) _txtWorkerPath.RightToLeft = RightToLeft.No;
        if (_txtGameExePath != null) _txtGameExePath.RightToLeft = RightToLeft.No;
        if (_txtAppId != null) _txtAppId.RightToLeft = RightToLeft.No;
        if (_lblFiles != null) _lblFiles.RightToLeft = RightToLeft.No;
    }

    private string ReadLogTailForView(int maxLines = 400)
    {
        try
        {
            if (!File.Exists(AppPaths.LogFile)) return "";
            using var fs = new FileStream(AppPaths.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            var all = new List<string>();
            string? line;
            while ((line = sr.ReadLine()) != null) all.Add(line);
            if (all.Count > maxLines) all = all.Skip(all.Count - maxLines).ToList();
            return string.Join(Environment.NewLine, all) + Environment.NewLine;
        }
        catch { return ""; }
    }

    private void RebuildUiForLanguage()
    {
        if (_switchingLanguage) return;
        _switchingLanguage = true;
        try
        {
            L.SetLanguage(_settings.Language);
            UnwireEvents();
            SuspendLayout();
            var old = Controls.Cast<Control>().ToList();
            Controls.Clear();
            foreach (var c in old) { try { c.Dispose(); } catch { } }
            BuildUi();
            WireEvents();
            ApplyLanguageLayout();
            if (_txtLog != null) _txtLog.Text = ReadLogTailForView();
            LoadSeasonalView();
            RefreshMarketGrid();
            RefreshAllData();
            UpdateDashboard();
            ResumeLayout(true);
        }
        catch (Exception ex)
        {
            Logger.Write("LANGUAGE: rebuild error: " + ex.Message);
        }
        finally { _switchingLanguage = false; }
    }

    private void ShowNotification(string title, string message, bool error)
    {
        if (IsDisposed || _notifyPanel == null || _notifyPanel.IsDisposed) return;
        string text = string.IsNullOrWhiteSpace(title) ? message : $"{title}: {message}";
        _lblNotify.Text = text;
        _notifyPanel.BackColor = error ? Color.FromArgb(253, 232, 232) : Color.FromArgb(226, 245, 233);
        _lblNotify.ForeColor = error ? Color.FromArgb(140, 30, 30) : Color.FromArgb(25, 100, 55);
        _notifyPanel.Visible = true;
        _notifyPanel.BringToFront();
    }

    private void OnEngineNotification(string title, string message, bool error)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                ShowNotification(title, message, error);
                try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
                if (error) { try { Activate(); } catch { } }
            }));
        }
        catch { }
    }

    private static Button MakeHeaderButton(string text, Color back)
    {
        return new Button
        {
            Text = text,
            AutoSize = true,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = back,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Margin = new Padding(6, 0, 0, 0),
            Padding = new Padding(8, 0, 8, 0),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
    }

    private TabPage BuildDashboardTab()
    {
        var page = new TabPage("Dashboard") { BackColor = Color.FromArgb(245, 247, 251), Padding = new Padding(14) };
        var card = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(20) };
        var title = new Label { Text = "Automation Status", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Color.FromArgb(24, 38, 62), AutoSize = true, Location = new Point(20, 16) };
        card.Controls.Add(title);

        _lnkProfile = new LinkLabel
        {
            Text = "GitHub: @Sinamzz",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            LinkColor = Color.FromArgb(46, 110, 170),
            ActiveLinkColor = Color.FromArgb(120, 60, 170),
            VisitedLinkColor = Color.FromArgb(46, 110, 170),
            LinkBehavior = LinkBehavior.HoverUnderline,
            Cursor = Cursors.Hand,
            Location = new Point(900, 20)
        };
        _lnkProfile.LinkClicked += (_, _) => OpenExternalUrl(AppInfo.ProfileUrl);
        _tips.SetToolTip(_lnkProfile, "Open the developer's GitHub profile: " + AppInfo.ProfileUrl);
        card.Controls.Add(_lnkProfile);

        int y = 60;
        Label AddRow(string caption, out Label valueLabel)
        {
            var cap = new Label { Text = caption, ForeColor = Color.FromArgb(100, 112, 130), AutoSize = true, Location = new Point(22, y), Font = new Font("Segoe UI", 10f) };
            valueLabel = new Label { Text = "—", ForeColor = Color.FromArgb(24, 38, 62), AutoSize = true, Location = new Point(230, y), Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            card.Controls.Add(cap);
            card.Controls.Add(valueLabel);
            y += 30;
            return cap;
        }

        AddRow("Scheduler / Status:", out _lblStatus);
        AddRow("Current phase:", out _lblPhase);
        AddRow("Connection:", out _lblConnection);
        AddRow("Cycle:", out _lblCycle);
        AddRow("Next run:", out _lblNextRun);
        AddRow("Hearts (breed charge):", out _lblHearts);
        AddRow("Inventory summary:", out _lblCounts);
        AddRow("Restricted inventory:", out _lblProtected);
        AddRow("Steam prices:", out _lblPrice);
        AddRow("Last completed cycle:", out _lblLastCycle);
        AddRow("Cycle tasks:", out _lblTasks);
        AddRow("Safety mode:", out _lblDryRun);

        var info = new Label
        {
            AutoSize = false,
            Bounds = new Rectangle(22, y + 14, 1060, 136),
            ForeColor = Color.FromArgb(80, 94, 114),
            Text = "Rules:\r\n" +
                   "• Breed only same-tier + same-star pairs, highest tier and stars first; continues until hearts run out.\r\n" +
                   "• Merge only groups of 10 same-tier + same-star fish where every fish has BreedCount = 0.\r\n" +
                   "• Restricted fish (factors enabled in Settings: Legendary, Mythic, 5★, seasonal, recipe seasons, price lock) are never touched; disabling price lock needs confirmation.\r\n" +
                   "• Every action and offspring is logged in English (text log + JSONL history)."
        };
        info.Font = new Font("Segoe UI", 9f);
        card.Controls.Add(info);
        card.Resize += (_, _) =>
        {
            if (_lnkProfile == null || _lnkProfile.IsDisposed) return;
            _lnkProfile.Location = new Point(Math.Max(20, card.ClientSize.Width - 20 - _lnkProfile.Width), 20);
        };
        page.Controls.Add(card);
        return page;
    }

    private TabPage BuildInventoryTab()
    {
        var page = new TabPage("Inventory") { BackColor = Color.FromArgb(245, 247, 251), Padding = new Padding(10) };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, WrapContents = false, BackColor = Color.White, Padding = new Padding(8, 6, 8, 4) };
        top.Controls.Add(new Label { Text = "Search:", AutoSize = true, Margin = new Padding(4, 7, 4, 0) });
        _txtSearch = new TextBox { Width = 230, Margin = new Padding(0, 3, 12, 0), PlaceholderText = "name / type / id / tier" };
        _cmbFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210, Margin = new Padding(0, 3, 12, 0) };
        _cmbFilter.Items.AddRange(new object[]
        {
            "All fish", "Eligible for Breed", "Eligible for Merge", "Restricted (do not touch)", "Has BreedCount > 0", "Exhausted (BreedCount = 0)", "Cooldown / unavailable"
        });
        _cmbFilter.SelectedIndex = 0;
        _lblInventorySummary = new Label { AutoSize = true, Margin = new Padding(8, 7, 0, 0), ForeColor = Color.FromArgb(80, 94, 114) };
        top.Controls.AddRange(new Control[] { _txtSearch, _cmbFilter, _lblInventorySummary });

        _gridAll = CreateGrid();
        AddColumns(_gridAll, new[]
        {
            ("ShortId", "ID", 90), ("Type", "Type", 80), ("Name", "Species", 175), ("Tier", "Tier", 90),
            ("Stars", "Stars", 80), ("Breed", "Breed (bc/bm)", 95), ("Status", "Status", 150),
            ("MarketUsd", "Market (USD)", 95), ("Protection", "Protection / Reason", 300), ("Cooldown", "Cooldown (nx)", 140)
        });
        _gridAll.CellFormatting += GridAll_CellFormatting;
        _gridAll.SelectionChanged += (_, _) => UpdateInventoryDetail();
        var detail = new Label { Dock = DockStyle.Bottom, Height = 26, Text = "Select a fish to see full details.", ForeColor = Color.FromArgb(70, 84, 104), BackColor = Color.White, Padding = new Padding(8, 4, 0, 0) };
        detail.Name = "lblInventoryDetail";

        var container = new Panel { Dock = DockStyle.Fill };
        container.Controls.Add(_gridAll);
        container.Controls.Add(detail);
        page.Controls.Add(container);
        page.Controls.Add(top);
        return page;
    }

    private TabPage BuildRestrictedTab()
    {
        var page = new TabPage("Restricted Inventory") { BackColor = Color.FromArgb(245, 247, 251), Padding = new Padding(10) };
        var note = new Label
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = Color.FromArgb(255, 243, 224),
            ForeColor = Color.FromArgb(130, 74, 0),
            Padding = new Padding(10, 6, 10, 0),
            Text = "AUTOMATION NEVER TOUCHES RESTRICTED FISH.\r\nProtected by the restriction factors enabled in Settings (defaults: Legendary, Mythic, 5★, seasonal fish, Season 3 recipe fish, price-locked fish above $1.00).\r\nSelect a fish and click 'Un-restrict Selected' to allow that single fish, or 'Refresh Rules' to re-apply every rule and re-restrict everything."
        };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, WrapContents = false, BackColor = Color.White, Padding = new Padding(8, 5, 8, 4) };
        _btnUnrestrict = new Button
        {
            Text = "Un-restrict Selected",
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(46, 110, 170),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            Margin = new Padding(0, 0, 8, 0)
        };
        _btnUnrestrict.FlatAppearance.BorderSize = 0;
        _btnRefreshRestrictions = new Button
        {
            Text = "Refresh Rules",
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(190, 60, 60),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            Margin = new Padding(0, 0, 8, 0)
        };
        _btnRefreshRestrictions.FlatAppearance.BorderSize = 0;
        _lblRestrictionOverrides = new Label { AutoSize = true, Margin = new Padding(6, 8, 0, 0), ForeColor = Color.FromArgb(80, 94, 114) };
        bar.Controls.AddRange(new Control[] { _btnUnrestrict, _btnRefreshRestrictions, _lblRestrictionOverrides });
        _tips.SetToolTip(_btnUnrestrict, "Manually un-restrict the selected fish: it leaves Restricted Inventory and follows normal Breed/Merge rules (Basic fish can never be automated).");
        _tips.SetToolTip(_btnRefreshRestrictions, "Clear every manual un-restrict override and re-apply all restriction rules from Settings to the whole inventory.");
        _gridRestricted = CreateGrid();
        AddColumns(_gridRestricted, new[]
        {
            ("ShortId", "ID", 90), ("Type", "Type", 80), ("Name", "Species", 175), ("Tier", "Tier", 95),
            ("Stars", "Stars", 80), ("Breed", "Breed (bc/bm)", 95), ("MarketUsd", "Market (USD)", 95), ("Protection", "Restriction Reason(s)", 520)
        });
        _gridRestricted.CellFormatting += (s, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == _gridRestricted.Columns["Protection"]!.Index)
                e.CellStyle!.ForeColor = Color.FromArgb(170, 40, 40);
        };
        page.Controls.Add(_gridRestricted);
        page.Controls.Add(bar);
        page.Controls.Add(note);
        return page;
    }

    private TabPage BuildSeasonalTab()
    {
        var page = new TabPage("Seasonal Watchlist") { BackColor = Color.FromArgb(245, 247, 251), Padding = new Padding(10) };
        var note = new Label
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = Color.FromArgb(232, 242, 255),
            ForeColor = Color.FromArgb(25, 65, 130),
            Padding = new Padding(10, 6, 10, 0),
            Text = "Seasonal fish and recipe ingredients/targets from the game data (Seasons 1, 2, and 3).\r\nSeasonal fish protection and per-season recipe fish protection can be toggled in Settings (defaults: Seasonal on, Season 3 recipe on)."
        };
        _gridSeasonal = CreateGrid();
        AddColumns(_gridSeasonal, new[]
        {
            ("Code", "Code", 85), ("Name", "Name", 180), ("Tier", "Tier", 100), ("Season", "Season", 65),
            ("Role", "Role", 170), ("Purpose", "Protected Because", 460)
        });
        _txtRecipes = new TextBox
        {
            Dock = DockStyle.Bottom,
            Height = 160,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9f),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        _gridSeasonal.Dock = DockStyle.Fill;
        var splitHost = new Panel { Dock = DockStyle.Fill };
        splitHost.Controls.Add(_gridSeasonal);
        splitHost.Controls.Add(_txtRecipes);
        page.Controls.Add(splitHost);
        page.Controls.Add(note);
        return page;
    }

    private TabPage BuildMarketTab()
    {
        var page = new TabPage("Steam Market Prices") { BackColor = Color.FromArgb(245, 247, 251), Padding = new Padding(10) };
        var top = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = Color.White, Padding = new Padding(10) };
        _btnFetchMarket = new Button
        {
            Text = "Fetch Steam Prices (USD)",
            Location = new Point(12, 12),
            Size = new Size(185, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(120, 88, 180),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        _lblMarketStatus = new Label { AutoSize = true, Location = new Point(212, 14), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.FromArgb(24, 38, 62) };
        _lblMarketSummary = new Label { AutoSize = false, Bounds = new Rectangle(212, 40, 980, 44), ForeColor = Color.FromArgb(80, 94, 114) };
        top.Controls.AddRange(new Control[] { _btnFetchMarket, _lblMarketStatus, _lblMarketSummary });
        _gridPrices = CreateGrid();
        AddColumns(_gridPrices, new[]
        {
            ("Type", "Type", 80), ("Name", "Species", 190), ("Stars", "Stars", 85), ("PriceUsd", "Lowest Price (USD)", 130),
            ("Locked", "Price Locked?", 110), ("PriceText", "Steam Price Text", 130), ("HashName", "Market Hash Name", 400)
        });
        _gridPrices.CellFormatting += (s, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == _gridPrices.Columns["Locked"]!.Index &&
                _gridPrices.Rows[e.RowIndex].DataBoundItem is PriceRow pr &&
                !string.IsNullOrEmpty(pr.Locked) && pr.Locked != L.T("no"))
            {
                e.CellStyle!.ForeColor = Color.FromArgb(175, 35, 35);
                e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
        };
        page.Controls.Add(_gridPrices);
        page.Controls.Add(top);
        return page;
    }

    private TabPage BuildLogsTab()
    {
        var page = new TabPage("Logs (English)") { BackColor = Color.FromArgb(245, 247, 251), Padding = new Padding(10) };
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, WrapContents = false, BackColor = Color.White, Padding = new Padding(6, 4, 6, 4) };
        _numHistoryHours = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 8760,
            Value = Math.Clamp(_settings.HistoryHours, 1, 8760),
            Width = 62,
            Margin = new Padding(2, 5, 2, 0)
        };
        _btnHistory = new Button
        {
            Text = L.F("Last {0}h History", (int)_numHistoryHours.Value),
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(46, 110, 170),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            Margin = new Padding(3, 0, 2, 0)
        };
        _btnHistory.FlatAppearance.BorderSize = 0;
        var lblHistoryHours = new Label { Text = "hours", AutoSize = true, Margin = new Padding(2, 8, 6, 0), ForeColor = Color.FromArgb(70, 86, 106) };
        _btnAllHistory = new Button
        {
            Text = "All History",
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(232, 238, 247),
            ForeColor = Color.FromArgb(24, 38, 62),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0)
        };
        _numHistoryHours.ValueChanged += (_, _) => _btnHistory.Text = L.F("Last {0}h History", (int)_numHistoryHours.Value);
        _btnHistory.Click += (_, _) => OpenHistoryWindow((int)_numHistoryHours.Value);
        _btnAllHistory.Click += (_, _) => OpenHistoryWindow(null);
        _tips.SetToolTip(_btnHistory, "Open the breed and merge history for the number of past hours set in the box.");
        _tips.SetToolTip(_numHistoryHours, "How many past hours to show in the history window (default: 24).");
        _tips.SetToolTip(_btnAllHistory, "Open every breed and merge ever recorded (all history).");
        var btnOpenFolder = new Button { Text = "Open Log Folder", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(232, 238, 247) };
        var btnOpenLog = new Button { Text = "Open Log File", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(232, 238, 247) };
        var btnClear = new Button { Text = "Clear View", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(232, 238, 247) };
        var lblLogPath = new Label { Text = "  " + AppPaths.LogFile, AutoSize = true, Margin = new Padding(10, 8, 0, 0), ForeColor = Color.FromArgb(90, 104, 124) };
        btnOpenFolder.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("explorer.exe", AppContext.BaseDirectory) { UseShellExecute = true }); } catch { } };
        btnOpenLog.Click += (_, _) => { try { if (File.Exists(AppPaths.LogFile)) Process.Start(new ProcessStartInfo("notepad.exe", AppPaths.LogFile) { UseShellExecute = true }); } catch { } };
        btnClear.Click += (_, _) => _txtLog.Clear();
        top.Controls.AddRange(new Control[] { _btnHistory, _numHistoryHours, lblHistoryHours, _btnAllHistory, btnOpenFolder, btnOpenLog, btnClear, lblLogPath });
        _txtLog = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = new Font("Consolas", 9f),
            BackColor = Color.FromArgb(20, 26, 36),
            ForeColor = Color.FromArgb(225, 232, 242)
        };
        page.Controls.Add(_txtLog);
        page.Controls.Add(top);
        return page;
    }

    private TabPage BuildSettingsTab()
    {
        var page = new TabPage("Settings") { BackColor = Color.FromArgb(245, 247, 251), Padding = new Padding(10), AutoScroll = true };
        var panel = new Panel { Dock = DockStyle.Top, Height = 980, BackColor = Color.White, Padding = new Padding(16) };
        int y = 14;

        Label AddLabel(string text, int x, int yy, int w = 190) => new() { Text = text, Location = new Point(x, yy), Size = new Size(w, 24), ForeColor = Color.FromArgb(65, 80, 100) };
        TextBox AddTextBox(string value, int x, int yy, int w)
        {
            var t = new TextBox { Text = value, Location = new Point(x, yy), Width = w };
            panel.Controls.Add(t);
            return t;
        }
        NumericUpDown AddNum(decimal value, decimal min, decimal max, int x, int yy, int w, int decimals = 0)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Location = new Point(x, yy), Width = w, DecimalPlaces = decimals, Increment = decimals > 0 ? 0.25m : 1m };
            panel.Controls.Add(n);
            return n;
        }
        void AddRow(string caption, Control control, int x = 16, int captionWidth = 200)
        {
            var lbl = AddLabel(caption, x, y + 3, captionWidth);
            panel.Controls.Add(lbl);
            control.Location = new Point(x + captionWidth + 6, y);
            if (!panel.Controls.Contains(control)) panel.Controls.Add(control);
            y += 34;
        }

        var section1 = new Label { Text = "Connection & Game Launch", UseMnemonic = false, Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Color.FromArgb(24, 38, 62), Location = new Point(16, y), AutoSize = true };
        panel.Controls.Add(section1); y += 28;

        _cmbLanguage = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
        _cmbLanguage.Items.AddRange(new object[] { "English", "فارسی" });
        _cmbLanguage.SelectedIndex = string.Equals(_settings.Language, "fa", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        AddRow("Language / زبان:", _cmbLanguage, 16, 200);
        _tips.SetToolTip(_cmbLanguage, "Switch the interface language (English / فارسی) and click Save Settings. Persian uses a right-to-left layout. Logs stay English.");
        y += 6;

        _txtWorkerPath = new TextBox { Text = _settings.WorkerPath, Width = 520 };
        var btnBrowseWorker = new Button { Text = "Browse...", Width = 80, Height = 25, Location = new Point(740, y) };
        btnBrowseWorker.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Executable (*.exe)|*.exe|All files (*.*)|*.*" };
            if (d.ShowDialog(this) == DialogResult.OK) _txtWorkerPath.Text = d.FileName;
        };
        panel.Controls.Add(btnBrowseWorker);
        AddRow("PCFishFrida.exe path:", _txtWorkerPath, 16, 200);

        _txtGameExePath = new TextBox { Text = _settings.GameExePath, Width = 520 };
        var btnBrowseGame = new Button { Text = "Browse...", Width = 80, Height = 25, Location = new Point(740, y) };
        btnBrowseGame.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "PCFish.exe|PCFish.exe|Executable (*.exe)|*.exe|All files (*.*)|*.*" };
            if (d.ShowDialog(this) == DialogResult.OK) _txtGameExePath.Text = d.FileName;
        };
        panel.Controls.Add(btnBrowseGame);
        AddRow("PCFish.exe path (optional):", _txtGameExePath, 16, 200);

        _numWorkerPort = AddNum(_settings.WorkerPort, 1024, 65535, 222, y, 100);
        panel.Controls.Add(AddLabel("Frida worker TCP port:", 16, y + 3, 200)); y += 34;

        _txtAppId = AddTextBox(_settings.SteamAppId, 222, y, 120);
        panel.Controls.Add(AddLabel("Steam App ID:", 16, y + 3, 200)); y += 34;

        _chkLaunchSteam = new CheckBox { Text = "Launch PC Fish through Steam if not running (waits for 60s Frida grace)", Checked = _settings.LaunchGameViaSteam, AutoSize = true, Location = new Point(16, y) };
        panel.Controls.Add(_chkLaunchSteam); y += 28;
        _chkCloseAfter = new CheckBox { Text = "Close PC Fish after each cycle", Checked = _settings.CloseGameAfterCycle, AutoSize = true, Location = new Point(16, y) };
        panel.Controls.Add(_chkCloseAfter); y += 28;
        _chkFetchOnStart = new CheckBox { Text = "Fetch Steam prices on startup (one session) and refresh price locks", Checked = _settings.PriceFetchOnStartup, AutoSize = true, Location = new Point(16, y) };
        panel.Controls.Add(_chkFetchOnStart); y += 30;

        var sectionFactors = new Label { Text = "Restriction Factors — choose what becomes Restricted (never touched)", Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Color.FromArgb(24, 38, 62), Location = new Point(16, y), AutoSize = true };
        panel.Controls.Add(sectionFactors); y += 28;

        _chkProtectLegendary = new CheckBox { Text = "Legendary (Tier 4)", Checked = _settings.ProtectLegendary, AutoSize = true, Location = new Point(16, y) };
        _chkProtectMythic = new CheckBox { Text = "Mythic (Tier 5)", Checked = _settings.ProtectMythic, AutoSize = true, Location = new Point(226, y) };
        _chkProtectFiveStar = new CheckBox { Text = "5★ fish (grade 5)", Checked = _settings.ProtectFiveStar, AutoSize = true, Location = new Point(436, y) };
        _chkProtectSeasonal = new CheckBox { Text = "Seasonal fish (Season > 0)", Checked = _settings.ProtectSeasonalFish, AutoSize = true, Location = new Point(646, y) };
        panel.Controls.AddRange(new Control[] { _chkProtectLegendary, _chkProtectMythic, _chkProtectFiveStar, _chkProtectSeasonal }); y += 28;

        _chkProtectS1 = new CheckBox { Text = "S1 recipe fish", Checked = _settings.ProtectSeason1Recipes, AutoSize = true, Location = new Point(16, y) };
        _chkProtectS2 = new CheckBox { Text = "S2 recipe fish", Checked = _settings.ProtectSeason2Recipes, AutoSize = true, Location = new Point(226, y) };
        _chkProtectS3 = new CheckBox { Text = "S3 (current) recipe fish", Checked = _settings.ProtectSeason3Recipes, AutoSize = true, Location = new Point(436, y) };
        panel.Controls.AddRange(new Control[] { _chkProtectS1, _chkProtectS2, _chkProtectS3 }); y += 28;

        _chkProtectPrice = new CheckBox { Text = "Price-locked fish (lowest market price above the USD threshold) — turning this OFF asks for confirmation", Checked = _settings.ProtectPriceLocked, AutoSize = true, ForeColor = Color.FromArgb(150, 70, 0), Location = new Point(16, y) };
        panel.Controls.Add(_chkProtectPrice); y += 30;

        _tips.SetToolTip(_chkProtectLegendary, "When ON, Legendary fish are Restricted and never bred, merged or exported.");
        _tips.SetToolTip(_chkProtectMythic, "When ON, Mythic fish are Restricted and never bred, merged or exported.");
        _tips.SetToolTip(_chkProtectFiveStar, "When ON, every 5★ fish is Restricted regardless of tier.");
        _tips.SetToolTip(_chkProtectSeasonal, "When ON, seasonal fish (Season > 0) are Restricted.");
        _tips.SetToolTip(_chkProtectS1, "When ON, fish used in Season 1 recipes are Restricted.");
        _tips.SetToolTip(_chkProtectS2, "When ON, fish used in Season 2 recipes are Restricted.");
        _tips.SetToolTip(_chkProtectS3, "When ON, fish used in Season 3 (current season) recipes are Restricted.");
        _tips.SetToolTip(_chkProtectPrice, "When ON, fish whose lowest market price is above the threshold are Restricted. Un-restricting $1+ fish requires confirmation and keeps the default threshold at $1.00.");

        _chkDryRun = new CheckBox { Text = "Dry-Run (build a plan, show the Dry-Run Plan Review window each cycle, never send BREED/MERGE)", Checked = _settings.DryRun, AutoSize = true, ForeColor = Color.FromArgb(150, 70, 0), Location = new Point(16, y) };
        panel.Controls.Add(_chkDryRun);
        _tips.SetToolTip(_chkDryRun, "When enabled, each cycle shows a review window with the planned breeds and merges. Approving or rejecting only continues to the next cycle; no game commands are sent.");
        y += 38;

        var section2 = new Label { Text = "Scheduling & Safety", UseMnemonic = false, Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Color.FromArgb(24, 38, 62), Location = new Point(16, y), AutoSize = true };
        panel.Controls.Add(section2); y += 28;

        _cmbCycleTasks = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        _cmbCycleTasks.Items.AddRange(new object[] { "Breed + Merge (both)", "Breed only", "Merge only" });
        _cmbCycleTasks.SelectedIndex = (_settings.EnableBreed, _settings.EnableMerge) switch
        {
            (true, true) => 0,
            (true, false) => 1,
            (false, true) => 2,
            _ => 0
        };
        AddRow("Tasks to run each cycle:", _cmbCycleTasks, 16, 200);
        _tips.SetToolTip(_cmbCycleTasks, "Choose which phases run in every cycle: Breed only, Merge only, or both. Disabled phases are skipped completely (and left out of Dry-Run plans).");

        _numMinDelay = AddNum(_settings.MinDelayMinutes, 1, 1440, 222, y, 90);
        _numMaxDelay = AddNum(_settings.MaxDelayMinutes, 1, 1440, 330, y, 90);
        panel.Controls.Add(AddLabel("Random delay (minutes):  min", 16, y + 3, 200)); panel.Controls.Add(AddLabel("max", 312, y + 3, 40)); y += 34;

        _numPriceLock = AddNum(_settings.PriceLockUsd, 0, 100000, 222, y, 100, 2);
        panel.Controls.Add(AddLabel("Price lock threshold (USD):", 16, y + 3, 200)); y += 34;

        _numConnectAttempts = AddNum(_settings.RetryConnectAttempts, 1, 20, 222, y, 80);
        _numConnectDelay = AddNum(_settings.RetryConnectDelaySeconds, 1, 600, 400, y, 80);
        panel.Controls.Add(AddLabel("Connect retries / delay (s):", 16, y + 3, 200)); panel.Controls.Add(AddLabel("delay", 312, y + 3, 60)); y += 34;

        _numActionAttempts = AddNum(_settings.RetryActionAttempts, 0, 10, 222, y, 80);
        _numActionDelay = AddNum(_settings.RetryActionDelaySeconds, 1, 600, 400, y, 80);
        panel.Controls.Add(AddLabel("Action retries / delay (s):", 16, y + 3, 200)); panel.Controls.Add(AddLabel("delay", 312, y + 3, 60)); y += 34;

        _numActionInterval = AddNum(_settings.ActionIntervalSeconds, 0, 600, 222, y, 90);
        panel.Controls.Add(AddLabel("Min seconds between actions:", 16, y + 3, 200)); y += 34;

        _numRecoveryGrace = AddNum(_settings.ConnectionRecoveryGraceSeconds, 30, 3600, 222, y, 80);
        _numMaxRestarts = AddNum(_settings.MaxGameRestarts, 1, 20, 400, y, 80);
        panel.Controls.Add(AddLabel("Reconnect grace before game restart (s):", 16, y + 3, 200)); panel.Controls.Add(AddLabel("max restarts", 312, y + 3, 84)); y += 34;

        _numMaxBreeds = AddNum(_settings.MaxBreedsPerCycle, 0, 200, 222, y, 90);
        _numMaxMerges = AddNum(_settings.MaxMergesPerCycle, 0, 200, 400, y, 90);
        panel.Controls.Add(AddLabel("Max breeds / cycle:", 16, y + 3, 200)); panel.Controls.Add(AddLabel("max merges", 320, y + 3, 90)); y += 40;

        var btnSave = new Button
        {
            Text = "Save Settings",
            Location = new Point(16, y),
            Size = new Size(150, 36),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(46, 160, 67),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnSave.Click += (_, _) => SaveSettingsFromUi();
        panel.Controls.Add(btnSave);
        _lblSettingsSave = new Label { AutoSize = true, Location = new Point(180, y + 8), ForeColor = Color.FromArgb(70, 90, 110) };
        panel.Controls.Add(_lblSettingsSave);
        y += 50;

        _lblFiles = new Label
        {
            AutoSize = false,
            Bounds = new Rectangle(16, y, 1100, 110),
            ForeColor = Color.FromArgb(90, 104, 124),
            Text = L.IsFa
                ? $"پوشهٔ فایل‌های داده: {AppContext.BaseDirectory}\r\nSettings: {AppPaths.SettingsFile}\r\nPrice cache: {AppPaths.PriceCacheFile}\r\nSeasonal protected: {AppPaths.SeasonalFile}\r\nLog: {AppPaths.LogFile}\r\nEvents/History: {AppPaths.EventsFile} / {AppPaths.HistoryFile}"
                : $"Data files folder: {AppContext.BaseDirectory}\r\nSettings: {AppPaths.SettingsFile}\r\nPrice cache: {AppPaths.PriceCacheFile}\r\nSeasonal protected: {AppPaths.SeasonalFile}\r\nLog: {AppPaths.LogFile}\r\nEvents/History: {AppPaths.EventsFile} / {AppPaths.HistoryFile}"
        };
        panel.Controls.Add(_lblFiles);
        page.Controls.Add(panel);
        return page;
    }

    private static DataGridView CreateGrid()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeight = 34,
            RowTemplate = { Height = 26 },
            AutoGenerateColumns = false
        };
        g.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(232, 238, 247);
        g.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(24, 38, 62);
        g.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(214, 228, 248);
        g.DefaultCellStyle.SelectionForeColor = Color.FromArgb(15, 25, 40);
        g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 253);
        g.EnableHeadersVisualStyles = false;
        return g;
    }

    private static void AddColumns(DataGridView grid, (string prop, string header, int width)[] cols)
    {
        foreach (var (prop, header, width) in cols)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = prop,
                HeaderText = header,
                Name = prop,
                FillWeight = width,
                MinimumWidth = 60,
                SortMode = DataGridViewColumnSortMode.Automatic
            });
        }
    }

    private void OnEngineDataChanged() => UiThread(RefreshAllData);
    private void OnEngineStatusChanged() => UiThread(UpdateDashboard);
    private void OnEngineAutoRunningChanged(bool _) => UiThread(UpdateDashboard);
    private void OnUiTimerTick(object? sender, EventArgs e) => UpdateDashboard();

    private void UnwireEvents()
    {
        try
        {
            Logger.LineWritten -= OnLogLine;
            _engine.PlanApprovalRequested -= ShowPlanReviewAsync;
            _engine.NotificationRequested -= OnEngineNotification;
            _engine.DataChanged -= OnEngineDataChanged;
            _engine.StatusChanged -= OnEngineStatusChanged;
            _engine.AutoRunningChanged -= OnEngineAutoRunningChanged;
            _uiTimer.Tick -= OnUiTimerTick;
            _uiTimer.Stop();
        }
        catch { }
    }

    private void WireEvents()
    {
        _btnStart.Click += (_, _) =>
        {
            try { SaveSettingsFromUi(silent: true); } catch { }
            _engine.StartAuto();
            UpdateDashboard();
        };
        _btnStop.Click += (_, _) => { _engine.StopAuto(); UpdateDashboard(); };
        _btnRunNow.Click += (_, _) => { _engine.TriggerRunNow(); UpdateDashboard(); };
        _btnFetch.Click += async (_, _) => await RunManualPriceFetchAsync();
        _btnFetchMarket.Click += async (_, _) => await RunManualPriceFetchAsync();

        _txtSearch.TextChanged += (_, _) => ApplyInventoryFilter();
        _cmbFilter.SelectedIndexChanged += (_, _) => ApplyInventoryFilter();
        _chkProtectPrice.CheckedChanged += (_, _) => PriceProtectionCheckChanged();
        _btnAbout.Click += (_, _) =>
        {
            try
            {
                using var dlg = new AboutDialog();
                dlg.ShowDialog(this);
            }
            catch (Exception ex) { Logger.Write("ABOUT: failed to open window: " + ex.Message); }
        };
        _btnUnrestrict.Click += (_, _) => UnrestrictSelectedFish();
        _btnRefreshRestrictions.Click += (_, _) => RefreshRestrictionRules();

        Logger.LineWritten += OnLogLine;
        _engine.PlanApprovalRequested += ShowPlanReviewAsync;
        _engine.NotificationRequested += OnEngineNotification;
        _engine.DataChanged += OnEngineDataChanged;
        _engine.StatusChanged += OnEngineStatusChanged;
        _engine.AutoRunningChanged += OnEngineAutoRunningChanged;

        _uiTimer.Tick += OnUiTimerTick;
        _uiTimer.Start();
    }

    private void OpenHistoryWindow(int? hours)
    {
        try
        {
            if (hours.HasValue)
            {
                _settings.HistoryHours = Math.Clamp(hours.Value, 1, 8760);
                SettingsStore.Save(_settings);
            }
            using var dlg = new HistoryViewerForm(hours);
            dlg.ShowDialog(this);
        }
        catch (Exception ex)
        {
            Logger.Write("HISTORY VIEW: failed to open window: " + ex.Message);
        }
    }

    private Task<bool> ShowPlanReviewAsync(DryRunPlan plan, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (IsDisposed || !IsHandleCreated)
        {
            Logger.Write("DRY-RUN REVIEW: main window is not available -> treating plan as rejected.");
            tcs.TrySetResult(false);
            return tcs.Task;
        }
        void ShowDialogOnUi()
        {
            try
            {
                using var dlg = new PlanReviewDialog(plan, ct);
                var result = dlg.ShowDialog(this);
                tcs.TrySetResult(result == DialogResult.OK);
            }
            catch (Exception ex)
            {
                Logger.Write("DRY-RUN REVIEW: could not show review window: " + ex.Message);
                tcs.TrySetResult(false);
            }
        }
        try
        {
            BeginInvoke(new Action(ShowDialogOnUi));
        }
        catch (Exception ex)
        {
            Logger.Write("DRY-RUN REVIEW: could not open review window: " + ex.Message);
            tcs.TrySetResult(false);
        }
        return tcs.Task;
    }

    private async Task RunManualPriceFetchAsync()
    {
        try
        {
            Logger.Write("UI: manual 'Fetch Steam Prices' clicked.");
            await _engine.FetchPricesManualAsync();
        }
        catch (Exception ex)
        {
            Logger.Write("UI: manual price fetch error: " + ex.Message);
        }
        UiThread(() => { RefreshMarketGrid(); RefreshAllData(); UpdateDashboard(); });
    }

    private static void OpenExternalUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Logger.Write($"LINK: could not open {url}: {ex.Message}"); }
    }

    private void UnrestrictSelectedFish()
    {
        try
        {
            if (_gridRestricted?.CurrentRow?.DataBoundItem is not FishRow row)
            {
                MessageBox.Show(this, L.T("Select a restricted fish in the list first."), L.T("Un-restrict fish"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var fish = _engine.LastFish.FirstOrDefault(f => string.Equals(f.id, row.Id, StringComparison.OrdinalIgnoreCase));
            if (fish == null)
            {
                MessageBox.Show(this, L.T("This fish is no longer in the current inventory snapshot."), L.T("Un-restrict fish"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var info = _protection.Evaluate(fish, includePrice: true);
            string msg = L.IsFa
                ? $"ماهی «{fish.Name}» {fish.TierName} {fish.Grade}★ (id={fish.ShortId}) را از لیست Restricted خارج کنیم؟\r\n\r\nدلیل‌های فعلی: {info.ReasonText}\r\n\r\nاین ماهی دیگر Restricted نیست و طبق قوانین عادی Breed/Merge می‌تواند انتخاب شود (ماهی Basic هیچ‌وقت انتخاب نمی‌شود). با دکمهٔ Refresh Rules می‌توانی همه‌چیز را دوباره بر اساس قوانین Restricted کنی."
                : $"Un-restrict \"{fish.Name}\" {fish.TierName} {fish.Grade}★ (id={fish.ShortId})?\r\n\r\nCurrent reasons: {info.ReasonText}\r\n\r\nThis fish will no longer be Restricted and follows normal Breed/Merge rules (Basic fish are never automated). Use Refresh Rules to re-apply all rules to everything.";
            if (MessageBox.Show(this, msg, L.T("Un-restrict selected fish"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (_protection.AllowFish(fish))
            {
                RefreshAllData();
                UpdateDashboard();
            }
        }
        catch (Exception ex)
        {
            Logger.Write("RESTRICTED: un-restrict selected failed: " + ex.Message);
        }
    }

    private void RefreshRestrictionRules()
    {
        try
        {
            int cleared = _protection.ClearManualOverrides("Refresh Rules button");
            RefreshAllData();
            UpdateDashboard();
            string msg = L.IsFa
                ? (cleared > 0
                    ? $"قوانین Restricted دوباره روی همهٔ ماهی‌ها اعمال شد. {cleared} مورد آزادسازی دستی پاک شد."
                    : "قوانین Restricted دوباره اعمال شد. هیچ آزادسازی دستی فعال نبود.")
                : (cleared > 0
                    ? $"Restriction rules re-applied to every fish. Cleared {cleared} manual un-restrict override(s)."
                    : "Restriction rules re-applied. There were no manual overrides to clear.");
            MessageBox.Show(this, msg, L.T("Refresh Rules"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Logger.Write("RESTRICTED: refresh rules failed: " + ex.Message);
        }
    }

    private void PriceProtectionCheckChanged()
    {
        if (_syncingFactorChecks) return;
        if (!_chkProtectPrice.Checked)
        {
            if (!ConfirmDisablePriceProtection())
            {
                _syncingFactorChecks = true;
                _chkProtectPrice.Checked = true;
                _syncingFactorChecks = false;
                _priceDisableConfirmed = false;
                return;
            }
            _priceDisableConfirmed = true;
            Logger.Write("SETTINGS: user confirmed turning OFF price-lock restriction for fish above the USD threshold (click Save Settings to apply).");
        }
        else
        {
            _priceDisableConfirmed = false;
            Logger.Write("SETTINGS: price-lock restriction re-enabled in the form (click Save Settings to apply).");
        }
    }

    private bool ConfirmDisablePriceProtection()
    {
        int above = _protection.Cache?.Items?.Count(q => q.PriceUsd > _settings.PriceLockUsd) ?? 0;
        string threshold = _settings.PriceLockUsd.ToString("0.00");
        string msg;
        string title;
        if (L.IsFa)
        {
            title = "تأیید غیر Restrict کردن ماهی‌های Price-locked بالای $1";
            msg = $"در حال خاموش کردن محافظت قیمتی (Price lock) برای ماهی‌های بالای ${threshold} هستی.\r\n\r\n" +
                  (above > 0 ? $"الان {above} آیتم بازار بالای ${threshold} هستند و دیگر به‌خاطر قیمت Restricted نمی‌مانند.\r\n\r\n" : "") +
                  "این ماهی‌ها ممکن است به‌صورت خودکار Breed یا Merge شوند مگر اینکه عامل فعال دیگری (Legendary، Mythic، 5★، فصلی، فصل‌های رسپی) محافظتشان کند.\r\n\r\n" +
                  "محافظت قیمت را روشن نگه دار مگر اینکه واقعاً بخواهی ماهی‌های $1+ را آزاد کنی.\r\n\r\nخاموش شود؟";
        }
        else
        {
            title = "Confirm un-restricting $1+ price-locked fish";
            msg = $"You are about to turn OFF price-lock protection for fish priced above ${threshold}.\r\n\r\n" +
                  (above > 0 ? $"Right now {above} market item(s) are above ${threshold} and would stop being restricted because of price.\r\n\r\n" : "") +
                  "Those fish can then be bred or merged automatically unless another enabled factor protects them (Legendary, Mythic, 5★, seasonal fish, recipe seasons).\r\n\r\n" +
                  "Keep price protection ON unless you really mean to un-restrict $1+ fish.\r\n\r\nContinue and turn it OFF?";
        }
        var res = MessageBox.Show(this, msg, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        return res == DialogResult.Yes;
    }

    private void SaveSettingsFromUi(bool silent = false)
    {
        string oldLanguage = _settings.Language;
        bool turningOffPrice = _settings.ProtectPriceLocked && !_chkProtectPrice.Checked;
        if (turningOffPrice && !_priceDisableConfirmed)
        {
            if (!ConfirmDisablePriceProtection())
            {
                _syncingFactorChecks = true;
                _chkProtectPrice.Checked = true;
                _syncingFactorChecks = false;
                return;
            }
            _priceDisableConfirmed = true;
        }

        decimal newThreshold = _numPriceLock.Value;
        if (_chkProtectPrice.Checked && newThreshold > 1.00m && newThreshold > _settings.PriceLockUsd)
        {
            string title;
            string msg;
            if (L.IsFa)
            {
                title = "تأیید ضعیف‌تر کردن محافظت قیمت بالای $1.00";
                msg = $"داری آستانهٔ Price lock را از ${_settings.PriceLockUsd:0.00} به ${newThreshold:0.00} بالا می‌بری.\r\n\r\n" +
                      $"ماهی‌های بین ${_settings.PriceLockUsd:0.00} تا ${newThreshold:0.00} دیگر به‌خاطر قیمت Restricted نمی‌مانند. بالای ${newThreshold:0.00} همچنان Restricted می‌مانند.\r\n\r\n" +
                      "آستانه را روی $1.00 یا کمتر نگه دار تا ماهی‌های $1+ تا حد امکان Restricted بمانند.\r\n\r\n" +
                      $"آستانهٔ ${newThreshold:0.00} ذخیره شود؟";
            }
            else
            {
                title = "Confirm weakening price protection above $1.00";
                msg = $"You are raising the price-lock threshold from ${_settings.PriceLockUsd:0.00} to ${newThreshold:0.00}.\r\n\r\n" +
                      $"Fish priced between ${_settings.PriceLockUsd:0.00} and ${newThreshold:0.00} will no longer be restricted by price. Fish above ${newThreshold:0.00} stay restricted.\r\n\r\n" +
                      "Keep the threshold at or below $1.00 so $1+ fish remain restricted as much as possible.\r\n\r\n" +
                      $"Save threshold ${newThreshold:0.00} anyway?";
            }
            var confirm = MessageBox.Show(this, msg, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes)
            {
                _numPriceLock.Value = Math.Clamp(_settings.PriceLockUsd, _numPriceLock.Minimum, _numPriceLock.Maximum);
                return;
            }
        }

        _settings.WorkerPath = _txtWorkerPath.Text.Trim();
        _settings.GameExePath = _txtGameExePath.Text.Trim();
        _settings.WorkerPort = (int)_numWorkerPort.Value;
        _settings.SteamAppId = string.IsNullOrWhiteSpace(_txtAppId.Text) ? "4842670" : _txtAppId.Text.Trim();
        _settings.LaunchGameViaSteam = _chkLaunchSteam.Checked;
        _settings.CloseGameAfterCycle = _chkCloseAfter.Checked;
        _settings.PriceFetchOnStartup = _chkFetchOnStart.Checked;
        _settings.ProtectLegendary = _chkProtectLegendary.Checked;
        _settings.ProtectMythic = _chkProtectMythic.Checked;
        _settings.ProtectFiveStar = _chkProtectFiveStar.Checked;
        _settings.ProtectSeasonalFish = _chkProtectSeasonal.Checked;
        _settings.ProtectPriceLocked = _chkProtectPrice.Checked;
        _settings.ProtectSeason1Recipes = _chkProtectS1.Checked;
        _settings.ProtectSeason2Recipes = _chkProtectS2.Checked;
        _settings.ProtectSeason3Recipes = _chkProtectS3.Checked;
        _settings.DryRun = _chkDryRun.Checked;
        _settings.MinDelayMinutes = (int)_numMinDelay.Value;
        _settings.MaxDelayMinutes = (int)_numMaxDelay.Value;
        if (_settings.MaxDelayMinutes < _settings.MinDelayMinutes) _settings.MaxDelayMinutes = _settings.MinDelayMinutes;
        _settings.PriceLockUsd = newThreshold;
        _settings.RetryConnectAttempts = (int)_numConnectAttempts.Value;
        _settings.RetryConnectDelaySeconds = (int)_numConnectDelay.Value;
        _settings.RetryActionAttempts = (int)_numActionAttempts.Value;
        _settings.RetryActionDelaySeconds = (int)_numActionDelay.Value;
        _settings.ActionIntervalSeconds = (int)_numActionInterval.Value;
        _settings.ConnectionRecoveryGraceSeconds = (int)_numRecoveryGrace.Value;
        _settings.MaxGameRestarts = (int)_numMaxRestarts.Value;
        int taskIndex = _cmbCycleTasks.SelectedIndex;
        _settings.EnableBreed = taskIndex != 2;
        _settings.EnableMerge = taskIndex != 1;
        _settings.Language = _cmbLanguage.SelectedIndex == 1 ? "fa" : "en";
        _settings.MaxBreedsPerCycle = (int)_numMaxBreeds.Value;
        _settings.MaxMergesPerCycle = (int)_numMaxMerges.Value;
        _settings.Normalize();
        SettingsStore.Save(_settings);
        _priceDisableConfirmed = false;
        if (!string.Equals(oldLanguage, _settings.Language, StringComparison.OrdinalIgnoreCase))
        {
            Logger.Write($"SETTINGS: language changed {oldLanguage} -> {_settings.Language}; rebuilding the interface.");
            RebuildUiForLanguage();
            return;
        }
        _lblSettingsSave.Text = L.F("Settings saved at {0} (price threshold ${1:0.00})", DateTime.Now.ToString("HH:mm:ss"), _settings.PriceLockUsd);
        if (!silent)
        {
            Logger.Write($"SETTINGS: saved | worker={_settings.WorkerPath} | game={_settings.GameExePath} | port={_settings.WorkerPort} | interval={_settings.MinDelayMinutes}-{_settings.MaxDelayMinutes} min | tasks=[breed={(_settings.EnableBreed ? "ON" : "OFF")}, merge={(_settings.EnableMerge ? "ON" : "OFF")}] | priceLock=${_settings.PriceLockUsd:0.00} | priceProtection={(_settings.ProtectPriceLocked ? "ON" : "OFF")} | launchSteam={_settings.LaunchGameViaSteam} | closeAfter={_settings.CloseGameAfterCycle} | dryRun={_settings.DryRun} | recoveryGrace={_settings.ConnectionRecoveryGraceSeconds}s | maxRestarts={_settings.MaxGameRestarts} | language={_settings.Language} | factors=[{_settings.DescribeRestrictionFactors()}]");
            RefreshAllData();
            UpdateDashboard();
        }
    }

    private void OnLogLine(string line)
    {
        if (IsDisposed) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (_txtLog == null || _txtLog.IsDisposed) return;
                if (_txtLog.TextLength > 1_500_000) _txtLog.Text = _txtLog.Text[^800_000..];
                _txtLog.AppendText(line + Environment.NewLine);
            }));
        }
        catch { }
    }

    private void UiThread(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            if (InvokeRequired) BeginInvoke(action);
            else action();
        }
        catch { }
    }

    private void RefreshAllData()
    {
        if (_initializing && !IsHandleCreated) return;
        var fish = _engine.LastFish.ToList();
        if (fish.Count > 0) _protection.PruneManualOverrides(fish.Select(f => f.id));
        var rows = new List<FishRow>(fish.Count);
        foreach (var f in fish)
        {
            var r = _protection.Evaluate(f, includePrice: true);
            string price = _protection.TryGetQuote(f.ty, f.Grade, out var q) ? $"${q.PriceUsd:0.00}" : "N/A";
            string status;
            if (r.Restricted) status = "RESTRICTED";
            else if (r.BasicBlocked) status = "Basic (ignored)";
            else if (f.lk) status = "Locked";
            else if (f.pl) status = "Placed in tank";
            else if (f.bc > 0) status = "BreedReady?";
            else status = "Exhausted (bc=0)";

            bool cooldownOk = true;
            string cooldownText = "";
            if (!string.IsNullOrWhiteSpace(f.nx))
            {
                cooldownText = f.nx!;
                var next = TryParseNextTime(f.nx);
                if (next.HasValue)
                {
                    if (next.Value > DateTime.Now) { cooldownOk = false; cooldownText = $"{f.nx} ({L.T("cooldown")})"; }
                    else cooldownText = $"{f.nx} ({L.T("ready")})";
                }
                else { cooldownOk = false; cooldownText = $"{f.nx} ({L.T("unparsed")})"; }
            }
            bool baseEligible = !r.Restricted && !r.BasicBlocked && f.Tier >= Catalog.CommonTier && f.Grade is >= 1 and <= 5;
            bool eligibleBreed = baseEligible && f.bc > 0 && !f.lk && !f.pl && cooldownOk;
            bool eligibleMerge = baseEligible && f.bc == 0 && !f.lk && !f.pl;
            if (!r.Restricted && !r.BasicBlocked)
            {
                if (f.lk) status = "Locked";
                else if (f.pl) status = "Placed in tank";
                else if (f.bc > 0) status = cooldownOk ? "Breed eligible" : "Cooldown";
                else status = "Merge eligible (bc=0)";
                if (r.ManualOverride && eligibleBreed) status = "Manually allowed · Breed eligible";
                else if (r.ManualOverride && eligibleMerge) status = "Manually allowed · Merge eligible";
                else if (r.ManualOverride) status = "Manually allowed";
            }

            rows.Add(new FishRow
            {
                Id = f.id,
                ShortId = f.ShortId,
                Type = f.ty,
                Name = f.Name,
                TierNum = f.Tier,
                Tier = $"{f.TierName} ({f.Tier})",
                StarNum = f.Grade,
                Stars = $"{f.Grade}★ {f.StarsText}",
                Breed = $"{f.bc}/{f.bm}",
                BreedCount = f.bc,
                BreedMax = f.bm,
                Status = status,
                MarketUsd = price,
                Protection = r.Reasons.Count > 0 ? string.Join("; ", r.Reasons) : "",
                Cooldown = cooldownText,
                IsRestricted = r.Restricted,
                IsManualOverride = r.ManualOverride,
                IsEligibleBreed = eligibleBreed,
                IsEligibleMerge = eligibleMerge,
                SearchText = $"{f.id} {f.ShortId} {f.ty} {f.Name} {f.TierName} {f.Grade} {r.ReasonText}".ToLowerInvariant()
            });
        }
        _allRows = rows.OrderByDescending(r => r.TierNum).ThenByDescending(r => r.StarNum).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.ShortId).ToList();
        ApplyInventoryFilter();
        RefreshRestrictedGrid();
        RefreshMarketGrid();
        RefreshDashboardCounts();
    }

    private static DateTime? TryParseNextTime(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = raw.Trim();
        if (DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc))
            return utc.ToLocalTime();
        if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
            return dto.LocalDateTime;
        return null;
    }

    private void ApplyInventoryFilter()
    {
        if (_gridAll == null || _gridAll.IsDisposed) return;
        string search = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
        int filter = _cmbFilter.SelectedIndex;
        IEnumerable<FishRow> q = _allRows;
        if (search.Length > 0) q = q.Where(r => r.SearchText.Contains(search, StringComparison.OrdinalIgnoreCase));
        q = filter switch
        {
            1 => q.Where(r => r.IsEligibleBreed),
            2 => q.Where(r => r.IsEligibleMerge),
            3 => q.Where(r => r.IsRestricted),
            4 => q.Where(r => r.BreedCount > 0),
            5 => q.Where(r => r.BreedCount == 0),
            6 => q.Where(r => r.Status.Contains("Cooldown", StringComparison.OrdinalIgnoreCase) || r.Status.Contains("Locked", StringComparison.OrdinalIgnoreCase) || r.Status.Contains("Placed", StringComparison.OrdinalIgnoreCase)),
            _ => q
        };
        var list = q.ToList();
        _gridAll.DataSource = new BindingList<FishRow>(list);
        int restricted = _allRows.Count(r => r.IsRestricted);
        int breed = _allRows.Count(r => r.IsEligibleBreed);
        int merge = _allRows.Count(r => r.IsEligibleMerge);
        _lblInventorySummary.Text = L.F("Total: {0} | Shown: {1} | Breed-eligible: {2} | Merge-eligible: {3} | Restricted: {4}",
            _allRows.Count, list.Count, breed, merge, restricted);
    }

    private void RefreshRestrictedGrid()
    {
        if (_gridRestricted == null || _gridRestricted.IsDisposed) return;
        var list = _allRows.Where(r => r.IsRestricted).OrderBy(r => r.TierNum).ThenByDescending(r => r.StarNum).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        _gridRestricted.DataSource = new BindingList<FishRow>(list);
        if (_lblRestrictionOverrides != null && !_lblRestrictionOverrides.IsDisposed)
            _lblRestrictionOverrides.Text = L.F("Restricted: {0} fish  ·  manual un-restrict overrides: {1}", list.Count, _protection.ManualOverrideCount);
        if (_btnUnrestrict != null && !_btnUnrestrict.IsDisposed) _btnUnrestrict.Enabled = list.Count > 0;
        if (_btnRefreshRestrictions != null && !_btnRefreshRestrictions.IsDisposed) _btnRefreshRestrictions.Enabled = _protection.ManualOverrideCount > 0;
    }

    private void RefreshMarketGrid()
    {
        if (_gridPrices == null || _gridPrices.IsDisposed) return;
        var cache = _protection.Cache;
        var rows = new List<PriceRow>();
        if (cache?.Items != null)
        {
            foreach (var q in cache.Items.OrderByDescending(x => x.PriceUsd))
            {
                rows.Add(new PriceRow
                {
                    Type = string.IsNullOrWhiteSpace(q.Type) ? "(unmatched)" : q.Type,
                    Name = q.Name,
                    Stars = q.Stars > 0 ? $"{q.Stars}★" : "—",
                    PriceUsd = $"${q.PriceUsd:0.00}",
                    Locked = q.PriceUsd > _settings.PriceLockUsd
                        ? (_settings.ProtectPriceLocked
                            ? L.F("YES (> ${0:0.00})", _settings.PriceLockUsd)
                            : L.T("above threshold — protection OFF"))
                        : L.T("no"),
                    PriceText = q.PriceText,
                    HashName = q.HashName
                });
            }
        }
        _gridPrices.DataSource = new BindingList<PriceRow>(rows);
        int locked = _protection.GetLockedQuotes().Count;
        if (cache != null)
        {
            string protText = _settings.ProtectPriceLocked ? L.T("ON (restricted)") : L.T("OFF (not restricted by price)");
            _lblMarketStatus.Text = L.F("Steam prices (USD): {0} quotes saved | last fetched {1} | above ${2:0.00}: {3} | price protection: {4}",
                cache.Items.Count, cache.FetchedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"), _settings.PriceLockUsd, locked, protText);
            _lblMarketSummary.Text = L.F("Source: Steam Community Market, appid {0}, currency USD. ", PriceFetcher.SteamAppId) +
                                     L.F("Price protection is {0}: items above ${1:0.00} are treated as restricted only while it is enabled. ",
                                         _settings.ProtectPriceLocked ? L.T("ON") : L.T("OFF"), _settings.PriceLockUsd) +
                                     L.F("Fetch status: {0}", _engine.LastPriceFetchMessage);
        }
        else
        {
            _lblMarketStatus.Text = L.F("Steam prices (USD): no price cache yet. Threshold: ${0:0.00}", _settings.PriceLockUsd);
            _lblMarketSummary.Text = L.T("Click 'Fetch Steam Prices (USD)' to fetch all market quotes in one session. ") +
                                     L.F("Fetch status: {0}", _engine.LastPriceFetchMessage);
        }
        _btnFetchMarket.Enabled = !_engine.IsPriceFetching;
        _btnFetch.Enabled = !_engine.IsPriceFetching;
        _btnFetch.Text = _engine.IsPriceFetching ? L.T("Fetching...") : L.T("Fetch Steam Prices");
        _btnFetchMarket.Text = _engine.IsPriceFetching ? L.T("Fetching Steam prices...") : L.T("Fetch Steam Prices (USD)");
    }

    private void LoadSeasonalView()
    {
        try
        {
            SeasonalWatchFile? file = null;
            if (File.Exists(AppPaths.SeasonalFile))
            {
                file = JsonSerializer.Deserialize<SeasonalWatchFile>(File.ReadAllText(AppPaths.SeasonalFile), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            file ??= Catalog.BuildSeasonalWatchFile();
            var rows = file.SeasonalFishTypes.Select(f => new SeasonalRow
            {
                Code = f.Code,
                Name = f.Name,
                Tier = $"{f.TierName} ({f.Tier})",
                Season = f.Season,
                Role = f.Role,
                Purpose = f.Purpose
            }).ToList();
            _gridSeasonal.DataSource = new BindingList<SeasonalRow>(rows);
            var sb = new StringBuilder();
            sb.AppendLine($"Saved seasonal protected data: {AppPaths.SeasonalFile}");
            sb.AppendLine($"Protected type codes ({Catalog.SeasonalProtectedTypes.Count}): {string.Join(", ", Catalog.SeasonalProtectedTypes.OrderBy(x => x))}");
            foreach (var r in file.Recipes.OrderBy(x => x.Season).ThenBy(x => x.Target))
            {
                sb.AppendLine($"[S{r.Season}] {r.TargetName} ({r.Target}): {r.IngredientsByGrade}");
            }
            _txtRecipes.Text = sb.ToString();
        }
        catch (Exception ex)
        {
            _txtRecipes.Text = "Failed to load seasonal watch data: " + ex.Message;
        }
    }

    private void RefreshDashboardCounts()
    {
        if (_lblCounts == null || _lblCounts.IsDisposed) return;
        var fish = _engine.LastFish;
        _lblCounts.Text = L.F("Total fish: {0} | Restricted: {1} | Breed-eligible: {2} | Merge-eligible: {3} | Basic: {4}",
            fish.Count, _allRows.Count(r => r.IsRestricted), _allRows.Count(r => r.IsEligibleBreed), _allRows.Count(r => r.IsEligibleMerge), fish.Count(f => f.Tier <= 0));
        int restricted = _allRows.Count(r => r.IsRestricted);
        _lblProtected.Text = L.F("{0} fish currently in RESTRICTED inventory (enabled factors: {1})", restricted, _settings.DescribeRestrictionFactors());
    }

    private void UpdateInventoryDetail()
    {
        if (_gridAll?.CurrentRow?.DataBoundItem is not FishRow row) return;
        var fish = _engine.LastFish.FirstOrDefault(f => f.id == row.Id);
        var detail = Controls.Find("lblInventoryDetail", true).FirstOrDefault() as Label;
        if (detail == null) return;
        if (fish == null) { detail.Text = L.T("Select a fish to see full details."); return; }
        detail.Text = L.F("Selected: id={0} | {1} [{2}] | {3} ({4}) | {5}★ {6} | BreedCount={7}/{8} | Placed={9} | Locked={10} | NextBreed={11} | Market={12} | {13}",
            fish.id, fish.Name, fish.ty, fish.TierName, fish.Tier, fish.Grade, fish.StarsText, fish.bc, fish.bm, fish.pl, fish.lk, fish.nx ?? L.T("ready"), row.MarketUsd, row.Protection);
    }

    private void GridAll_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _gridAll.Rows.Count) return;
        if (_gridAll.Rows[e.RowIndex].DataBoundItem is not FishRow row) return;
        var colName = _gridAll.Columns[e.ColumnIndex].Name;
        if (colName == "Protection")
        {
            if (row.IsRestricted) { e.CellStyle!.ForeColor = Color.FromArgb(175, 35, 35); e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold); }
        }
        else if (colName == "Status")
        {
            if (L.IsFa && e.Value is string st)
            {
                string raw = st;
                if (st.StartsWith("Manually allowed", StringComparison.Ordinal)) st = st.Replace("Manually allowed", "آزادشدهٔ دستی").Replace("Breed eligible", "واجد Breed").Replace("Merge eligible", "واجد Merge");
                else st = L.T(st);
                e.Value = st;
                e.FormattingApplied = true;
                if (row.IsRestricted) e.CellStyle!.ForeColor = Color.FromArgb(175, 35, 35);
                else if (row.IsManualOverride) { e.CellStyle!.ForeColor = Color.FromArgb(176, 102, 12); e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold); }
                else if (row.IsEligibleBreed || row.IsEligibleMerge) e.CellStyle!.ForeColor = Color.FromArgb(20, 120, 60);
                else e.CellStyle!.ForeColor = Color.FromArgb(85, 96, 112);
                return;
            }
            if (row.IsRestricted) e.CellStyle!.ForeColor = Color.FromArgb(175, 35, 35);
            else if (row.IsManualOverride) { e.CellStyle!.ForeColor = Color.FromArgb(176, 102, 12); e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold); }
            else if (row.IsEligibleBreed || row.IsEligibleMerge) e.CellStyle!.ForeColor = Color.FromArgb(20, 120, 60);
            else e.CellStyle!.ForeColor = Color.FromArgb(85, 96, 112);
        }
        else if (colName == "Tier" && row.TierNum >= 4)
        {
            e.CellStyle!.ForeColor = Color.FromArgb(120, 70, 170);
            e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        }
        else if (colName == "Stars" && row.StarNum >= 5)
        {
            e.CellStyle!.ForeColor = Color.FromArgb(190, 100, 0);
            e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        }
    }

    private void UpdateDashboard()
    {
        if (_lblStatus == null || _lblStatus.IsDisposed) return;
        string state = _engine.CycleInProgress ? L.T("Running cycle") : (_engine.AutoRunning ? L.T("Auto running (scheduled)") : L.T("Stopped"));
        if (_engine.IsPriceFetching) state += L.T(" | price fetch running");
        _lblStatus.Text = state;
        _lblPhase.Text = L.T(_engine.Phase);
        var w = _engine.Worker;
        _lblConnection.Text = w.IsConnected
            ? L.F("Connected (worker {0}, 127.0.0.1:{1}, minInterval={2}s)", Path.GetFileName(w.WorkerPath), _settings.WorkerPort, w.MinIntervalSeconds)
            : L.F("Not connected (worker port {0}; launched when cycle runs)", _settings.WorkerPort);
        _lblCycle.Text = L.F("#{0} | Last breeds={1}, last merges={2}", _engine.CycleNumber, _engine.LastCycleBreeds, _engine.LastCycleMerges);
        if (_engine.NextRunAt.HasValue)
        {
            var remain = _engine.NextRunAt.Value - DateTime.Now;
            if (remain < TimeSpan.Zero) remain = TimeSpan.Zero;
            _lblNextRun.Text = L.F("{0:yyyy-MM-dd HH:mm:ss} (in {1:mm\\:ss}) | random interval {2}-{3} min | click 'Skip Wait & Run' to start now",
                _engine.NextRunAt.Value, remain, _settings.MinDelayMinutes, _settings.MaxDelayMinutes);
            _stripNext.Text = L.F("Next run: {0:HH:mm:ss} (in {1:mm\\:ss})", _engine.NextRunAt.Value, remain);
        }
        else
        {
            _lblNextRun.Text = _engine.CycleInProgress ? L.T("Cycle running...") : L.T("Not scheduled");
            _stripNext.Text = L.T("Next run: —");
        }
        _lblHearts.Text = _engine.LastCharge >= 0
            ? L.F("{0} / 5 hearts", _engine.LastCharge) + (_engine.LastState?.secToHeart > 0 ? L.F(" (next heart ~{0}s)", _engine.LastState.secToHeart) : "")
            : "—";
        _lblPrice.Text = _engine.LastPriceFetchMessage + L.F(" | price protection: {0}", _settings.ProtectPriceLocked ? L.T("ON") : L.T("OFF"));
        _lblLastCycle.Text = L.F("Cycle #{0}: breeds={1}, merges={2}, status={3}", _engine.CycleNumber, _engine.LastCycleBreeds, _engine.LastCycleMerges,
            _engine.CycleInProgress ? L.T("running") : L.T("completed"));
        _lblTasks.Text = L.T(_settings.CycleTasksLabel());
        _lblDryRun.Text = _settings.DryRun
            ? L.T("DRY-RUN ENABLED — plan review window opens each cycle; no real BREED/MERGE commands are sent.")
            : L.T("LIVE — real BREED/MERGE commands enabled by rules.");

        _btnStart.Enabled = !_engine.CycleInProgress;
        _btnStop.Enabled = _engine.AutoRunning;
        _btnRunNow.Enabled = !_engine.CycleInProgress;
        _btnFetch.Enabled = !_engine.IsPriceFetching;
        _btnFetch.Text = _engine.IsPriceFetching ? L.T("Fetching...") : L.T("Fetch Steam Prices");
        _stripStatus.Text = L.F("Status: {0} | Phase: {1} | Hearts: {2}", state, L.T(_engine.Phase), _engine.LastCharge >= 0 ? _engine.LastCharge.ToString() : "—");
        _stripPrice.Text = _protection.Cache != null
            ? L.F("Prices: {0} quotes | above ${1:0.00}: {2} | priceProt: {3}", _protection.Cache.Items.Count, _settings.PriceLockUsd, _protection.GetLockedQuotes().Count, _settings.ProtectPriceLocked ? L.T("ON") : L.T("OFF"))
            : L.F("Prices: no cache (threshold ${0:0.00}, priceProt {1})", _settings.PriceLockUsd, _settings.ProtectPriceLocked ? L.T("ON") : L.T("OFF"));
        RefreshDashboardCounts();
    }
}
