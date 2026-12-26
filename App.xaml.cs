using System.Windows;
using System.IO;
using System.Text.Json;
using System.IO.Pipes;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace EmuSyncLauncher;
public partial class App : Application
{
    static string PipeName=>"EmuSyncLauncher-v2-"+Process.GetCurrentProcess().SessionId;
    async void OnStartup(object sender, StartupEventArgs e)
    {
        if(e.Args.Length==2&&e.Args[0]=="--apply-update")
        {
            try{await LauncherUpdates.Apply(e.Args[1]);Shutdown(0);}
            catch(Exception ex){MessageBox.Show("No se pudo completar la actualización del Launcher. "+ex.Message,"EmuSync Launcher",MessageBoxButton.OK,MessageBoxImage.Warning);Shutdown(1);}return;
        }
        if(e.Args.Length==2&&e.Args[0]=="--update-check-test")
        {
            try{UpdateTests.Run(e.Args[1]);Shutdown(0);}catch(Exception ex){File.WriteAllText(e.Args[1],ex.ToString());Shutdown(1);}return;
        }
        if(e.Args.Length==2&&e.Args[0]=="--steam-check-test")
        {
            try{SteamTests.Run(e.Args[1]);Shutdown(0);}catch(Exception ex){File.WriteAllText(e.Args[1],ex.ToString());Shutdown(1);}return;
        }
        if(e.Args.Length==2&&e.Args[0]=="--check")
        {
            try { var api=new SyncApi();var games=await api.Games();var rows=new List<object>();foreach(var g in games)rows.Add(new{g.Name,g.AutoSync,g.Origin,LocalPathDetected=!string.IsNullOrEmpty(g.LocalPath),LocalPathExists=Directory.Exists(g.LocalPath),Status=await api.Status(g.Id)});File.WriteAllText(e.Args[1],JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));Shutdown(0); }
            catch(Exception ex){File.WriteAllText(e.Args[1],ex.ToString());Shutdown(1);}return;
        }
        if(e.Args.Length==2&&e.Args[0]=="--migration-check")
        {
            try{MigrationCheck(e.Args[1]);Shutdown(0);}catch(Exception ex){File.WriteAllText(e.Args[1],ex.ToString());Shutdown(1);}return;
        }
        if(e.Args.Length==2&&e.Args[0]=="--features-check")
        {
            try{await FeaturesCheck(e.Args[1]);Shutdown(0);}catch(Exception ex){File.WriteAllText(e.Args[1],ex.ToString());Shutdown(1);}return;
        }
        string? id=e.Args.Length==2&&e.Args[0]=="--play"&&Covers.ValidId(e.Args[1])?e.Args[1]:null;
        if(e.Args.Length>0&&id==null){MessageBox.Show("Acceso directo no válido.");Shutdown(1);return;}
        var mutex=new Mutex(true,@"Local\EmuSyncLauncher-v1",out bool first);
        if(!first)
        {
            try{using var client=new NamedPipeClientStream(".",PipeName,PipeDirection.Out,PipeOptions.Asynchronous);await client.ConnectAsync(2500);using var writer=new StreamWriter(client){AutoFlush=true};await writer.WriteLineAsync(id??"SHOW");}
            catch{MessageBox.Show("EmuSync Launcher ya está abierto. Usa su ventana para iniciar el juego.");}
            finally{mutex.Dispose();Shutdown();}return;
        }
        var stop=new CancellationTokenSource();
        Exit+=(_,_)=>{stop.Cancel();mutex.Dispose();};
        var window=new MainWindow(id);MainWindow=window;window.Show();
        _=Listen(window,stop.Token);
    }
    static async Task Listen(MainWindow window,CancellationToken stop)
    {
        while(!stop.IsCancellationRequested)
        {
            try
            {
                using var server=new NamedPipeServerStream(PipeName,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(stop);
                using var reader=new StreamReader(server);
                var command=await reader.ReadLineAsync(stop);
                if(command=="SHOW")_ = window.Dispatcher.BeginInvoke(new Action(window.ShowLauncher));
                else if(command!=null&&Covers.ValidId(command))_ = window.Dispatcher.BeginInvoke(new Action(()=>_=window.RequestPlay(command)));
            }
            catch(OperationCanceledException){return;}
            catch{try{await Task.Delay(500,stop);}catch{return;}}
        }
    }
    static void MigrationCheck(string result)
    {
        if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EMUSYNC_LAUNCHER_TEST_ROOT")))throw new InvalidOperationException("Usa una carpeta de pruebas.");
        Directory.CreateDirectory(Store.Root);
        string config=Path.Combine(Store.Root,"games.json");
        // Solo una configuración de ejemplo, en una carpeta nueva de pruebas.
        var old=new Dictionary<string,LaunchConfig>{{"example-game",new(){Exe=Path.Combine(Store.Root,"example.exe"),Args="--example"}}};
        string original=JsonSerializer.Serialize(old);
        File.WriteAllText(config,original);
        string notice=Path.Combine(Store.Root,"notices.txt");File.WriteAllText(notice,"off");
        var coverDir=Path.Combine(Store.Root,"Covers");Directory.CreateDirectory(coverDir);
        var cover=Path.Combine(coverDir,"example-game.jpg");File.WriteAllText(cover,"fixture");
        var loaded=Store.Load();
        if(!loaded.TryGetValue("example-game",out var saved)||saved.Exe!=old["example-game"].Exe||saved.Args!="--example")throw new IOException("No se preservó el juego.");
        if(File.ReadAllText(config)!=original)throw new IOException("La lectura modificó la configuración.");
        var backup=Path.Combine(Store.Root,"Migration","before-0.3.0","games.json");
        if(File.ReadAllText(backup)!=original)throw new IOException("Copia de migración incorrecta.");
        loaded["example-game"].Args="--updated";Store.Save(loaded);
        if(Store.Load()["example-game"].Args!="--updated"||File.ReadAllText(backup)!=original||File.ReadAllText(notice)!="off"||File.ReadAllText(cover)!="fixture")throw new IOException("No se preservaron los ajustes anteriores.");
        File.WriteAllText(result,"Configuración antigua conservada, copia intacta, preferencia de avisos y carátula sin modificar.");
    }
    static async Task FeaturesCheck(string result)
    {
        if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EMUSYNC_LAUNCHER_TEST_ROOT")))throw new InvalidOperationException("Usa una carpeta de pruebas.");
        Directory.CreateDirectory(Store.Root);
        var game=new Game("test-cover","Juego de prueba",false,null,null,null);
        var visual=new DrawingVisual();using(var dc=visual.RenderOpen())dc.DrawRectangle(Brushes.MediumPurple,null,new Rect(0,0,120,180));
        var bitmap=new RenderTargetBitmap(120,180,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);
        var file=Path.Combine(Store.Root,"fixture.png");using(var output=File.Create(file)){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));encoder.Save(output);}
        Covers.Import(game.Id,file);if(Covers.Cached(game.Id)==null)throw new IOException("La carátula no se ha guardado.");
        var path=Shortcuts.Create(game,new LaunchConfig{Exe=Environment.ProcessPath!},Store.Root);if(!File.Exists(path))throw new IOException("No se creó el acceso directo.");
        var window=new MainWindow(null,true);
        var api=new SyncApi();var games=await api.Games();var root=window.Preview(games);root.Measure(new Size(1240,780));root.Arrange(new Rect(0,0,1240,780));root.UpdateLayout();var preview=new RenderTargetBitmap(1240,780,96,96,PixelFormats.Pbgra32);preview.Render(root);using(var shot=File.Create(Path.Combine(Store.Root,"preview.png"))){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(preview));png.Save(shot);} File.WriteAllText(result,$"Carátula importada y leída; acceso creado: {Path.GetFileName(path)}; interfaz inicializada; juegos reales: {games.Count}");
    }
}



