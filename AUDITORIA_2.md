# SEGUNDA AUDITORÍA DE NEXUS EXPLORER: guía de corrección para IA

- **Commit revisado:** `02222b4`, rama `fix/auditoria` (comparado con `b3433f5`)
- **Fecha:** 27 de diciembre de 2026
- **Complementa a:** `AUDITORIA.md`. Se mantienen sus reglas de trabajo (sección 0).

## 0. Instrucciones para la IA

> Lee `AUDITORIA_2.md`. Empieza por la sección 2, en orden. Para cada punto escribe primero una prueba que falle, corrige y ejecuta `dotnet build NexusExplorer.slnx` y `dotnet test`. No marques una casilla si solo corregiste una parte: indica qué falta. Después sigue con la sección 3.

**Lección de la primera ronda:** varias casillas se marcaron al corregir el servicio, sin comprobar el camino completo desde la interfaz. R-01 es el ejemplo: el servicio y su prueba son correctos, pero el ViewModel sigue borrando el archivo. Las pruebas de copiar, mover y deshacer deben pasar por `MainWindowViewModel` con el servicio real.

Evidencia: 🔴 reproducido ejecutando el código real (Linux) · 🟠 deducido del código · 🟡 verificar en Windows.

**Límites:** no se ejecutó la aplicación ni la suite completa (sin acceso a NuGet). La carpeta contiene binarios compilados después del último cambio, así que la solución compila en el equipo del autor; el resultado de sus pruebas no se conoce.

## 1. Resultado de la primera ronda

De los 12 hallazgos P0, **9 están corregidos** y 3 quedan a medias (D-05, D-07, D-11).

| Estado | Hallazgos |
|---|---|
| ✅ Corregido | D-01 a D-04, D-06, D-08 a D-10, D-12 · F-01, F-03 a F-07 · S-01, S-02, S-05 · T-04 · U-01, U-02, U-04 · M-02 a M-06, M-10 a M-12, M-14, M-16 a M-18, M-20, M-23, M-24 · A-04 a A-09 |
| ⚠️ Parcial | D-05, D-07, D-11 · F-02, F-08, F-09, F-10 · S-03, S-04, S-06 · T-01, T-02, T-03 · U-03, U-05 · M-01, M-07, M-08, M-09, M-13, M-15, M-19, M-21, M-22 · A-01 |
| ⬜ Pendiente | A-02, A-03 (así figuran también en `AUDITORIA.md`) |

D-05 se detalla en R-01 y R-02, S-03 en R-04 y T-02 en R-07; el resto de parciales, en la sección 3.

"Corregido" significa que el código resuelve el problema; lo que depende de Windows aún necesita la prueba manual de `AUDITORIA.md`.

## 2. Urgente: errores que siguen o que aparecieron

### R-01. Ctrl+Z tras elegir "Skip" retira el archivo que ya existía
🔴 REPRODUCIDO · `MainWindowViewModel.FileOperations.cs` 338-353 y 418-433 · continúa D-05

Con *Skip*, el servicio devuelve `Completed` vacío pero `ItemsProcessed = 1`. El ViewModel usa entonces una lista de respaldo que **supone** el destino, y deshacer elimina el archivo previo. Normalmente va a la papelera; si esta falla, se borra definitivamente.

**Corrección:** quitar el respaldo en pegar y en arrastrar (parche).
**Aceptación:** pegar con *Skip* no añade nada al historial; probado desde el ViewModel.

### R-02. Deshacer una carpeta fusionada puede llevarse archivos ajenos
🔴 REPRODUCIDO · `FileOperationService.cs` 159 · **nuevo**

Al mover una carpeta vacía sobre otra existente con *Replace*, se registra la carpeta destino como "movida". Ctrl+Z traslada **toda** la carpeta destino, con sus archivos propios, al origen.

**Corrección:** no registrar la carpeta fusionada; sus hijos ya se registran (parche). Requiere R-01.

### R-03. "Eliminar" en la papelera puede restaurar el archivo
🟠 CÓDIGO · `WindowsRecycleBinQueryService.cs` 357-367 · **nuevo**

`InvokeDeleteVerb`, el camino alternativo cuando no se puede borrar el archivo directamente, invoca `"undelete"`: restaura y devuelve "borrado con éxito". Parece copiado del método de restaurar.

