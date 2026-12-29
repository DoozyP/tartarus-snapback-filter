using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;
sealed class MainForm : Form
{
    readonly MonitorLoop loop = new();
    readonly Route route = new();
    readonly Thread worker;
    readonly Timer timer = new() { Interval = 35 };
    readonly Button toggle = new(), pause = new();
    readonly Label state = new(), detail = new(), info = new();
    bool paused, starting, live, waiting, reconnecting;
    long nextCheck;
    string? lastError;
    static readonly Color green = Color.FromArgb(103, 237, 189), muted = Color.FromArgb(166, 180, 196), amber = Color.FromArgb(253, 166, 106);
    readonly Color panel = Color.FromArgb(29, 37, 48);
    readonly (double t, Vector2 raw, Vector2 clean)[] data = new (double, Vector2, Vector2)[2400];
    int head;
    static Font F(float size, bool bold = false) => new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    Label Put(Label l, string s, int x, int y, int width, int height, Color color, int size, bool bold = false)
    {
        l.Text = s;
        l.SetBounds(x, y, width, height);
        l.ForeColor = color;
        l.Font = F(size, bold);
        l.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(l);
        return l;
    }
    void Btn(Button b, string s, int x, int y, int width, bool primary)
    {
        b.SetBounds(x, y, width, 40);
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.Cursor = Cursors.Hand;
        b.BackColor = primary ? green : panel;
        b.ForeColor = primary ? BackColor : Color.White;
        b.Text = s;
        b.Font = F(14, true);
        Controls.Add(b);
    }
    public MainForm()
    {
        Text = "Tartarus Filter  ·  League of Legends";
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(17, 23, 32);
        ForeColor = Color.White;
        DoubleBuffered = true;
        ClientSize = new Size(720, 494);
        Put(new Label(), "Tartarus V2 Pro", 26, 17, 465, 41, Color.White, 28, true);
        Put(state, "Looking for controller", 438, 23, 254, 29, green, 15, true).TextAlign = ContentAlignment.MiddleRight;
        Put(detail, "Left stick    /    True Analog    /    League of Legends", 28, 57, 655, 25, muted, 15);
        Put(new Label(), "Physical stick", 28, 90, 162, 27, amber, 14, true);
        Put(new Label(), "Filtered stick", 173, 90, 160, 27, green, 14, true);
        Put(new Label(), "Last 1.5 seconds", 467, 90, 225, 27, muted, 14).TextAlign = ContentAlignment.MiddleRight;
        Put(info, "", 28, 345, 664, 68, Color.White, 15);
        Btn(pause, "Freeze graph", 28, 428, 152, false);
        pause.Click += (s, e) => { paused = !paused; pause.Text = paused ? "Resume graph" : "Freeze graph"; };
        var help = new Button();
        Btn(help, "How it works", 192, 428, 158, false);
        help.Click += (s, e) => Help();
        Btn(toggle, Route.Cli == null ? "HidHide setup guide" : "Start for League", 457, 428, 235, true);
        toggle.Click += (s, e) =>
        {
            if (Route.Cli == null)
            {
                Help();
                return;
            }
            if (waiting || live || route.Applied)
            {
                TurnOff();
                return;
            }
            lastError = null;
            waiting = true;
            nextCheck = Environment.TickCount64 + 450;
            loop.WantOutput = true;
            toggle.Text = "Cancel setup";
        };
        worker = new Thread(loop.Run) { IsBackground = true, Name = "Tartarus left stick" };
        timer.Tick += (s, e) => RefreshData();
        if (DeviceDpi != 96)
            Scale(new SizeF(DeviceDpi / 96f, DeviceDpi / 96f));
        Shown += (s, e) => { worker.Start(); timer.Start(); };
        FormClosing += (s, e) =>
        {
            if (starting)
            {
                e.Cancel = true;
                return;
            }
            if (!TurnOff() && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = MessageBox.Show(this, "The HidHide rule could not be cleared. Close anyway and turn off device hiding in the HidHide Configuration Client?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes;
                if (e.Cancel)
                    return;
            }
            timer.Stop();
            loop.Stop = true;
            if (worker.IsAlive)
                worker.Join(1800);
        };
    }
    bool TurnOff()
    {
        try
        {
            route.Stop();
            live = false;
            waiting = false;
            reconnecting = false;
            loop.WantOutput = false;
            toggle.Text = Route.Cli == null ? "HidHide setup guide" : "Start for League";
            return true;
        }
        catch (Exception ex)
        {
            toggle.Text = "Retry cleanup";
            MessageBox.Show(this, ex.Message, Text);
            return false;
        }
    }
    void Help()
    {
        string text = "In Synapse, choose True Analog and Left Stick. Before entering a game, click Start for League. Disconnect the Tartarus USB cable and wait until this app says Player 1 reserved. Plug the Tartarus back in and wait for Active for League.\n\nKeep the app open or minimized. Try Directional Movement in Practice Tool first. Stop the filter after leaving the game. HidHide restricts the original stick in League only. Other apps may see both controllers.\n\nThe orange line is the physical signal. Green is the filtered stick. Freeze the graph after a flick to see the rebound. Held reversals can take about 17 ms longer.\n\nClosing normally restores the temporary rule. If the app quits unexpectedly, open it and complete setup again, then stop the filter. You can also disable device hiding in HidHide.";
        if (Route.Cli == null)
        {
            text += "\n\nHidHide is missing. Install it only if you want to use the filter in League. Restart Windows after installation, then reopen this app. Open the official HidHide release page?";
            if (MessageBox.Show(this, text, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo("https://github.com/nefarius/HidHide/releases/latest") { UseShellExecute = true });
        }
        else
            MessageBox.Show(this, text, Text);
    }
    void RefreshData()
    {
        if (!starting && loop.Error != null)
        {
            var message = loop.Error;
            loop.Error = null;
            if (live || waiting)
                TurnOff();
            lastError = message;
        }
        if (live && loop.Slot < 0 && !reconnecting)
            reconnecting = true;
        if ((waiting || reconnecting) && loop.OutSlot == 0 && loop.Slot > 0 && !starting && Environment.TickCount64 >= nextCheck)
        {
            starting = true;
            try
            {
                var devices = Route.Devices();
                if (reconnecting && route.Applied)
                    route.Stop();
                route.Start(devices);
                live = true;
                waiting = false;
                reconnecting = false;
                toggle.Text = "Stop for League";
                lastError = null;
            }
            catch (Exception ex)
            {
                TurnOff();
                lastError = ex.Message;
            }
            finally { starting = false; }
        }
        if ((waiting || reconnecting) && loop.Slot < 0)
            nextCheck = Environment.TickCount64 + 1100;
        state.Text = starting ? "Connecting…" : (waiting || reconnecting) ? (loop.OutSlot < 0 ? "Free up player 1" : loop.Slot < 0 ? "Player 1 reserved" : "Connecting…") : loop.Slot < 0 ? "Waiting for stick" : live ? "Active for League" : "Preview only";
        state.ForeColor = loop.Slot < 0 || waiting ? amber : green;
        info.Text = lastError ?? ((waiting || reconnecting) ? (loop.OutSlot < 0 ?
            "Unplug the Tartarus USB cable and any other controllers. Keep this app open and wait for “Player 1 reserved” before reconnecting." :
            loop.Slot < 0 ? "Plug the Tartarus back in now. The filtered controller has the first slot. Wait for “Active for League” before entering Practice Tool." : "Checking the controller assignment for League…") :
            loop.Slot < 0 ? "Connect one Tartarus V2 Pro. In Synapse, choose True Analog and Left Stick." :
            live ? "Keep this window open or minimized while playing. Use Directional Movement in League. Stop the filter after you leave the game." :
            Route.Cli == null ? "Preview only. Flick the stick and freeze the graph to check the rebound. To send filtered movement to League, install HidHide and restart Windows." :
            "Start before entering Practice Tool. This creates a virtual pad and temporarily hides the original controller from League. Leave the filter open while playing.");
        if (paused || WindowState == FormWindowState.Minimized)
            return;
        lock (loop.Gate)
        {
            Array.Copy(loop.Samples, data, data.Length);
            head = loop.Head;
        }
        Invalidate(new Rectangle(0, ClientSize.Height * 119 / 494, ClientSize.Width, ClientSize.Height * 223 / 494));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.ScaleTransform(ClientSize.Width / 720f, ClientSize.Height / 494f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var bg = new SolidBrush(panel);
        using var m = new SolidBrush(muted);
        using var font = F(13, true);
        using var grid = new Pen(Color.FromArgb(54, 66, 80), 1);
        using var center = new Pen(Color.FromArgb(90, 105, 120), 1);
        using var raw = new Pen(amber, 3.5f);
        using var clean = new Pen(green, 1.8f);
        int n = data.Length;
        var end = data[(head + n - 1) % n].t;
        for (int row = 0; row < 2; row++)
        {
            int y = 175 + row * 109;
            g.FillRectangle(bg, 28, y - 50, 664, 100);
            g.DrawString(row == 0 ? "X" : "Y", font, m, 40, y - 9);
            for (int i = 0; i < 7; i++)
                g.DrawLine(grid, 69 + i * 101, y - 41, 69 + i * 101, y + 41);
            g.DrawLine(center, 69, y, 675, y);
            for (int kind = 0; kind < 2; kind++)
            {
                PointF? previous = null;
                for (int i = 0; i < n; i++)
                {
                    var pt = data[(head + i) % n];
                    if (pt.t < end - 1500 || pt.t <= 0)
                        continue;
                    var v = kind == 0 ? pt.raw : pt.clean;
                    var q = new PointF(675 - (float)(end - pt.t) * .404f, y - (row == 0 ? v.X : v.Y) * 40);
                    if (previous.HasValue)
                        g.DrawLine(kind == 0 ? raw : clean, previous.Value, q);
                    previous = q;
                }
            }
        }
    }
}
