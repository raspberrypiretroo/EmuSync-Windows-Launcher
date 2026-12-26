using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.ComponentModel;
namespace EmuSyncLauncher;
public partial class MainWindow:Window
{
    readonly SyncApi api=new();Dictionary<string,LaunchConfig> config=new(); bool busy,connected,initialized,checking,configurationReadable=true;int selectionEpoch;GameTile? Tile=>GamesList.SelectedItem as GameTile;Game? Current=>Tile?.Game;
    readonly string? startupId; Task initial=Task.CompletedTask;WindowsNotice? notices;readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(30)};
    string NoticeFile=>Path.Combine(Store.Root,"notices.txt");
    public MainWindow(string? id=null,bool test=false)
    {
        startupId=id;InitializeComponent();
        try{config=Store.Load();}catch(Exception e){configurationReadable=false;MessageBox.Show("No se pudo leer la configuración. No se sobrescribirá. "+e.Message);}
        try{NoticeCheck.IsChecked=!File.Exists(NoticeFile)||File.ReadAllText(NoticeFile)!="off";}catch{}
        initialized=true;
        if(!test){Loaded+=OnLoaded;timer.Tick+=async(_,_)=>await CheckCurrent();Closed+=(_,_)=>{timer.Stop();notices?.Dispose();};}
        Enable();
    }
    async void OnLoaded(object sender,RoutedEventArgs e)
    {
        try{notices=new WindowsNotice(ShowLauncher);}catch{}
        initial=Refresh();await initial;timer.Start();
        _ = CheckUpdates(false);
        if(startupId!=null)await RequestPlay(startupId);
    }
    public void ShowLauncher(){if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Show();Activate();}
    public async Task RequestPlay(string id)
    {
        await initial;
        if(busy){Notify("EmuSync Launcher","Ya hay un juego o una sincronización en curso.",true);ShowLauncher();return;}
        ShowLauncher();SearchBox.Text="";
        if(GamesList.ItemsSource is not IEnumerable<GameTile> tiles||!tiles.Any(t=>t.Game.Id==id))await Refresh();
        var tile=(GamesList.ItemsSource as IEnumerable<GameTile>)?.FirstOrDefault(t=>t.Game.Id==id);
        if(!connected||tile==null){Error(new InvalidOperationException("No se encuentra el juego en EmuSync. Actualiza la biblioteca."));return;}
        if(!config.TryGetValue(id,out var c)||!File.Exists(c.Exe)){GamesList.SelectedItem=tile;Error(new InvalidOperationException("Configura el ejecutable del juego antes de usar este acceso."));return;}
        if(busy){Notify("EmuSync Launcher","Ya hay una operación en curso.",true);return;}
        GamesList.SelectedItem=tile;
        // Un acceso directo siempre usa la configuración guardada.
        ExeBox.Text=c.Exe;ArgsBox.Text=c.Args;await Play();
    }
    void Notify(string title,string body,bool error=false){if(NoticeCheck.IsChecked==true)notices?.Show(title,body,error);}
    void NoticeChanged(object sender,RoutedEventArgs e){if(!initialized)return;try{Directory.CreateDirectory(Store.Root);File.WriteAllText(NoticeFile,NoticeCheck.IsChecked==true?"on":"off");}catch{}}
    void SetBusy(bool value){busy=value;UpdateButton.IsEnabled=!value&&!checkingUpdates;RefreshButton.IsEnabled=!value;GamesList.IsEnabled=!value;SearchBox.IsEnabled=!value;Enable();}
    void Enable(){bool ready=!busy&&connected&&Current!=null&&configurationReadable;PlayButton.IsEnabled=ready;SyncButton.IsEnabled=ready;SaveButton.IsEnabled=ready;BrowseButton.IsEnabled=ready;ExeBox.IsEnabled=ready;ArgsBox.IsEnabled=ready;CoverButton.IsEnabled=ready;AutoCoverButton.IsEnabled=ready;ShortcutButton.IsEnabled=ready;FolderShortcutButton.IsEnabled=ready;SteamButton.IsEnabled=ready;}
    void Log(string message){Activity.Text=message;Store.Note(message);}
    async Task Refresh()
    {
        if(busy)return;SetBusy(true);
        try{
            var old=Current?.Id;var games=await api.Games();connected=true;Connection.Text="● EmuSync conectado";Connection.Foreground=Brushes.LightGreen;
            var tiles=games.Select(g=>new GameTile(g){Cover=Covers.Cached(g.Id)}).ToList();GamesList.ItemsSource=tiles;ApplySearch();
            GameCount.Text=$"{games.Count} "+(games.Count==1?"juego":"juegos");GamesList.SelectedItem=tiles.FirstOrDefault(x=>x.Game.Id==old)??GamesList.Items.Cast<GameTile>().FirstOrDefault();
            Log(games.Count==0?"No hay juegos. Añádelos en EmuSync.":"Biblioteca actualizada.");
            foreach(var tile in tiles.Where(t=>t.Cover==null))_ = LoadCover(tile,false);
        }catch(Exception e){connected=false;Connection.Text="● EmuSync no disponible";Connection.Foreground=Brushes.Salmon;Log("No se pudo conectar. Abre EmuSync. "+e.Message);}finally{SetBusy(false);}
    }
    void ApplySearch(){if(GamesList?.ItemsSource==null||SearchBox==null)return;var q=SearchBox.Text.Trim();CollectionViewSource.GetDefaultView(GamesList.ItemsSource).Filter=o=>o is GameTile t&&t.Name.Contains(q,StringComparison.CurrentCultureIgnoreCase);}
    void SearchChanged(object sender,TextChangedEventArgs e)=>ApplySearch();
    async Task LoadCover(GameTile tile,bool retry)
    {
        var image=await Covers.Auto(tile.Game,retry);if(image!=null){tile.Cover=Covers.Cached(tile.Game.Id)??image;if(Current?.Id==tile.Game.Id){if(Tile!=null)Tile.Cover=tile.Cover;DetailCover.Source=tile.Cover;}}
        if(retry)Log(image==null?"No se encontró una coincidencia exacta. Puedes elegir tu propia carátula.":"Carátula preparada.");
    }
    void AutoCoverClick(object sender,RoutedEventArgs e)
    {
        if(busy||Tile is not{} tile)return;
        SetBusy(true);
        try{new ArtworkWindow(this,tile.Game).ShowDialog();tile.Cover=Covers.Cached(tile.Game.Id);DetailCover.Source=tile.Cover;}
        catch(Exception ex){Error(ex);}finally{SetBusy(false);}
    }
    void CoverClick(object sender,RoutedEventArgs e)
    {
        if(Tile is not{} tile)return;var dialog=new OpenFileDialog{Filter="Imágenes (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp",CheckFileExists=true};
        if(dialog.ShowDialog()!=true)return;try{tile.Cover=Covers.Import(tile.Game.Id,dialog.FileName);DetailCover.Source=tile.Cover;Log("Carátula guardada.");}catch(Exception ex){Error(ex);}
    }
    bool checkingUpdates;
    LauncherRelease? available;
    async void UpdateClick(object sender,RoutedEventArgs e)
    {
        if(busy||checkingUpdates)return;
        await CheckUpdates(true);
    }
    async Task CheckUpdates(bool interactive)
    {
        if(checkingUpdates||busy)return;
        checkingUpdates=true;UpdateButton.IsEnabled=false;
        if(interactive)SetBusy(true);
        var old=available;
        try
        {
            UpdateButton.Content="Comprobando...";
            available=await LauncherUpdates.Check();
            if(available==null)
            {
                UpdateButton.Content="Launcher al día";UpdateButton.Background=Brushes.DarkSlateGray;
                if(interactive)MessageBox.Show(this,"Tienes la última versión: v"+LauncherUpdates.Current.ToString(3),"Actualizaciones",MessageBoxButton.OK,MessageBoxImage.Information);
                return;
            }
            UpdateButton.Content="Actualizar a "+available.Tag;UpdateButton.Background=new SolidColorBrush(Color.FromRgb(116,97,209));
            if(!interactive){if(old?.Tag!=available.Tag)Notify("Actualización del Launcher","Disponible "+available.Tag+". Pulsa Actualizaciones para instalar.");return;}
            if(MessageBox.Show(this,"Disponible "+available.Tag+". Se actualizarán solo los archivos del Launcher. Tus ajustes y partidas se conservarán. ¿Instalar ahora?","Actualizar Launcher",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            UpdateButton.Content="Descargando...";Log("Descargando y verificando "+available.Tag+"...");
            await LauncherUpdates.Prepare(available);
            Log("Actualización preparada. Reiniciando el Launcher...");
            SetBusy(false);Close();
        }
        catch(Exception ex)
        {
            UpdateButton.Content="Actualizaciones";UpdateButton.Background=new SolidColorBrush(Color.FromRgb(39,50,70));
            UpdateButton.ToolTip=ex.Message;
            if(interactive)MessageBox.Show(this,ex.Message,"Actualizaciones",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        finally{checkingUpdates=false;if(interactive)SetBusy(false);UpdateButton.IsEnabled=!busy;}
    }
    async void RefreshClick(object sender,RoutedEventArgs e)=>await Refresh();
    async void Selected(object sender,SelectionChangedEventArgs e)
    {
        if(!initialized)return;int epoch=++selectionEpoch;var g=Current;Enable();
        if(g==null){GameTitle.Text="Selecciona un juego";DetailCover.Source=null;DetailInitials.Text="ES";GameStatus.Text="Sin selección";LastSync.Text="";SavePath.Text="";ExeBox.Text="";ArgsBox.Text="";AutoSyncText.Text="";return;}
        GameTitle.Text=g.Name;DetailInitials.Text=g.Initials;DetailCover.Source=Tile?.Cover;LastSync.Text=$"Última sincronización: {g.Origin} · {g.Last}";SavePath.Text=string.IsNullOrEmpty(g.LocalPath)?"No configurada en este PC":g.LocalPath;
        var c=config.GetValueOrDefault(g.Id);ExeBox.Text=c?.Exe??"";ArgsBox.Text=c?.Args??"";AutoSyncText.Text=g.AutoSync==false?"":"Desactiva la sincronización automática del juego en EmuSync antes de usar este lanzador.";GameStatus.Text="Consultando estado…";
        try{var s=await api.Status(g.Id);if(epoch!=selectionEpoch||busy&&initialized&&Activity.Text.StartsWith("Jugando"))return;ShowState(s);}catch{if(epoch==selectionEpoch){GameStatus.Text="No se pudo verificar el estado";GameStatus.Foreground=Brushes.Salmon;}}
    }
    async Task CheckCurrent(){if(busy||checking||!connected||Current is not{} g)return;int epoch=selectionEpoch;checking=true;try{var s=await api.Status(g.Id);if(!busy&&epoch==selectionEpoch)ShowState(s);}catch{if(!busy&&epoch==selectionEpoch){GameStatus.Text="No se pudo verificar el estado";GameStatus.Foreground=Brushes.Salmon;}}finally{checking=false;}}
    void ShowState(SyncState s){GameStatus.Text=s.Label;GameStatus.Foreground=s.Label=="PC al día"?Brushes.LightGreen:Brushes.Khaki;if(s.LastSyncedAtUtc is{} t){var origin=api.Origin(s.LastSyncedFrom);Tile?.SetOrigin(origin);LastSync.Text=$"Última sincronización: {origin} · {t.ToLocalTime():dd/MM/yyyy HH:mm}";}}
    void BrowseClick(object sender,RoutedEventArgs e){var dialog=new OpenFileDialog{Filter="Ejecutables (*.exe)|*.exe",CheckFileExists=true};if(dialog.ShowDialog()==true)ExeBox.Text=dialog.FileName;}
    LaunchConfig SaveConfig(Game g){if(!configurationReadable)throw new InvalidOperationException("No se puede guardar hasta recuperar la configuración original.");var path=ExeBox.Text.Trim().Trim('"');if(!Path.IsPathFullyQualified(path)||!File.Exists(path)||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Selecciona un archivo .exe válido.");var c=new LaunchConfig{Exe=path,Args=ArgsBox.Text.Trim()};config[g.Id]=c;Store.Save(config);return c;}
    void SaveClick(object sender,RoutedEventArgs e){if(Current is not{} g)return;try{SaveConfig(g);Log("Configuración guardada.");}catch(Exception ex){Error(ex);}}
    void ShortcutClick(object sender,RoutedEventArgs e){if(Current is not{} g)return;try{var c=SaveConfig(g);var path=Shortcuts.Create(g,c,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));Log("Acceso directo creado en el escritorio: "+Path.GetFileName(path));Notify("Acceso directo creado",g.Name+" se abrirá con sincronización.");}catch(Exception ex){Error(ex);}}
    void FolderShortcutClick(object sender,RoutedEventArgs e)
    {
        if(busy||Current is not{} g)return;
        using var dialog=new System.Windows.Forms.FolderBrowserDialog{Description="Elige la carpeta para el acceso directo sincronizado",UseDescriptionForTitle=true,ShowNewFolderButton=true};
        if(dialog.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
        try{var c=SaveConfig(g);var path=Shortcuts.Create(g,c,dialog.SelectedPath);Log("Acceso directo creado: "+Path.GetFileName(path));Notify("Acceso directo creado",g.Name+" se abrirá con sincronización.");}catch(Exception ex){Error(ex);}
    }
    void SteamClick(object sender,RoutedEventArgs e)
    {
        if(busy||Current is not{} g)return;
        try
        {
            if(SteamShortcuts.SteamRunning())throw new InvalidOperationException("Cierra Steam por completo desde Steam → Salir. Luego pulsa Añadir a Steam otra vez.");
            var account=SteamShortcuts.SelectAccount(this,SteamShortcuts.Accounts());if(account==null)return;
            if(MessageBox.Show(this,"Se añadirá "+g.Name+" como juego ajeno a Steam en la cuenta seleccionada. Se conservará una copia de la biblioteca de accesos. ¿Continuar?","Añadir a Steam",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            var c=SaveConfig(g);SetBusy(true);
            var result=SteamShortcuts.Add(g,c,account.Config);
            string message=(result.Updated?"Acceso actualizado":"Juego añadido")+" a Steam. Abre Steam para verlo. "+(result.Cover?"Carátula lista. ":"Sin carátula disponible. ")+(result.Icon?"Icono listo.":"Icono no disponible.");
            Log(message);Notify("Steam",message);MessageBox.Show(this,message,"EmuSync Launcher",MessageBoxButton.OK,MessageBoxImage.Information);
        }catch(Exception ex){Error(ex);}finally{SetBusy(false);}
    }
    void Error(Exception e){Log("Atención: "+e.Message);Notify("EmuSync: atención",e.Message,true);MessageBox.Show(this,e.Message,"EmuSync Launcher",MessageBoxButton.OK,MessageBoxImage.Warning);}
    static bool IsRunning(string exe){foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))){using(p){return true;}}return false;}
    static async Task RunLauncher(LaunchConfig c)
    {
        var psi=new ProcessStartInfo("powershell.exe"){UseShellExecute=false,CreateNoWindow=true};
        psi.ArgumentList.Add("-NoProfile");psi.ArgumentList.Add("-NonInteractive");psi.ArgumentList.Add("-Command");psi.ArgumentList.Add("$ErrorActionPreference='Stop'; try { $p=@{FilePath=$env:ESL_EXE;WorkingDirectory=(Split-Path -LiteralPath $env:ESL_EXE);Wait=$true;PassThru=$true}; if($env:ESL_ARGS){$p.ArgumentList=$env:ESL_ARGS}; Start-Process @p | Out-Null; exit 0 } catch { exit 1 }");
        psi.Environment["ESL_EXE"]=c.Exe;psi.Environment["ESL_ARGS"]=c.Args;
        using var p=Process.Start(psi)??throw new InvalidOperationException("No se pudo abrir el lanzador.");await p.WaitForExitAsync();if(p.ExitCode!=0)throw new InvalidOperationException("No se pudo iniciar o esperar al lanzador.");
    }
    async void PlayClick(object sender,RoutedEventArgs e)=>await Play();
    async Task Play()
    {
        if(busy||!connected||Current is not{} g)return;SetBusy(true);++selectionEpoch;
        try{
            var c=SaveConfig(g);if(IsRunning(c.Exe))throw new InvalidOperationException("El lanzador ya está abierto. Ciérralo primero.");
            Log("Comprobando partida de "+g.Name+"…");Notify("Comprobando partida",g.Name);await api.Sync(g.Id,false,Log);ShowState(await api.Status(g.Id));
            if(IsRunning(c.Exe))throw new InvalidOperationException("El lanzador ya está abierto.");
            Notify("Partida lista","Abriendo "+g.Name);Log("Jugando a "+g.Name+". Cierra también el lanzador al terminar.");await RunLauncher(c);await Task.Delay(2000);
            if(IsRunning(c.Exe))throw new InvalidOperationException("El lanzador sigue abierto. Ciérralo antes de sincronizar.");
            Log("Juego cerrado. Comprobando partida…");Notify("Juego cerrado","Comprobando y subiendo la partida si has realizado cambios.");
            await api.Sync(g.Id,true,Log);ShowState(await api.Status(g.Id));Log("Todo al día. Ya puedes cambiar de dispositivo.");Notify("Sincronización confirmada",g.Name+" · Ya puedes cambiar de dispositivo.");
        }catch(Exception ex){Error(ex);GameStatus.Text="Sincronización no confirmada";GameStatus.Foreground=Brushes.Salmon;}finally{SetBusy(false);}
    }
    async void SyncClick(object sender,RoutedEventArgs e)
    {
        if(busy||Current is not{} g)return;SetBusy(true);++selectionEpoch;
        try{var c=config.GetValueOrDefault(g.Id);if(c!=null&&IsRunning(c.Exe))throw new InvalidOperationException("Cierra el juego y su lanzador antes de sincronizar.");var s=await api.Status(g.Id);s.Validate();if(s.RequiresDownload==true&&MessageBox.Show(this,"Se descargará la partida remota. Se guardará una copia local antes. ¿Continuar?","Confirmar descarga",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;await api.Sync(g.Id,false,Log);ShowState(await api.Status(g.Id));Notify("Sincronización confirmada",g.Name);}
        catch(Exception ex){Error(ex);}finally{SetBusy(false);}
    }
    internal FrameworkElement Preview(IReadOnlyList<Game> games)
    {
        connected=true;Connection.Text="● EmuSync conectado";Connection.Foreground=Brushes.LightGreen;
        var tiles=games.Select(g=>new GameTile(g)).ToList();
        GamesList.ItemsSource=tiles;GameCount.Text=$"{games.Count} juegos";GamesList.SelectedItem=tiles.FirstOrDefault();
        if(tiles.Count>0){GameStatus.Text="PC al día";GameStatus.Foreground=Brushes.LightGreen;}
        Activity.Text="Biblioteca actualizada.";Enable();
        return (FrameworkElement)Content;
    }
    void OnClosing(object? sender,CancelEventArgs e){if(busy){e.Cancel=true;MessageBox.Show(this,"Espera a que termine el juego o la sincronización antes de cerrar EmuSync Launcher.");}}
}


