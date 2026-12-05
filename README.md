# Steam Backup Scanner

Calcula cuánto espacio en disco necesitas para respaldar tu biblioteca de Steam — tanto lo que ya
tienes instalado como el resto de tu biblioteca en línea, aunque no esté instalado en este equipo.

## Cómo funciona

| Fuente | Qué aporta | Exactitud |
|---|---|---|
| Local (`appmanifest_*.acf`) | Tamaño exacto de lo que ya está instalado | Exacto |
| Steam Web API (`GetOwnedGames`) | Lista completa de juegos que posees | — |
| PICS (vía SteamKit2, sesión anónima) | Tamaño estimado de lo que no está instalado | Estimado (la misma cifra que muestra Steam antes de instalar) |

Sin una API Key, la app funciona igual mostrando sólo lo instalado localmente (tamaño exacto).
Con una API Key, además escanea tu biblioteca completa y estima el tamaño de lo no instalado.

## Requisitos

- Windows con Steam instalado y al menos una cuenta con sesión iniciada alguna vez (para listarla).
- .NET 9 SDK para compilar (`dotnet --version`).
- Opcional: una API Key de Steam (gratuita) en <https://steamcommunity.com/dev/apikey>, y que el
  perfil tenga "Detalles del juego" en **Público** (Perfil → Editar perfil → Privacidad).

## Compilar y ejecutar

```powershell
dotnet build
dotnet test
dotnet run --project src\SteamScanner
```

## Uso

1. Elige tu cuenta (se detectan automáticamente desde Steam) y, si quieres ver la biblioteca
   completa, pega tu API Key — sólo vive en memoria mientras la app está abierta; al cerrarla se
   olvida y hay que volver a pegarla la próxima vez.
2. Pulsa **Escanear**.
3. Marca los juegos a respaldar (por defecto, los ya instalados).
4. Elige la carpeta o unidad destino: la app te dice si cabe o cuánto falta.
5. Exporta el inventario a CSV o JSON si lo necesitas.

## Estructura

```
src/SteamScanner/       App WPF (.NET 9, MVVM con CommunityToolkit.Mvvm)
  Models/               Tipos de datos (GameEntry, SteamAccount, BackupEstimate, ...)
  Vdf/                  Lectura de archivos de Steam (VDF local, loginusers, appinfo.vdf)
  Services/             Steam Web API, PICS (SteamKit2), cálculo de tamaños, exportación
  ViewModels/, Views/   Interfaz
tests/SteamScanner.Tests/  Pruebas unitarias (xUnit)
```

## Notas y límites conocidos

- El tamaño estimado por PICS es el mismo que muestra el cliente de Steam antes de instalar; puede
  variar un poco del tamaño real en disco (idiomas instalados, archivos generados después, etc.).
  Cada fila de la tabla muestra su origen ("Exacto" o "Estimado") para que quede claro.
  Steam no expone un tamaño "comprimido" separado del tamaño de instalación en PICS, así que la
  cifra de respaldo es el tamaño de instalación real, no una estimación de descarga.
- Los depots compartidos entre juegos (p. ej. redistribuibles) se cuentan una sola vez al sumar el
  total de varios juegos seleccionados, nunca una vez por cada juego que los referencia.
- Los juegos que guardan sus depots dentro del `appinfo` de su propio DLC (campo `hasdepotsindlc`,
  una minoría de casos) no se contabilizan todavía; la mayoría de los juegos los declara directamente
  en su propia sección de depots, que sí está cubierta.
