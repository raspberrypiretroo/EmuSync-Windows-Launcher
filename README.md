# EmuSync Launcher para Windows

Lanzador independiente para juegos registrados en EmuSync. Sincroniza antes de abrir un ejecutable y vuelve a comprobar al cerrarlo. No es el cliente oficial de EmuSync.

## Descarga
[Última versión para Windows](https://github.com/raspberrypiretroo/EmuSync-Windows-Launcher/releases/latest).
Extrae el ZIP y abre EmuSyncLauncher.exe. Si actualizas manualmente, conserva la carpeta de instalación.

## Requisitos
- Windows 10/11 con .NET Desktop Runtime 9.
- EmuSync instalado y agente local activo.
- AutoSync desactivado para los juegos controlados mediante el lanzador.

## Carátulas y accesos (0.6.0)
Desde la ficha del juego, Gestionar carátulas permite importar imágenes propias o buscar en SteamGridDB con una clave API individual (solo en memoria durante la sesión). No se incluye ninguna clave. Selecciona la coincidencia del juego y el tipo: vertical, horizontal, fondo, logotipo o icono. Las imágenes se guardan localmente.
Añadir a Steam crea un acceso que pasa por el Launcher. Copia las imágenes disponibles si faltan en Steam. Aplicar a Steam reemplaza explícitamente las imágenes guardadas del acceso EmuSync, con una copia de seguridad local. Cierra Steam antes; no se alteran otros accesos. La biblioteca ficticia y el actualizador se han probado; la API en vivo y Steam real requieren comprobación por el usuario.

## Privacidad
Los juegos se obtienen del agente local; cada usuario selecciona sus ejecutables.
Los ajustes y carátulas se guardan en %LOCALAPPDATA%/EmuSyncLauncher. El programa no accede directamente a Dropbox. Se pueden buscar carátulas por nombre en Steam o importarlas manualmente. No se incluyen rutas, juegos, identificadores ni credenciales de un usuario.

## Actualizaciones
Se consulta GitHub Releases al iniciar y al pulsar Actualizaciones. La instalación requiere confirmación. Solo acepta publicaciones estables con paquete EmuSync-Launcher-Windows-vX.Y.Z.zip, carpeta EmuSync-Launcher-vX.Y.Z y los cuatro archivos del programa. Verifica tamaño, SHA-256 de GitHub y versión del DLL. Cierra el programa, reemplaza cuatro archivos, conserva copia local y reinicia. Si falla la sustitución, intenta restaurar los archivos anteriores. No modifica ajustes ni partidas. La comprobación no requiere tokens. SHA-256 verifica integridad, no es firma de autor independiente del repositorio.

## Compilación
SDK .NET 9: dotnet build -c Release. Sin paquetes NuGet externos.
No se ha elegido todavía una licencia de código abierto.