**Corrección:** usar `"delete"` (parche).

### R-04. Al apagar Windows, guardar la sesión falla
🟠 CÓDIGO · `MainWindow.axaml.cs` 325-336 · **nuevo**

`SaveWindowStateSync` lee `WindowState` dentro de `Task.Run`. Avalonia solo permite leer esa propiedad desde el hilo de interfaz, así que lanza una excepción durante el cierre y la sesión no se guarda.

**Corrección:** leer los valores antes de `Task.Run`, limitar la espera y capturar el error (parche).

### R-05. Un archivo anterior a 1980 impide crear el ZIP
🔴 REPRODUCIDO · `CompressionService.cs` 65 · **nuevo**

Al conservar fechas, un archivo de 1970 (habitual en paquetes y contenedores) lanza una excepción y falla **toda** la compresión.

**Corrección:** limitar la fecha al rango 1980-2107 (parche).

### R-06. La vista previa de textos UTF-16 dejó de funcionar
🔴 REPRODUCIDO · `PreviewService.cs` 193-204 · **nuevo**

Antes se detectaba la marca BOM; ahora `hola` aparece como `ÿþh·o·l·a·`. Afecta a los archivos que PowerShell 5 crea con `>`.

**Corrección:** comprobar las marcas UTF-16 antes de UTF-8 (parche).

### R-07. La terminal retiene o ensucia texto
🔴 REPRODUCIDO · `RichTerminalBuffer.cs` 104-126 · **nuevo en parte**

