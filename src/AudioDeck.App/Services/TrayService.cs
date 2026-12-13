using System.Windows;
using AudioDeck.Core.Profiles;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace AudioDeck.App.Services;

/// <summary>
/// System tray icon: double-click opens AudioDeck; menu with Mini Mixer, microphone mute,
/// profiles and Exit. Keeps the app reachable while it runs in the background.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Drawing.Icon? _appIcon;

    public TrayService()
    {
        var info = Application.GetResourceStream(new Uri("pack://application:,,,/AudioDeck;component/Assets/AudioDeck.ico"));
        if (info is not null)
        {
            using var stream = info.Stream;
            _appIcon = new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        }

        _icon = new Forms.NotifyIcon
        {
            Icon = _appIcon ?? Drawing.SystemIcons.Application,
            Text = "AudioDeck",
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    public event EventHandler? OpenRequested;

    public event EventHandler? MiniMixerRequested;

    public event EventHandler? ToggleMicRequested;

    public event EventHandler<Guid?>? ProfileRequested;

    public event EventHandler? ExitRequested;

    /// <summary>Rebuilds the menu with the current state (called when it changes).</summary>
    public void Update(bool micAvailable, bool micMuted, IReadOnlyList<AudioProfile> profiles, Guid? activeProfile)
    {
        var menu = new Forms.ContextMenuStrip { Renderer = new DarkRenderer(), ShowImageMargin = false, ShowCheckMargin = true };
        menu.Items.Add(Item(Loc.Get("Tray.Open"), () => OpenRequested?.Invoke(this, EventArgs.Empty), bold: true));
        menu.Items.Add(Item(Loc.Get("View.MiniMixer"), () => MiniMixerRequested?.Invoke(this, EventArgs.Empty)));
        menu.Items.Add(new Forms.ToolStripSeparator());

        var mic = Item(Loc.Get("Tray.MuteMic"), () => ToggleMicRequested?.Invoke(this, EventArgs.Empty));
        mic.Checked = micMuted;
        mic.Enabled = micAvailable;
        menu.Items.Add(mic);

        var profileMenu = new Forms.ToolStripMenuItem(Loc.Get("Nav.Profiles")) { ForeColor = Drawing.Color.FromArgb(236, 238, 244) };
        var none = Item(Loc.Get("Profile.None"), () => ProfileRequested?.Invoke(this, null));
        none.Checked = activeProfile is null;
        profileMenu.DropDownItems.Add(none);
        foreach (var p in profiles)
        {
            var id = p.Id;
            var item = Item(p.Name, () => ProfileRequested?.Invoke(this, id));
            item.Checked = id == activeProfile;
            profileMenu.DropDownItems.Add(item);
        }

        profileMenu.DropDown.Renderer = new DarkRenderer();
        menu.Items.Add(profileMenu);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Item(Loc.Get("Tray.Exit"), () => ExitRequested?.Invoke(this, EventArgs.Empty)));

        var old = _icon.ContextMenuStrip;
        _icon.ContextMenuStrip = menu;
        old?.Dispose();
    }

    public void ShowHint(string title, string text) => _icon.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.None);

    private static Forms.ToolStripMenuItem Item(string text, Action onClick, bool bold = false)
    {
        var item = new Forms.ToolStripMenuItem(text) { ForeColor = Drawing.Color.FromArgb(236, 238, 244) };
        if (bold)
        {
            item.Font = new Drawing.Font(item.Font, Drawing.FontStyle.Bold);
        }

        item.Click += (_, _) => onClick();
        return item;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _appIcon?.Dispose();
    }

    /// <summary>Graphite menu matching the app.</summary>
    private sealed class DarkRenderer : Forms.ToolStripProfessionalRenderer
    {
        public DarkRenderer()
            : base(new DarkColors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Drawing.Color.FromArgb(236, 238, 244) : Drawing.Color.FromArgb(94, 100, 116);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Drawing.Color.FromArgb(146, 152, 168);
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
        {
            using var brush = new Drawing.SolidBrush(Drawing.Color.FromArgb(91, 108, 255));
            var r = e.ImageRectangle;
            e.Graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillEllipse(brush, r.X + (r.Width / 2) - 4, r.Y + (r.Height / 2) - 4, 8, 8);
        }
    }

    private sealed class DarkColors : Forms.ProfessionalColorTable
    {
        private static readonly Drawing.Color Bg = Drawing.Color.FromArgb(28, 32, 41);
        private static readonly Drawing.Color Hover = Drawing.Color.FromArgb(46, 51, 64);
        private static readonly Drawing.Color Line = Drawing.Color.FromArgb(46, 51, 64);

        public override Drawing.Color ToolStripDropDownBackground => Bg;

        public override Drawing.Color MenuBorder => Line;

        public override Drawing.Color MenuItemBorder => Hover;

        public override Drawing.Color MenuItemSelected => Hover;

        public override Drawing.Color MenuItemSelectedGradientBegin => Hover;

        public override Drawing.Color MenuItemSelectedGradientEnd => Hover;

        public override Drawing.Color MenuItemPressedGradientBegin => Hover;

        public override Drawing.Color MenuItemPressedGradientEnd => Hover;

        public override Drawing.Color ImageMarginGradientBegin => Bg;

        public override Drawing.Color ImageMarginGradientMiddle => Bg;

        public override Drawing.Color ImageMarginGradientEnd => Bg;

        public override Drawing.Color CheckBackground => Bg;

        public override Drawing.Color CheckSelectedBackground => Hover;

        public override Drawing.Color CheckPressedBackground => Hover;

        public override Drawing.Color SeparatorDark => Line;

        public override Drawing.Color SeparatorLight => Line;
    }
}
