using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace PCFishAutoFarmer;

public sealed class AboutDialog : Form
{
    public AboutDialog()
    {
        Text = L.T("About PCFish Auto Farmer");
        Icon = AppIcon.Get();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 500);
        BackColor = Color.FromArgb(245, 247, 251);
        Font = new Font("Segoe UI", 9.5f);

        var header = new Panel { Dock = DockStyle.Top, Height = 104, BackColor = Color.FromArgb(24, 38, 62) };
        var pic = new PictureBox
        {
            Size = new Size(64, 64),
            Location = new Point(22, 20),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.Transparent
        };
        try { var ico = AppIcon.Get(); if (ico != null) pic.Image = ico.ToBitmap(); } catch { }
        header.Controls.Add(pic);
        header.Controls.Add(new Label
        {
            Text = "PCFish Auto Farmer",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 16f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(102, 20)
        });
        header.Controls.Add(new Label
        {
            Text = L.F("Version {0}", AppInfo.Version),
            ForeColor = Color.FromArgb(160, 210, 235),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(104, 56)
        });

        int y = 124;
        var desc = new Label
        {
            Text = L.T("Windows desktop companion for PC FISH: Taskbar Aquarium — automated breeding and merging cycles, Steam Community Market USD price locks, seasonal watchlist and protected Restricted inventory."),
            ForeColor = Color.FromArgb(55, 70, 90),
            AutoSize = false,
            Bounds = new Rectangle(26, y, 508, 68)
        };
        Controls.Add(desc);
        y += 78;

        var authorTitle = new Label
        {
            Text = L.T("Developer"),
            ForeColor = Color.FromArgb(110, 122, 140),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(26, y)
        };
        Controls.Add(authorTitle);
        y += 20;
        var lnkProfile = new LinkLabel
        {
            Text = L.IsFa
                ? $"سینا  ·  پروفایل گیت‌هاب: github.com/{AppInfo.GitHubHandle}"
                : $"Sina  ·  GitHub profile: github.com/{AppInfo.GitHubHandle}",
            AutoSize = true,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            LinkColor = Color.FromArgb(46, 110, 170),
            ActiveLinkColor = Color.FromArgb(120, 60, 170),
            LinkBehavior = LinkBehavior.HoverUnderline,
            Location = new Point(26, y)
        };
        lnkProfile.LinkClicked += (_, _) => OpenUrl(AppInfo.ProfileUrl);
        Controls.Add(lnkProfile);
        y += 30;

        var lnkRepo = new LinkLabel
        {
            Text = L.IsFa
                ? $"مخزن پروژه: github.com/{AppInfo.GitHubHandle}/PCFishAutoFarmer"
                : $"Project repository: github.com/{AppInfo.GitHubHandle}/PCFishAutoFarmer",
            AutoSize = true,
            LinkColor = Color.FromArgb(46, 110, 170),
            ActiveLinkColor = Color.FromArgb(120, 60, 170),
            LinkBehavior = LinkBehavior.HoverUnderline,
            Location = new Point(26, y)
        };
        lnkRepo.LinkClicked += (_, _) => OpenUrl(AppInfo.RepoUrl);
        Controls.Add(lnkRepo);
        y += 30;

        var btnProfile = new Button
        {
            Text = L.T("Open GitHub Profile"),
            Location = new Point(26, y),
            Size = new Size(170, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(46, 110, 170),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnProfile.FlatAppearance.BorderSize = 0;
        btnProfile.Click += (_, _) => OpenUrl(AppInfo.ProfileUrl);
        var btnRepo = new Button
        {
            Text = L.T("Open Repository"),
            Location = new Point(206, y),
            Size = new Size(150, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(232, 238, 247),
            ForeColor = Color.FromArgb(24, 38, 62),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btnRepo.Click += (_, _) => OpenUrl(AppInfo.RepoUrl);
        Controls.Add(btnProfile);
        Controls.Add(btnRepo);
        y += 42;

        var btnStar = new Button
        {
            Text = L.T("Star on GitHub"),
            Location = new Point(26, y),
            Size = new Size(170, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(214, 150, 20),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnStar.FlatAppearance.BorderSize = 0;
        btnStar.Click += (_, _) => OpenUrl(AppInfo.StarUrl);
        var btnFork = new Button
        {
            Text = L.T("Fork on GitHub"),
            Location = new Point(206, y),
            Size = new Size(150, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(84, 96, 118),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        btnFork.FlatAppearance.BorderSize = 0;
        btnFork.Click += (_, _) => OpenUrl(AppInfo.ForkUrl);
        Controls.Add(btnStar);
        Controls.Add(btnFork);
        y += 46;

        var linkText = new Label
        {
            Text = AppInfo.ProfileUrl + "   ·   " + AppInfo.RepoUrl,
            ForeColor = Color.FromArgb(110, 122, 140),
            Font = new Font("Segoe UI", 8.5f),
            AutoSize = false,
            Bounds = new Rectangle(26, y, 508, 20),
            TextAlign = ContentAlignment.MiddleLeft
        };
        Controls.Add(linkText);
        y += 26;

        var disclaimer = new Label
        {
            Text = L.T("Unofficial community tool. Not affiliated with Steam, Valve or the PC FISH developers. All game names and trademarks belong to their owners."),
            ForeColor = Color.FromArgb(120, 132, 148),
            Font = new Font("Segoe UI", 8.2f),
            AutoSize = false,
            Bounds = new Rectangle(26, y, 508, 40)
        };
        Controls.Add(disclaimer);

        var btnClose = new Button
        {
            Text = L.T("Close"),
            Size = new Size(110, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(46, 160, 67),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            DialogResult = DialogResult.OK,
            UseVisualStyleBackColor = false
        };
        btnClose.FlatAppearance.BorderSize = 0;
        btnClose.Location = new Point(ClientSize.Width - btnClose.Width - 26, ClientSize.Height - btnClose.Height - 18);
        btnClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        Controls.Add(btnClose);
        AcceptButton = btnClose;
        CancelButton = btnClose;

        Controls.Add(header);
        if (L.IsFa)
        {
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
        }
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Logger.Write("LINK: could not open " + url + ": " + ex.Message); }
    }
}