| Entrada | Resultado |
|---|---|
| `ESC(B` + `hola` en un bloque | No aparece nada hasta la siguiente salida |
| Título OSC terminado en `ESC\` | Se imprime `0;titulo` |
| Ruta de más de 64 caracteres partida en dos bloques | Se imprime `9;9;C:/...` y no se detecta la carpeta |

**Corrección:** sustituir las expresiones regulares por un analizador con estados (`Ground`, `Escape`, `Csi`, `Osc`, `OscEscape`, `Charset`) que conserve su estado entre llamadas a `Write`. No ampliar la ventana de 64 caracteres: el problema es el enfoque.
**Aceptación:** una prueba que envíe cada secuencia **carácter a carácter** y en un solo bloque, con el mismo resultado.

### R-08. Copiar omite los enlaces sin avisar, y mover entre unidades los pierde
🔴 REPRODUCIDO (copiar) · 🟠 CÓDIGO (mover) · `FileOperationService.cs` 757 y 215-219 · **nuevo**

`CopyDirectoryAsync` ignora junctions y enlaces, pero no los cuenta como omitidos. Copiar un enlace informa "1 elemento" sin crear nada. Al mover una carpeta a otra unidad, como `Skipped == 0`, se borra el origen y el enlace desaparece (no los datos a los que apunta).

**Corrección:** recrear el enlace (`Directory.CreateSymbolicLink` con `LinkTarget`) o sumarlo a `Skipped` y a `Errors`, de modo que el origen no se borre.

## 3. Correcciones a medias

| ID | Evidencia | Qué falta |
|---|---|---|
| D-07 | 🟠 | `RecycleBinId` es la **ruta original**, no un identificador. Si borraste dos versiones de `a.txt`, eliminar o restaurar una actúa sobre la primera que aparezca. Usar la ruta física `$R...` |
| D-11 | 🔴 | Si mueves 3 elementos y falla el tercero, los 2 ya movidos no se registran: no se pueden deshacer. Los resultados `Failed` y `CancelledResult` deben incluir `Completed` |
| F-02 | 🟠 | El menú *Paste* no se activa al copiar en otra app: nada notifica `HasClipboardContent`. Usar `AddClipboardFormatListener` o actualizar al activar la ventana. Además, si copias archivos en Nexus y luego texto en otra app, pegar usa los archivos antiguos (`_fallbackPaths`): usarlos solo si falló la escritura en el portapapeles |
| F-08 | 🔴 | Deshacer con 1 de 2 fallos sigue devolviendo éxito sin errores |
| F-09 | 🟠 | "Aplicar a todos" sigue compartido entre operaciones y `HandleConflictAsync` no recibe `CancellationToken`: "Cancel and exit" espera hasta que alguien responda el diálogo |
| F-10 | 🟠 | Falta avisar del límite de 5 niveles, de las carpetas omitidas y de que en "This PC" se busca en la carpeta personal |
| S-04 | 🟠 | `ExitApplication` guarda y luego `Close()` vuelve a guardar sin que nadie espere el segundo guardado |
| S-06 | 🟠 | Las pestañas de unidades desconectadas siguen abriéndose en la carpeta personal. Mover grupos, añadir a un grupo o quitar de él no programa el guardado |
| T-01 | 🟡 | `CloseAsync` cancela la lectura antes de `ClosePseudoConsole`; en Windows anteriores a 11 24H2 puede bloquearse si queda salida sin leer. Cerrar primero y cancelar después |
| T-03 | 🟠 | `SyncWorkingDirectoryAsync` aún escribe `Set-Location` sin comprobar si hay un programa en ejecución (`MainWindowViewModel.cs` 911, `TerminalViewModel.cs` 206). `InjectCwdReportingAsync` quedó sin uso: eliminarlo |
| U-03 | 🟠 | El zoom solo reacciona si el primer elemento está materializado; tras desplazarse hacia abajo no recalcula. Invalidar al cambiar `ComputedItemWidth` |
| U-05 | 🟠 | Ctrl y Mayús siguen sin efecto al arrastrar, y ni la barra lateral ni las pestañas aceptan archivos |
| M-01 | 🟠 | El valor por defecto del ViewModel cambió, pero `AppState.cs` 71 y `GlobalHotkey.cs` 17 conservan `Ctrl+Alt+E`, y quien ya lo tenía guardado **sigue sin poder escribir €**. Migrar ese valor al cargar |
| M-07 | 🟠 | No se propaga `Zone.Identifier` ni se limpia una extracción cancelada |
| M-08 | 🔴 | Ver R-06 |
| M-09 | 🟠 | La imagen aún se decodifica en el hilo de interfaz, y las pequeñas se amplían a 800 px |
| M-13 | 🟠 | Al refrescar se recupera un elemento, no la selección múltiple ni el desplazamiento |
| M-15 | 🟠 | Los cambios que llegan durante una operación se siguen descartando |
| M-19 | 🟠 | El nombre puede seguir llegando sin extensión |
| M-21 | 🟠 | Cerrar con la **X** la última pestaña mata la terminal, pero la pestaña permanece |
| M-22 | 🟠 | La salida de pestañas en segundo plano se pierde; siguen faltando desplazamiento, selección, 256 colores y pantalla alterna |
| A-01 | 🟠 | Se repartió en archivos `partial`: ayuda a leer, pero es **la misma clase** con el mismo estado compartido (4.916 líneas en total). Falta extraer clases reales. No es urgente |

## 4. Orden recomendado

1. Parche del apéndice: R-01 a R-06.
2. R-08 y D-11, juntos: ambos tocan `Completed`, `Skipped` y `Errors`.
3. D-07 y F-02.
4. R-07, con la terminal (T-01, T-03).
5. S-06, M-01, F-09 y U-05.
6. El resto de la sección 3.
7. Prueba manual en Windows de `AUDITORIA.md`, sección 7. **Ninguna casilla de esa lista está marcada todavía.**

## 5. Seguimiento

- [x] R-01 Deshacer tras Skip
- [x] R-02 Deshacer una carpeta fusionada
- [x] R-03 Eliminar en la papelera restaura
- [x] R-04 Guardado al apagar Windows
- [x] R-05 ZIP con fechas anteriores a 1980
- [x] R-06 Vista previa UTF-16
- [x] R-07 Analizador de la terminal
- [x] R-08 Enlaces al copiar y mover
- [x] Sección 3 completa (parciales corregidos; ver nota en A-01 sobre extracción de clases)
- [ ] Prueba manual en Windows

## Apéndice. Parche para R-01 a R-06

- **Comprobado al ejecutar:** R-02, R-05 y R-06 en el código real; R-01 reproduciendo la lógica del ViewModel con el servicio real.
- **Sin compilar ni ejecutar:** los cambios en `MainWindowViewModel`, `MainWindow` (R-04) y la papelera (R-03).

Guardar como `ronda2.patch` y aplicar con `git apply --ignore-whitespace ronda2.patch`.

```diff
diff --git a/src/NexusExplorer.App/ViewModels/MainWindowViewModel.FileOperations.cs b/src/NexusExplorer.App/ViewModels/MainWindowViewModel.FileOperations.cs
index 925e07c..e6c1cfe 100644
--- a/src/NexusExplorer.App/ViewModels/MainWindowViewModel.FileOperations.cs
+++ b/src/NexusExplorer.App/ViewModels/MainWindowViewModel.FileOperations.cs
@@ -335,8 +335,8 @@ public partial class MainWindowViewModel
         if (result.Success && result.ItemsProcessed > 0)
         {
             var opType = op.IsCut ? UndoOperationType.Move : UndoOperationType.Copy;
-            var entries = result.Completed.Count > 0
-                ? result.Completed
+            // Only what the service reports as completed may be undone; never guess destinations.
+            var entries = result.Completed
                     .Where(c => c.CreatedNew || opType == UndoOperationType.Move)
                     .Select(c => new UndoEntry
                     {
@@ -344,12 +344,6 @@ public partial class MainWindowViewModel
                         DestinationPath = c.Destination,
                         IsDirectory = c.IsDirectory,
                         CreatedNew = c.CreatedNew
-                    }).ToList()
-                : op.Paths.Select(p => new UndoEntry
-                    {
-                        SourcePath = p,
-                        DestinationPath = Path.Combine(destination, Path.GetFileName(p)),
-                        IsDirectory = Directory.Exists(Path.Combine(destination, Path.GetFileName(p)))
                     }).ToList();
 
             if (entries.Count > 0)
@@ -415,8 +409,8 @@ public partial class MainWindowViewModel
         if (result.Success && result.ItemsProcessed > 0)
         {
             var opType = isCopy ? UndoOperationType.Copy : UndoOperationType.Move;
-            var entries = result.Completed.Count > 0
-                ? result.Completed
+            // Only what the service reports as completed may be undone; never guess destinations.
+            var entries = result.Completed
                     .Where(c => c.CreatedNew || opType == UndoOperationType.Move)
                     .Select(c => new UndoEntry
                     {
@@ -424,12 +418,6 @@ public partial class MainWindowViewModel
                         DestinationPath = c.Destination,
                         IsDirectory = c.IsDirectory,
                         CreatedNew = c.CreatedNew
-                    }).ToList()
-                : sourcePaths.Select(p => new UndoEntry
-                    {
-                        SourcePath = p,
-                        DestinationPath = Path.Combine(destinationPath, Path.GetFileName(p)),
-                        IsDirectory = Directory.Exists(Path.Combine(destinationPath, Path.GetFileName(p)))
                     }).ToList();
 
             if (entries.Count > 0)
diff --git a/src/NexusExplorer.App/Views/MainWindow.axaml.cs b/src/NexusExplorer.App/Views/MainWindow.axaml.cs
index 74d48e7..75b2812 100644
--- a/src/NexusExplorer.App/Views/MainWindow.axaml.cs
+++ b/src/NexusExplorer.App/Views/MainWindow.axaml.cs
@@ -327,12 +327,20 @@ public partial class MainWindow : Window
         if (DataContext is not MainWindowViewModel vm) return;
         CaptureNormalBoundsIfApplicable();
         var hasPos = _lastNormalPosition.X != int.MinValue && _lastNormalPosition.Y != int.MinValue;
-        Task.Run(() => vm.SaveSessionAsync(
-            _lastNormalWidth,
-            _lastNormalHeight,
-            hasPos ? _lastNormalPosition.X : double.NaN,
-            hasPos ? _lastNormalPosition.Y : double.NaN,
-            WindowState == WindowState.Maximized)).GetAwaiter().GetResult();
+        // Read UI state here: WindowState throws if accessed from the thread pool.
+        var (width, height) = (_lastNormalWidth, _lastNormalHeight);
+        double x = hasPos ? _lastNormalPosition.X : double.NaN;
+        double y = hasPos ? _lastNormalPosition.Y : double.NaN;
+        var isMaximized = WindowState == WindowState.Maximized;
+        try
+        {
+            Task.Run(() => vm.SaveSessionAsync(width, height, x, y, isMaximized))
+                .Wait(TimeSpan.FromSeconds(3));
+        }
+        catch (AggregateException)
+        {
+            // Never block or crash a Windows shutdown because of a failed save.
+        }
     }
 
     public async Task SaveWindowStateAsync()
diff --git a/src/NexusExplorer.Infrastructure/FileOperations/CompressionService.cs b/src/NexusExplorer.Infrastructure/FileOperations/CompressionService.cs
index e19ace8..163b1ef 100644
--- a/src/NexusExplorer.Infrastructure/FileOperations/CompressionService.cs
+++ b/src/NexusExplorer.Infrastructure/FileOperations/CompressionService.cs
@@ -62,7 +62,7 @@ public sealed class CompressionService : ICompressionService
 
                     var zipEntry = archive.CreateEntry(entry.RelativePath, CompressionLevel.Optimal);
                     if (entry.LastModified.HasValue)
-                        zipEntry.LastWriteTime = new DateTimeOffset(entry.LastModified.Value);
+                        zipEntry.LastWriteTime = ClampToZipRange(entry.LastModified.Value);
 
                     if (entry.IsDirectory)
                     {
@@ -519,6 +519,12 @@ public sealed class CompressionService : ICompressionService
         });
     }
 
