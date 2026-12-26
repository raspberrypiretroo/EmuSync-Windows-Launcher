using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;

namespace EmuSyncLauncher;
internal static class SteamTests
{
    internal static void Run(string output)
    {
        if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EMUSYNC_LAUNCHER_TEST_ROOT")))throw new InvalidOperationException("Usa una carpeta de pruebas.");
        string root=Path.Combine(Store.Root,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        string steam=Path.Combine(root,"fake-steam");Directory.CreateDirectory(steam);
        string existingExe=Path.Combine(root,"Other.exe");
        var old=new List<VdfEntry>{new(0,"shortcuts",children:[new(0,"0",children:[new(2,"appid",BitConverter.GetBytes(0x81234567u)),new(1,"AppName",SteamShortcuts.Utf8.GetBytes("Otro juego")),new(1,"Exe",SteamShortcuts.Utf8.GetBytes(existingExe)),new(7,"unknown64",BitConverter.GetBytes(123456789UL)),new(0,"tags",children:[new(1,"0",SteamShortcuts.Utf8.GetBytes("Colección"))])])])};
        var original=SteamShortcuts.Serialize(old);
        if(!SteamShortcuts.Serialize(SteamShortcuts.Parse(original)).SequenceEqual(original))throw new IOException("No conserva los datos VDF.");
        string vdf=Path.Combine(steam,"shortcuts.vdf");File.WriteAllBytes(vdf,original);
        var game=new Game("test-steam","Juego de prueba",false,null,null,null);
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawRectangle(Brushes.MediumPurple,null,new Rect(0,0,120,180));
        var bitmap=new RenderTargetBitmap(120,180,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);
        string image=Path.Combine(root,"test.png");using(var f=File.Create(image)){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));encoder.Save(f);}
        Covers.Import(game.Id,image);
        var cfg=new LaunchConfig{Exe=Environment.ProcessPath!};
        var first=SteamShortcuts.Add(game,cfg,steam,true);
        if(first.Updated||!first.Cover||!first.Icon||first.Backup==null||!File.ReadAllBytes(first.Backup).SequenceEqual(original))throw new IOException("La primera alta o copia de seguridad no es correcta.");
        var parsed=SteamShortcuts.Parse(File.ReadAllBytes(vdf));if(parsed[0].Children.Count!=2)throw new IOException("No se conservó el otro juego.");
        var oldOnly=new List<VdfEntry>{new(0,"shortcuts",children:[parsed[0].Children[0]])};
        if(!SteamShortcuts.Serialize(oldOnly).SequenceEqual(original))throw new IOException("Se modificó el acceso ajeno.");
        var record=parsed[0].Children[1].Children;
        if(record.Single(e=>e.Name=="LaunchOptions").Text!="--play test-steam"||record.Single(e=>e.Name=="Exe").Text.Trim('"')!=Environment.ProcessPath)throw new IOException("Acceso no apunta al Launcher.");
        string art=Path.Combine(steam,"grid",first.AppId+"p.jpg");byte[] artOriginal=File.ReadAllBytes(art);
        var second=SteamShortcuts.Add(game,cfg,steam,true);
        if(!second.Updated||second.AppId!=first.AppId||SteamShortcuts.Parse(File.ReadAllBytes(vdf))[0].Children.Count!=2||!File.ReadAllBytes(art).SequenceEqual(artOriginal))throw new IOException("Duplicado o carátula sobrescrita.");
        foreach(var kind in Enum.GetValues<ArtKind>())Artwork.Import(game.Id,kind,image);
        var untouched=Path.Combine(steam,"grid","999p.jpg");File.WriteAllText(untouched,"fixture");
        if(SteamShortcuts.ApplyArtwork(game,steam,true)!=5)throw new IOException("No se aplicaron las cinco imágenes.");
        foreach(var kind in Enum.GetValues<ArtKind>())
        {
            string path=Path.Combine(steam,"grid",first.AppId+Artwork.Stem(kind)+Path.GetExtension(Artwork.PathFor(game.Id,kind)));
            if(!File.Exists(path)||!File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(Artwork.PathFor(game.Id,kind))))throw new IOException("Imagen incorrecta: "+kind);
        }
        if(File.ReadAllText(untouched)!="fixture")throw new IOException("Se modificó otro juego.");
        var finalTree=SteamShortcuts.Parse(File.ReadAllBytes(vdf));
        if(!SteamShortcuts.Serialize(new List<VdfEntry>{new(0,"shortcuts",children:[finalTree[0].Children[0]])}).SequenceEqual(original))throw new IOException("Se modificó otro acceso.");
        if(!Directory.EnumerateFiles(Path.Combine(Store.Root,"SteamBackups"),first.AppId+"p.jpg",SearchOption.AllDirectories).Any(x=>File.ReadAllBytes(x).SequenceEqual(artOriginal)))throw new IOException("Falta copia de la carátula previa.");
        var malformed=new byte[]{0,115,0,15,0,8,8};File.WriteAllBytes(vdf,malformed);
        try{SteamShortcuts.Add(game,cfg,steam,true);throw new Exception("Se aceptó archivo inválido.");}catch(InvalidDataException){}
        if(!File.ReadAllBytes(vdf).SequenceEqual(malformed))throw new IOException("Se modificó un VDF inválido.");
        string shortcutFolder=Path.Combine(root,"custom-folder");Directory.CreateDirectory(shortcutFolder);
        if(!File.Exists(Shortcuts.Create(game,cfg,shortcutFolder)))throw new IOException("No se creó acceso en otra carpeta.");
        var window=new MainWindow(null,true);var preview=window.Preview([game]);preview.Measure(new Size(1240,780));preview.Arrange(new Rect(0,0,1240,780));preview.UpdateLayout();
        var screenshot=new RenderTargetBitmap(1240,780,96,96,PixelFormats.Pbgra32);screenshot.Render(preview);
        using(var file=File.Create(Path.Combine(Store.Root,"preview.png"))){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(screenshot));png.Save(file);}
        File.WriteAllText(output,"OK: VDF ajeno intacto, alta y actualización idempotente, carátula e icono, respaldo, rechazo de formato inválido, acceso en carpeta e interfaz.");
    }
}
