# Prerrequisitos de desarrollo

Lo necesario para compilar, probar y modificar IAConector. Para dejarlo funcionando con Telegram, ver
[INSTALACION.md](INSTALACION.md).

## Obligatorios

| Herramienta | Versión | Verificar |
|-------------|---------|-----------|
| .NET SDK | 10.0.x (fijado en `global.json`) | `dotnet --version` |
| Git | 2.x | `git --version` |

```powershell
winget install Microsoft.DotNet.SDK.10
```

En macOS y Linux, instala el SDK de .NET 10 desde https://dotnet.microsoft.com/download o con el gestor de paquetes
de tu sistema.

## Para las funciones locales

| Herramienta | Para qué |
|-------------|----------|
| Claude Code CLI (`claude`) con sesión iniciada | El agente de cada sesión de herdr |
| herdr | Sesiones de agentes, `/sesiones`, temas del foro |
| Microsoft Edge o Google Chrome | Botón «📄 PDF» bajo los turnos de una sesión (sin uno, el botón te lo explica; ruta propia en `Pdf:BrowserPath`) |

## macOS y Linux

- Para correr el bot desde el código usa `dotnet run --project IAConector.Worker`; para dejarlo corriendo, instálalo con
  `sh scripts/publish.sh --install --autostart` (launchd o systemd), igual que `publish.ps1 -Install -Autostart` en
  Windows.
- Las comparaciones de rutas distinguen mayúsculas solo en Linux (`PathComparison`): en Windows y macOS
  `Repos` y `repos` son la misma carpeta.
- En Linux, el ejecutable publicado necesita `libicu` (viene en casi todas las distribuciones de escritorio).

## Paquetes de instalación

`scripts/publish.ps1` (Windows) o `sh scripts/publish.sh` (macOS y Linux) arman los paquetes autocontenidos de los
cinco runtimes desde cualquier sistema, con `SHA256SUMS`. `.github/workflows/release.yml` los arma al subir un tag
`vX.Y.Z`, pero todavía no se ha subido ninguno. Detalle en [INSTALACION.md](INSTALACION.md#armar-los-paquetes).

El instalador de Windows con la app de escritorio (Velopack) se arma aparte, con
`scripts\package\package-windows.ps1`. Usa `vpk` 1.2.161, la herramienta local fijada en `.config/dotnet-tools.json`
(el script corre `dotnet tool restore` para instalarla). `release.yml` no lo arma. Detalle en
[INSTALACION.md](INSTALACION.md#armar-el-instalador).

## Editor

| Opción | Nota |
|--------|------|
| Visual Studio 2026 | Necesario para abrir la solución en Visual Studio (.NET 10 usa MSBuild 18). VS 2022 no la abre |
| VS Code / Cursor | Con C# Dev Kit; todo funciona por `dotnet` CLI |

## Migraciones (EF Core)

```powershell
dotnet tool install --global dotnet-ef
cd IAConector.Infra.EntityFramework
dotnet ef migrations add <Nombre> --project . --startup-project .
```

- El bot aplica las migraciones solo al arrancar; no hace falta `database update`.
- La base es SQLite: no hace falta ningún servidor para generar migraciones ni para correr las pruebas.
- Antes de commitear, confirma que el modelo y las migraciones calzan:
  `dotnet ef migrations has-pending-model-changes --project IAConector.Infra.EntityFramework` debe decir que no hay cambios.
- Revisa la migración generada: si EF interpreta un cambio de columna como renombre, ajústala a mano.

## Verificar el entorno

```powershell
dotnet restore IAConector.sln
dotnet build IAConector.sln
dotnet test IAConector.sln
```

## Compilar con el bot corriendo

El bot en ejecución bloquea su carpeta `bin`. Para compilar sin detenerlo, usa otra salida:

```powershell
dotnet build IAConector.Worker -p:OutDir="$env:TEMP\iaconector-build\"
```

## Problemas comunes

| Problema | Solución |
|----------|----------|
| `dotnet` no reconocido | Instalar SDK 10 y reiniciar la terminal |
| VS 2022: no encuentra `Microsoft.NET.Sdk.Worker` | Usar VS 2026 o `dotnet build` |
| `NETSDK1064` / falta `project.assets.json` | `dotnet restore IAConector.sln` por terminal |
| Archivo bloqueado al compilar | El bot está corriendo: detenlo o compila con `OutDir` |
| `database is locked` | Otro programa tiene `iaconector.db` abierto con un candado (por ejemplo, un visor de SQLite); ciérralo |
