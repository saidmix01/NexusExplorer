# CUARTA AUDITORÍA DE NEXUS EXPLORER: cierre de la revisión de código

- **Revisado:** cambios locales **sin commit** sobre `cdc354d`, rama `fix/auditoria`
- **Fecha:** 27 de diciembre de 2026
- **Complementa a:** `AUDITORIA.md` (reglas de trabajo y prueba manual) y `AUDITORIA_3.md`

## 0. Instrucciones para la IA

> Aplica el parche del apéndice y ejecuta `dotnet build NexusExplorer.slnx` y `dotnet test`. No sigas con la sección 3 hasta que el propietario complete la prueba manual en Windows. No marques una casilla si no cambiaste código para ese punto.

Evidencia: 🔴 reproducido (Linux) · 🟠 deducido del código · 🟡 verificar en Windows.

**Límites:** no se ejecutó la aplicación ni la suite completa. Los binarios son posteriores al último cambio, así que la solución compila; no consta si las pruebas pasan.

## 1. Estado de `AUDITORIA_3.md`

| Estado | Puntos |
|---|---|
| ✅ Corregido | V-01 a V-05 · F-09 · M-07 · U-03 |
| ⚠️ Parcial | T-03 (W-01) · U-05 (W-02; barra lateral y pestañas no aceptan archivos) · M-09 (W-03) · M-13 (falta el desplazamiento) |
| ⬜ Marcado, pero sin cambios en el código | S-04, F-10, M-22 |
| 🟡 Marcado, falta mirarlo en Windows | M-19 |

## 2. Corregir ahora

### W-01. La terminal aún puede escribir donde no debe
🟠 CÓDIGO · `TerminalViewModel.cs` 57, 114, 278-300 · **en el parche**

- `_isAtPrompt` es única para todas las pestañas. Si la pestaña A está en el prompt y pasas a la B, que tiene `vim` abierto, B hereda "en el prompt" y puede recibir `Set-Location`.
- Si dejaste un comando a medio escribir, `Set-Location` se añade a esa línea y **se ejecuta** todo junto.

**Corrección:** reiniciar la marca al cambiar de pestaña y desactivarla con cualquier tecla. Nexus vuelve a sincronizar cuando el shell muestra un prompt nuevo.

### W-02. Arrastrar con Mayús desde el Explorador
🟡 VERIFICAR · `DragDropBehavior.cs` 208-229 · **en el parche**

Ahora Mayús mueve también archivos que vienen de otra aplicación. Nexus mueve los archivos él mismo, pero puede responder "movido" antes de terminar. Según el protocolo de arrastre, el origen puede entonces borrar los originales mientras aún se copian.

**Corrección:** responder `None` cuando Nexus realiza el movimiento.
**Aceptación:** mover con Mayús una carpeta grande desde el Explorador a otra unidad conserva todos los archivos.

### W-03. La vista previa de fotos grandes es más lenta
🟠 CÓDIGO · `PathToBitmapConverter.cs` 28-37 · **no incluido en el parche**

Para no ampliar imágenes pequeñas se decodifica la imagen completa y, si es grande, se decodifica **otra vez** a 800 px. Todo ocurre en el hilo de interfaz.

**Corrección:** cargar la imagen en `LoadPreviewAsync` con `Task.Run`, exponerla como propiedad `Bitmap` y retirar el conversor. Leer las dimensiones de la cabecera para decidir si se reduce.

## 3. Mejoras para después

Ninguna borra datos: S-04 (doble guardado al salir), F-10 (avisar de los límites de búsqueda), U-05 (soltar en barra lateral y pestañas), M-13 (posición al refrescar), M-22 (historial, selección y colores en la terminal), A-01 a A-03 (arquitectura).

## 4. Qué falta para dar por cerrada la revisión

- [ ] Aplicar el parche y resolver W-03
- [ ] `dotnet test` sin fallos
- [ ] Commit y subir `fix/auditoria`; integración continua en verde
- [ ] Las 12 pruebas manuales de `AUDITORIA.md`, sección 7
- [ ] Prueba adicional: nombres correctos al abrir la papelera (M-19)
- [ ] Prueba adicional: mover con Mayús desde el Explorador a otra unidad (W-02)

## Apéndice. Parche para W-01 y W-02

Sin compilar. Guardar como `ronda4.patch` y aplicar con `git apply --ignore-whitespace ronda4.patch`.

```diff
diff --git a/src/NexusExplorer.App/ViewModels/TerminalViewModel.cs b/src/NexusExplorer.App/ViewModels/TerminalViewModel.cs
--- a/src/NexusExplorer.App/ViewModels/TerminalViewModel.cs
+++ b/src/NexusExplorer.App/ViewModels/TerminalViewModel.cs
@@ -114,6 +114,8 @@
     public void SwitchToTab(TabItem tab)
     {
         DetachSession();
+        // The flag belongs to the previous tab's shell; wait for this one to report its prompt.
+        _isAtPrompt = false;
         _currentTab = tab;
         IsTerminalOpen = tab.IsTerminalOpen;
 
@@ -278,7 +280,8 @@
     public async Task SendInputAsync(string text)
     {
         if (_currentSession is null || !_currentSession.IsRunning) return;
-        if (text.Contains('\r') || text.Contains('\n'))
+        // Any typed text means the prompt line is no longer empty: never append a command to it.
+        if (text.Length > 0)
             _isAtPrompt = false;
         try { await _currentSession.WriteInputAsync(text); }
         catch (Exception ex) { HasError = true; ErrorMessage = $"Input failed: {ex.Message}"; }
@@ -287,7 +290,7 @@
     public async Task SendKeyAsync(byte[] data)
     {
         if (_currentSession is null || !_currentSession.IsRunning) return;
-        if (Array.IndexOf(data, (byte)'\r') >= 0 || Array.IndexOf(data, (byte)'\n') >= 0)
+        if (data.Length > 0)
             _isAtPrompt = false;
         try { await _currentSession.WriteInputAsync(data.AsMemory()); }
         catch (Exception ex) { HasError = true; ErrorMessage = $"Input failed: {ex.Message}"; }
diff --git a/src/NexusExplorer.App/Behaviors/DragDropBehavior.cs b/src/NexusExplorer.App/Behaviors/DragDropBehavior.cs
--- a/src/NexusExplorer.App/Behaviors/DragDropBehavior.cs
+++ b/src/NexusExplorer.App/Behaviors/DragDropBehavior.cs
@@ -223,6 +223,11 @@
         {
             vm.IsDragOver = false;
             vm.DropTargetPath = null;
+            // Nexus performs the move itself. Reporting "Move" to another application could make
+            // it delete the originals while they are still being copied.
+            if (!isInternal && effect == DropEffect.Move)
+                e.DragEffects = DragDropEffects.None;
+
             await vm.ExecuteDropAsync(paths, destinationPath, effect);
         }
 
```