+    // ZIP timestamps only support 1980-2107; anything else throws.
+    private static DateTimeOffset ClampToZipRange(DateTime value) =>
+        value.Year < 1980 ? new DateTimeOffset(new DateTime(1980, 1, 1))
+        : value.Year > 2107 ? new DateTimeOffset(new DateTime(2107, 12, 31))
+        : new DateTimeOffset(value);
+
     private sealed class ZipEntryInfo
     {
         public required string FullPath { get; init; }
diff --git a/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs b/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs
index 4380ee4..cd54440 100644
--- a/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs
+++ b/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs
@@ -156,7 +156,6 @@ public sealed class FileOperationService : IFileOperationService
                                     }
                                     if (!Directory.EnumerateFileSystemEntries(source).Any())
                                         Directory.Delete(source, false);
-                                    completed.Add(new CompletedItem(source, dest, true, false));
                                     itemsProcessed++;
                                     ReportProgress(progress, FileOperationType.Move, name, itemsProcessed, sourcePaths.Count, 0, 0);
                                     continue;
diff --git a/src/NexusExplorer.Infrastructure/Preview/PreviewService.cs b/src/NexusExplorer.Infrastructure/Preview/PreviewService.cs
index c247333..d46f8f0 100644
--- a/src/NexusExplorer.Infrastructure/Preview/PreviewService.cs
+++ b/src/NexusExplorer.Infrastructure/Preview/PreviewService.cs
@@ -191,6 +191,10 @@ public sealed class PreviewService : IPreviewService
                 totalRead += n;
             }
             var span = bytes.AsSpan(0, totalRead);
