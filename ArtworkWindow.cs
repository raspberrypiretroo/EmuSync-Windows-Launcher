using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace EmuSyncLauncher;

internal sealed class ArtworkWindow:Window
{
    static string sessionKey="";
    readonly Game game;
    readonly ComboBox kinds=new(){ItemsSource=Enum.GetValues<ArtKind>(),SelectedIndex=0,MinWidth=180};
    readonly TextBox query=new(){MinWidth=220};
    readonly PasswordBox key=new(){MinWidth=160};
    readonly ComboBox matches=new(){MinWidth=220};
    readonly WrapPanel results=new();
    readonly Image preview=new(){Height=205,Stretch=Stretch.Uniform};
    readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray};
    readonly Button search=new(){Content="Buscar juegos"},load=new(){Content="Ver imágenes"},import=new(){Content="Importar imagen"},apply=new(){Content="Aplicar a Steam"};
    ArtKind Kind=>kinds.SelectedItem is ArtKind k?k:ArtKind.Portrait;
    bool busy;
    internal ArtworkWindow(Window owner,Game game)
    {
        this.game=game;Owner=owner;Title="Carátulas · "+game.Name;Width=960;Height=740;MinWidth=720;MinHeight=570;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=new SolidColorBrush(Color.FromRgb(17,21,30));Foreground=Brushes.White;FontFamily=new FontFamily("Segoe UI");
        var buttons=new Style(typeof(Button));buttons.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(12,9,12,9)));buttons.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(0,0,8,6)));Resources[typeof(Button)]=buttons;
        var root=new DockPanel{Margin=new Thickness(22)};Content=root;
        var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        header.Children.Add(new TextBlock{Text=game.Name,FontSize=23,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        var settings=new WrapPanel{Margin=new Thickness(0,0,0,10)};header.Children.Add(settings);
        var template=new DataTemplate();var f=new FrameworkElementFactory(typeof(TextBlock));f.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding{Converter=new KindLabel()});template.VisualTree=f;kinds.ItemTemplate=template;
        settings.Children.Add(kinds);settings.Children.Add(import);var site=new Button{Content="Abrir SteamGridDB"};settings.Children.Add(site);settings.Children.Add(apply);
        var line=new WrapPanel{Margin=new Thickness(0,0,0,6)};header.Children.Add(line);
        line.Children.Add(new TextBlock{Text="Clave API (solo esta sesión):",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)});
        key.Password=sessionKey;key.Margin=new Thickness(0,0,8,6);line.Children.Add(key);var getKey=new Button{Content="Obtener clave"};line.Children.Add(getKey);
        var searchLine=new WrapPanel{Margin=new Thickness(0,0,0,6)};header.Children.Add(searchLine);query.Text=game.Name;query.Margin=new Thickness(0,0,8,6);searchLine.Children.Add(query);searchLine.Children.Add(search);matches.Margin=new Thickness(0,0,8,6);searchLine.Children.Add(matches);searchLine.Children.Add(load);
        var footer=new StackPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);footer.Children.Add(status);var close=new Button{Content="Cerrar",HorizontalAlignment=HorizontalAlignment.Right,IsCancel=true};footer.Children.Add(close);
        var main=new Grid();main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(240)});main.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});root.Children.Add(main);
        var current=new StackPanel{Margin=new Thickness(0,0,18,0)};main.Children.Add(current);current.Children.Add(new TextBlock{Text="Imagen guardada",FontSize=16,Margin=new Thickness(0,0,0,10)});current.Children.Add(preview);
        var scroller=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=results};Grid.SetColumn(scroller,1);main.Children.Add(scroller);
        kinds.SelectionChanged+=(_,_)=>{results.Children.Clear();UpdatePreview();};
        import.Click+=(_,_)=>{try{var dlg=new OpenFileDialog{Filter="Imágenes|*.jpg;*.jpeg;*.png;*.bmp;*.ico",CheckFileExists=true};if(dlg.ShowDialog(this)==true){Artwork.Import(game.Id,Kind,dlg.FileName);UpdatePreview();status.Text="Imagen guardada. Puedes aplicarla a Steam.";}}catch(Exception e){status.Text=e.Message;}};
        site.Click+=(_,_)=>Open("https://www.steamgriddb.com/search/grids?term="+Uri.EscapeDataString(query.Text));
        getKey.Click+=(_,_)=>Open("https://www.steamgriddb.com/profile/preferences/api");
        search.Click+=async(_,_)=>await Work(async()=>{matches.ItemsSource=await Artwork.Search(sessionKey,query.Text.Trim());matches.SelectedIndex=matches.Items.Count>0?0:-1;status.Text=matches.Items.Count+" coincidencias. Selecciona el juego y pulsa Ver imágenes.";});
        load.Click+=async(_,_)=>await Work(async()=>{
            if(matches.SelectedItem is not ArtGame found)throw new IOException("Selecciona primero un juego.");
            var kind=Kind;results.Children.Clear();var list=await Artwork.Results(sessionKey,found.Id,kind);
            foreach(var item in list)
            {
                var button=new Button{Width=150,Height=175,ToolTip="Guardar "+item.Width+" × "+item.Height};
                var panel=new StackPanel();var image=new Image{Height=132,Stretch=Stretch.Uniform};panel.Children.Add(image);panel.Children.Add(new TextBlock{Text=item.Width+" × "+item.Height,HorizontalAlignment=HorizontalAlignment.Center});button.Content=panel;results.Children.Add(button);
                button.Click+=async(_,_)=>await Work(async()=>{var bytes=await Artwork.Download(item.Url);Artwork.Save(game.Id,kind,bytes);UpdatePreview();status.Text="Imagen guardada. Puedes aplicarla a Steam.";});
                try{image.Source=Artwork.Decode(await Artwork.Download(item.Thumb),240);}catch{panel.Children.Add(new TextBlock{Text="Sin vista previa"});}
            }
            status.Text=list.Count+" imágenes. Pulsa una para guardarla.";
        });
        apply.Click+=(_,_)=>{try{
            if(SteamShortcuts.SteamRunning())throw new IOException("Cierra Steam desde Steam → Salir antes de aplicar las imágenes.");
            var account=SteamShortcuts.SelectAccount(this,SteamShortcuts.Accounts());if(account==null)return;
            if(MessageBox.Show(this,"Se reemplazarán las imágenes elegidas de este acceso EmuSync. Se guardará una copia de las anteriores. ¿Continuar?","Aplicar a Steam",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            status.Text=SteamShortcuts.ApplyArtwork(game,account.Config)+" imágenes aplicadas. Abre Steam para verlas.";
        }catch(Exception e){status.Text=e.Message;}};
        Closing+=(_,e)=>{if(busy)e.Cancel=true;};UpdatePreview();status.Text="Importa tus imágenes o busca en SteamGridDB. Puedes usarlas sin tocar los guardados.";
    }
    void UpdatePreview()=>preview.Source=Artwork.Cached(game.Id,Kind);
    void Open(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception e){status.Text=e.Message;}}
    async Task Work(Func<Task> action)
    {
        if(busy)return;busy=true;sessionKey=key.Password.Trim();search.IsEnabled=load.IsEnabled=import.IsEnabled=apply.IsEnabled=kinds.IsEnabled=matches.IsEnabled=false;results.IsEnabled=false;status.Text="Cargando...";
        try{await action();}catch(Exception e){status.Text=e.Message;}finally{busy=false;search.IsEnabled=load.IsEnabled=import.IsEnabled=apply.IsEnabled=kinds.IsEnabled=matches.IsEnabled=true;results.IsEnabled=true;}
    }
    sealed class KindLabel:System.Windows.Data.IValueConverter
    {
        public object Convert(object value,Type targetType,object parameter,System.Globalization.CultureInfo culture)=>value is ArtKind k?Artwork.Label(k):"";
        public object ConvertBack(object value,Type targetType,object parameter,System.Globalization.CultureInfo culture)=>throw new NotSupportedException();
    }
}
