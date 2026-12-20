using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PCFishAutoFarmer;

public sealed class HistoryViewerForm : Form
{
    private readonly FlowLayoutPanel _flow;

    public HistoryViewerForm(int? hours = 24)
    {
        var events = HistoryStore.LoadHistory(hours);
        var previous = HistoryStore.LoadSeenState();
        var viewedAtUtc = DateTimeOffset.UtcNow;
        var seenSet = new HashSet<string>(previous?.SeenKeys ?? new List<string>(), StringComparer.Ordinal);
        bool legacySeen = previous != null && (previous.SeenKeys == null || previous.SeenKeys.Count == 0) && previous.LastViewedUtc > DateTimeOffset.MinValue;

        int breedCount = 0, mergeCount = 0, newCount = 0;
        var rows = new List<(HistoryEvent Ev, bool IsNew)>();
        foreach (var ev in events)
        {
            if (ev.IsBreed) breedCount++;
            else if (ev.IsMerge) mergeCount++;
            bool isNew = !seenSet.Contains(ev.Key) &&
                         !(legacySeen && ev.Timestamp.ToUniversalTime() <= previous!.LastViewedUtc.ToUniversalTime());
            if (isNew) newCount++;
            rows.Add((ev, isNew));
            if (!string.IsNullOrEmpty(ev.Key)) seenSet.Add(ev.Key);
        }
        int seenCount = events.Count - newCount;
        HistoryStore.SaveSeenState(viewedAtUtc, seenSet);
        string rangeLog = hours.HasValue ? $"last {hours.Value}h" : "all history";
        Logger.Write($"HISTORY VIEW: {rangeLog} -> {breedCount} breed(s), {mergeCount} merge(s); new (bold)={newCount}, seen earlier={seenCount}; marked shown entries as seen up to {viewedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}");
        Logger.Event("history_viewed", new { hours = hours, breeds = breedCount, merges = mergeCount, newCount, seenEarlier = seenCount });

        string titleText = hours.HasValue
            ? L.F("Breed & Merge History — Last {0} Hours", hours.Value)
            : L.T("Breed & Merge History — All History");
        Text = titleText;
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(920, 620);
        Size = new Size(1180, 800);
        BackColor = Color.FromArgb(244, 246, 250);
        Font = new Font("Segoe UI", 9f);
        ShowInTaskbar = false;
        Icon = AppIcon.Get();

        var header = new Panel { Dock = DockStyle.Top, Height = 94, BackColor = Color.FromArgb(24, 38, 62) };
        header.Controls.Add(new Label
        {
            Text = titleText,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(22, 12)
        });
        header.Controls.Add(new Label
        {
            Text = "Bold = new since your last visit   ·   dimmed = seen earlier   ·   BREED = green   ·   MERGE = purple   ·   click Details to see every fish involved",
            ForeColor = Color.FromArgb(198, 222, 238),
            Font = new Font("Segoe UI", 9.3f),
            AutoSize = true,
            Location = new Point(24, 43)
        });
        string lastView = previous == null ? L.T("first time viewed") : previous.LastViewedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        string scopeText = hours.HasValue
            ? L.F("Showing breeds and merges from the last {0} hour(s).", hours.Value)
            : L.T("Showing every breed and merge recorded so far.");
        header.Controls.Add(new Label
        {
            Text = $"{scopeText}  ·  " + L.F("Previous view: {0} — entries shown now are marked as seen for your next visit (newest first).", lastView),
            ForeColor = Color.FromArgb(150, 184, 205),
            Font = new Font("Segoe UI", 8.8f),
            AutoSize = true,
            Location = new Point(24, 66)
        });
        var stats = new Label
        {
            Text = L.F("Breeds: {0}   ·   Merges: {1}", breedCount, mergeCount) + "\r\n" + L.F("NEW: {0}   ·   Seen: {1}", newCount, seenCount),
            ForeColor = Color.FromArgb(255, 225, 173),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            AutoSize = false,
            Size = new Size(310, 48),
            TextAlign = ContentAlignment.MiddleRight,
            Location = new Point(header.Width - 332, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        header.Controls.Add(stats);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 30, BackColor = Color.FromArgb(232, 238, 247) };
        footer.Controls.Add(new Label
        {
            Text = "Click a card (or its Details button) to expand the parents / offspring breakdown for BREED, or the ten merged fish and result for MERGE.",
            ForeColor = Color.FromArgb(70, 86, 106),
            Font = new Font("Segoe UI", 8.6f),
            AutoSize = true,
            Location = new Point(14, 7)
        });

        _flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.FromArgb(244, 246, 250),
            Padding = new Padding(16, 12, 16, 16)
        };
        if (rows.Count == 0)
        {
            _flow.Controls.Add(new Label
            {
                Text = "No breeds or merges recorded in the last 24 hours.\r\nRun a live cycle and every breed and merge will appear here with fish icons and full details.",
                AutoSize = false,
                Size = new Size(860, 130),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(95, 110, 130),
                Font = new Font("Segoe UI", 11f),
                BackColor = Color.White,
                Margin = new Padding(0, 8, 0, 0)
            });
        }
        else
        {
            foreach (var (ev, isNew) in rows)
            {
                var card = new HistoryCard(ev, isNew);
                card.Toggled += _ => _flow.PerformLayout();
                _flow.Controls.Add(card);
            }
        }
        _flow.Resize += (_, _) => ResizeCards();

        Controls.Add(_flow);
        Controls.Add(footer);
        Controls.Add(header);
        if (L.IsFa)
        {
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
        }
        L.LocalizeTree(this);
        Shown += (_, _) => ResizeCards();
        Resize += (_, _) => ResizeCards();
    }

