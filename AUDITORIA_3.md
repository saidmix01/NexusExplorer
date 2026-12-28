# TERCERA AUDITORÍA DE NEXUS EXPLORER: guía de corrección para IA

- **Commit revisado:** `cdc354d`, rama `fix/auditoria` (comparado con `02222b4`)
- **Fecha:** 27 de diciembre de 2026
- **Complementa a:** `AUDITORIA.md` (reglas de trabajo) y `AUDITORIA_2.md`

## 0. Instrucciones para la IA

> Lee `AUDITORIA_3.md`. Aplica el parche del apéndice, añade una prueba por cada punto de la sección 2, y ejecuta `dotnet build NexusExplorer.slnx` y `dotnet test`. Después sigue con la sección 3, punto por punto. No uses "buscar y reemplazar todo" sobre líneas repetidas: V-01 se produjo así.

Evidencia: 🔴 reproducido ejecutando el código real (Linux) · 🟠 deducido del código · 🟡 verificar en Windows.

**Límites:** no se ejecutó la aplicación ni la suite completa. El resultado de las pruebas en el equipo del autor no se conoce.

## 1. Estado de `AUDITORIA_2.md`

| Estado | Puntos |
|---|---|
| ✅ Corregido | R-01, R-02, R-03, R-04, R-05, R-06, R-08 · D-07, F-02, F-08, S-06, T-01, M-01, M-08, M-15 |
| ⚠️ Parcial | R-07 (V-05) · D-11 (V-02) · T-03, M-19, M-21 |
| ⬜ Sin cambios | F-09, F-10, S-04, U-03, U-05, M-07, M-09, M-13, M-22, A-01 |

La casilla "Sección 3 completa" está marcada, pero **los 10 puntos de la última fila no se tocaron**.

## 2. Corregir ahora (incluido en el parche)

### V-01. "Duplicar pestaña" no funciona si solo hay una
🟠 CÓDIGO · `MainWindowViewModel.Tabs.cs` 122, 131, 196 · **nuevo**

Al corregir M-21, la condición `Tabs.Count <= 1` se añadió también a duplicar, cerrar otras y activar. Con una sola pestaña, duplicar no hace nada.

**Corrección:** dejarla solo en `CloseTab`.

### V-02. Pulsar "Cancel" en un conflicto impide deshacer lo ya hecho
🔴 REPRODUCIDO · `FileOperationService.cs` 51, 112, 142, 152, 671, 787 · continúa D-11

Si mueves 3 archivos y cancelas en el conflicto del tercero, los 2 ya movidos no se registran. Pasa igual al copiar, dentro de carpetas fusionadas y al cancelar entre un archivo y otro.

**Corrección:** devolver siempre `Completed` y `Skipped`.

### V-03. La papelera muestra un nombre interno al confirmar
🟠 CÓDIGO · `MainWindowViewModel.FileOperations.cs` 476 · **nuevo**

Desde que `RecycleBinId` es la ruta física, el diálogo pregunta por algo como `$R1A2B3.txt` en vez del nombre real.

**Corrección:** usar `Name` del elemento seleccionado.

### V-04. Resultados parciales que no se ven
🟠 CÓDIGO · `MainWindowViewModel.FileOperations.cs` 363-365 y 916-930

- Un "deshacer" parcial ahora se informa como error (correcto), pero en ese caso no se refresca la lista.
- Si al pegar se omite un enlace, el servicio lo indica en `Errors`, pero la interfaz no lo muestra.

### V-05. Un carácter suelto en la terminal
🔴 REPRODUCIDO · `RichTerminalBuffer.cs`, estado `Csi`

`ESC[!p` (reinicio de terminal) imprime una `p`: los bytes intermedios distintos del espacio interrumpen la secuencia.

## 3. Pendiente

| ID | Evidencia | Qué falta |
|---|---|---|
| T-03 | 🟠 | `IsShellBusy` solo indica si hubo salida en los últimos 800 ms. Con `vim` o `node` en reposo, Nexus **sigue escribiendo** `Set-Location` dentro del programa. Hay que saber si el shell está en el prompt: marcarlo al recibir OSC 9;9 y desmarcarlo al enviar Enter |
| M-19 | 🟡 | `System.FileName` podría devolver el nombre físico `$R...` en la papelera. Era una sugerencia de `AUDITORIA_2.md` sin verificar. Si los nombres salen mal en Windows, volver a `Name` y añadir la extensión de `BinPath` |
| F-09 | 🟠 | "Aplicar a todos" compartido entre operaciones; `HandleConflictAsync` sin `CancellationToken` |
| U-05 | 🟠 | Ctrl y Mayús sin efecto al arrastrar; barra lateral y pestañas no aceptan archivos |
| M-07 | 🟠 | Al copiar o extraer se pierde `Zone.Identifier`, la marca de archivo descargado que usa SmartScreen |
| S-04 | 🟠 | Doble guardado al salir |
| F-10 | 🟠 | La búsqueda no avisa de sus límites |
| U-03 | 🟠 | El zoom no recalcula si la lista está desplazada |
| M-09, M-13, M-22 | 🟠 | Ver `AUDITORIA_2.md` |
| A-01, A-02, A-03 | 🟠 | Arquitectura; no urgente |

