using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Forms=System.Windows.Forms;
namespace EmuSyncLauncher;

public sealed class GameTile(Game game):INotifyPropertyChanged
{
    public Game Game {get;}=game;
    public string Name=>Game.Name;
    public string Initials=>Game.Name.Contains(":")?string.Concat(Game.Name.Split(':',2)[1].Split(' ',StringSplitOptions.RemoveEmptyEntries).Take(3).Select(x=>x[0])).ToUpperInvariant():Game.Initials;
    string? origin; public string Origin=>origin??Game.Origin; public void SetOrigin(string value){origin=value;PropertyChanged?.Invoke(this,new(nameof(Origin)));}
    ImageSource? cover;
    public ImageSource? Cover{get=>cover;set{cover=value;PropertyChanged?.Invoke(this,new(nameof(Cover)));}}
    public event PropertyChangedEventHandler? PropertyChanged;
}
public static class Covers
{
    const int MaxBytes=8*1024*1024;
    static readonly HttpClient http=new(){Timeout=TimeSpan.FromSeconds(9)};
    static readonly Dictionary<string,DateTime> attempted=new();
    static readonly System.Threading.SemaphoreSlim gate=new(2);
    public static bool ValidId(string id)=>Regex.IsMatch(id,@"\A[a-zA-Z0-9_-]{1,128}\z");
    static string FileFor(string id){if(!ValidId(id))throw new InvalidOperationException("Identificador de juego no válido.");return Path.Combine(Store.Root,"Covers",id+".jpg");}
    public static BitmapSource Decode(byte[] bytes)
    {
        if(bytes.Length==0||bytes.Length>MaxBytes)throw new IOException("La imagen debe pesar menos de 8 MB.");
        using var stream=new MemoryStream(bytes);
        var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=480;img.StreamSource=stream;img.EndInit();img.Freeze();return img;
    }
    static BitmapSource Read(string file)
    {
        var info=new FileInfo(file);if(info.Length>MaxBytes)throw new IOException("La imagen pesa más de 8 MB.");
        return Decode(File.ReadAllBytes(file));
    }
    public static BitmapSource? Cached(string id)
    {
        try{var file=FileFor(id);return File.Exists(file)?Read(file):null;}catch{return null;}
    }
    static BitmapSource Save(string id,BitmapSource img)
    {
        string file=FileFor(id);Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var output=File.Create(tmp)){var encoder=new JpegBitmapEncoder{QualityLevel=90};encoder.Frames.Add(BitmapFrame.Create(img));encoder.Save(output);}File.Move(tmp,file,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}
        return img;
    }
    public static BitmapSource Import(string id,string file)=>Save(id,Read(file));
    static string Normalize(string s)=>string.Concat(s.Normalize(NormalizationForm.FormD).Where(char.IsLetterOrDigit)).ToLowerInvariant();
    public static async Task<BitmapSource?> Auto(Game g,bool retry=false)
    {
        if(!ValidId(g.Id))return null;
        var local=Cached(g.Id);if(local!=null)return local;
        var companion=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"EmuSyncCompanion","covers");
        foreach(var ext in new[]{".jpg",".png",".jpeg"}){var f=Path.Combine(companion,g.Id+ext);try{if(File.Exists(f))return Import(g.Id,f);}catch{}}
        lock(attempted){if(!retry&&attempted.TryGetValue(g.Id,out var last)&&DateTime.UtcNow-last<TimeSpan.FromHours(1))return null;attempted[g.Id]=DateTime.UtcNow;}
        await gate.WaitAsync();
        try
        {
            var url="https://store.steampowered.com/api/storesearch/?term="+Uri.EscapeDataString(g.Name)+"&l=english&cc=ES";
            using var response=await http.GetAsync(url);if(!response.IsSuccessStatusCode)return null;
            using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if(!json.RootElement.TryGetProperty("items",out var items)||items.ValueKind!=JsonValueKind.Array)return null;
            var exact=items.EnumerateArray().Where(x=>x.TryGetProperty("name",out var n)&&Normalize(n.GetString()??"")==Normalize(g.Name)&&x.TryGetProperty("id",out var id)&&id.TryGetInt32(out _)).ToArray();
            if(exact.Length!=1)return null;int appId=exact[0].GetProperty("id").GetInt32();
            using var image=await http.GetAsync($"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg",HttpCompletionOption.ResponseHeadersRead);
            if(!image.IsSuccessStatusCode||image.Content.Headers.ContentLength>MaxBytes)return null;
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(9));
            using var input=await image.Content.ReadAsStreamAsync(timeout.Token);using var bytes=new MemoryStream();var buffer=new byte[16384];int count;
            while((count=await input.ReadAsync(buffer,timeout.Token))>0){if(bytes.Length+count>MaxBytes)return null;bytes.Write(buffer,0,count);}
            // Una carátula elegida manualmente mientras se descarga tiene prioridad.
            var decoded=Decode(bytes.ToArray());return Cached(g.Id)??Save(g.Id,decoded);
        }catch{return null;}finally{gate.Release();}
    }
}
public static class Shortcuts
{
    public static string Create(Game g,LaunchConfig c,string folder)
    {
        if(!Covers.ValidId(g.Id))throw new InvalidOperationException("Identificador no válido.");
        if(!Directory.Exists(folder))throw new IOException("No se encuentra la carpeta del escritorio.");
        var exe=Environment.ProcessPath??throw new InvalidOperationException("No se encuentra EmuSync Launcher.");
        string name=string.Concat(g.Name.Select(x=>Path.GetInvalidFileNameChars().Contains(x)?'_':x)).Trim(' ','.');
        if(name.Length>70)name=name[..70];if(string.IsNullOrWhiteSpace(name))name="Juego";
        string args="--play "+g.Id, initial=name+" - EmuSync";dynamic? shell=null,link=null;
        try
        {
            var type=Type.GetTypeFromProgID("WScript.Shell")??throw new InvalidOperationException("Windows no permite crear accesos directos.");
            shell=Activator.CreateInstance(type)!;
            for(int i=1;i<=100;i++)
            {
                string path=Path.Combine(folder,initial+(i==1?"":$" ({i})")+".lnk");
                link=shell.CreateShortcut(path);
                if(File.Exists(path)&&(!string.Equals((string)link.TargetPath,exe,StringComparison.OrdinalIgnoreCase)||!string.Equals((string)link.Arguments,args,StringComparison.Ordinal))){Marshal.FinalReleaseComObject(link);link=null;continue;}
                link.TargetPath=exe;link.Arguments=args;link.WorkingDirectory=Path.GetDirectoryName(exe);link.Description="Abrir "+g.Name+" con sincronización de EmuSync";link.IconLocation=c.Exe+",0";link.Save();return path;
            }
            throw new IOException("No hay nombre libre para el acceso directo.");
        }
        finally{if(link!=null)Marshal.FinalReleaseComObject(link);if(shell!=null)Marshal.FinalReleaseComObject(shell);}
    }
}
public sealed class WindowsNotice:IDisposable
{
    readonly Forms.NotifyIcon icon;
    readonly System.Drawing.Icon graphic;
    public WindowsNotice(Action open)
    {
        graphic=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??(System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        icon=new Forms.NotifyIcon{Icon=graphic,Text="EmuSync Launcher",Visible=true};
        icon.DoubleClick+=(_,_)=>open();
        icon.BalloonTipClicked+=(_,_)=>open();
    }
    public void Show(string title,string body,bool error=false){try{icon.ShowBalloonTip(4500,title,body,error?Forms.ToolTipIcon.Warning:Forms.ToolTipIcon.Info);}catch{}}
    public void Dispose(){icon.Visible=false;icon.Dispose();graphic.Dispose();}
}