    private void ResizeCards()
    {
        if (_flow == null || _flow.IsDisposed) return;
        int width = _flow.ClientSize.Width - _flow.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 4;
        width = Math.Max(620, width);
        foreach (Control c in _flow.Controls)
        {
            if (c is HistoryCard card) card.SetCardWidth(width);
            else if (c is Label lbl && lbl.Width != width) lbl.Width = width;
        }
        _flow.PerformLayout();
    }
}

public sealed class HistoryCard : Panel
{
    private static readonly Color BreedColor = Color.FromArgb(31, 138, 91);
    private static readonly Color BreedColorDim = Color.FromArgb(152, 188, 169);
    private static readonly Color MergeColor = Color.FromArgb(108, 79, 214);
    private static readonly Color MergeColorDim = Color.FromArgb(166, 156, 206);
    private static readonly Color NewText = Color.FromArgb(20, 38, 60);
    private static readonly Color NewSub = Color.FromArgb(86, 100, 120);
    private static readonly Color SeenText = Color.FromArgb(139, 149, 165);
    private static readonly Color SeenSub = Color.FromArgb(167, 176, 190);
    private static readonly Color NewBorder = Color.FromArgb(196, 210, 226);
    private static readonly Color SeenBorder = Color.FromArgb(224, 229, 236);
    private static readonly Color SeenBack = Color.FromArgb(240, 243, 247);
    private static readonly Color FlowBack = Color.FromArgb(244, 246, 250);

