using System.Diagnostics;

namespace AudioSink;

public sealed class MainForm : Form
{
    private readonly TextBox host = new() { PlaceholderText = "e.g. 192.168.1.42", Dock = DockStyle.Fill };
    private readonly TextBox key = new() { PlaceholderText = "32-character key from the Android app", Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly ComboBox source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly Button start = new() { Text = "Start streaming", AutoSize = true };
    private readonly Button refresh = new() { Text = "Refresh devices", AutoSize = true };
    private readonly Label status = new() { Text = "Stopped", AutoSize = true, MaximumSize = new Size(610,0) };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 500 };
    private AudioSender? sender;
    private bool closing;

    public MainForm()
    {
        Text = "Audio Sink — Windows sender"; ClientSize = new Size(700,640); MinimumSize = new Size(640,550);
        Font = new Font("Segoe UI",10); BackColor = Color.FromArgb(248,249,251);
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, AutoScroll = true };
        Controls.Add(panel);
        void Add(Control c) { panel.Controls.Add(c,0,panel.RowCount++); c.Margin = new Padding(0,0,0,12); }
        Add(new Label { Text = "Play PC audio on Android", AutoSize = true, Font = new Font(Font.FontFamily,19,FontStyle.Bold) });
        Add(new Label { Text = "Start listening on your phone, then enter its address and pairing key.", AutoSize = true });
        Add(new Label { Text = "Phone IPv4 address", AutoSize = true }); Add(host);
        Add(new Label { Text = "Pairing key", AutoSize = true }); Add(key);
        Add(new Label { Text = "Windows audio source", AutoSize = true }); Add(source);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.Add(start); buttons.Controls.Add(refresh);
        var settings = new Button { Text = "Windows sound settings",AutoSize = true }; buttons.Controls.Add(settings);
        Add(buttons); Add(status);
        Add(new Label { Text = "For a dedicated sound output: install VAC Lite, make its playback endpoint the Windows default, and select its Input here. Mirror output sends audio already playing on an existing speaker device.", AutoSize = true, MaximumSize = new Size(600,0) });
        Add(new Label { Text = "Stereo · 48 kHz · encrypted LAN audio · UDP 40100",AutoSize = true });
        refresh.Click += (_,_) => ReloadSources();
        settings.Click += (_,_) => Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true });
        start.Click += async (_,_) => await Toggle();
        timer.Tick += (_,_) => { if (sender != null) status.Text = sender.Status; }; timer.Start();
        FormClosing += async (_,args) => {
            if (closing || sender == null) return;
            args.Cancel = true; closing = true; timer.Stop();
            await Stop(); Close();
        };
        FormClosed += (_,_) => timer.Dispose();
        ReloadSources();
    }
    private void ReloadSources()
    {
        try
        {
            source.DataSource = AudioSender.Sources();
            // Prefer a virtual cable; never silently select a physical microphone.
            int recommended = -1;
            for (int i=0;i<source.Items.Count;i++)
                if (source.Items[i] is AudioSource s && !s.Loopback && (s.Name.Contains("Virtual Cable",StringComparison.OrdinalIgnoreCase) || s.Name.Contains("CABLE Output",StringComparison.OrdinalIgnoreCase))) { recommended=i; break; }
            source.SelectedIndex = recommended;
            status.Text = recommended >= 0 ? "Virtual cable found. Ready to pair." : "Select an audio source. Install VAC Lite for a dedicated Windows sound output.";
        }
        catch (Exception ex) { status.Text = "Could not list audio devices: " + ex.Message; }
    }
    private async Task Toggle()
    {
        start.Enabled = false;
        try
        {
            if (sender != null) { await Stop(); return; }
            if (source.SelectedItem is not AudioSource selected) throw new ArgumentException("Select an audio source first.");
            sender = new AudioSender();
            sender.Start(selected,host.Text.Trim(),key.Text.Trim());
            host.Enabled = key.Enabled = source.Enabled = refresh.Enabled = false;
            start.Text = "Stop streaming";
        }
        catch (Exception ex) { await Stop(); status.Text = ex.Message; }
        finally { start.Enabled = true; }
    }
    private async Task Stop()
    {
        var active = sender; sender = null;
        if (active != null) await active.DisposeAsync();
        host.Enabled = key.Enabled = source.Enabled = refresh.Enabled = true;
        start.Text = "Start streaming"; status.Text = "Stopped";
    }
}
