using System.Buffers.Binary;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SNMultiPiP;
internal static class Program
{
    public const string Origin = "chrome-extension://ikcbjmnbehggkcaahhomgmeiichcknak/";
    [STAThread]
    static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length == 1 && args[0] == "--self-test") return SelfTest();
        if (args.Length == 0 || !string.Equals(args[0], Origin, StringComparison.Ordinal)) return 2;
        using var host = new Host(Console.OpenStandardInput(), Console.OpenStandardOutput());
        var keyboard=new PreviewKeyboardFilter();Application.AddMessageFilter(keyboard);
        try{Application.Run(host);}finally{Application.RemoveMessageFilter(keyboard);}
        return 0;
    }
    private static int SelfTest()
    {
        var r = PreviewSurface.Fit(new Size(1920,1080),new Rectangle(0,0,400,300));
        if (Math.Abs(r.Height-225)>.01 || Math.Abs(r.Width-400)>.01) return 3;
        var c=PreviewSurface.Normalize(new Point(100,100),new Point(300,200),r);
        if (Math.Abs(c.Width-.5)>.01 || Math.Abs(c.X-.25)>.01) return 4;
        if (!PreviewSurface.Normalize(new Point(0,0),new Point(1,1),r).IsEmpty) return 5;
        using var first=new Preview(1,1,null); using var second=new Preview(2,2,null);
        using var sample=new Bitmap(24,16); using(var g=Graphics.FromImage(sample))g.Clear(Color.Blue);
        using var ms=new MemoryStream(); sample.Save(ms,ImageFormat.Jpeg);
        var frame=Convert.ToBase64String(ms.ToArray());
        if(!first.Receive(frame)||!second.Receive(frame)||!first.TopMost||!second.TopMost) return 6;
        var commands=new List<string>();var other=new List<string>();
        first.TransportRequested+=commands.Add;second.TransportRequested+=other.Add;
        first.ReturnRequested+=()=>commands.Add("return");
        first.Show();second.Show();Application.DoEvents();
        foreach(var name in new[]{"back10","toggle","forward10","return"}){
            if(first.Controls.Find(name,true).SingleOrDefault() is not Button button) return 7;
            button.PerformClick();
        }
        if(!commands.SequenceEqual(new[]{"back10","toggle","forward10","return"})||other.Count!=0)return 8;
        commands.Clear();
        if(!PreviewKeyboardFilter.Route(first,Keys.Left,Keys.None,true,false)||
           !PreviewKeyboardFilter.Route(first,Keys.Right,Keys.None,true,false)||
           !PreviewKeyboardFilter.Route(first,Keys.Space,Keys.None,true,false)||
           !PreviewKeyboardFilter.Route(first,Keys.Space,Keys.None,true,true)||
           !PreviewKeyboardFilter.Route(first,Keys.Space,Keys.None,false,false)||
           PreviewKeyboardFilter.Route(first,Keys.Space,Keys.Control,true,false)||
           PreviewKeyboardFilter.Route(first,Keys.A,Keys.None,true,false)||
           !PreviewKeyboardFilter.Route(second,Keys.Space,Keys.None,true,false))return 19;
        if(!commands.SequenceEqual(new[]{"back10","forward10","toggle"})||!other.SequenceEqual(new[]{"toggle"}))return 20;
        first.Activate();Application.DoEvents();
        var keyFilter=new PreviewKeyboardFilter();
        if(Form.ActiveForm==first){
            var focused=first.Controls.Find("toggle",true).Single();focused.Focus();
            var msg=Message.Create(focused.Handle,0x0100,(IntPtr)Keys.Right,IntPtr.Zero);
            if(!keyFilter.PreFilterMessage(ref msg)||commands.Last()!="forward10")return 21;
            var inactive=Message.Create(second.Handle,0x0100,(IntPtr)Keys.Left,IntPtr.Zero);
            if(keyFilter.PreFilterMessage(ref inactive)||other.Count!=1)return 22;
        }
        first.ReportStatus("Paused");
        if(first.Controls.Find("mediaStatus",true).SingleOrDefault()?.Text!="Paused")return 9;
        if(second.Controls.Find("mediaStatus",true).SingleOrDefault()?.Text=="Paused")return 10;
        var group=new List<Preview>{first,second};
        foreach(var v in group){v.BeforeExpand+=p=>PreviewGroup.PrepareExpand(p,group);v.LayoutChanged+=()=>PreviewGroup.Update(group);}
        var old=first.Bounds;var small=second.Bounds;
        second.SetPinPreference(false);if(second.TopMost)return 11;
        if(first.Controls.Find("expand",true).SingleOrDefault() is not Button expand)return 12;
        expand.PerformClick();Application.DoEvents();
        if(!first.Expanded||first.Bounds!=Screen.FromControl(first).WorkingArea||second.Bounds!=small||!second.TopMost||!PreviewGroup.IsAbove(second,first))return 13;
        first.Activate();Application.DoEvents();if(!PreviewGroup.IsAbove(second,first))return 14;
        using var third=new Preview(3,3,null);group.Add(third);third.Show();PreviewGroup.Update(group);Application.DoEvents();if(!PreviewGroup.IsAbove(third,first))return 15;
        expand.PerformClick();Application.DoEvents();if(first.Expanded||first.Bounds!=old||second.TopMost)return 16;
        first.ToggleExpanded();second.ToggleExpanded();Application.DoEvents();
        if(first.Expanded||!second.Expanded||!PreviewGroup.IsAbove(first,second))return 17;
        group.Remove(second);second.Close();PreviewGroup.Update(group);if(first.IsDisposed||!first.Visible||first.Expanded||third.IsDisposed)return 18;
        group.Clear();third.Close();first.Close();
        return 0;
    }
}
internal sealed class Host : ApplicationContext
{
    private readonly Stream input, output;
    private readonly Control dispatcher=new();
    private readonly Dictionary<int,Preview> windows=new();
    private int ordinal;
    private bool ending;
    public Host(Stream input,Stream output)
    {
        this.input=input;this.output=output;
        _ = dispatcher.Handle; // Create a UI-thread message target even before the first window.
        _=Task.Run(ReadLoop);
    }
    private async Task ReadLoop()
    {
        try {
            var header=new byte[4];
            while(true){
                await input.ReadExactlyAsync(header);
                var len=BinaryPrimitives.ReadUInt32LittleEndian(header);
                if(len==0||len>2*1024*1024)break;
                var body=new byte[(int)len];await input.ReadExactlyAsync(body);
                using var msg=JsonDocument.Parse(body);
                if(msg.RootElement.ValueKind!=JsonValueKind.Object)continue;
                var clone=msg.RootElement.Clone();dispatcher.Invoke(()=>Handle(clone));
            }
        }catch(EndOfStreamException){}catch(IOException){}catch(JsonException){}catch(InvalidOperationException){}finally{try{dispatcher.BeginInvoke(Shutdown);}catch{}}
    }
    private void Send(object message)
    {
        if(ending)return;
        try{var bytes=JsonSerializer.SerializeToUtf8Bytes(message);if(bytes.Length>1024*1024)return;
            Span<byte> header=stackalloc byte[4];BinaryPrimitives.WriteUInt32LittleEndian(header,(uint)bytes.Length);
            output.Write(header);output.Write(bytes);output.Flush();
        }catch(IOException){Shutdown();}catch(ObjectDisposedException){Shutdown();}
    }
    private void Handle(JsonElement message)
    {
        if(ending||!message.TryGetProperty("tabId",out var id)||id.ValueKind!=JsonValueKind.Number||!id.TryGetInt32(out int tabId)||!message.TryGetProperty("type",out var t)||t.ValueKind!=JsonValueKind.String)return;
        switch(t.GetString()){
            case "open":
                if(windows.ContainsKey(tabId)||windows.Count>=6)return;
                RectangleF? crop=null;
                if(message.TryGetProperty("crop",out var raw)&&raw.ValueKind==JsonValueKind.Object){
                    if(raw.TryGetProperty("x",out var x)&&x.TryGetSingle(out var a)&&raw.TryGetProperty("y",out var y)&&y.TryGetSingle(out var b)&&raw.TryGetProperty("w",out var w)&&w.TryGetSingle(out var c)&&raw.TryGetProperty("h",out var h)&&h.TryGetSingle(out var d)&&float.IsFinite(a)&&float.IsFinite(b)&&float.IsFinite(c)&&float.IsFinite(d)&&a>=0&&b>=0&&c>.02f&&d>.02f&&a+c<=1.00001f&&b+d<=1.00001f)crop=new(a,b,c,d);
                }
                var view=new Preview(tabId,++ordinal,crop);windows.Add(tabId,view);
                if(message.TryGetProperty("mediaStatus",out var mediaStatus)&&mediaStatus.ValueKind==JsonValueKind.String&&mediaStatus.GetString() is {Length:<80} initial)view.ReportStatus(initial);
                view.TransportRequested+=command=>Send(new{type="transport",tabId,command});
                view.ReturnRequested+=()=>Send(new{type="return",tabId});
                view.BeforeExpand+=p=>PreviewGroup.PrepareExpand(p,windows.Values);
                view.LayoutChanged+=()=>PreviewGroup.Update(windows.Values);
                view.FormClosed+=(_,_)=>{if(windows.Remove(tabId))Send(new{type="stop",tabId});PreviewGroup.Update(windows.Values);};view.Show();PreviewGroup.Update(windows.Values);break;
            case "transportStatus":
                if(windows.TryGetValue(tabId,out var controlled)&&message.TryGetProperty("message",out var m)&&m.ValueKind==JsonValueKind.String&&m.GetString() is {Length:<80} status)controlled.ReportStatus(status);
                break;
            case "close":
                if(windows.Remove(tabId,out var p)){p.Close();p.Dispose();PreviewGroup.Update(windows.Values);}break;
            case "frame":
                bool rendered=false;
                if(windows.TryGetValue(tabId,out var preview)&&message.TryGetProperty("jpeg",out var jpeg)&&jpeg.ValueKind==JsonValueKind.String){var s=jpeg.GetString();if(s is {Length:>0 and <1500000})rendered=preview.Receive(s);}
                Send(new{type="ack",tabId,rendered});break;
        }
    }
    private void Shutdown(){if(ending)return;ending=true;var all=windows.Values.ToList();windows.Clear();foreach(var window in all){window.Close();window.Dispose();}ExitThread();}
    protected override void Dispose(bool disposing){if(disposing){dispatcher.Dispose();input.Dispose();output.Dispose();}base.Dispose(disposing);}
}
// Manage z-order without ownership (closing a large preview must never close small ones).
internal static class PreviewGroup
{
    private static readonly IntPtr HWND_TOPMOST=new(-1);
    private const uint SWP_NOSIZE=0x0001,SWP_NOMOVE=0x0002,SWP_NOACTIVATE=0x0010,SWP_NOOWNERZORDER=0x0200;
    [DllImport("user32.dll",SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd,IntPtr hWndInsertAfter,int X,int Y,int cx,int cy,uint uFlags);
    [DllImport("user32.dll")]private static extern IntPtr GetWindow(IntPtr hWnd,uint uCmd);
    internal static bool IsAbove(Preview upper,Preview lower){
        if(!upper.IsHandleCreated||!lower.IsHandleCreated)return false;
        // GW_HWNDPREV moves upward in the Z-order. No other windows are modified.
        IntPtr h=lower.Handle;
        for(int i=0;i<4096;i++){h=GetWindow(h,3);if(h==IntPtr.Zero)return false;if(h==upper.Handle)return true;}
        return false;
    }
    internal static void PrepareExpand(Preview target,IEnumerable<Preview> group){
        foreach(var other in group.ToArray())if(other!=target&&other.Expanded)other.RestoreSize();
    }
    internal static void Update(IEnumerable<Preview> group){
        var all=group.Where(p=>!p.IsDisposed&&!p.Disposing).ToArray();
        var expanded=all.FirstOrDefault(p=>p.Expanded);
        foreach(var p in all)p.ApplyOverlay(expanded!=null&&p!=expanded);
        if(expanded==null||!expanded.IsHandleCreated)return;
        foreach(var p in all)
            if(p!=expanded&&p.Visible&&p.IsHandleCreated&&!IsAbove(p,expanded))
                SetWindowPos(p.Handle,HWND_TOPMOST,0,0,0,0,SWP_NOSIZE|SWP_NOMOVE|SWP_NOACTIVATE|SWP_NOOWNERZORDER);
    }
}
// App-local message filter: handle keys before focused buttons/checkboxes
// can consume them. Never registers global keyboard hooks or shortcuts.
internal sealed class PreviewKeyboardFilter : IMessageFilter
{
    internal static string? Command(Keys key,Keys modifiers)
    {
        if((modifiers&(Keys.Control|Keys.Shift|Keys.Alt))!=0)return null;
        return key switch{Keys.Space=>"toggle",Keys.Left=>"back10",Keys.Right=>"forward10",_=>null};
    }
    internal static bool Route(Preview preview,Keys key,Keys modifiers,bool down,bool repeat)
    {
        var command=Command(key,modifiers);if(command==null)return false;
        if(down&&!repeat)preview.SendTransport(command);return true;
    }
    public bool PreFilterMessage(ref Message m)
    {
        const int WM_KEYDOWN=0x0100,WM_KEYUP=0x0101;
        if(m.Msg!=WM_KEYDOWN&&m.Msg!=WM_KEYUP)return false;
        // A message must belong to the currently active floating preview.
        if(Control.FromChildHandle(m.HWnd)?.FindForm() is not Preview preview||Form.ActiveForm!=preview)return false;
        return Route(preview,(Keys)m.WParam.ToInt64(),Control.ModifierKeys,m.Msg==WM_KEYDOWN,(m.LParam.ToInt64()&(1L<<30))!=0);
    }
}
internal sealed class Preview : Form
{
    private readonly PreviewSurface surface;
    private readonly Label mediaStatus;
    private readonly Button expandButton;
    private Rectangle restoredBounds;
    private bool pinnedPreference=true,overlayMode,layoutQueued;
    public bool Expanded {get;private set;}
    public event Action<Preview>? BeforeExpand;
    public event Action? LayoutChanged;
    public event Action<string>? TransportRequested;
    public event Action? ReturnRequested;
    public void ReportStatus(string status)=>mediaStatus.Text=status;
    internal void SendTransport(string command){ReportStatus("…");TransportRequested?.Invoke(command);}
    public Preview(int tabId,int ordinal,RectangleF? crop)
    {
        Text=$"SN MultiPiP • Tab {ordinal}";TopMost=true;ShowInTaskbar=false;
        FormBorderStyle=FormBorderStyle.SizableToolWindow;StartPosition=FormStartPosition.Manual;
        MinimumSize=new Size(380,235);ClientSize=new Size(440,345);AutoScaleMode=AutoScaleMode.Dpi;MaximizeBox=true;MinimizeBox=false;
        var area=Screen.PrimaryScreen?.WorkingArea??new Rectangle(0,0,1280,720);
        Location=new Point(Math.Max(area.Left,area.Right-Width-18-((ordinal-1)%3)*35),Math.Max(area.Top,area.Top+40+((ordinal-1)%4)*45));
        surface=new PreviewSurface{Dock=DockStyle.Fill,Crop=crop??new RectangleF(0,0,1,1)};
        var controls=new TableLayoutPanel{Dock=DockStyle.Bottom,Height=105,ColumnCount=1,RowCount=3,Padding=new Padding(5,2,5,2)};
        controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<3;i++)controls.RowStyles.Add(new RowStyle(SizeType.Percent,100f/3));
        FlowLayoutPanel Row()=>new(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,Padding=System.Windows.Forms.Padding.Empty,Margin=System.Windows.Forms.Padding.Empty,WrapContents=false};
        Button ControlButton(string name,string title,string hint,Action action){
            var b=new Button{Name=name,Text=title,AutoSize=true,Margin=new Padding(3,3,3,3),AccessibleName=hint};
            b.Click+=(_,_)=>action();return b;
        }
        var toolbar=Row();var rewind=ControlButton("back10","−10s","Seek back ten seconds (Left Arrow)",()=>SendTransport("back10"));
        var play=ControlButton("toggle","Play / Pause","Play or pause video (Space)",()=>SendTransport("toggle"));
        var forward=ControlButton("forward10","+10s","Seek forward ten seconds (Right Arrow)",()=>SendTransport("forward10"));
        toolbar.Controls.AddRange([rewind,play,forward]);
        var backRow=Row();var back=ControlButton("return","↩ Back to Tab","Return to original Chrome tab",()=>ReturnRequested?.Invoke());
        expandButton=ControlButton("expand","Full Screen","Fill display with other previews above",ToggleExpanded);
        mediaStatus=new Label{Name="mediaStatus",AutoSize=false,AutoEllipsis=true,Text="Ready",Size=new Size(125,25),TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(5,3,0,0)};
        backRow.Controls.AddRange([back,expandButton,mediaStatus]);
        var row=Row();
        var cropButton=new Button{Text="Crop video",AutoSize=true};var reset=new Button{Text="Reset",AutoSize=true};var pin=new CheckBox{Text="Always on top",AutoSize=true,Checked=true,Margin=new Padding(8,7,0,0)};
        cropButton.Click+=(_,_)=>surface.BeginCrop();reset.Click+=(_,_)=>surface.ResetCrop();pin.CheckedChanged+=(_,_)=>SetPinPreference(pin.Checked);
        surface.CropChanged+=()=>cropButton.Text=surface.Selecting?"Drag area…":"Crop video";
        row.Controls.AddRange([cropButton,reset,pin]);
        controls.Controls.Add(toolbar,0,0);controls.Controls.Add(backRow,0,1);controls.Controls.Add(row,0,2);
        Controls.Add(surface);Controls.Add(controls);
    }
    internal void SetPinPreference(bool pinned){pinnedPreference=pinned;ApplyOverlay(overlayMode);LayoutChanged?.Invoke();}
    internal void ApplyOverlay(bool overlay){
        overlayMode=overlay&&!Expanded;bool desired=pinnedPreference||overlayMode;
        if(TopMost!=desired)TopMost=desired;
    }
    public void ToggleExpanded(){
        if(Expanded){RestoreSize();return;}
        BeforeExpand?.Invoke(this);restoredBounds=Bounds;
        var area=Screen.FromControl(this).WorkingArea;
        Expanded=true;expandButton.Text="Restore";ApplyOverlay(false);LayoutChanged?.Invoke();
        Bounds=area;QueueLayoutUpdate();
    }
    public void RestoreSize(){
        if(!Expanded)return;Expanded=false;expandButton.Text="Full Screen";
        Bounds=restoredBounds;ApplyOverlay(false);LayoutChanged?.Invoke();
    }
    private void QueueLayoutUpdate(){
        if(!Expanded||layoutQueued||!IsHandleCreated||IsDisposed)return;
        layoutQueued=true;
        BeginInvoke((Action)(()=>{layoutQueued=false;if(Expanded&&!IsDisposed)LayoutChanged?.Invoke();}));
    }
    protected override void OnActivated(EventArgs e){base.OnActivated(e);QueueLayoutUpdate();}
    protected override void WndProc(ref Message m){
        // Intercept maximize/restore so no isolated fullscreen or hidden sibling previews.
        const int WM_SYSCOMMAND=0x0112,SC_MAXIMIZE=0xF030,SC_RESTORE=0xF120,WM_WINDOWPOSCHANGED=0x0047;
        if(m.Msg==WM_SYSCOMMAND){
            int command=(int)(m.WParam.ToInt64()&0xfff0L);
            if(command==SC_MAXIMIZE||(command==SC_RESTORE&&Expanded)){ToggleExpanded();return;}
        }
        base.WndProc(ref m);
        if(m.Msg==WM_WINDOWPOSCHANGED)QueueLayoutUpdate();
    }
    public bool Receive(string jpeg){try{var bytes=Convert.FromBase64String(jpeg);using var stream=new MemoryStream(bytes);using var image=Image.FromStream(stream,true,true);if(image.Width<1||image.Height<1||image.Width>1920||image.Height>1080)return false;surface.Receive(new Bitmap(image));return true;}catch(ArgumentException){return false;}catch(FormatException){return false;}catch(OutOfMemoryException){return false;}}
}
internal sealed class PreviewSurface : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal RectangleF Crop {get;set;}=new(0,0,1,1);
    public bool Selecting {get;private set;}
    public event Action? CropChanged;
    private Bitmap? frame;private Point start,end;private bool dragging;private RectangleF display;
    public PreviewSurface(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);BackColor=Color.Black;}
    public void Receive(Bitmap bitmap){var old=frame;frame=bitmap;old?.Dispose();Invalidate();}
    internal static RectangleF Fit(Size source,Rectangle bounds){if(source.Width<=0||source.Height<=0||bounds.Width<=0||bounds.Height<=0)return RectangleF.Empty;float f=Math.Min(bounds.Width/(float)source.Width,bounds.Height/(float)source.Height);float w=source.Width*f,h=source.Height*f;return new(bounds.X+(bounds.Width-w)/2,bounds.Y+(bounds.Height-h)/2,w,h);}
    internal static RectangleF Normalize(Point a,Point b,RectangleF displayed){var raw=RectangleF.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));var r=RectangleF.Intersect(raw,displayed);if(r.Width<8||r.Height<8||displayed.Width<=0||displayed.Height<=0)return RectangleF.Empty;return new((r.X-displayed.X)/displayed.Width,(r.Y-displayed.Y)/displayed.Height,r.Width/displayed.Width,r.Height/displayed.Height);}
    protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.Clear(Color.Black);if(frame is null){TextRenderer.DrawText(e.Graphics,"Waiting for video…",Font,ClientRectangle,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;}
        var area=Selecting?new RectangleF(0,0,1,1):Crop;
        RectangleF source=new(area.X*frame.Width,area.Y*frame.Height,area.Width*frame.Width,area.Height*frame.Height);
        source=RectangleF.Intersect(source,new(0,0,frame.Width,frame.Height));if(source.Width<=0||source.Height<=0)return;
        display=Fit(new Size((int)Math.Ceiling(source.Width),(int)Math.Ceiling(source.Height)),ClientRectangle);
        e.Graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;e.Graphics.DrawImage(frame,display,source,GraphicsUnit.Pixel);
        if(Selecting){using var pen=new Pen(Color.Cyan,2);e.Graphics.DrawRectangle(pen,display.X,display.Y,display.Width,display.Height);if(dragging){var raw=RectangleF.FromLTRB(Math.Min(start.X,end.X),Math.Min(start.Y,end.Y),Math.Max(start.X,end.X),Math.Max(start.Y,end.Y));var r=RectangleF.Intersect(raw,display);using var brush=new SolidBrush(Color.FromArgb(60,Color.Cyan));e.Graphics.FillRectangle(brush,r);e.Graphics.DrawRectangle(pen,r.X,r.Y,r.Width,r.Height);}}
    }
    public void BeginCrop(){if(frame is null)return;Selecting=true;dragging=false;Invalidate();CropChanged?.Invoke();}
    public void ResetCrop(){Crop=new(0,0,1,1);Selecting=false;dragging=false;Invalidate();CropChanged?.Invoke();}
    protected override void OnMouseDown(MouseEventArgs e){if(Selecting&&display.Contains(e.Location)){start=end=e.Location;dragging=true;Capture=true;Invalidate();}base.OnMouseDown(e);}
    protected override void OnMouseMove(MouseEventArgs e){if(dragging){end=e.Location;Invalidate();}base.OnMouseMove(e);}
    protected override void OnMouseUp(MouseEventArgs e){if(dragging){dragging=false;Capture=false;end=e.Location;var r=Normalize(start,end,display);if(!r.IsEmpty){Crop=r;Selecting=false;}Invalidate();CropChanged?.Invoke();}base.OnMouseUp(e);}
    protected override void Dispose(bool disposing){if(disposing){frame?.Dispose();frame=null;}base.Dispose(disposing);}
}