    private static readonly Font FBadge = new("Segoe UI", 7.8f, FontStyle.Bold);
    private static readonly Font FTime = new("Segoe UI", 8.8f);
    private static readonly Font FTimeBold = new("Segoe UI", 8.8f, FontStyle.Bold);
    private static readonly Font FNew = new("Segoe UI", 7.4f, FontStyle.Bold);
    private static readonly Font FButton = new("Segoe UI", 8.6f, FontStyle.Bold);
    private static readonly Font FCaption = new("Segoe UI", 7.3f, FontStyle.Bold);
    private static readonly Font FName = new("Segoe UI", 10f);
    private static readonly Font FNameBold = new("Segoe UI", 10f, FontStyle.Bold);
    private static readonly Font FNameSmall = new("Segoe UI", 9.2f);
    private static readonly Font FNameSmallBold = new("Segoe UI", 9.2f, FontStyle.Bold);
    private static readonly Font FDetailName = new("Segoe UI", 10.5f);
    private static readonly Font FDetailNameBold = new("Segoe UI", 10.5f, FontStyle.Bold);
    private static readonly Font FSub = new("Segoe UI", 8.3f);
    private static readonly Font FSubBold = new("Segoe UI", 8.3f, FontStyle.Bold);
    private static readonly Font FSection = new("Segoe UI", 8.4f, FontStyle.Bold);
    private static readonly Font FSmall = new("Segoe UI", 8f);
    private static readonly Font FSmallBold = new("Segoe UI", 8f, FontStyle.Bold);
    private static readonly Font FArrow = new("Segoe UI Symbol", 12f, FontStyle.Bold);

    private Rectangle _detailsRect;
    private bool _hoverDetails;

    public HistoryEvent Event { get; }
    public bool IsNew { get; }
    public bool Expanded { get; private set; }
    public event Action<HistoryCard>? Toggled;

    public HistoryCard(HistoryEvent ev, bool isNew)
    {
        Event = ev;
        IsNew = isNew;
        Margin = new Padding(0, 0, 0, 10);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = ComputeHeight();
    }

    private int CompactHeight => Event.IsMerge ? 132 : 110;
    private Color ActionColor => Event.IsMerge ? (IsNew ? MergeColor : MergeColorDim) : (IsNew ? BreedColor : BreedColorDim);
    private Color PrimaryText => IsNew ? NewText : SeenText;
    private Color SecondaryText => IsNew ? NewSub : SeenSub;

    public void SetCardWidth(int width)
    {
        if (Width != width) Width = width;
        int h = ComputeHeight();
        if (Height != h) Height = h;
        Invalidate();
    }

    private int ComputeHeight()
    {
        if (!Expanded) return CompactHeight;
        int inner = Event.IsBreed ? BreedDetailsInnerHeight() : MergeDetailsInnerHeight();
        return CompactHeight + 8 + inner + 12;
    }

    private static int BreedDetailsInnerHeight() => 18 + 82 + 36;

    private int MergeDetailsInnerHeight()
    {
        int rows = (Event.Consumed.Count + 1) / 2;
        int res = Event.ResultFish != null ? 50 : 24;
        return 18 + rows * 34 + 12 + 17 + res + 6 + 36;
    }

