using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Diagnostics;
namespace EmuSyncLauncher;
public sealed record Game(string Id,string Name,bool? AutoSync,Dictionary<string,string>? SyncSourceIdLocations,string? LastSyncedFrom,DateTimeOffset? LastSyncTimeUtc)
{
    [JsonIgnore] public string? LocalDeviceId {get;init;}
    [JsonIgnore] public string Origin {get;init;}="Sin sincronizar";
    public string LocalPath=>LocalDeviceId is{} id?SyncSourceIdLocations?.GetValueOrDefault(id)??"":"";
    public string Initials=>string.Concat(Name.Split(' ',StringSplitOptions.RemoveEmptyEntries).Take(3).Select(x=>x[0])).ToUpperInvariant();
    public string Last=>LastSyncTimeUtc?.ToLocalTime().ToString("dd/MM/yyyy HH:mm")??"Sin fecha";
}
public sealed record SyncState(bool? RequiresUpload,bool? RequiresDownload,bool? LocalFolderPathIsUnset,bool? LocalFolderPathExists,DateTimeOffset? LastSyncedAtUtc,string? LastSyncedFrom)
{
    public void Validate()
    {
        if(RequiresUpload is null||RequiresDownload is null||LocalFolderPathIsUnset is null||LocalFolderPathExists is null)throw new InvalidOperationException("Respuesta inesperada de EmuSync.");
        if(LocalFolderPathIsUnset==true||LocalFolderPathExists!=true)throw new InvalidOperationException("La carpeta local de guardado no existe o no está configurada.");
        if(RequiresUpload==true&&RequiresDownload==true)throw new InvalidOperationException("Conflicto de partidas. Revísalo en EmuSync.");
    }
    public string Label=>LocalFolderPathExists!=true||LocalFolderPathIsUnset!=false?"Ruta no disponible":RequiresUpload==true&&RequiresDownload==true?"Conflicto":RequiresUpload==true?"Pendiente de subir":RequiresDownload==true?"Pendiente de descargar":RequiresUpload==false&&RequiresDownload==false?"PC al día":"Sin verificar";
}
public sealed class SyncApi
{
    // No se almacena ningún identificador personal. EmuSync informa del dispositivo local.
    public sealed record Device(string Id,string? Name,int? PlatformId);
    Device? local;
    Dictionary<string,string> deviceNames=new(StringComparer.Ordinal);
    readonly HttpClient http=new(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){BaseAddress=new Uri("http://127.0.0.1:5353/"),Timeout=TimeSpan.FromSeconds(180)};
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true};
    async Task<JsonDocument> Get(string path){using var response=await http.GetAsync(path);response.EnsureSuccessStatusCode();return JsonDocument.Parse(await response.Content.ReadAsStringAsync());}
    static JsonElement Unwrap(JsonElement root)=>root.ValueKind==JsonValueKind.Object&&root.TryGetProperty("value",out var val)?val:root;
    public string Origin(string? id)=>string.IsNullOrEmpty(id)?"Sin sincronizar":id==local?.Id?"PC":deviceNames.GetValueOrDefault(id,"Otro dispositivo");
    public async Task<Device> LocalDevice()
    {
        try{using var doc=await Get("SyncSource/Local");var result=JsonSerializer.Deserialize<Device>(Unwrap(doc.RootElement).GetRawText(),Json);if(result==null||!Covers.ValidId(result.Id))throw new InvalidOperationException("Identificador local no válido.");local=result;return result;}
        catch(Exception ex){local=null;throw new InvalidOperationException("No se pudo identificar este PC en EmuSync. Comprueba el agente y el dispositivo local antes de sincronizar.",ex);}
    }
    public async Task<List<Game>> Games()
    {
        var current=await LocalDevice();
        try{using var devices=await Get("SyncSource");var all=JsonSerializer.Deserialize<List<Device>>(Unwrap(devices.RootElement).GetRawText(),Json)??new();deviceNames=all.Where(d=>!string.IsNullOrWhiteSpace(d.Id)&&!string.IsNullOrWhiteSpace(d.Name)).GroupBy(d=>d.Id).ToDictionary(g=>g.Key,g=>g.First().Name!,StringComparer.Ordinal);}catch{deviceNames=new(StringComparer.Ordinal);}
        using var doc=await Get("Game");var games=JsonSerializer.Deserialize<List<Game>>(Unwrap(doc.RootElement).GetRawText(),Json)??throw new InvalidOperationException("Lista de juegos no disponible.");
        return games.Select(g=>g with{LocalDeviceId=current.Id,Origin=Origin(g.LastSyncedFrom)}).ToList();
    }
    public async Task<SyncState> Status(string id){using var doc=await Get("GameSync/"+Uri.EscapeDataString(id));return JsonSerializer.Deserialize<SyncState>(doc.RootElement.GetRawText(),Json)??throw new InvalidOperationException("Estado no disponible.");}
    public async Task Sync(string id,bool after,Action<string> progress)
    {
        var g=(await Games()).Single(x=>x.Id==id);
        if(g.AutoSync!=false)throw new InvalidOperationException("Desactiva «Automatically sync this game?» en EmuSync antes de usar este lanzador.");
        var state=await Status(id);state.Validate();
        if(after&&state.RequiresDownload==true)throw new InvalidOperationException("Hay una versión remota más reciente. No se descargará después de jugar. Revisa EmuSync.");
        if(state.RequiresDownload==true){progress("Creando copia local antes de descargar…");await Task.Run(()=>Store.Backup(g));var again=await Status(id);again.Validate();if(again.RequiresDownload!=true||again.RequiresUpload==true)throw new InvalidOperationException("El estado cambió durante la copia. Vuelve a comprobarlo.");}
        if(state.RequiresDownload==false&&state.RequiresUpload==false){progress("Partida al día.");return;}
        progress(state.RequiresDownload==true?"Descargando partida…":"Subiendo partida…");
        using(var response=await http.PostAsync("GameSync/"+Uri.EscapeDataString(id),null))response.EnsureSuccessStatusCode();
        var deadline=DateTime.UtcNow.AddSeconds(90);
        do{state=await Status(id);state.Validate();if(after&&state.RequiresDownload==true)throw new InvalidOperationException("Apareció una versión remota nueva. Revisa EmuSync.");if(state.RequiresUpload==false&&state.RequiresDownload==false){progress("Sincronización confirmada.");return;}await Task.Delay(2000);}while(DateTime.UtcNow<deadline);
        throw new TimeoutException("EmuSync no confirmó la sincronización. No cambies de dispositivo todavía.");
    }
}
public sealed class LaunchConfig {public string Exe{get;set;}="";public string Args{get;set;}="";}
public static class Store
{
    public static readonly string Root=Environment.GetEnvironmentVariable("EMUSYNC_LAUNCHER_TEST_ROOT")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EmuSyncLauncher");
    static string ConfigPath=>Path.Combine(Root,"games.json");
    // Se mantiene exactamente el directorio y formato usados en versiones anteriores.
    static void PreserveConfiguration()
    {
        if(!File.Exists(ConfigPath))return;
        var migration=Path.Combine(Root,"Migration","before-0.3.0");
        Directory.CreateDirectory(migration);
        var backup=Path.Combine(migration,"games.json");
        if(!File.Exists(backup))File.Copy(ConfigPath,backup,false);
        var notice=Path.Combine(Root,"notices.txt");
        var noticeBackup=Path.Combine(migration,"notices.txt");
        if(File.Exists(notice)&&!File.Exists(noticeBackup))File.Copy(notice,noticeBackup,false);
    }
    public static Dictionary<string,LaunchConfig> Load()
    {
        if(!File.Exists(ConfigPath))return new();
        PreserveConfiguration();
        return JsonSerializer.Deserialize<Dictionary<string,LaunchConfig>>(File.ReadAllText(ConfigPath))??throw new InvalidDataException("La configuración anterior está vacía o no es válida.");
    }
    public static void Save(Dictionary<string,LaunchConfig> data)
    {
        Directory.CreateDirectory(Root);PreserveConfiguration();
        var tmp=ConfigPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));File.Move(tmp,ConfigPath,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static void Backup(Game g)
    {
        if(string.IsNullOrWhiteSpace(g.LocalDeviceId)||!Path.IsPathFullyQualified(g.LocalPath)||!Directory.Exists(g.LocalPath)||!System.Text.RegularExpressions.Regex.IsMatch(g.Id,"^[a-zA-Z0-9_-]+$"))throw new InvalidOperationException("No se pudo encontrar la carpeta local del juego para protegerla.");
        var src=Path.GetFullPath(g.LocalPath);var dest=Path.Combine(Root,"Backups",g.Id,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6]);Directory.CreateDirectory(dest);
        if(dest.StartsWith(src.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("La copia no puede estar dentro de la partida.");
        Copy(src,dest);
        static void Copy(string from,string to){foreach(var f in Directory.EnumerateFiles(from)){if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)throw new IOException("La carpeta contiene enlaces; copia manual necesaria.");File.Copy(f,Path.Combine(to,Path.GetFileName(f)));}foreach(var d in Directory.EnumerateDirectories(from)){if((File.GetAttributes(d)&FileAttributes.ReparsePoint)!=0)throw new IOException("La carpeta contiene enlaces; copia manual necesaria.");var target=Path.Combine(to,Path.GetFileName(d));Directory.CreateDirectory(target);Copy(d,target);}}
    }
    public static void Note(string s){try{Directory.CreateDirectory(Root);File.AppendAllText(Path.Combine(Root,"activity.log"),DateTime.Now.ToString("s")+" "+s+Environment.NewLine);}catch{}}
}
