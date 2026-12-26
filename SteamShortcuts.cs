using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EmuSyncLauncher;

internal sealed class VdfEntry(byte type,string name,byte[]? data=null,List<VdfEntry>? children=null)
{
    internal byte Type=type;
    internal string Name=name;
    internal byte[] Data=data??[];
    internal List<VdfEntry> Children=children??[];
    internal string Text=>Type==1?SteamShortcuts.Utf8.GetString(Data):"";
    internal uint Number=>Type==2&&Data.Length==4?BitConverter.ToUInt32(Data):0;
}
internal record SteamAccount(string Config,string Label);
internal record SteamShortcutResult(uint AppId,string Name,bool Updated,bool Cover,bool Icon,string? Backup);

internal static class SteamShortcuts
{
    internal static readonly UTF8Encoding Utf8=new(false,true);
    const int MaxFile=32*1024*1024;
    internal static bool SteamRunning()=>Process.GetProcessesByName("steam").Any(p=>{p.Dispose();return true;});
    internal static List<SteamAccount> Accounts()
    {
        var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
            if(key?.GetValue("SteamPath") is string p)roots.Add(p);
        using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"))
            if(key?.GetValue("InstallPath") is string p)roots.Add(p);
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam"));
        var result=new List<SteamAccount>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var root in roots)
        {
            string users=Path.Combine(root,"userdata");if(!Directory.Exists(users))continue;
            foreach(var dir in Directory.EnumerateDirectories(users))
            {
                string id=Path.GetFileName(dir);if(!uint.TryParse(id,out _)||id=="0")continue;
                string config=Path.GetFullPath(Path.Combine(dir,"config"));
                if(Directory.Exists(config)&&seen.Add(config))result.Add(new(config,"Cuenta Steam "+id+" · "+Path.GetFullPath(root)));
            }
        }
        return result;
    }
    internal static SteamAccount? SelectAccount(Window owner,IReadOnlyList<SteamAccount> accounts)
    {
        if(accounts.Count==0)throw new IOException("No se encontró una cuenta local de Steam. Abre Steam e inicia sesión primero; luego ciérralo por completo.");
        if(accounts.Count==1)return accounts[0];
        var window=new Window{Title="Selecciona tu cuenta de Steam",Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=640,Height=350,MinWidth=480,MinHeight=250,Background=new SolidColorBrush(Color.FromRgb(25,33,49)),Foreground=Brushes.White};
        var panel=new DockPanel{Margin=new Thickness(18)};window.Content=panel;
        var hint=new TextBlock{Text="Hay varias cuentas locales. Elige la cuenta en la que quieres añadir el juego.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(hint,Dock.Top);panel.Children.Add(hint);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
        var list=new ListBox{ItemsSource=accounts,DisplayMemberPath="Label"};
        var cancel=new Button{Content="Cancelar",Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,10,0),IsCancel=true};
        var ok=new Button{Content="Seleccionar",Padding=new Thickness(12,7,12,7),IsEnabled=false,IsDefault=true};
        buttons.Children.Add(cancel);buttons.Children.Add(ok);panel.Children.Add(list);
        list.SelectionChanged+=(_,_)=>ok.IsEnabled=list.SelectedItem!=null;ok.Click+=(_,_)=>window.DialogResult=true;
        return window.ShowDialog()==true?list.SelectedItem as SteamAccount:null;
    }
    static byte[] ReadCString(BinaryReader r)
    {
        using var s=new MemoryStream();while(true){byte b=r.ReadByte();if(b==0)return s.ToArray();if(s.Length>1024*1024)throw new InvalidDataException("Campo VDF demasiado grande.");s.WriteByte(b);}
    }
    static List<VdfEntry> ReadList(BinaryReader r,int depth)
    {
        if(depth>32)throw new InvalidDataException("VDF demasiado profundo.");
        var list=new List<VdfEntry>();
        while(true)
        {
            byte type=r.ReadByte();if(type==8)return list;
            string name=Utf8.GetString(ReadCString(r));
            if(type==0)list.Add(new(type,name,children:ReadList(r,depth+1)));
            else if(type==1)list.Add(new(type,name,ReadCString(r)));
            else if(type is 2 or 3 or 4 or 6 or 7)
            {
                int n=type==7?8:4;byte[] data=r.ReadBytes(n);if(data.Length!=n)throw new EndOfStreamException();list.Add(new(type,name,data));
            }
            else throw new InvalidDataException("Formato de Steam no compatible. No se modificará la biblioteca.");
            if(list.Count>100000)throw new InvalidDataException("Demasiadas entradas VDF.");
        }
    }
    internal static List<VdfEntry> Parse(byte[] bytes)
    {
        if(bytes.Length>MaxFile)throw new InvalidDataException("El archivo de Steam es demasiado grande.");
        using var stream=new MemoryStream(bytes);using var r=new BinaryReader(stream);
        var root=ReadList(r,0);
        if(stream.Position!=stream.Length||root.Count!=1||root[0].Type!=0||!root[0].Name.Equals("shortcuts",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("No se reconoce shortcuts.vdf. No se modificará.");
        return root;
    }
    static void WriteCString(BinaryWriter w,byte[] bytes){w.Write(bytes);w.Write((byte)0);}
    static void WriteList(BinaryWriter w,List<VdfEntry> list)
    {
        foreach(var e in list){w.Write(e.Type);WriteCString(w,Utf8.GetBytes(e.Name));if(e.Type==0)WriteList(w,e.Children);else if(e.Type==1)WriteCString(w,e.Data);else w.Write(e.Data);}
        w.Write((byte)8);
    }
    internal static byte[] Serialize(List<VdfEntry> data){using var s=new MemoryStream();using(var w=new BinaryWriter(s,Utf8,true))WriteList(w,data);return s.ToArray();}
    static VdfEntry? Find(List<VdfEntry> l,string key)=>l.FirstOrDefault(e=>e.Name.Equals(key,StringComparison.OrdinalIgnoreCase));
    static string Get(List<VdfEntry> l,string key)=>Find(l,key)?.Text??"";
    static void Set(List<VdfEntry> l,VdfEntry value){var e=Find(l,value.Name);if(e==null)l.Add(value);else{e.Type=value.Type;e.Data=value.Data;e.Children=value.Children;}}
    static VdfEntry S(string name,string value){if(value.Contains('\0'))throw new InvalidDataException("Texto no válido.");return new(1,name,Utf8.GetBytes(value));}
    static VdfEntry I(string name,uint value)=>new(2,name,BitConverter.GetBytes(value));
    internal static uint AppId(string exe,string name){uint crc=0xffffffff;foreach(byte b in Utf8.GetBytes(exe+name)){crc^=b;for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0u);}return (~crc)|0x80000000u;}
    static string Quote(string p)=>"\""+p+"\"";
    static string ExistingName(string p)=>Path.GetFileName(p.Trim('"'));
    internal static (uint id,string name,bool updated) Upsert(List<VdfEntry> root,Game game,string launcher,string? icon)
    {
        if(!Covers.ValidId(game.Id)||string.IsNullOrWhiteSpace(game.Name))throw new InvalidDataException("Juego no válido.");
        var entries=root[0].Children;
        if(entries.Any(x=>x.Type!=0))throw new InvalidDataException("Steam contiene entradas no compatibles.");
        string exe=Quote(launcher),args="--play "+game.Id;
        var matches=entries.Where(x=>Get(x.Children,"LaunchOptions")==args&&ExistingName(Get(x.Children,"Exe")).Equals("EmuSyncLauncher.exe",StringComparison.OrdinalIgnoreCase)).ToList();
        if(matches.Count>1)throw new InvalidDataException("Hay más de un acceso de EmuSync para este juego. Elimina el duplicado en Steam primero.");
        bool updated=matches.Count==1;var item=matches.FirstOrDefault();
        if(item==null)
        {
            int k=0;while(entries.Any(x=>x.Name==k.ToString()))k++;
            item=new(0,k.ToString());entries.Add(item);
        }
        var c=item.Children;
        string name=updated?Get(c,"AppName"):game.Name;
        if(string.IsNullOrWhiteSpace(name))name=game.Name;
        var used=entries.Where(x=>x!=item).Select(x=>Find(x.Children,"appid")?.Number??0).ToHashSet();
        uint id=updated?Find(c,"appid")?.Number??0:0;
        if(id==0||used.Contains(id))
        {
            string initial=name;id=AppId(exe,name);int i=2;while(used.Contains(id)){name=initial+" (EmuSync "+i+++ ")";id=AppId(exe,name);}
        }
        Set(c,I("appid",id));Set(c,S("AppName",name));Set(c,S("Exe",exe));Set(c,S("StartDir",Quote(Path.GetDirectoryName(launcher)!)));Set(c,S("LaunchOptions",args));
        if(!string.IsNullOrEmpty(icon)&&(!updated||string.IsNullOrEmpty(Get(c,"icon"))))Set(c,S("icon",icon));
        if(!updated)
        {
            if(Find(c,"icon")==null)Set(c,S("icon",""));
            Set(c,S("ShortcutPath",""));Set(c,I("IsHidden",0));Set(c,I("AllowDesktopConfig",1));Set(c,I("AllowOverlay",1));Set(c,I("OpenVR",0));
            Set(c,I("Devkit",0));Set(c,S("DevkitGameID",""));Set(c,I("DevkitOverrideAppID",0));Set(c,I("LastPlayTime",0));Set(c,S("FlatpakAppID",""));
            Set(c,new(0,"tags",children:[S("0","EmuSync")]));
        }
        return(id,name,updated);
    }
    static bool HasArt(string directory,string stem)=>new[]{".jpg",".jpeg",".png",".ico"}.Any(ext=>File.Exists(Path.Combine(directory,stem+ext)));
    static void SaveNew(string path,byte[] bytes)
    {
        using var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);f.Write(bytes);
    }
    internal static int ApplyArtwork(Game game,string steamConfig,bool test=false)
    {
        if(!Covers.ValidId(game.Id))throw new IOException("Identificador no válido.");
        if(!test&&SteamRunning())throw new IOException("Cierra Steam por completo.");
        string vdf=Path.Combine(steamConfig,"shortcuts.vdf");
        if(!File.Exists(vdf))throw new IOException("Añade el juego a Steam desde el Launcher primero.");
        if(new FileInfo(vdf).Length>MaxFile)throw new IOException("Biblioteca demasiado grande.");
        var before=File.ReadAllBytes(vdf);var root=Parse(before);
        var matches=root[0].Children.Where(x=>x.Type==0&&Get(x.Children,"LaunchOptions")=="--play "+game.Id&&ExistingName(Get(x.Children,"Exe")).Equals("EmuSyncLauncher.exe",StringComparison.OrdinalIgnoreCase)).ToList();
        if(matches.Count!=1)throw new IOException("No hay un acceso EmuSync único para este juego. Añádelo a Steam primero.");
        var shortcut=matches[0].Children;uint id=Find(shortcut,"appid")?.Number??0;
        if(id==0||root[0].Children.Count(x=>x.Type==0&&Find(x.Children,"appid")?.Number==id)!=1)throw new IOException("Identificador Steam no válido o duplicado.");
        string grid=Path.Combine(steamConfig,"grid");
        var sources=Enum.GetValues<ArtKind>().Where(k=>Artwork.Cached(game.Id,k)!=null).ToArray();
        if(sources.Length==0)throw new IOException("Guarda al menos una imagen primero.");
        Directory.CreateDirectory(grid);
        string backup=Path.Combine(Store.Root,"SteamBackups","art-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(backup);SaveNew(Path.Combine(backup,"shortcuts.vdf"),before);
        var originals=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var created=new List<string>();bool changedVdf=false;
        try
        {
            foreach(var kind in sources)
            {
                if(!test&&SteamRunning())throw new IOException("Steam se ha abierto.");
                string stem=id+Artwork.Stem(kind),source=Artwork.PathFor(game.Id,kind),target=Path.Combine(grid,stem+Path.GetExtension(source));
                foreach(string ext in new[]{".jpg",".jpeg",".png",".ico",".webp"})
                {
                    var old=Path.Combine(grid,stem+ext);if(!File.Exists(old))continue;
                    var saved=Path.Combine(backup,Path.GetFileName(old));File.Copy(old,saved,false);originals[old]=saved;File.Delete(old);
                }
                created.Add(target);SaveNew(target,File.ReadAllBytes(source));
                if(kind==ArtKind.Icon)Set(shortcut,S("icon",target));
            }
            if(!test&&SteamRunning()||!File.ReadAllBytes(vdf).SequenceEqual(before))throw new IOException("Steam ha modificado la biblioteca. Inténtalo otra vez.");
            var next=Serialize(root);Parse(next);
            if(!next.SequenceEqual(before)){string tmp=vdf+"."+Guid.NewGuid().ToString("N")+".tmp";try{SaveNew(tmp,next);File.Replace(tmp,vdf,null);changedVdf=true;}finally{if(File.Exists(tmp))File.Delete(tmp);}}
            return sources.Length;
        }
        catch
        {
            foreach(var f in created)if(File.Exists(f))File.Delete(f);
            foreach(var old in originals)File.Copy(old.Value,old.Key,true);
            if(changedVdf)File.Copy(Path.Combine(backup,"shortcuts.vdf"),vdf,true);
            throw;
        }
    }
    internal static SteamShortcutResult Add(Game game,LaunchConfig config,string steamConfig,bool test=false,string? launcherOverride=null)
    {
        if(!test&&SteamRunning())throw new InvalidOperationException("Cierra Steam completamente (Steam → Salir) antes de añadir el juego. Después vuelve a abrirlo.");
        if(!Directory.Exists(steamConfig))throw new IOException("No existe la carpeta de configuración de Steam.");
        string vdf=Path.Combine(steamConfig,"shortcuts.vdf");
        bool existed=File.Exists(vdf);if(existed&&new FileInfo(vdf).Length>MaxFile)throw new IOException("Biblioteca demasiado grande.");
        byte[] before=existed?File.ReadAllBytes(vdf):[];
        var tree=existed?Parse(before):new List<VdfEntry>{new(0,"shortcuts")};
        string launcher=launcherOverride??Environment.ProcessPath??throw new IOException("No se encuentra el Launcher.");
        var (id,name,updated)=Upsert(tree,game,launcher,null);
        string grid=Path.Combine(steamConfig,"grid");
        string icon=Path.Combine(grid,id+"_icon.png");
        byte[]? iconBytes=null,coverBytes=null;
        try{using var ico=System.Drawing.Icon.ExtractAssociatedIcon(config.Exe);if(ico!=null){using var bitmap=ico.ToBitmap();using var m=new MemoryStream();bitmap.Save(m,System.Drawing.Imaging.ImageFormat.Png);iconBytes=m.ToArray();}}catch{}
        try{if(Artwork.Cached(game.Id,ArtKind.Icon)!=null)iconBytes=File.ReadAllBytes(Artwork.PathFor(game.Id,ArtKind.Icon));}catch{}
        try{if(Covers.Cached(game.Id)!=null)coverBytes=File.ReadAllBytes(Path.Combine(Store.Root,"Covers",game.Id+".jpg"));}catch{}
        bool existingIcon=HasArt(grid,id+"_icon");
        if(iconBytes!=null&&!existingIcon)Upsert(tree,game,launcher,icon);
        byte[] next=Serialize(tree);Parse(next);
        string backupDir=Path.Combine(Store.Root,"SteamBackups",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N"));
        string? backup=null;
        if(existed){Directory.CreateDirectory(backupDir);backup=Path.Combine(backupDir,"shortcuts.vdf");SaveNew(backup,before);}
        string tmp=vdf+".emusync-"+Guid.NewGuid().ToString("N")+".tmp";
        var created=new List<string>();
        bool artCover=false,artIcon=false,committed=false;
        try
        {
            SaveNew(tmp,next);
            if(!test&&SteamRunning())throw new IOException("Steam se ha abierto. No se realizarán cambios.");
            if(File.Exists(vdf)!=existed||(existed&&!File.ReadAllBytes(vdf).SequenceEqual(before)))throw new IOException("Steam ha modificado la biblioteca. Vuelve a intentarlo con Steam cerrado.");
            // Preserve all existing artwork. Create only the missing portrait and icon.
            if(iconBytes!=null&&!existingIcon||coverBytes!=null&&!HasArt(grid,id+"p"))
            {
                Directory.CreateDirectory(grid);
                if(iconBytes!=null&&!existingIcon){SaveNew(icon,iconBytes);created.Add(icon);artIcon=true;}
                if(coverBytes!=null&&!HasArt(grid,id+"p")){string portrait=Path.Combine(grid,id+"p.jpg");SaveNew(portrait,coverBytes);created.Add(portrait);artCover=true;}
            }
            foreach(var kind in new[]{ArtKind.Landscape,ArtKind.Hero,ArtKind.Logo})
            {
                string stem=id+Artwork.Stem(kind);
                if(HasArt(grid,stem)||Artwork.Cached(game.Id,kind)==null)continue;
                Directory.CreateDirectory(grid);string art=Path.Combine(grid,stem+".png");SaveNew(art,File.ReadAllBytes(Artwork.PathFor(game.Id,kind)));created.Add(art);
            }
            if(!test&&SteamRunning())throw new IOException("Steam se ha abierto durante la operación.");
            if(File.Exists(vdf)!=existed||(existed&&!File.ReadAllBytes(vdf).SequenceEqual(before)))throw new IOException("La biblioteca cambió durante la operación.");
            if(existed)File.Replace(tmp,vdf,null);else File.Move(tmp,vdf);
            committed=true;
            return new(id,name,updated,artCover||HasArt(grid,id+"p"),artIcon||HasArt(grid,id+"_icon"),backup);
        }
        finally
        {
            if(File.Exists(tmp))File.Delete(tmp);
            if(!committed)foreach(var path in created)try{File.Delete(path);}catch{}
        }
    }
}