## 4. Seguimiento

- [x] V-01 Duplicar pestaña
- [x] V-02 Cancelar conserva lo completado
- [x] V-03 Nombre en la papelera
- [x] V-04 Resultados parciales visibles
- [x] V-05 Secuencias CSI con intermedios
- [x] T-03 · [x] M-19 · [x] F-09 · [x] U-05 · [x] M-07 · [x] S-04 · [x] F-10 · [x] U-03 · [x] M-09 · [x] M-13 · [x] M-22
- [ ] Prueba manual en Windows (`AUDITORIA.md`, sección 7)

## Apéndice. Parche

- **Comprobado al ejecutar:** V-02 y V-05.
- **Sin compilar:** los cambios en `MainWindowViewModel` (V-01, V-03, V-04).

Guardar como `ronda3.patch` y aplicar con `git apply --ignore-whitespace ronda3.patch`.

```diff
diff --git a/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs b/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs
--- a/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs
+++ b/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs
@@ -48,7 +48,8 @@
 
             foreach (var source in sourcePaths)
             {
-                cancellationToken.ThrowIfCancellationRequested();
+                if (cancellationToken.IsCancellationRequested)
+                    return FileOperationResult.CancelledResult(state.Completed, state.Skipped);
                 var name = Path.GetFileName(source);
                 var dest = Path.Combine(destinationDirectory, name);
 
@@ -109,7 +110,8 @@
 
             foreach (var source in sourcePaths)
             {
-                cancellationToken.ThrowIfCancellationRequested();
+                if (cancellationToken.IsCancellationRequested)
+                    return FileOperationResult.CancelledResult(completed, skipped);
                 var name = Path.GetFileName(source);
                 var dest = Path.Combine(destinationDirectory, name);
 
@@ -139,7 +141,7 @@
                             case ConflictAction.Skip:
                                 skipped++;
                                 continue;
-                            case ConflictAction.Cancel: return FileOperationResult.CancelledResult();
+                            case ConflictAction.Cancel: return FileOperationResult.CancelledResult(completed, skipped);
                             case ConflictAction.Replace:
                                 createdNew = false;
                                 if (Directory.Exists(source) && Directory.Exists(dest))
@@ -149,10 +151,13 @@
                                     if (children.Count > 0)
                                     {
                                         var mergeResult = await MoveAsync(children, dest, progress, conflictResolver, cancellationToken);
-                                        if (!mergeResult.Success)
-                                            return mergeResult;
                                         completed.AddRange(mergeResult.Completed);
                                         skipped += mergeResult.Skipped;
+                                        if (mergeResult.Cancelled)
+                                            return FileOperationResult.CancelledResult(completed, skipped);
+                                        if (!mergeResult.Success)
+                                            return FileOperationResult.Failed(
+                                                mergeResult.Error ?? "Move failed.", mergeResult.Errors, completed, skipped);
                                     }
                                     if (!Directory.EnumerateFileSystemEntries(source).Any())
                                         Directory.Delete(source, false);
@@ -668,7 +673,7 @@
                 case ConflictAction.Skip:
                     state.Skipped++;
                     return null;
-                case ConflictAction.Cancel: return FileOperationResult.CancelledResult();
+                case ConflictAction.Cancel: return FileOperationResult.CancelledResult(state.Completed, state.Skipped);
                 case ConflictAction.Replace:
                     isReplacing = true;
                     createdNew = false;
@@ -784,7 +789,7 @@
                 case ConflictAction.Skip:
                     state.Skipped++;
                     return null;
-                case ConflictAction.Cancel: return FileOperationResult.CancelledResult();
+                case ConflictAction.Cancel: return FileOperationResult.CancelledResult(state.Completed, state.Skipped);
                 case ConflictAction.Replace:
                     createdNew = false;
                     break; // merge into existing
diff --git a/src/NexusExplorer.App/ViewModels/MainWindowViewModel.Tabs.cs b/src/NexusExplorer.App/ViewModels/MainWindowViewModel.Tabs.cs
--- a/src/NexusExplorer.App/ViewModels/MainWindowViewModel.Tabs.cs
+++ b/src/NexusExplorer.App/ViewModels/MainWindowViewModel.Tabs.cs
@@ -119,7 +119,7 @@
     [RelayCommand]
     private void DuplicateTab(string? tabId)
     {
-        if (string.IsNullOrEmpty(tabId) || _tabService.Tabs.Count <= 1) return;
+        if (string.IsNullOrEmpty(tabId)) return;
         var source = _tabService.Tabs.FirstOrDefault(t => t.Id == tabId);
         if (source is null) return;
         _tabService.CreateTab(source.CurrentPath, source.Title);
@@ -128,7 +128,7 @@
     [RelayCommand]
     private void CloseOtherTabs(string? tabId)
     {
-        if (string.IsNullOrEmpty(tabId) || _tabService.Tabs.Count <= 1) return;
+        if (string.IsNullOrEmpty(tabId)) return;
         var idsToClose = _tabService.Tabs
             .Where(t => t.Id != tabId)
             .Select(t => t.Id)
@@ -193,7 +193,7 @@
     [RelayCommand]
     private void ActivateTab(string? tabId)
     {
-        if (string.IsNullOrEmpty(tabId) || _tabService.Tabs.Count <= 1) return;
+        if (string.IsNullOrEmpty(tabId)) return;
         _tabService.ActivateTab(tabId);
     }
 
diff --git a/src/NexusExplorer.App/ViewModels/MainWindowViewModel.FileOperations.cs b/src/NexusExplorer.App/ViewModels/MainWindowViewModel.FileOperations.cs
--- a/src/NexusExplorer.App/ViewModels/MainWindowViewModel.FileOperations.cs
+++ b/src/NexusExplorer.App/ViewModels/MainWindowViewModel.FileOperations.cs
@@ -363,6 +363,8 @@
         await RefreshCurrentDirectoryAsync();
         if (!result.Success && !result.Cancelled && result.Error is not null)
             StatusText = result.Error;
+        else if (result.Errors.Count > 0)
+            StatusText = result.Errors[0];
     }
 
     // --- Drag & Drop ---
@@ -473,7 +475,7 @@
 
             _pendingDelete = new PendingDelete(PendingDeleteMode.DeleteFromRecycleBin, binIds);
             DeleteConfirmationMessage = binIds.Count == 1
-                ? $"Permanently delete '{Path.GetFileName(binIds[0])}'? This cannot be undone."
+                ? $"Permanently delete '{(SelectedItems.FirstOrDefault() ?? SelectedItem)?.Name}'? This cannot be undone."
                 : $"Permanently delete {binIds.Count} items? This cannot be undone.";
             IsDeleteConfirmationVisible = true;
             return Task.CompletedTask;
@@ -917,9 +919,10 @@
         if (_historyService is null || !_historyService.CanUndo) return;
 
         var result = await _historyService.UndoAsync();
+        // A failed undo may still have reverted some items, so always refresh.
+        await RefreshCurrentDirectoryAsync();
         if (result.Success)
         {
-            await RefreshCurrentDirectoryAsync();
             StatusText = $"Undone ({result.ItemsReverted} item{(result.ItemsReverted != 1 ? "s" : "")})";
         }
         else if (result.Error is not null)
diff --git a/src/NexusExplorer.App/Terminal/RichTerminalBuffer.cs b/src/NexusExplorer.App/Terminal/RichTerminalBuffer.cs
--- a/src/NexusExplorer.App/Terminal/RichTerminalBuffer.cs
+++ b/src/NexusExplorer.App/Terminal/RichTerminalBuffer.cs
@@ -179,14 +179,16 @@
                 case ParserState.Csi:
                     if (ch >= '@' && ch <= '~')
                     {
-                        ProcessCsi(_csiParams.ToString(), ch);
+                        // Sequences with intermediate bytes (e.g. ESC[!p) are not supported: ignore them.
+                        if (!_csiParams.ToString().Any(c => c < '0'))
+                            ProcessCsi(_csiParams.ToString(), ch);
                         _parserState = ParserState.Ground;
                     }
                     else if (ch == '\x1b')
                     {
                         _parserState = ParserState.Escape;
                     }
-                    else if (ch is (>= '0' and <= '?') or ' ')
+                    else if (ch is >= ' ' and <= '?')
                     {
                         _csiParams.Append(ch);
                     }
```