    private void Toggle()
    {
        Expanded = !Expanded;
        Height = ComputeHeight();
        Invalidate();
        Toggled?.Invoke(this);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Toggle();
        base.OnMouseClick(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool hover = _detailsRect.Contains(e.Location);
        if (hover != _hoverDetails)
        {
            _hoverDetails = hover;
            Invalidate(_detailsRect);
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoverDetails)
        {
            _hoverDetails = false;
            Invalidate(_detailsRect);
        }
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(FlowBack);

        var cardRect = new Rectangle(1, 1, Width - 3, Height - 3);
        using (var path = RoundRect(cardRect, 12))
        {
            using var bg = new SolidBrush(IsNew ? Color.White : SeenBack);
            g.FillPath(bg, path);
            using var pen = new Pen(IsNew ? NewBorder : SeenBorder, IsNew ? 1.4f : 1f);
            g.DrawPath(pen, path);
        }
        using (var accent = new SolidBrush(ActionColor))
            g.FillRectangle(accent, 1, 12, 5, Height - 24);

        var badgeRect = new Rectangle(16, 11, 64, 21);
        using (var bp = RoundRect(badgeRect, 10))
        {
            using var bgb = new SolidBrush(ActionColor);
            g.FillPath(bgb, bp);
        }
        DrawCentered(g, Event.IsMerge ? "MERGE" : "BREED", FBadge, Color.White, badgeRect);

        string timeText = $"{Event.Timestamp.ToLocalTime():yyyy-MM-dd HH:mm:ss}  ·  {RelativeTime(Event.Timestamp)}";
        TextRenderer.DrawText(g, timeText, IsNew ? FTimeBold : FTime, new Point(90, 15), SecondaryText, TextFormatFlags.NoPadding);
        if (IsNew)
        {
            int tw = TextRenderer.MeasureText(g, timeText, FTimeBold, Size.Empty, TextFormatFlags.NoPadding).Width;
            var nr = new Rectangle(90 + tw + 8, 13, 40, 17);
            using var np = RoundRect(nr, 8);
            using var nb = new SolidBrush(Color.FromArgb(255, 231, 194));
            g.FillPath(nb, np);
            using var npen = new Pen(Color.FromArgb(233, 180, 106));
            g.DrawPath(npen, np);
            DrawCentered(g, "NEW", FNew, Color.FromArgb(153, 80, 10), nr);
        }

        int pillW = 92, pillH = 24;
        _detailsRect = new Rectangle(Width - 16 - pillW, 10, pillW, pillH);
        using (var dp = RoundRect(_detailsRect, 11))
        {
            Color fill = _hoverDetails ? Color.FromArgb(232, 243, 252) : (IsNew ? Color.White : Color.FromArgb(246, 248, 251));
            using var fb = new SolidBrush(fill);
            g.FillPath(fb, dp);
            using var pen = new Pen(ActionColor, 1.1f);
            g.DrawPath(pen, dp);
        }
        string btnText = Expanded ? L.T("Hide") : L.T("Details");
        var bsz = TextRenderer.MeasureText(g, btnText, FButton, Size.Empty, TextFormatFlags.NoPadding);
        int bx = _detailsRect.X + (_detailsRect.Width - bsz.Width) / 2 - 5;
        int by = _detailsRect.Y + (_detailsRect.Height - bsz.Height) / 2;
        TextRenderer.DrawText(g, btnText, FButton, new Point(bx, by), ActionColor, TextFormatFlags.NoPadding);
        int cx = Math.Min(_detailsRect.Right - 13, bx + bsz.Width + 8);
        int cy = _detailsRect.Y + _detailsRect.Height / 2;
        using (var cp = new Pen(ActionColor, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            if (Expanded) g.DrawLines(cp, new[] { new Point(cx - 4, cy + 2), new Point(cx, cy - 2), new Point(cx + 4, cy + 2) });
            else g.DrawLines(cp, new[] { new Point(cx - 4, cy - 2), new Point(cx, cy + 2), new Point(cx + 4, cy - 2) });
        }

        if (Event.IsBreed) PaintBreedSummary(g);
        else PaintMergeSummary(g);

        if (Expanded)
        {
            int sepY = CompactHeight - 5;
            using (var sp = new Pen(IsNew ? Color.FromArgb(226, 233, 241) : Color.FromArgb(224, 229, 236), 1f))
                g.DrawLine(sp, 20, sepY, Width - 20, sepY);
            int y = CompactHeight + 8;
            if (Event.IsBreed) PaintBreedDetails(g, y);
            else PaintMergeDetails(g, y);
        }
    }

    private void PaintBreedSummary(Graphics g)
    {
        int pad = 18, sepW = 30, y = 44, chipH = 52;
        int chipW = (Width - pad * 2 - sepW * 2) / 3;
        var rA = new Rectangle(pad, y, chipW, chipH);
        var s1 = new Rectangle(rA.Right, y, sepW, chipH);
        var rB = new Rectangle(s1.Right, y, chipW, chipH);
        var s2 = new Rectangle(rB.Right, y, sepW, chipH);
        var rC = new Rectangle(s2.Right, y, chipW, chipH);
        DrawFishChip(g, rA, Event.ParentA, "PARENT A", PrimaryText, SecondaryText);
        DrawGlyph(g, s1, "+");
        DrawFishChip(g, rB, Event.ParentB, "PARENT B", PrimaryText, SecondaryText);
        DrawGlyph(g, s2, "→");
        DrawFishChip(g, rC, Event.Child, "OFFSPRING", PrimaryText, SecondaryText);
    }

    private void PaintMergeSummary(Graphics g)
    {
        int y = 44, x = 18;
        int n = Math.Min(Event.Consumed.Count, 10);
        for (int i = 0; i < n; i++)
        {
            var f = Event.Consumed[i];
            var bmp = FishIconFactory.Get(f.Type, f.Stars, 30, !IsNew);
            g.DrawImage(bmp, x, y + 11, 30, 30);
            x += 32;
        }
        if (n == 0)
        {
            TextRenderer.DrawText(g, "No consumed fish recorded", FSub, new Point(20, y + 18), SecondaryText, TextFormatFlags.NoPadding);
            x = 216;
        }
        DrawGlyph(g, new Rectangle(x, y, 30, 52), "→");
        x += 36;
        var rChip = new Rectangle(x, y, Math.Max(220, Width - 18 - x), 52);
        DrawFishChip(g, rChip, Event.ResultFish, L.F("RESULT OF {0} MERGED FISH", Event.Consumed.Count), PrimaryText, SecondaryText);
        string summary = L.T("Merged: ") + BuildMergeSummary(Event.Consumed);
        TextRenderer.DrawText(g, summary, IsNew ? FSubBold : FSub, new Rectangle(20, 101, Width - 40, 19), SecondaryText,
            TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
    }

    private static string BuildMergeSummary(List<HistoryFish> fish)
    {
        if (fish.Count == 0) return "—";
        return string.Join("  ·  ", fish.GroupBy(f => $"{f.DisplayName} {f.Stars}★")
            .Select(grp => $"{grp.Count()}× {grp.Key}"));
    }

    private void PaintBreedDetails(Graphics g, int y)
    {
        TextRenderer.DrawText(g, L.T("PARENTS & OFFSPRING"), FSection, new Point(20, y), IsNew ? ActionColor : SeenSub, TextFormatFlags.NoPadding);
        y += 18;
        int sepW = 26;
        int colW = (Width - 40 - sepW * 2) / 3;
        var rA = new Rectangle(20, y, colW, 78);
        var s1 = new Rectangle(rA.Right, y, sepW, 78);
        var rB = new Rectangle(s1.Right, y, colW, 78);
        var s2 = new Rectangle(rB.Right, y, sepW, 78);
        var rC = new Rectangle(s2.Right, y, colW, 78);
        DrawDetailFish(g, rA, Event.ParentA, "PARENT A");
        DrawGlyph(g, s1, "+");
        DrawDetailFish(g, rB, Event.ParentB, "PARENT B");
        DrawGlyph(g, s2, "→");
        DrawDetailFish(g, rC, Event.Child, "OFFSPRING");
        y += 82;
        string m1 = $"Request: {(string.IsNullOrEmpty(Event.RequestId) ? "—" : Event.RequestId)}   ·   Hearts: {Event.HeartsBefore} → {Event.HeartsAfter}";
        string m2 = $"resultOk={Event.ResultOk}   ·   verified={Event.Verified}   ·   msg={(string.IsNullOrEmpty(Event.Msg) ? "—" : Event.Msg)}   ·   errorKind={(string.IsNullOrEmpty(Event.ErrorKind) ? "—" : Event.ErrorKind)}";
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g, m1, IsNew ? FSmallBold : FSmall, new Rectangle(20, y, Width - 40, 18), SecondaryText, flags);
        y += 18;
        TextRenderer.DrawText(g, m2, FSmall, new Rectangle(20, y, Width - 40, 18), SecondaryText, flags);
    }

    private void PaintMergeDetails(Graphics g, int y)
    {
        TextRenderer.DrawText(g, L.F("MERGED FISH ({0})", Event.Consumed.Count), FSection, new Point(20, y), IsNew ? ActionColor : SeenSub, TextFormatFlags.NoPadding);
        y += 18;
        int n = Event.Consumed.Count;
        int rows = Math.Max(1, (n + 1) / 2);
        int colW = (Width - 40 - 16) / 2;
        const int rowH = 34;
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        for (int i = 0; i < n; i++)
        {
            int col = i % 2;
            int row = i / 2;
            var f = Event.Consumed[i];
            int x = 20 + col * (colW + 16);
            int yy = y + row * rowH;
            var bmp = FishIconFactory.Get(f.Type, f.Stars, 26, !IsNew);
            g.DrawImage(bmp, x, yy + 3, 26, 26);
            TextRenderer.DrawText(g, f.DisplayName, IsNew ? FNameSmallBold : FNameSmall, new Rectangle(x + 32, yy, colW - 32, 18), PrimaryText, flags);
            string sub = $"{f.TierName} ({f.Tier}) · {f.Stars}★ · bc {f.Bc}/{f.Bm} · id {f.ShortId}";
            TextRenderer.DrawText(g, sub, FSub, new Rectangle(x + 32, yy + 17, colW - 32, 16), SecondaryText, flags);
        }
        y += rows * rowH + 12;
        TextRenderer.DrawText(g, L.T("RESULT FISH"), FSection, new Point(20, y), IsNew ? ActionColor : SeenSub, TextFormatFlags.NoPadding);
        y += 17;
        if (Event.ResultFish != null)
        {
            var rf = Event.ResultFish;
            var bmp = FishIconFactory.Get(rf.Type, rf.Stars, 44, !IsNew);
            g.DrawImage(bmp, 20, y, 44, 44);
            int tx = 20 + 44 + 10;
            int tw = Width - 40 - 54;
            TextRenderer.DrawText(g, rf.DisplayName, IsNew ? FDetailNameBold : FDetailName, new Rectangle(tx, y - 2, tw, 20), PrimaryText, flags);
            string l1 = $"{rf.TierName} ({rf.Tier}) · {rf.Stars}★ · bc {rf.Bc}/{rf.Bm}";
            TextRenderer.DrawText(g, l1, FSub, new Rectangle(tx, y + 17, tw, 16), SecondaryText, flags);
            string idText = rf.Id.Length <= 12 ? rf.Id : rf.Id[..12];
            TextRenderer.DrawText(g, $"type {rf.Type} · id {idText}", FSub, new Rectangle(tx, y + 32, tw, 16), SecondaryText, flags);
            y += 50;
        }
        else
        {
            TextRenderer.DrawText(g, L.T("No result fish recorded"), FSub, new Point(20, y + 4), SecondaryText, TextFormatFlags.NoPadding);
            y += 24;
        }
        y += 6;
        string m1 = $"Consumed: {n}/10   ·   resultOk={Event.ResultOk}   ·   verified={Event.Verified}";
        string m2 = $"msg={(string.IsNullOrEmpty(Event.Msg) ? "—" : Event.Msg)}   ·   errorKind={(string.IsNullOrEmpty(Event.ErrorKind) ? "—" : Event.ErrorKind)}";
        TextRenderer.DrawText(g, m1, IsNew ? FSmallBold : FSmall, new Rectangle(20, y, Width - 40, 18), SecondaryText, flags);
        y += 18;
        TextRenderer.DrawText(g, m2, FSmall, new Rectangle(20, y, Width - 40, 18), SecondaryText, flags);
    }

    private void DrawFishChip(Graphics g, Rectangle r, HistoryFish? fish, string caption, Color primary, Color secondary)
    {
        caption = L.T(caption);
        if (fish == null)
        {
            TextRenderer.DrawText(g, caption, FCaption, new Point(r.X + 2, r.Y + 9), IsNew ? ActionColor : SeenSub, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, L.T("Not recorded in history"), FSub, new Rectangle(r.X + 2, r.Y + 24, r.Width - 4, 18), secondary,
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
            return;
        }
        int icon = Math.Min(46, r.Height);
        var bmp = FishIconFactory.Get(fish.Type, fish.Stars, icon, !IsNew);
        g.DrawImage(bmp, r.X, r.Y + (r.Height - icon) / 2, icon, icon);
        int tx = r.X + icon + 8;
        int tw = Math.Max(30, r.Width - icon - 8);
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g, caption, FCaption, new Point(tx, r.Y + 2), IsNew ? ActionColor : SeenSub, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, fish.DisplayName, IsNew ? FNameBold : FName, new Rectangle(tx, r.Y + 14, tw, 19), primary, flags);
        string sub = $"{fish.TierName} · {fish.Stars}★ · bc {fish.Bc}/{fish.Bm}";
        TextRenderer.DrawText(g, sub, FSub, new Rectangle(tx, r.Y + 34, tw, 17), secondary, flags);
    }

    private void DrawDetailFish(Graphics g, Rectangle r, HistoryFish? fish, string caption)
    {
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g, caption, FCaption, new Point(r.X, r.Y), IsNew ? ActionColor : SeenSub, TextFormatFlags.NoPadding);
        if (fish == null)
        {
            TextRenderer.DrawText(g, L.T("Not recorded in history"), FDetailName, new Rectangle(r.X, r.Y + 20, r.Width, 22), SecondaryText, flags);
            return;
        }
        int icon = 48;
        var bmp = FishIconFactory.Get(fish.Type, fish.Stars, icon, !IsNew);
        g.DrawImage(bmp, r.X, r.Y + 16, icon, icon);
        int tx = r.X + icon + 8;
        int tw = Math.Max(40, r.Width - icon - 8);
        TextRenderer.DrawText(g, fish.DisplayName, IsNew ? FNameBold : FName, new Rectangle(tx, r.Y + 13, tw, 19), PrimaryText, flags);
        string line2 = $"{fish.TierName} ({fish.Tier}) · {fish.Stars}★ · bc {fish.Bc}/{fish.Bm}";
        string idShown = fish.Id.Length <= 10 ? fish.Id : fish.Id[..10];
        TextRenderer.DrawText(g, line2, FSmall, new Rectangle(tx, r.Y + 33, tw, 16), SecondaryText, flags);
        TextRenderer.DrawText(g, $"type {fish.Type} · id {idShown}", FSmall, new Rectangle(tx, r.Y + 49, tw, 16), SecondaryText, flags);
    }

    private void DrawGlyph(Graphics g, Rectangle r, string glyph)
    {
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var brush = new SolidBrush(IsNew ? SecondaryText : SeenSub);
        var rect = new RectangleF(r.X, r.Y, r.Width, r.Height);
        if (glyph == "→")
        {
            g.DrawString("→", FArrow, brush, rect, sf);
        }
        else
        {
            using var font = new Font("Segoe UI", 13f, FontStyle.Bold);
            g.DrawString(glyph, font, brush, rect, sf);
        }
    }

    private static void DrawCentered(Graphics g, string text, Font font, Color color, Rectangle rect)
    {
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, new RectangleF(rect.X, rect.Y, rect.Width, rect.Height), sf);
    }

    private static string RelativeTime(DateTimeOffset when)
    {
        var d = DateTimeOffset.Now - when;
        if (d.TotalSeconds < 60) return "just now";
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes}m ago";
        if (d.TotalHours < 24) return $"{(int)d.TotalHours}h {d.Minutes}m ago";
        return $"{(int)d.TotalDays}d ago";
    }

    private static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
