# EmuSync Launcher para Windows

Lanzador independiente para juegos registrados en EmuSync. Sincroniza antes de abrir un ejecutable y vuelve a comprobar al cerrarlo. No es el cliente oficial de EmuSync.

## Descarga
[Última versión para Windows](https://github.com/raspberrypiretroo/EmuSync-Windows-Launcher/releases/latest).
Extrae el ZIP y abre EmuSyncLauncher.exe. Si actualizas manualmente, conserva la carpeta de instalación.

## Requisitos
- Windows 10/11 con .NET Desktop Runtime 9.
- EmuSync instalado y agente local activo.
- AutoSync desactivado para los juegos controlados mediante el lanzador.

## Accesos (0.5.0)
Desde la ficha del juego se puede crear un acceso directo en el escritorio, elegir otra carpeta o añadirlo a Steam como juego ajeno a Steam. Todos usan EmuSync Launcher con el identificador del juego: sincronizan antes de arrancar y al cerrar el lanzador.
Para añadir a Steam, ciérralo por completo mediante Steam → Salir. Si hay varias cuentas locales, selecciona una. Se crea una copia de shortcuts.vdf en %LOCALAPPDATA%/EmuSyncLauncher/SteamBackups. No se crean duplicados intencionadamente: una entrada existente del mismo juego se actualiza. Las carátulas existentes se respetan; se añade la portada vertical que tenga el Launcher y el icono del ejecutable cuando están disponibles. No descarga banners ni logos adicionales. Abre Steam al terminar.
Se ha probado con una biblioteca ficticia; la prueba en Steam real queda pendiente.

## Privacidad
Los juegos se obtienen del agente local; cada usuario selecciona sus ejecutables.
Los ajustes y carátulas se guardan en %LOCALAPPDATA%/EmuSyncLauncher. El programa no accede directamente a Dropbox. Se pueden buscar carátulas por nombre en Steam o importarlas manualmente. No se incluyen rutas, juegos, identificadores ni credenciales de un usuario.

## Actualizaciones
Se consulta GitHub Releases al iniciar y al pulsar Actualizaciones. La instalación requiere confirmación. Solo acepta publicaciones estables con paquete EmuSync-Launcher-Windows-vX.Y.Z.zip, carpeta EmuSync-Launcher-vX.Y.Z y los cuatro archivos del programa. Verifica tamaño, SHA-256 de GitHub y versión del DLL. Cierra el programa, reemplaza cuatro archivos, conserva copia local y reinicia. Si falla la sustitución, intenta restaurar los archivos anteriores. No modifica ajustes ni partidas. La comprobación no requiere tokens. SHA-256 verifica integridad, no es firma de autor independiente del repositorio.

## Compilación
SDK .NET 9: dotnet build -c Release. Sin paquetes NuGet externos.
No se ha elegido todavía una licencia de código abierto.
