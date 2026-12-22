using System.Buffers.Binary;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;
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
        Application.Run(host);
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
        if(ending||!message.TryGetProperty("tabId",out var id)||!id.TryGetInt32(out int tabId)||!message.TryGetProperty("type",out var t)||t.ValueKind!=JsonValueKind.String)return;
        switch(t.GetString()){
            case "open":
                if(windows.ContainsKey(tabId)||windows.Count>=6)return;
                RectangleF? crop=null;
                if(message.TryGetProperty("crop",out var raw)&&raw.ValueKind==JsonValueKind.Object){
                    if(raw.TryGetProperty("x",out var x)&&x.TryGetSingle(out var a)&&raw.TryGetProperty("y",out var y)&&y.TryGetSingle(out var b)&&raw.TryGetProperty("w",out var w)&&w.TryGetSingle(out var c)&&raw.TryGetProperty("h",out var h)&&h.TryGetSingle(out var d)&&float.IsFinite(a)&&float.IsFinite(b)&&float.IsFinite(c)&&float.IsFinite(d)&&a>=0&&b>=0&&c>.02f&&d>.02f&&a+c<=1.00001f&&b+d<=1.00001f)crop=new(a,b,c,d);
                }
                var view=new Preview(tabId,++ordinal,crop);windows.Add(tabId,view);
                view.FormClosed+=(_,_)=>{if(windows.Remove(tabId))Send(new{type="stop",tabId});};view.Show();break;
            case "close":
                if(windows.Remove(tabId,out var p)){p.Close();p.Dispose();}break;
            case "frame":
                bool rendered=false;
                if(windows.TryGetValue(tabId,out var preview)&&message.TryGetProperty("jpeg",out var jpeg)&&jpeg.ValueKind==JsonValueKind.String){var s=jpeg.GetString();if(s is {Length:>0 and <1500000})rendered=preview.Receive(s);}
                Send(new{type="ack",tabId,rendered});break;
        }
    }
    private void Shutdown(){if(ending)return;ending=true;var all=windows.Values.ToList();windows.Clear();foreach(var window in all){window.Close();window.Dispose();}ExitThread();}
    protected override void Dispose(bool disposing){if(disposing){dispatcher.Dispose();input.Dispose();output.Dispose();}base.Dispose(disposing);}
}
internal sealed class Preview : Form
{
    private readonly PreviewSurface surface;
    public Preview(int tabId,int ordinal,RectangleF? crop)
    {
        Text=$"SN MultiPiP • Tab {ordinal}";TopMost=true;ShowInTaskbar=false;
        FormBorderStyle=FormBorderStyle.SizableToolWindow;StartPosition=FormStartPosition.Manual;
        MinimumSize=new Size(270,180);ClientSize=new Size(420,285);
        var area=Screen.PrimaryScreen?.WorkingArea??new Rectangle(0,0,1280,720);
        Location=new Point(Math.Max(area.Left,area.Right-Width-18-((ordinal-1)%3)*35),Math.Max(area.Top,area.Top+40+((ordinal-1)%4)*45));
        surface=new PreviewSurface{Dock=DockStyle.Fill,Crop=crop??new RectangleF(0,0,1,1)};
        var row=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=39,FlowDirection=FlowDirection.LeftToRight,Padding=new Padding(5,4,0,0),WrapContents=false};
        var cropButton=new Button{Text="Crop video",AutoSize=true};var reset=new Button{Text="Reset",AutoSize=true};var pin=new CheckBox{Text="Always on top",AutoSize=true,Checked=true,Margin=new Padding(8,7,0,0)};
        cropButton.Click+=(_,_)=>surface.BeginCrop();reset.Click+=(_,_)=>surface.ResetCrop();pin.CheckedChanged+=(_,_)=>TopMost=pin.Checked;
        surface.CropChanged+=()=>cropButton.Text=surface.Selecting?"Drag area…":"Crop video";
        row.Controls.AddRange([cropButton,reset,pin]);Controls.Add(surface);Controls.Add(row);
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
