using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace PCFishAutoFarmer;

public sealed class PlanReviewDialog : Form
{
    private readonly DryRunPlan _plan;
    private readonly CancellationToken _ct;
    private CancellationTokenRegistration _ctRegistration;

    private sealed class PlanRow
    {
        public string Index { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Group { get; set; } = "";
        public string Summary { get; set; } = "";
        public string Details { get; set; } = "";
    }

    public PlanReviewDialog(DryRunPlan plan, CancellationToken ct)
    {
        _plan = plan;
        _ct = ct;

        Text = $"Dry-Run Plan Review - Cycle #{plan.Cycle}";
        Icon = AppIcon.Get();
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1020, 620);
        MinimumSize = new Size(840, 500);
        BackColor = Color.FromArgb(245, 247, 251);
        Font = new Font("Segoe UI", 9f);
        ShowInTaskbar = false;

        BuildUi();
        if (L.IsFa)
        {
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
        }
        L.LocalizeTree(this);

        Shown += (_, _) =>
        {
            Activate();
            _ctRegistration = _ct.Register(OnCancelRequested);
        };
        FormClosed += (_, _) => _ctRegistration.Dispose();
    }

    private void OnCancelRequested()
    {
        try
        {
            if (!IsDisposed && IsHandleCreated)
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    DialogResult = DialogResult.Cancel;
                    Close();
                }));
            }
        }
        catch { }
    }

    private void BuildUi()
    {
        var rows = _plan.Actions.Select((a, i) => new PlanRow
        {
            Index = (i + 1).ToString(),
            Kind = a.Kind,
            Group = a.Group,
            Summary = a.Summary,
            Details = a.Details
        }).ToList();

        var grid = new DataGridView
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
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeight = 34,
            RowTemplate = { Height = 32 },
            AutoGenerateColumns = false
        };
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(232, 238, 247);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(24, 38, 62);
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(214, 228, 248);
        grid.DefaultCellStyle.SelectionForeColor = Color.FromArgb(15, 25, 40);
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 253);

        void AddCol(string prop, string header, int weight)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = prop,
                HeaderText = header,
                Name = prop,
                FillWeight = weight,
                MinimumWidth = 44,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
        }
        AddCol("Index", "#", 26);
        AddCol("Kind", "Action", 52);
        AddCol("Group", "Tier / Stars", 86);
        AddCol("Summary", "Planned Action", 170);
        AddCol("Details", "Details", 340);

        grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != grid.Columns["Kind"]!.Index) return;
            string kind = Convert.ToString(e.Value) ?? "";
            if (kind.Equals("BREED", StringComparison.OrdinalIgnoreCase))
            {
                e.CellStyle!.ForeColor = Color.FromArgb(30, 105, 60);
                e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
            else if (kind.Equals("MERGE", StringComparison.OrdinalIgnoreCase))
            {
                e.CellStyle!.ForeColor = Color.FromArgb(105, 68, 170);
                e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
        };
        grid.DataSource = new BindingList<PlanRow>(rows);

        var gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 6, 14, 6), BackColor = Color.FromArgb(245, 247, 251) };
        gridHost.Controls.Add(grid);

        if (rows.Count == 0)
        {
            grid.Visible = false;
            var empty = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            var emptyTitle = new Label
            {
                Text = "No actions are planned for this cycle.",
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.FromArgb(24, 38, 62),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill
            };
            var emptyHint = new Label
            {
                Text = "There are no legal same-tier / same-star breed pairs with hearts left and no eligible group of 10 BreedCount=0 fish to merge.\r\nThe scheduler will continue to the next cycle.",
                ForeColor = Color.FromArgb(95, 110, 130),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Bottom,
                Height = 64
            };
            empty.Controls.Add(emptyTitle);
            empty.Controls.Add(emptyHint);
            gridHost.Controls.Add(empty);
            empty.BringToFront();
        }

        var header = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = Color.FromArgb(24, 38, 62) };
        header.Controls.Add(new Label
        {
            Text = $"Dry-Run Plan Review — Cycle #{_plan.Cycle}",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(20, 14)
        });
        header.Controls.Add(new Label
        {
            Text = "Dry-Run is ON — nothing in this plan will be sent to the game. Review the planned actions, then approve or reject.",
            ForeColor = Color.FromArgb(190, 215, 235),
            Font = new Font("Segoe UI", 9.5f),
            AutoSize = true,
            Location = new Point(22, 50)
        });
        var badge = new Label
        {
            Text = "DRY-RUN",
            ForeColor = Color.White,
            BackColor = Color.FromArgb(196, 104, 24),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(104, 32),
            Location = new Point(header.Width - 124, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        header.Controls.Add(badge);

        var stats = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 72,
            ColumnCount = 7,
            RowCount = 1,
            BackColor = Color.FromArgb(245, 247, 251),
            Padding = new Padding(10, 8, 10, 6)
        };
        for (int i = 0; i < 7; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 7f));
        void AddStat(string caption, string value, Color color)
        {
            var tile = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(4, 0, 4, 0) };
            tile.Controls.Add(new Label
            {
                Text = caption,
                ForeColor = Color.FromArgb(100, 112, 130),
                Font = new Font("Segoe UI", 8.25f),
                AutoSize = true,
                Location = new Point(10, 6)
            });
            tile.Controls.Add(new Label
            {
                Text = value,
                ForeColor = color,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(10, 26)
            });
            stats.Controls.Add(tile);
        }
        AddStat("Fish in tank", _plan.FishCount.ToString(), Color.FromArgb(24, 38, 62));
        AddStat("Hearts", _plan.Hearts.ToString(), Color.FromArgb(190, 70, 80));
        AddStat("Restricted", _plan.RestrictedCount.ToString(), Color.FromArgb(170, 45, 45));
        AddStat("Breed-eligible", _plan.BreedEligible.ToString(), Color.FromArgb(30, 120, 70));
        AddStat("Merge-eligible", _plan.MergeEligible.ToString(), Color.FromArgb(105, 68, 170));
        AddStat("Planned breeds", _plan.BreedCount.ToString(), Color.FromArgb(30, 120, 70));
        AddStat("Planned merges", _plan.MergeCount.ToString(), Color.FromArgb(105, 68, 170));

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 88, BackColor = Color.White };
        var hintLabel = new Label
        {
            Text = "Approve: accept this plan and continue to the next scheduled cycle.\r\nReject: discard this plan and continue to the next scheduled cycle. Dry-Run never sends BREED or MERGE commands.",
            ForeColor = Color.FromArgb(70, 86, 106),
            Font = new Font("Segoe UI", 9f),
            AutoSize = false,
            Bounds = new Rectangle(18, 12, 600, 46)
        };
        footer.Controls.Add(hintLabel);
        footer.Controls.Add(new Label
        {
            Text = "Enter = Approve    ·    Esc = Reject    ·    Closing this window counts as Reject",
            ForeColor = Color.FromArgb(120, 132, 150),
            Font = new Font("Segoe UI", 8.25f),
            AutoSize = true,
            Location = new Point(18, 62)
        });

        var btnReject = new Button
        {
            Text = "Reject && Skip",
            Size = new Size(150, 40),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(190, 60, 60),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            DialogResult = DialogResult.Cancel,
            UseVisualStyleBackColor = false
        };
        btnReject.FlatAppearance.BorderSize = 0;

        var btnApprove = new Button
        {
            Text = "Approve && Continue",
            Size = new Size(180, 40),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(46, 160, 67),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            DialogResult = DialogResult.OK,
            UseVisualStyleBackColor = false
        };
        btnApprove.FlatAppearance.BorderSize = 0;

        footer.Controls.Add(btnReject);
        footer.Controls.Add(btnApprove);
        void PositionFooterButtons()
        {
            int right = footer.ClientSize.Width - 16;
            btnReject.Location = new Point(right - btnReject.Width, 18);
            btnApprove.Location = new Point(btnReject.Left - btnApprove.Width - 10, 18);
            int labelWidth = Math.Max(260, btnApprove.Left - 18 - 14);
            hintLabel.Bounds = new Rectangle(18, 12, labelWidth, 46);
        }
        footer.Resize += (_, _) => PositionFooterButtons();
        PositionFooterButtons();
        AcceptButton = btnApprove;
        CancelButton = btnReject;

        Controls.Add(gridHost);
        Controls.Add(footer);
        Controls.Add(stats);
        Controls.Add(header);
    }
}
