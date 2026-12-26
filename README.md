# EmuSync Launcher para Windows

Lanzador independiente para juegos registrados en EmuSync. Sincroniza antes de abrir un ejecutable y vuelve a comprobar al cerrarlo. Este proyecto no es el cliente oficial de EmuSync.

## Descarga
[Descargar la última versión para Windows](https://github.com/raspberrypiretroo/EmuSync-Windows-Launcher/releases/latest). Extrae el ZIP y abre EmuSyncLauncher.exe. Si actualizas manualmente, conserva la carpeta de instalación.

## Requisitos
- Windows 10/11 con .NET Desktop Runtime 9.
- EmuSync instalado y agente local activo.
- AutoSync desactivado para los juegos controlados mediante el lanzador.

## Configuración y privacidad
Los juegos se obtienen del agente local; cada usuario selecciona sus ejecutables. Los ajustes y carátulas se guardan en %LOCALAPPDATA%/EmuSyncLauncher. El programa no accede directamente a Dropbox. Se pueden buscar carátulas por nombre en Steam o importarlas manualmente. No se incluyen rutas, juegos, identificadores ni credenciales de un usuario.

## Actualizaciones (0.4.0)
Se consulta GitHub Releases al iniciar y al pulsar Actualizaciones. La instalación requiere confirmación. Solo acepta publicaciones estables con paquete EmuSync-Launcher-Windows-vX.Y.Z.zip, carpeta EmuSync-Launcher-vX.Y.Z y los cuatro archivos del programa. Verifica tamaño, SHA-256 de GitHub y versión del DLL. Cierra el programa, reemplaza cuatro archivos, conserva copia local y reinicia. Si falla la sustitución, intenta restaurar los archivos anteriores. No modifica ajustes ni partidas. La comprobación no requiere tokens. SHA-256 verifica integridad, no es firma de autor independiente del repositorio. La instalación de una nueva versión desde GitHub se validará en la siguiente release.

## Compilación
SDK .NET 9: `dotnet build -c Release`. Sin paquetes NuGet externos.

No se ha elegido todavía una licencia de código abierto.