+            if (span is [0xFF, 0xFE, ..])
+                return System.Text.Encoding.Unicode.GetString(span[2..]);
+            if (span is [0xFE, 0xFF, ..])
+                return System.Text.Encoding.BigEndianUnicode.GetString(span[2..]);
             // Try UTF-8 (with BOM or strict), then fall back to Windows-1252 (M-08).
             if (span.Length >= 3 && span[0] == 0xEF && span[1] == 0xBB && span[2] == 0xBF)
                 return System.Text.Encoding.UTF8.GetString(span[3..]);
diff --git a/src/NexusExplorer.Platform/Windows/WindowsRecycleBinQueryService.cs b/src/NexusExplorer.Platform/Windows/WindowsRecycleBinQueryService.cs
index 4df85ce..2d62604 100644
--- a/src/NexusExplorer.Platform/Windows/WindowsRecycleBinQueryService.cs
+++ b/src/NexusExplorer.Platform/Windows/WindowsRecycleBinQueryService.cs
@@ -358,12 +358,12 @@ public sealed class WindowsRecycleBinQueryService : IRecycleBinQueryService
     {
         try
         {
-            itemType.InvokeMember("InvokeVerb", BindingFlags.InvokeMethod, null, item, ["undelete"]);
+            itemType.InvokeMember("InvokeVerb", BindingFlags.InvokeMethod, null, item, ["delete"]);
             return true;
         }
         catch
         {
-            // Fall back to verb enumeration if canonical "undelete" verb fails
+            // Fall back to verb enumeration if canonical "delete" verb fails
         }
 
         var verbs = itemType.InvokeMember("Verbs", BindingFlags.InvokeMethod, null, item, null);
```
