using System.Diagnostics;
namespace AudioSink;

public sealed class MainForm : Form
{
    readonly List<Pairing> pairings=[];
    readonly Dictionary<Guid,PhoneSession> sessions=[];
    readonly ListView phones=new(){Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,HideSelection=false,MultiSelect=false};
    readonly TextBox address=new(){PlaceholderText="192.168.1.42",Dock=DockStyle.Fill};
    readonly TextBox key=new(){PlaceholderText="32-character pairing key",UseSystemPasswordChar=true,Dock=DockStyle.Fill};
    readonly TextBox nickname=new(){PlaceholderText="Studio phone (optional)",Dock=DockStyle.Fill};
    readonly Label status=new(){AutoSize=true,Text="Start listening on Android, then pair once.",MaximumSize=new(700,0)};
    readonly Label meter=new(){Dock=DockStyle.Fill,Text="48 kHz / 16 bit / stereo\nEncrypted PCM over your local network",AutoSize=true};
    readonly Button pair=new(){Text="Pair phone",AutoSize=true};
    readonly System.Windows.Forms.Timer timer=new(){Interval=400};
    readonly Icon appIcon=AppIcons.Load("app.ico"),trayIcon=AppIcons.Load("tray.ico",SystemInformation.SmallIconSize);
    readonly NotifyIcon tray=new(){Text="Audio Sink — phone outputs",Visible=true};
    bool exiting,disposed;
    static readonly Color Background=Color.FromArgb(24,29,27),Panel=Color.FromArgb(34,41,37),Ink=Color.FromArgb(211,218,202),Green=Color.FromArgb(147,185,134);
    public MainForm(bool loadSaved=true)
    {
        Icon=appIcon;tray.Icon=trayIcon;
        Text="audio_sink / Windows patchbay";ClientSize=new(820,700);MinimumSize=new(720,640);Font=new("Consolas",10);BackColor=Background;ForeColor=Ink;
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new(22),ColumnCount=1,RowCount=8};Controls.Add(layout);
        layout.RowStyles.Add(new(SizeType.Absolute,28));layout.RowStyles.Add(new(SizeType.Absolute,40));layout.RowStyles.Add(new(SizeType.Absolute,52));
        layout.RowStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,48));layout.RowStyles.Add(new(SizeType.Absolute,170));layout.RowStyles.Add(new(SizeType.Absolute,62));layout.RowStyles.Add(new(SizeType.Absolute,48));
        layout.Controls.Add(new Label{Text="JDT / AUDIO      ●  WINDOWS PATCHBAY",AutoSize=true,ForeColor=Green},0,0);
        layout.Controls.Add(new Label{Text="audio_sink",AutoSize=true,Font=new("Consolas",23,FontStyle.Bold)},0,1);
        layout.Controls.Add(new Label{Text="Pair a phone. Select its Audio Sink output in Windows.\nOutputs appear only while the receiver is connected.",AutoSize=true},0,2);
        phones.Columns.Add("PHONE",160);phones.Columns.Add("ADDRESS",145);phones.Columns.Add("CONNECTION / OUTPUT",400);layout.Controls.Add(phones,0,3);
        phones.OwnerDraw=true;phones.DrawColumnHeader+=(_,e)=>{using var brush=new SolidBrush(Panel);e.Graphics.FillRectangle(brush,e.Bounds);TextRenderer.DrawText(e.Graphics,e.Header!.Text,Font,e.Bounds,Green,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);};phones.DrawItem+=(_,e)=>e.DrawDefault=true;phones.DrawSubItem+=(_,e)=>e.DrawDefault=true;
        phones.SizeChanged+=(_,_)=>phones.Columns[2].Width=Math.Max(250,phones.ClientSize.Width-305);
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new(0,6,0,0)};layout.Controls.Add(actions,0,4);
        Button Action(string label,EventHandler click){var b=new Button{Text=label,AutoSize=true};b.Click+=click;actions.Controls.Add(b);return b;}
        Action("Connect / disconnect",async(_,_)=>await Toggle());Action("Forget",async(_,_)=>await Forget());
        Action("Windows sound",(_,_)=>Process.Start(new ProcessStartInfo("ms-settings:sound"){UseShellExecute=true}));
        var inputs=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=4,Padding=new(10),BackColor=Panel};inputs.ColumnStyles.Add(new(SizeType.Absolute,140));inputs.ColumnStyles.Add(new(SizeType.Percent,100));layout.Controls.Add(inputs,0,5);
        void Field(string label,Control control,int row){inputs.Controls.Add(new Label{Text=label,AutoSize=true,Padding=new(0,4,0,0)},0,row);inputs.Controls.Add(control,1,row);}
        Field("Phone IPv4",address,0);Field("Pairing key",key,1);Field("Output name",nickname,2);inputs.Controls.Add(pair,1,3);
        layout.Controls.Add(status,0,6);layout.Controls.Add(meter,0,7);pair.Click+=async(_,_)=>await Pair();
        Style(this);
        var menu=new ContextMenuStrip();menu.Items.Add("Open patchbay",null,(_,_)=>ShowWindow());menu.Items.Add("Quit and remove outputs",null,async(_,_)=>await Quit());tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>ShowWindow();
        FormClosing+=(_,e)=>{if(!exiting){e.Cancel=true;Hide();tray.ShowBalloonTip(1800,"Audio Sink","Streaming continues. Use the tray menu to quit and remove outputs.",ToolTipIcon.Info);}};
        FormClosed+=(_,_)=>{timer.Dispose();tray.Dispose();appIcon.Dispose();trayIcon.Dispose();};
        timer.Tick+=(_,_)=>RefreshRows();timer.Start();
        try {if(loadSaved)pairings.AddRange(PairingStore.Load());foreach(var phone in pairings)Connect(phone);RefreshRows();}
        catch(Exception ex){status.Text="Could not load saved phones: "+ex.Message;pair.Enabled=false;}
    }
    static void Style(Control root){foreach(Control c in root.Controls){c.ForeColor=Ink;if(c is TextBox or ListView)c.BackColor=Background;else if(c is Button b){b.BackColor=Panel;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Color.FromArgb(79,97,78);b.Cursor=Cursors.Hand;}Style(c);}}
    void ShowWindow(){Show();WindowState=FormWindowState.Normal;Activate();}
    Guid? Selected=>phones.SelectedItems.Count==0?null:(Guid)phones.SelectedItems[0].Tag!;
    void RefreshRows(){var selected=Selected;phones.BeginUpdate();phones.Items.Clear();foreach(var p in pairings){sessions.TryGetValue(p.Id,out var session);var row=new ListViewItem(new[]{p.Name,p.Address,session?.Status??"Disconnected"}){Tag=p.Id,ForeColor=session?.Connected==true?Green:Ink};phones.Items.Add(row);row.Selected=p.Id==selected;}phones.EndUpdate();meter.Text=selected.HasValue&&sessions.TryGetValue(selected.Value,out var active)?active.Statistics:"48 kHz / 16 bit / stereo    |    AES-GCM / LAN\nClose window: keep streaming. Tray menu: quit.";}
    void Connect(Pairing p){var session=new PhoneSession(p);sessions.Add(p.Id,session);session.Start();}
    async Task Disconnect(Guid id){if(sessions.Remove(id,out var s))await s.DisposeAsync();}
    async Task Toggle(){if(Selected is not Guid id)return;if(sessions.ContainsKey(id))await Disconnect(id);else Connect(pairings.Single(p=>p.Id==id));RefreshRows();}
    async Task Forget(){if(Selected is not Guid id)return;await Disconnect(id);pairings.RemoveAll(p=>p.Id==id);PairingStore.Save(pairings);RefreshRows();}
    async Task Pair(){pair.Enabled=false;try{
        string host=address.Text.Trim();int port=40100;int colon=host.IndexOf(':');if(colon>=0){port=int.Parse(host[(colon+1)..]);host=host[..colon];}
        string secret=key.Text.Trim();ControlCodec.ParseKey(secret);status.Text="Authenticating receiver…";
        ReceiverIdentity? found=null;for(int i=0;i<3&&found==null;i++)found=await PhonePresence.Check(host,port,secret,CancellationToken.None);
        if(found==null)throw new InvalidOperationException("No authenticated reply. Check IP/key, Listening, Wi-Fi and Android control-protocol update.");
        if(!found.Ready)throw new InvalidOperationException("Receiver found, but audio is not ready. Start listening on Android.");
        string name=nickname.Text.Trim();if(name.Length==0)name=found.Name;if(name.Length==0)name="Android";name=new string(name.Where(c=>!char.IsControl(c)).Take(48).ToArray());
        if(pairings.Any(p=>p.Id!=found.Id&&p.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))name+=" "+found.Id.ToString("N")[..4];
        var saved=Pairing.Create(found,name,host,port,secret);await Disconnect(found.Id);pairings.RemoveAll(p=>p.Id==found.Id);pairings.Add(saved);PairingStore.Save(pairings);Connect(saved);key.Clear();status.Text="Paired. Select Audio Sink - "+name+" in Windows sound settings.";RefreshRows();
    }catch(Exception ex){status.Text=ex.Message;}finally{pair.Enabled=true;}}
    async Task Quit(){if(disposed)return;disposed=true;Enabled=false;timer.Stop();try{foreach(var id in sessions.Keys.ToArray())await Disconnect(id);PhoneEndpoint.CleanupOrphans();}catch(Exception ex){MessageBox.Show("Output cleanup failed: "+ex.Message+"\nRestart Audio Sink to retry cleanup.");}finally{exiting=true;Close();}}
}
