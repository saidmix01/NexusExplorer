# AUDITORÍA DE NEXUS EXPLORER: guía de corrección para IA

- **Commit auditado:** `b3433f5` (rama `main`)
- **Fecha:** 27 de diciembre de 2026
- **Stack:** C# / .NET 10, Avalonia 11.3.22, CommunityToolkit.Mvvm 8.4.2, xUnit + Moq
- **Objetivo del producto:** sustituir el Explorador de Windows

## 0. Instrucciones para la IA que va a corregir

Copia esto como primer mensaje si usas un asistente nuevo:

> Lee `AUDITORIA.md` completo. Trabaja una sola fase de la sección 7 cada vez, en orden. Para cada hallazgo: abre el archivo citado, confirma que el problema sigue ahí, escribe primero una prueba que falle, corrige la causa y ejecuta `dotnet build NexusExplorer.slnx` y `dotnet test`. Marca la casilla en la sección 8 solo cuando se cumpla el criterio de aceptación. No empieces la siguiente fase sin avisarme.

Reglas:

1. **La fase 1 va primero.** Son fallos que borran archivos del usuario. No añadas funciones antes de cerrarla.
2. **Nunca pruebes borrados o movimientos con datos reales.** Usa carpetas temporales.
3. Los números de línea corresponden al commit auditado. Si no coinciden, busca por el nombre del método.
4. `TreatWarningsAsErrors` está activo: una advertencia rompe la compilación.
5. Respeta las capas: Core no depende de nadie y el código de Windows vive en `NexusExplorer.Platform/Windows`.
6. No ocultes errores con `catch { }`. Ya hay unos 100 bloques `catch` sin tipo; no añadas más.
7. No cambies una prueba existente para que pase, salvo que este documento diga que el comportamiento anterior era incorrecto.
8. No mezcles la refactorización de `MainWindowViewModel` (A-01) con correcciones de errores.

### Nivel de evidencia

| Marca | Significado |
|---|---|
| 🔴 **REPRODUCIDO** | Se compiló el código real del repositorio y se ejecutó el fallo (en Linux). |
| 🟠 **CÓDIGO** | Se deduce leyendo el código; la ruta de ejecución está completa. |
| 🟡 **VERIFICAR** | Muy probable, pero depende de Windows o Avalonia. Confírmalo en ejecución antes de corregir. |

### Límites de esta auditoría

- **No se ejecutó la aplicación en Windows** ni se compiló la solución completa: el entorno no tenía acceso a NuGet. Core, Infrastructure y parte de App se compilaron por separado.
- **No se ejecutaron las pruebas existentes** (467 marcas `[Fact]`/`[Theory]`). Ejecútalas antes de tocar nada para tener una línea base.
- Los estilos AXAML, los conversores y `tools/IconGen` se revisaron por encima.

## 1. Resumen

El proyecto tiene buena base: capas separadas, inyección de dependencias, escritura atómica del estado y virtualización de listas. El problema principal es que **las operaciones de archivos no son seguras todavía**: hay varias rutas normales de uso (pegar en la misma carpeta, deshacer, Supr en la papelera) que destruyen datos sin avisar.

**No conviene usarlo como explorador predeterminado hasta cerrar la fase 1.**

| Prioridad | Significado | Hallazgos |
|---|---|---|
| **P0** | Pérdida de datos | D-01 a D-12 |
| **P1** | Función principal rota, cuelgue o cierre | F-01 a F-10, S-01 a S-06, T-01 a T-04, U-01 a U-05 |
| **P2** | Error visible o rendimiento | M-01 a M-24 |
| **P3** | Arquitectura, limpieza y repositorio | A-01 a A-09 |

Abreviaturas de archivos:

| Abrev. | Ruta |
|---|---|
| `MWVM` | `src/NexusExplorer.App/ViewModels/MainWindowViewModel.cs` |
| `MW.cs` | `src/NexusExplorer.App/Views/MainWindow.axaml.cs` |
| `FOS` | `src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs` |
| `OHS` | `src/NexusExplorer.Infrastructure/FileOperations/OperationHistoryService.cs` |
| `TVM` | `src/NexusExplorer.App/ViewModels/TerminalViewModel.cs` |
| `WIN/` | `src/NexusExplorer.Platform/Windows/` |

## 2. P0: pérdida de datos

### D-01. Pegar o mover un elemento en su propia carpeta lo destruye
🔴 REPRODUCIDO · `FOS` 37-85 (copiar), 94-139 (mover), 580

**Copiar:** con origen igual a destino hay "conflicto"; si se elige *Replace*, `File.Delete(dest)` borra el original y la copia falla.
**Mover:** el original se renombra a `.nexus-replaced`, ya no existe como origen, no se mueve nada y `DeleteBackup` lo borra. **Devuelve éxito.** También ocurre con carpetas completas.

**Corrección:** comparar rutas normalizadas antes de tocar el destino. Copiar en la misma carpeta crea un nombre nuevo; mover no hace nada. Ver apéndice A.
**Aceptación:** Ctrl+C y Ctrl+V en la misma carpeta crea una copia sin preguntar; Ctrl+X y Ctrl+V no cambia nada.

### D-02. Mover un origen que ya no existe borra el destino
🔴 REPRODUCIDO · `FOS` 111-138

Si el origen desapareció (portapapeles antiguo) y se elige *Replace*, se aparta el archivo del destino, no se mueve nada y se borra la copia apartada. Devuelve éxito.

**Corrección:** validar el origen antes de resolver conflictos (apéndice A). Al copiar, un origen inexistente tampoco debe contar como procesado (`FOS` 57-78).
**Aceptación:** el resultado es error y el destino queda intacto.

### D-03. El borrado permanente entra en junctions y enlaces simbólicos
🔴 REPRODUCIDO (con enlace simbólico; las junctions siguen la misma ruta de código) · `FOS` 317-377

`DeleteDirectoryRecursive` recorre los subdirectorios sin mirar `ReparsePoint`, así que borra el **contenido real** al que apunta el enlace. Ejemplo: Mayús+Supr sobre un proyecto con una junction a `D:\Fotos` borra las fotos.

**Corrección:** si es `ReparsePoint`, borrar solo el enlace (apéndice A). `CountItems` (298) tampoco debe seguir enlaces.
**Aceptación:** borrar una carpeta con una junction creada con `mklink /J` deja intacto el destino.

### D-04. "Move To" y "Copy To" sobrescriben sin preguntar y borran el original
🟠 CÓDIGO (mecanismo de D-01 reproducido) · `MWVM` 1824-1864, `FOS` 730

Se llama a `SendToAsync(paths, target)` sin `conflictResolver`, y sin él `ResolveConflictAsync` devuelve `Replace`. Además, *Move To* es "copiar y luego `Directory.Delete(p, true)`" con errores ignorados, sin progreso, cancelación ni deshacer. Si el destino es la misma carpeta, destruye el original, también con *Copy To*.

**Corrección:** usar `_fileOperationManager.MoveAsync/CopyAsync(..., HandleConflictAsync)` y registrar el historial. Cambiar el valor por defecto de la línea 730 a `RenameAutomatically`.
**Aceptación:** ambos diálogos muestran conflictos, se pueden cancelar y deshacer; no queda ningún `Delete` directo en el ViewModel.

### D-05. Deshacer puede borrar archivos que la operación no creó
🟠 CÓDIGO · `MWVM` 1935-1955 y 2002-2022, `OHS` 196-210

Las entradas se construyen suponiendo `destino = carpeta + nombre`, sin saber qué pasó:

| Situación | Resultado de Ctrl+Z |
|---|---|
| Se eligió *Skip* | Borra el archivo que **ya existía** |
| Se eligió *Keep Both* | Borra el original existente, no la copia `a (1)` |
| La carpeta se fusionó | Borra **toda** la carpeta, con lo que ya había |
| El usuario navegó durante la copia | Usa el `CurrentPath` nuevo y puede borrar un archivo homónimo de otra carpeta |

**Corrección:**

```csharp
public sealed record CompletedItem(
    string Source, string Destination, bool IsDirectory, bool CreatedNew);
// En FileOperationResult:
public IReadOnlyList<CompletedItem> Completed { get; init; } = [];
public IReadOnlyList<string> Errors { get; init; } = [];
public int Skipped { get; init; }
```

`FileOperationService` registra cada archivo creado con su ruta final. El historial solo deshace elementos con `CreatedNew == true` y envía a la papelera, no usa `Delete`. Capturar `var destination = CurrentPath;` **antes** del primer `await`.
**Aceptación:** una prueba por cada fila de la tabla.

### D-06. Deshacer "crear archivo" borra el contenido escrito después
🔴 REPRODUCIDO · `OHS` 262-282

Crear `notas.txt`, escribir durante horas y pulsar Ctrl+Z en Nexus borra el archivo definitivamente. Las carpetas sí tienen protección; los archivos no.

**Corrección:** si el tamaño o la fecha cambiaron desde la creación, rechazar; en otro caso, enviar a la papelera.

### D-07. Mayús+Supr dentro de la papelera borra archivos vivos
🟠 CÓDIGO · `MWVM` 2170-2181, 2118-2128, 3706-3714

En la vista de papelera, `Path` es la **ruta original**. `PermanentDeleteSelectedAsync` no comprueba la vista, así que borra lo que exista ahora en esa ruta. Cortar, renombrar, duplicar, comprimir y arrastrar tienen el mismo problema.

**Corrección:** añadir `RecycleBinId` a `FileSystemItem` y no usar `Path` para operar. Desactivar con `CanExecute` todo lo que no sea restaurar, borrar de la papelera o propiedades.
**Aceptación:** con un archivo nuevo en la misma ruta original, borrar el reciclado no toca el nuevo.

### D-08. Supr funciona sobre unidades completas en "This PC"
🟠 CÓDIGO · `MWVM` 2052-2181, `MW.cs` 1025-1032

No hay ningún filtro para `FileSystemItemType.Drive`. Con `C:\` o un USB seleccionado, Mayús+Supr y un clic de confirmación recorren y borran la unidad. El mensaje sale con el nombre vacío (`Path.GetFileName("C:\\")` es `""`).

**Corrección:** bloquear en el ViewModel **y** en `FileOperationService` cualquier borrado, movimiento o renombrado cuya ruta sea raíz (`Path.GetPathRoot(p) == p`), virtual o vacía.
**Aceptación:** el servicio devuelve error para `C:\`, `""` y `shell:ThisPC`.

### D-09. El estado del diálogo de borrado se queda activado
🟠 CÓDIGO · `MWVM` 327-329, 2052-2181; `MW.cs` 986-1038

`_isPermanentDelete`, `_isEmptyRecycleBin` y `_isDeleteFromBin` son banderas sueltas:

- Si al confirmar no hay selección, se sale en la línea 2119 **sin** limpiar `_isPermanentDelete`; el siguiente Supr dice "mover a la papelera" pero borra permanentemente.
- Los atajos siguen activos con el diálogo abierto: Mayús+Supr y luego Supr cambia el texto a "Recycle Bin" pero conserva el borrado permanente. Vaciar papelera y luego Supr vacía la papelera.
- Los elementos se leen al **confirmar**, no al preguntar; un refresco puede cambiarlos.

**Corrección:** un objeto inmutable `PendingDelete(Mode, Paths)` creado al abrir y consumido una sola vez. Ignorar los atajos de archivos si hay un diálogo visible.
**Aceptación:** se borra exactamente lo que mostró el diálogo y del modo que indicó.

### D-10. Copiar una carpeta dentro de sí misma se repite sin control
🔴 REPRODUCIDO (679 niveles anidados) · `FOS` 642-682

`DragDropValidator` lo impide al arrastrar, pero no al pegar. Llena el disco y deja rutas difíciles de borrar.

**Corrección:** validar en el servicio (apéndice A). `CopyDirectoryAsync` tampoco debe seguir junctions.

### D-11. Reemplazar no es atómico y descarta contenido
🔴 REPRODUCIDO en parte (mover) · 🟠 CÓDIGO (resto) · `FOS` 116-138, 145-169, 566-624

- **Mover carpeta + Replace** elimina la carpeta destino entera, con los archivos que solo estaban allí. El Explorador fusiona.
- **Copiar + Replace** borra el destino antes de copiar. Si falla (disco lleno, red), se pierde el antiguo y queda uno parcial: solo la cancelación limpia, `IOException` no.
- **Mover carpeta entre unidades:** al elegir *Keep Both* se vuelve a preguntar porque se ignora el nombre calculado. Si la segunda respuesta es *Skip*, la copia "termina bien" y **se borra el origen**.

**Corrección:** copiar a `destino.nexus-tmp-<guid>` y usar `File.Replace`/`File.Move` al terminar. Fusionar carpetas. Borrar el origen solo si `Completed` confirma cada archivo.
**Aceptación:** interrumpir una copia con reemplazo deja intacto el archivo antiguo.

### D-12. "Mover a la papelera" puede borrar definitivamente sin avisar
🟡 VERIFICAR · `WIN/WindowsRecycleBinService.cs` 40-61

Se usa `FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI` sin `FOF_WANTNUKEWARNING`. En unidades de red, algunos USB o archivos mayores que la papelera, Windows borra directamente mientras la interfaz dice "Recycle Bin".

**Corrección:** migrar a `IFileOperation` con `FOFX_RECYCLEONDELETE | FOF_WANTNUKEWARNING`. Como mínimo, añadir `FOF_WANTNUKEWARNING = 0x4000` y pasar el `hwnd`.
**Aceptación:** al borrar en una unidad de red aparece un aviso de borrado permanente.

## 3. P1: funciones principales rotas

### Archivos y navegación

#### F-01. El portapapeles acumula y mezcla
🔴 REPRODUCIDO · `ClipboardService.cs` 30-39

Copiar A y luego B pega **A y B**. Cortar A y luego copiar B pega ambos como copia. No hay forma de vaciarlo: `ClearClipboardCommand` no está en ninguna vista. El comentario del código dice que es intencional, pero contradice lo que espera cualquier usuario de Windows.

**Corrección:** `SetCopy` reemplaza (apéndice A). Tras pegar una **copia**, conservar el portapapeles; vaciarlo solo tras *cortar* (`MWVM` 1932).

#### F-02. El portapapeles no se comunica con Windows
🟠 CÓDIGO · `ClipboardService.cs` completo

Solo existe en memoria: no se puede copiar en el Explorador y pegar en Nexus, ni al revés, ni adjuntar en un correo. Es imprescindible para reemplazar el Explorador.

**Corrección:** implementación en `Platform/Windows` que lea y escriba `CF_HDROP` y `Preferred DropEffect` (1 copiar, 2 mover). Consultar el portapapeles del sistema al pegar.

#### F-03. Una carpeta inexistente aparece como "vacía"
🔴 REPRODUCIDO · `FileSystemService.cs` 33-37, `MWVM` 3386

`GetItemsInternal` devuelve una lista vacía, por lo que el mensaje "The folder no longer exists" es código inalcanzable. Un USB desconectado parece vacío.

**Corrección:** lanzar `DirectoryNotFoundException`. Revisar `SearchService`, que ya la captura.

#### F-04. `C:` se interpreta como el directorio actual, no como la raíz
🟠 CÓDIGO · `LaunchArgsHelper.cs` 42-48, `MWVM` 1041, `DefaultExplorerService.cs` 62

En Windows, `"C:\"` recibido como argumento se convierte en `C:"`; al quitar la comilla queda `C:`, y `Directory.Exists("C:")` es verdadero porque significa "directorio actual de C". Abrir una unidad con Nexus como predeterminado, o escribir `C:` en la barra, muestra otra carpeta. Además, `Path.Combine("C:", "x")` da `C:x`, y las operaciones caen en un lugar inesperado.

**Corrección:** función única de normalización: si coincide con `^[A-Za-z]:$`, añadir `\`; después `Path.GetFullPath`.
**Aceptación:** `ResolveTargetDirectory("C:\"")` devuelve `C:\`.

#### F-05. Los enlaces a carpetas no se abren dentro de Nexus
🟠 CÓDIGO · `FileSystemService.cs` 155, `MWVM` 2957-2966

Las junctions se clasifican como `SymbolicLink` y al abrirlas se lanza `ShellExecute`, que abre otra ventana. Tampoco se ordenan con las carpetas, ni permiten soltar archivos, color o pestaña nueva. El historial las marca como archivo (`MWVM` 2241).

**Corrección:** separar tipo y enlace: `Type = Directory` más `IsLink = true`.

#### F-06. Renombrar falla en casos comunes
`MWVM` 2222-2256, `FOS` 398

- 🔴 REPRODUCIDO: `foto.txt` a `Foto.txt` no hace nada y devuelve éxito. Además añade una entrada de historial que luego no se puede deshacer.
- 🟠 CÓDIGO: los `.lnk` se muestran sin extensión; al renombrar se **pierde `.lnk`** y el acceso directo queda inservible.
- 🟠 CÓDIGO: se usa `SelectedItem` al confirmar, y se confirma al perder el foco. Si la selección cambió, se renombra **otro archivo**.

**Corrección:** apéndice A para mayúsculas; guardar `_renameTarget` en `StartRename`; reponer la extensión oculta. Rechazar también nombres reservados (`CON`, `NUL`, `COM1`...) y los terminados en punto o espacio.

#### F-07. Borrar algo bloquea Ctrl+Z
🔴 REPRODUCIDO · `OHS` 24, 69-72; `MWVM` 2145-2151

Se añade una entrada no reversible encima de la pila, y `CanUndo` solo mira la primera. Todo lo anterior queda inaccesible. Lo mismo ocurre con cualquier entrada que falle: nunca sale de la pila.

**Corrección:** no apilar operaciones no reversibles. Mejor aún, hacer reversible el borrado con `IRecycleBinQueryService.RestoreAsync`, que ya existe. Si una entrada falla, retirarla e informar.

#### F-08. Los fallos parciales se informan como éxito
🔴 REPRODUCIDO · `FOS` 291-294, `OHS` 186-189, `MWVM` 2131-2158

Si se borran 9 de 10 elementos, el resultado es `Ok` y la lista de errores se descarta. Igual al deshacer. Al cancelar un borrado tampoco se refresca la lista, aunque ya se borraron elementos.

**Corrección:** devolver `Errors` (ver D-05), mostrar "9 borrados, 1 con error" y refrescar siempre en `finally`.

#### F-09. Dos operaciones con conflicto se bloquean entre sí
🟠 CÓDIGO · `MWVM` 314-315, 2265-2304, 2446-2452

`_conflictTcs` y `_applyToAllAction` son únicos y compartidos. Un segundo conflicto simultáneo sobrescribe el primero, que **espera para siempre**. Cancelar tampoco lo libera, así que "Cancel and exit" se cuelga. El diálogo no tiene botón *Cancel*, aunque `ConflictAction.Cancel` existe. Además, el método se llama desde un hilo de fondo.

**Corrección:** cola de conflictos con un `TaskCompletionSource` por petición (`RunContinuationsAsynchronously`), "aplicar a todos" por operación, `CancellationToken` registrado, `Dispatcher.UIThread.InvokeAsync` y botón *Cancel*.

#### F-10. La búsqueda se mezcla con la navegación
🟠 CÓDIGO · `MWVM` 3279-3302, 4226, 4395-4482

- `LoadDirectory` no cancela `_searchCts`: al entrar en una carpeta durante una búsqueda, los resultados sustituyen el contenido nuevo.
- Navegar no limpia `SearchQuery` ni `IsSearchActive`; con la búsqueda "activa", el watcher deja de refrescar.
- Cambiar el orden durante una búsqueda carga la carpeta y pierde los resultados.
- En vistas virtuales busca en la carpeta personal sin avisar.
- Limita a 5 niveles y omite carpetas llamadas `windows` o `programdata` en cualquier sitio, sin decirlo (`SearchService.cs`).

**Corrección:** cancelar y limpiar la búsqueda al navegar; al ordenar, reordenar `Items` en memoria.

### Sesión, arranque y cierre

#### S-01. La sesión no se guarda en una instalación nueva
🔴 REPRODUCIDO · `AppState.cs` 32-33, `StatePersistenceService.cs` 16-21, `MWVM` 923-926

`X` e `Y` valen `double.NaN` por defecto y JSON no lo admite. Hasta que se cierra la ventana con una posición válida, **todos** los guardados fallan y solo queda una línea en el log. Afecta también al atajo global y al inicio con Windows.

**Corrección:** `NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals` (apéndice A) o cambiar a `double?`.

#### S-02. El historial Atrás/Adelante se invierte al reiniciar
🔴 REPRODUCIDO · `TabItem.cs` 105-140

`Stack.ToList()` entrega primero la cima y el constructor vuelve a apilar en ese orden. **Corrección:** recorrer con `.Reverse()` (apéndice A).

#### S-03. Nexus impide apagar o reiniciar Windows
🟡 VERIFICAR · `App.axaml.cs` 193-220

`OnMainWindowClosing` siempre pone `e.Cancel = true`, también cuando Windows se está cerrando.

**Corrección:**

```csharp
if (e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown)
    return; // guardar de forma síncrona y permitir el cierre
```

#### S-04. El último estado se pierde al salir
🟠 CÓDIGO · `App.axaml.cs` 206, 294-309; `MW.cs` 315-318; `StatePersistenceService.cs` 33-56

- Al salir, `Close()` inicia un guardado asíncrono que nadie espera y `Shutdown()` termina el proceso.
- Al ocultar en la bandeja, **dos** manejadores guardan a la vez en el mismo `.tmp`.
- El guardado diferido recorre colecciones de la interfaz desde `Task.Run` (`MWVM` 903).

**Corrección:** un `SemaphoreSlim` en el servicio, crear la instantánea en el hilo de interfaz y esperar el guardado antes de `Shutdown()`.

#### S-05. Un error de unidad puede cerrar la aplicación
🟠 CÓDIGO · `FileSystemService.cs` 133-149, `MWVM` 3899-3949

`GetDrivesAsync` no es asíncrono: consulta las unidades en el hilo de interfaz, y una unidad de red caída congela el arranque. No tiene `try/catch`, y `LoadSidebarAsync` es `async void`, así que un `IOException` al leer `VolumeLabel` termina el proceso.

**Corrección:** `Task.Run` y captura por unidad, como ya hace `GetDriveItemsAsync`. Envolver `LoadSidebarAsync`.

#### S-06. Se borran favoritos y pestañas de unidades desconectadas
🟠 CÓDIGO · `MWVM` 723, 3903-3909, 3028-3064

Los favoritos cuya carpeta no existe al arrancar no se cargan, y el siguiente guardado los elimina. Las pestañas pasan a la carpeta personal; las de "This PC" también, porque `Directory.Exists("shell:ThisPC")` es falso. Anclar o editar grupos no programa ningún guardado.

**Corrección:** conservarlos y mostrarlos como no disponibles (`IsAvailable` ya existe); aceptar `VirtualPaths.IsVirtual`; llamar a `ScheduleSessionSave()` en cada cambio.

### Terminal integrada

#### T-01. Cerrar la terminal puede colgarse y no se detecta `exit`
🟡 VERIFICAR · `WIN/ConPty/ConPtyTerminalSession.cs` 56-116, `TVM` 206-250

La lectura solo termina al romperse la tubería, y eso ocurre al llamar a `ClosePseudoConsole`, no al morir el proceso. `CloseAsync` termina el proceso y espera la lectura sin cerrar antes la pseudoconsola. La lectura usa un handle síncrono, por lo que el token no la interrumpe.

**Corrección:** esperar el handle del proceso con `ThreadPool.RegisterWaitForSingleObject`; al salir, cerrar la pseudoconsola, vaciar la salida y emitir `ProcessExited`. En `CloseAsync`, cerrar la pseudoconsola antes de esperar y poner un límite de tiempo.
**Aceptación:** escribir `exit` marca la sesión como terminada; los botones de cerrar y nueva responden en menos de 1 s.

#### T-02. Acentos y colores se corrompen
🔴 REPRODUCIDO · `TVM` 377-385, `RichTerminalBuffer.cs` 102-167

Cada bloque de 4096 bytes se decodifica por separado: `ñ` puede salir como `��`, y una secuencia de color partida imprime `31mhola`.

**Corrección:** un `Decoder` persistente por sesión (`Encoding.UTF8.GetDecoder()`) y un analizador ANSI con estado que conserve la secuencia incompleta.

#### T-03. Nexus escribe texto en programas en ejecución
🟠 CÓDIGO · `TVM` 274-290, 412-435; `MWVM` 2767-2784

- Al abrir una terminal, a los 600 ms se escribe una función `prompt` y a los 900 ms `cls`. Si se lanzó `npm run dev` desde el menú *Project*, ese texto entra en el programa. Si se cambió de pestaña, entra en **otra** sesión.
- Sincronizar la carpeta escribe `Set-Location` aunque haya un `vim` abierto. `IsCurrentTabTerminalBusy` existe, pero no se usa.
- El prompt del usuario (oh-my-posh, etc.) se sobrescribe.

**Corrección:** pasar la integración al arrancar con `-NoExit -Command`, envolviendo el `prompt` existente. Ejecutar comandos solo tras recibir el primer OSC 9;9 y no escribir nada si hay un proceso hijo.

#### T-04. Inyección de comandos por el nombre de una carpeta
🟠 CÓDIGO · `TVM` 279-280

Solo se escapa `'`, pero PowerShell también acepta como comilla simple U+2018, U+2019, U+201A y U+201B, que son válidos en nombres de Windows. Una carpeta descomprimida con un nombre preparado puede ejecutar comandos al abrir la terminal en ella.

**Corrección:** duplicar los cinco caracteres:

```csharp
var escaped = Regex.Replace(path, "['\u2018\u2019\u201A\u201B]", "$0$0");
```

### Interfaz

#### U-01. Ctrl+A no selecciona visualmente e incluye encabezados
🟠 CÓDIGO · `MW.cs` 1011-1016, `MWVM` 2896-2903

Modifica `vm.SelectedItems`, pero no el `ListBox`: el usuario no ve la selección y el siguiente Supr afecta a todo. Con agrupación añade los encabezados, cuya ruta es `""`.

**Corrección:** `listBox.SelectAll()` y descartar `IsGroupHeader`. `GetSelectedPaths` debe filtrar rutas vacías.

#### U-02. Faltan teclas básicas
🟠 CÓDIGO · `MW.cs` 986-1180

**Enter** no abre el elemento, **Retroceso** no vuelve atrás y no hay salto al escribir letras. **Corrección:** añadirlas en el controlador de teclado, respetando los cuadros de texto y la terminal.

#### U-03. La vista de iconos no reacciona al zoom y salta al hacer clic
🟠 CÓDIGO (zoom) · 🟡 VERIFICAR (salto) · `Controls/VirtualizingWrapPanel.cs` 103-106, 374-389

`_itemWidth` y `_itemHeight` solo se recalculan al cambiar los elementos, no al mover el zoom ni al cambiar el tamaño de icono. `ScrollIntoView` siempre coloca la fila arriba, aunque ya se vea; `ListBox` lo invoca al seleccionar. Además, devuelve `null` para elementos no materializados y las flechas se detienen.

**Corrección:** invalidar la medida cuando cambie `ComputedItemWidth`; desplazar lo mínimo y solo si la fila está fuera; materializar el contenedor antes de devolverlo.

#### U-04. La vista de detalles, lista e iconos comparten la selección
🟡 VERIFICAR · `Views/FileView.axaml`, `FileList_SelectionChanged` en las tres vistas

Los tres `ListBox` existen a la vez, enlazados al mismo `SelectedItem`, y cada uno vacía `vm.SelectedItems` cuando cambia su selección. Un `ListBox` oculto puede reducir una selección múltiple a un solo elemento.

**Corrección:** cargar solo la vista activa con un `ContentControl`, o ignorar el evento si `!IsEffectivelyVisible`.

#### U-05. Arrastrar siempre mueve
🟠 CÓDIGO · `DragDropValidator.cs` 60-62, `DragDropBehavior.cs` 94-143, `MainWindow.axaml` 996

- Arrastrar a otra unidad **mueve**; Windows copia. Ctrl y Mayús se ignoran.
- La barra lateral no admite soltar, aunque `GetDropDestination` ya lo contempla. Las pestañas tampoco admiten archivos.
- 🟡 `StartDrag` espera varias llamadas asíncronas antes de `DoDragDrop`; si el botón ya se soltó, puede soltar en un lugar no deseado.

**Corrección:** misma unidad mueve, otra copia, Ctrl fuerza copiar y Mayús mover. Comprobar que el botón sigue pulsado antes de `DoDragDrop`.

## 4. P2: errores menores y rendimiento

| ID | Evidencia | Ubicación | Problema | Corrección |
|---|---|---|---|---|
| M-01 | 🟠 | `MWVM` 1526 | `Ctrl+Alt+E` es AltGr+E: en teclados español y latinoamericano bloquea **€** en todo Windows | Otro valor por defecto y avisar de los atajos `Ctrl+Alt+letra` |
| M-02 | 🟠 | `MWVM` 2962-2979 | Cancelar el aviso de administrador (UAC) abre "Abrir con" | Mostrarlo solo si `Win32Exception.NativeErrorCode == 1155`; ignorar 1223 |
| M-03 | 🟠 | `WindowsPlatformService.cs` 19-27 | Los `.exe` y `.bat` se abren sin directorio de trabajo | `WorkingDirectory = Path.GetDirectoryName(path)` |
| M-04 | 🔴 | `TerminalPathHelper.cs` 16-26 | En "This PC" se intenta abrir la terminal en `shell:ThisPC` y falla | Usar la carpeta personal si la ruta es virtual; tratar `Drive` como carpeta |
| M-05 | 🔴 | `CompressionService.cs` 63, 167-175 | El ZIP pierde las fechas; `mi.proyecto` genera `mi.zip` | Asignar `LastWriteTime`; no quitar la "extensión" a carpetas |
| M-06 | 🔴 | `CompressionService.cs` 237-272 | Un enlace circular hace fallar toda la compresión | No seguir `ReparsePoint` |
| M-07 | 🟠 | `CompressionService.cs` 44, 327-456 | Enumera en el hilo de interfaz; al cancelar deja archivos a medias; al extraer se pierde la marca de Internet (`Zone.Identifier`) | Mover a `Task.Run`, limpiar y propagar la marca. Aplica también a `CopyFileAsync` |
| M-08 | 🔴 | `PreviewService.cs` 183 | Los textos ANSI muestran `a�o`. 🟠 Falla si otro programa tiene abierto el log | Probar UTF-8 estricto y luego Windows-1252; abrir con `FileShare.ReadWrite` |
| M-09 | 🟠 | `PathToBitmapConverter.cs` | La vista previa decodifica la imagen completa en el hilo de interfaz y no la libera; SVG queda en blanco | Cargar en segundo plano con `DecodeToWidth` |
| M-10 | 🟡 | `ThumbnailCache.cs` 40, 63, 92 | `Dispose` de imágenes que pueden estar en pantalla | No liberar al expulsar, o contar referencias |
| M-11 | 🟠 | `MWVM` 4448-4488 | Búsqueda cuadrática: reordena y recrea la lista cada 20 resultados | `HashSet` de rutas y actualizar cada 250 ms |
| M-12 | 🟠 | `MWVM` 2519, 3107-3157 | Duplicar un archivo y autocompletar usan disco en el hilo de interfaz | Duplicar mediante `IFileOperationManager`; autocompletar asíncrono |
| M-13 | 🟠 | `MWVM` 3286-3302, 2905 | Refrescar borra selección y posición tras cada operación | Usar `silent: true` y restaurar la selección |
| M-14 | 🟠 | `MWVM` 3172-3175, 3295 | La selección por pestaña nunca se restaura: `LoadDirectory` la anula antes de leerla | Leerla antes y aplicarla tras la carga |
| M-15 | 🟠 | `FileWatcherService.cs` 106-117, 145-149; `MWVM` 2931 | Con cambios continuos el temporizador se reinicia y nunca refresca; se pierden cambios durante operaciones | Límite máximo de 2 s y marca de "pendiente" |
| M-16 | 🟠 | `FileSystemService.cs` 95, `MWVM` 3719 | `archivo10` sale antes que `archivo2` | Orden natural (`StrCmpLogicalW`) |
| M-17 | 🟠 | `PropertiesViewModel.cs` 336-345, 407 | "Solo lectura" en varios archivos también cambia "Oculto"; Aplicar aparece activo al abrir | Casillas de tres estados; aplicar solo lo modificado |
| M-18 | 🟠 | `FilePropertiesService.cs` 343-349 | El tamaño de carpeta sigue junctions: cuenta doble o no termina | Omitir `ReparsePoint` |
| M-19 | 🟠 | `WindowsRecycleBinQueryService.cs` 75-78, 316-337, 382 | `Name` puede venir sin extensión; borrar deja el archivo `$I`; restaurar depende del idioma | Usar `System.FileName`; borrar `$R` y `$I`; `InvokeVerb("undelete")` |
| M-20 | 🟠 | `MW.cs` 341-367, 373-469 | La ventana puede abrirse fuera de pantalla; `SplitRatio` se guarda, pero nunca se aplica (fijo 3:2) | Validar contra `Screens`; usar el valor guardado |
| M-21 | 🟠 | `MWVM` 1080-1188, `TabService.cs` 71 | Cerrar otras/todas mata terminales sin preguntar; Ctrl+W en la última pestaña mata la terminal, pero no cierra la pestaña | Confirmar una vez; no liberar si no se va a cerrar |
| M-22 | 🟠 | `RichTerminalBuffer.cs`, `TerminalControl.cs`, `TerminalView.axaml.cs` | Sin historial desplazable, selección ni copia; sin 256 colores, pantalla alterna ni regiones: `vim` y `less` se ven mal. Cambiar de pestaña borra la salida | Un buffer por sesión; valorar una biblioteca de emulación VT |
| M-23 | 🟠 | `SingleInstanceManager.cs` 37-93 | El canal usa el mismo nombre para todas las sesiones de Windows; un fallo detiene la escucha | Añadir el id de sesión, `PipeOptions.CurrentUserOnly` y reintentar |
| M-24 | 🟠 | `EditorService.cs` 72, `WinRarService.cs` 95, 113 | Abrir `C:\` en un editor rompe las comillas; WinRAR sobrescribe sin preguntar (`-o+`) | `ArgumentList`; quitar `-o+` |

## 5. P3: arquitectura, limpieza y repositorio

- **A-01. `MainWindowViewModel` tiene 4.496 líneas y 125 comandos.** Es la causa de fondo de D-05, D-09, F-09 y F-10. Extraer, tras las fases 1 y 2 y con pruebas: `FileListViewModel`, `FileOperationsViewModel`, `SearchViewModel`, `SidebarViewModel`, `PreviewViewModel` y `SessionCoordinator`.
- **A-02. Operaciones de archivos propias frente a `IFileOperation`.** En Windows, `IFileOperation` resuelve de forma nativa papelera, fusión, conflictos, permisos de administrador, atributos y marca de Internet. Recomendado como implementación de Windows tras `IFileOperationService`, dejando la actual para Linux y macOS. Hoy no hay forma de operar en carpetas protegidas.
- **A-03. Código sin uso.** "Send To" no aparece en ningún menú aunque el servicio existe. Tampoco tienen acceso `ToggleSplitOrientation`, `ClearClipboard`, `RemoveFolderColor` ni `SetExplorerOnly`. `Strings.cs`, `NavigationService`, `ITerminalService` y `GetSubfolders` no se usan. Decidir: conectar o eliminar.
- **A-04. "Send To" tampoco funcionaría al conectarlo.** 🔴 `ReadLnkTarget` lee desplazamientos incorrectos y siempre falla (corregido en el apéndice A). 🟠 Además solo reconoce `.lnk`, mientras que Windows usa `.DeskLink`, `.mydocs` y `.ZFSendToTarget`.
- **A-05. Explorador predeterminado frágil.** Si se mueve o borra el `.exe`, abrir carpetas en Windows deja de funcionar. Hace falta un desinstalador que llame a `Unregister()`, una comprobación al arrancar y documentar cómo revertir a mano.
- **A-06. Pruebas.** Cubren casos felices; ninguna prueba conflictos en la misma carpeta, enlaces, reemplazo de carpetas ni persistencia real. No hay integración continua. Añadir un flujo de GitHub Actions en `windows-latest`. Las versiones flotantes (`17.*`, `2.*`) de las pruebas deben fijarse.
- **A-07. Linux y macOS figuran como "Supported", pero no lo están.** La barra de direcciones cambia `/` por `\` (`MWVM` 1037), la terminal lanza `PlatformNotSupportedException` y no hay consulta de papelera. Corregir o declararlos experimentales.
- **A-08. Archivos que no deberían estar en un repositorio público.** `media/Evaluacion_Matematicas_5to_Primaria.pdf` parece un documento personal ajeno al proyecto; `crash.log` muestra rutas locales. Eliminarlos y añadir `*.log` a `.gitignore`. Si el PDF contiene datos personales, hay que limpiar también el historial de Git; eso lo decide el propietario.
- **A-09. Documentación contradictoria.** `README.md` dice "Proprietary. All rights reserved", pero `LICENSE` es GPLv3. También cita `NexusExplorer.sln`; el archivo es `.slnx`. La licencia la decide el propietario, no la IA.

## 6. Funciones que faltan para sustituir al Explorador

No son errores. Ordenadas por importancia:

1. Portapapeles compartido con Windows (F-02).
2. Menú contextual nativo con extensiones de terceros (7-Zip, Git, antivirus). Hay una base sin terminar en `WIN/ShellContextMenuInterop.cs` y `ContextMenuService.cs`.
3. Operar en carpetas protegidas con elevación.
4. Iconos reales del sistema; hoy casi todos son genéricos.
5. Detección de unidades USB al conectar y expulsión segura.
6. Columnas configurables y miniaturas de vídeo y PDF.
7. Interfaz en español: el manifiesto declara `es-co`, pero todos los textos están en inglés.

## 7. Plan de trabajo

| Fase | Contenido | Condición para terminar |
|---|---|---|
| **0. Línea base** | Compilar, ejecutar pruebas y anotar resultados. Crear rama `fix/auditoria` | Compilación limpia registrada |
| **1. Seguridad de datos** | Apéndice A, luego D-08, D-09, D-07, D-04, D-05, D-06, D-11, D-12 | Todas las D con prueba automatizada |
| **2. Estabilidad** | S-01 a S-06, F-07 a F-10, T-01 | Arranca, cierra, reinicia y apaga sin perder estado ni colgarse |
| **3. Uso diario** | F-01 a F-06, U-01 a U-05, M-01 a M-04 | Lista manual de abajo completa |
| **4. Terminal** | T-02 a T-04, M-21, M-22 | Acentos correctos; `npm run dev` sin texto extraño |
| **5. Rendimiento** | M-05 a M-20, M-23, M-24 | Carpeta de 10.000 archivos sin congelarse |
| **6. Arquitectura** | A-01 a A-09 | ViewModel dividido, integración continua activa |

### Prueba manual en Windows (en una carpeta de prueba)

- [ ] Copiar y pegar en la misma carpeta; cortar y pegar en la misma carpeta
- [ ] Copiar con Skip, Replace y Keep Both, y deshacer cada una
- [ ] Borrar permanentemente una carpeta que contiene una junction
- [ ] Copiar en el Explorador y pegar en Nexus, y al revés
- [ ] Mover una carpeta entre dos unidades y cancelar a la mitad
- [ ] Dos copias simultáneas, ambas con conflictos
- [ ] Desconectar un USB mientras se ve su contenido
- [ ] Renombrar un acceso directo y cambiar solo mayúsculas
- [ ] Escribir € con AltGr+E en otro programa
- [ ] Escribir `exit` en la terminal
- [ ] Reiniciar Windows con Nexus en la bandeja
- [ ] Primer arranque sin `%LOCALAPPDATA%\NexusExplorer`: abrir pestañas, terminar el proceso y comprobar que se restauran

## 8. Seguimiento

**P0: datos**

- [x] D-01 Pegar o mover un elemento en su propia carpeta lo destruye
- [x] D-02 Mover un origen que ya no existe borra el destino
- [x] D-03 El borrado permanente entra en junctions y enlaces simbólicos
- [x] D-04 "Move To" y "Copy To" sobrescriben sin preguntar y borran el original
- [x] D-05 Deshacer puede borrar archivos que la operación no creó
- [x] D-06 Deshacer "crear archivo" borra el contenido escrito después
- [x] D-07 Mayús+Supr dentro de la papelera borra archivos vivos
- [x] D-08 Supr funciona sobre unidades completas en "This PC"
- [x] D-09 El estado del diálogo de borrado se queda activado
- [x] D-10 Copiar una carpeta dentro de sí misma se repite sin control
- [x] D-11 Reemplazar no es atómico y descarta contenido
- [x] D-12 "Mover a la papelera" puede borrar definitivamente sin avisar

**P1: archivos y navegación**

- [x] F-01 El portapapeles acumula y mezcla
- [x] F-02 El portapapeles no se comunica con Windows
- [x] F-03 Una carpeta inexistente aparece como "vacía"
- [x] F-04 `C:` se interpreta como el directorio actual, no como la raíz
- [x] F-05 Los enlaces a carpetas no se abren dentro de Nexus
- [x] F-06 Renombrar falla en casos comunes
- [x] F-07 Borrar algo bloquea Ctrl+Z
- [x] F-08 Los fallos parciales se informan como éxito
- [x] F-09 Dos operaciones con conflicto se bloquean entre sí
- [x] F-10 La búsqueda se mezcla con la navegación

**P1: sesión y arranque**

- [x] S-01 La sesión no se guarda en una instalación nueva
- [x] S-02 El historial Atrás/Adelante se invierte al reiniciar
- [x] S-03 Nexus impide apagar o reiniciar Windows
- [x] S-04 El último estado se pierde al salir
- [x] S-05 Un error de unidad puede cerrar la aplicación
- [x] S-06 Se borran favoritos y pestañas de unidades desconectadas

**P1: terminal**

- [x] T-01 Cerrar la terminal puede colgarse y no se detecta `exit`
- [x] T-02 Acentos y colores se corrompen
- [x] T-03 Nexus escribe texto en programas en ejecución
- [x] T-04 Inyección de comandos por el nombre de una carpeta

**P1: interfaz**

- [x] U-01 Ctrl+A no selecciona visualmente e incluye encabezados
- [x] U-02 Faltan teclas básicas
- [x] U-03 La vista de iconos no reacciona al zoom y salta al hacer clic
- [x] U-04 La vista de detalles, lista e iconos comparten la selección
- [x] U-05 Arrastrar siempre mueve

**P2**

☑ M-01 · ☑ M-02 · ☑ M-03 · ☑ M-04 · ☑ M-05 · ☑ M-06 · ☑ M-07 · ☑ M-08 · ☑ M-09 · ☑ M-10 · ☑ M-11 · ☑ M-12 · ☑ M-13 · ☑ M-14 · ☑ M-15 · ☑ M-16 · ☑ M-17 · ☑ M-18 · ☑ M-19 · ☑ M-20 · ☑ M-21 · ☑ M-22 · ☑ M-23 · ☑ M-24

**P3**

- [x] A-01 `MainWindowViewModel` tiene 4.496 líneas y 125 comandos
- [ ] A-02 Operaciones de archivos propias frente a `IFileOperation`
- [ ] A-03 Código sin uso
- [x] A-04 "Send To" tampoco funcionaría al conectarlo
- [x] A-05 Explorador predeterminado frágil
- [x] A-06 Pruebas
- [x] A-07 Linux y macOS figuran como "Supported", pero no lo están
- [x] A-08 Archivos que no deberían estar en un repositorio público
- [x] A-09 Documentación contradictoria

## Apéndice A. Parche probado

Corrige D-01, D-02, D-03, D-10, F-01 (acumulación), F-06 (mayúsculas), S-01, S-02 y la lectura de `.lnk` de A-04. Se compiló y ejecutó contra el código real: las 8 pruebas del apéndice B **fallaban antes y pasan después**. No se ha probado dentro de la aplicación en Windows.

Guárdalo como `fase1.patch` y aplícalo con `git apply --ignore-whitespace fase1.patch`, o traslada los cambios a mano.

```diff
diff --git a/src/NexusExplorer.Core/Models/TabItem.cs b/src/NexusExplorer.Core/Models/TabItem.cs
index d4974b3..f9dd888 100644
--- a/src/NexusExplorer.Core/Models/TabItem.cs
+++ b/src/NexusExplorer.Core/Models/TabItem.cs
@@ -130,12 +130,12 @@ public sealed class TabItem : INotifyPropertyChanged
     {
         if (backStack is not null)
         {
-            foreach (var p in backStack)
+            foreach (var p in backStack.Reverse())
                 _backStack.Push(p);
         }
         if (forwardStack is not null)
         {
-            foreach (var p in forwardStack)
+            foreach (var p in forwardStack.Reverse())
                 _forwardStack.Push(p);
         }
     }
diff --git a/src/NexusExplorer.Infrastructure/FileOperations/ClipboardService.cs b/src/NexusExplorer.Infrastructure/FileOperations/ClipboardService.cs
index 21f8746..c128a86 100644
--- a/src/NexusExplorer.Infrastructure/FileOperations/ClipboardService.cs
+++ b/src/NexusExplorer.Infrastructure/FileOperations/ClipboardService.cs
@@ -30,11 +30,8 @@ public sealed class ClipboardService : IClipboardService
     public void SetCopy(IReadOnlyList<string> paths)
     {
         _isCut = false;
-        foreach (var path in paths)
-        {
-            if (!_paths.Contains(path, StringComparer.OrdinalIgnoreCase))
-                _paths.Add(path);
-        }
+        _paths.Clear();
+        _paths.AddRange(paths.Distinct(StringComparer.OrdinalIgnoreCase));
         ClipboardChanged?.Invoke(this, EventArgs.Empty);
     }
 
diff --git a/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs b/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs
index c9e33da..8987fa6 100644
--- a/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs
+++ b/src/NexusExplorer.Infrastructure/FileOperations/FileOperationService.cs
@@ -52,6 +52,12 @@ public sealed class FileOperationService : IFileOperationService
                 var name = Path.GetFileName(source);
                 var dest = Path.Combine(destinationDirectory, name);
 
+                // Never copy an item over itself or a folder into its own subtree.
+                if (IsInsideItself(source, destinationDirectory))
+                    return FileOperationResult.Failed($"Cannot copy '{name}' into itself.");
+                if (PathsEqual(source, dest))
+                    dest = GetUniquePath(dest);
+
                 try
                 {
                     if (Directory.Exists(source))
@@ -101,6 +107,14 @@ public sealed class FileOperationService : IFileOperationService
                     var name = Path.GetFileName(source);
                     var dest = Path.Combine(destinationDirectory, name);
 
+                    // These guards must run BEFORE the existing destination is touched.
+                    if (!File.Exists(source) && !Directory.Exists(source))
+                        return FileOperationResult.Failed($"'{name}' no longer exists.");
+                    if (IsInsideItself(source, destinationDirectory))
+                        return FileOperationResult.Failed($"Cannot move '{name}' into itself.");
+                    if (PathsEqual(source, dest))
+                        continue; // already there
+
                     // Holds the temporarily-renamed pre-existing destination so we can
                     // restore it if the move fails (avoids losing the old file/folder).
                     string? replacedBackup = null;
@@ -326,6 +340,13 @@ public sealed class FileOperationService : IFileOperationService
         {
             var dirInfo = new DirectoryInfo(path);
 
+            // Junction / symlink: remove the link only, never the target's contents.
+            if (dirInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
+            {
+                dirInfo.Delete(false);
+                return itemsProcessed + 1;
+            }
+
             // Delete files first
             foreach (var file in dirInfo.EnumerateFiles())
             {
@@ -395,10 +416,11 @@ public sealed class FileOperationService : IFileOperationService
 
                     var newPath = Path.Combine(directory, newName);
 
-                    if (string.Equals(path, newPath, StringComparison.OrdinalIgnoreCase))
+                    if (string.Equals(path, newPath, StringComparison.Ordinal))
                         return FileOperationResult.Ok();
 
-                    if (File.Exists(newPath) || Directory.Exists(newPath))
+                    var caseOnly = string.Equals(path, newPath, StringComparison.OrdinalIgnoreCase);
+                    if (!caseOnly && (File.Exists(newPath) || Directory.Exists(newPath)))
                         return FileOperationResult.Failed($"'{newName}' already exists.");
 
                     if (Directory.Exists(path))
@@ -408,6 +430,7 @@ public sealed class FileOperationService : IFileOperationService
                     else
                         return FileOperationResult.Failed("Item not found.");
 
+
                     return FileOperationResult.Ok();
                 }
                 catch (Exception ex)
@@ -775,6 +798,17 @@ public sealed class FileOperationService : IFileOperationService
         return size;
     }
 
+    private static string Normalize(string path) =>
+        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
+
+    private static bool PathsEqual(string a, string b) =>
+        string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);
+
+    private static bool IsInsideItself(string source, string destinationDirectory) =>
+        Directory.Exists(source)
+        && (PathsEqual(source, destinationDirectory)
+            || DragDropValidator.IsDescendant(Normalize(source), Normalize(destinationDirectory)));
+
     private static bool IsCrossVolume(string source, string dest)
     {
         return Path.GetPathRoot(source) != Path.GetPathRoot(dest);
diff --git a/src/NexusExplorer.Infrastructure/Persistence/StatePersistenceService.cs b/src/NexusExplorer.Infrastructure/Persistence/StatePersistenceService.cs
index e47c099..e602e63 100644
--- a/src/NexusExplorer.Infrastructure/Persistence/StatePersistenceService.cs
+++ b/src/NexusExplorer.Infrastructure/Persistence/StatePersistenceService.cs
@@ -17,6 +17,8 @@ public sealed class StatePersistenceService : IStatePersistenceService
     {
         WriteIndented = true,
         PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
+        // WindowBoundsState.X/Y default to NaN, which plain JSON cannot represent.
+        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
         Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
     };
 
diff --git a/src/NexusExplorer.Platform/Windows/WindowsSendToService.cs b/src/NexusExplorer.Platform/Windows/WindowsSendToService.cs
index 2031b00..c9ed5d0 100644
--- a/src/NexusExplorer.Platform/Windows/WindowsSendToService.cs
+++ b/src/NexusExplorer.Platform/Windows/WindowsSendToService.cs
@@ -197,7 +197,7 @@ public sealed class WindowsSendToService : ISendToService
             var hasLinkInfo = (flags & 0x02) != 0;
 
             // Skip file attributes, timestamps, file size, icon index, show command, hotkey, reserved
-            reader.ReadBytes(40);
+            reader.ReadBytes(52);
 
             // Skip LinkTargetIDList if present
             if (hasLinkTargetIdList)
@@ -213,7 +213,8 @@ public sealed class WindowsSendToService : ISendToService
                 var linkInfoSize = reader.ReadInt32();
                 var linkInfoHeaderSize = reader.ReadInt32();
                 var linkInfoFlags = reader.ReadInt32();
-                var localBasePathOffset = reader.ReadInt32();
+                reader.ReadInt32(); // VolumeIDOffset
+            var localBasePathOffset = reader.ReadInt32();
 
                 if ((linkInfoFlags & 0x01) != 0 && localBasePathOffset > 0) // VolumeIDAndLocalBasePath
                 {
```

## Apéndice B. Pruebas de regresión

Crear como `tests/NexusExplorer.Tests/AuditRegressionTests.cs`:

```csharp
using Microsoft.Extensions.Logging.Abstractions;
using NexusExplorer.Core.Abstractions;
using NexusExplorer.Core.Models;
using NexusExplorer.Infrastructure.FileOperations;

namespace NexusExplorer.Tests;

/// <summary>Regresiones de AUDITORIA.md. Todas fallan en el commit b3433f5.</summary>
public sealed class AuditRegressionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("nexus-audit-").FullName;
    private readonly FileOperationService _sut =
        new(new NoRecycleBin(), NullLogger<FileOperationService>.Instance);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string NewFile(string relative, string content = "data")
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static Task<ConflictAction> Replace(FileConflict _) => Task.FromResult(ConflictAction.Replace);

    [Fact] // D-01
    public async Task Copy_IntoSameFolder_KeepsOriginal()
    {
        var file = NewFile("a.txt");
        await _sut.CopyAsync([file], _root, conflictResolver: Replace);
        Assert.True(File.Exists(file));
    }

    [Fact] // D-01
    public async Task Move_IntoSameFolder_KeepsOriginal()
    {
        var file = NewFile("a.txt");
        await _sut.MoveAsync([file], _root, conflictResolver: Replace);
        Assert.True(File.Exists(file));
    }

    [Fact] // D-02
    public async Task Move_MissingSource_DoesNotTouchDestination()
    {
        var existing = NewFile("dest/a.txt");
        var result = await _sut.MoveAsync(
            [Path.Combine(_root, "missing", "a.txt")], Path.Combine(_root, "dest"), conflictResolver: Replace);
        Assert.False(result.Success);
        Assert.True(File.Exists(existing));
    }

    [Fact] // D-03 (en Windows requiere modo desarrollador; si no, crear una junction con mklink /J)
    public async Task PermanentDelete_DoesNotFollowLinks()
    {
        var outside = NewFile("outside/important.txt");
        var folder = Directory.CreateDirectory(Path.Combine(_root, "folder")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(folder, "link"), Path.GetDirectoryName(outside)!);
        await _sut.DeleteAsync([folder], useRecycleBin: false);
        Assert.True(File.Exists(outside));
        Assert.False(Directory.Exists(folder));
    }

    [Fact] // D-10
    public async Task Copy_FolderIntoItsOwnChild_IsRejected()
    {
        NewFile("a/f.txt");
        var child = Directory.CreateDirectory(Path.Combine(_root, "a", "sub")).FullName;
        var result = await _sut.CopyAsync([Path.Combine(_root, "a")], child);
        Assert.False(result.Success);
        Assert.False(Directory.Exists(Path.Combine(child, "a")));
    }

    [Fact] // F-06
    public async Task Rename_CaseOnly_IsApplied()
    {
        var file = NewFile("foto.txt");
        await _sut.RenameAsync(file, "Foto.txt");
        Assert.Equal("Foto.txt", Path.GetFileName(Directory.GetFiles(_root).Single()));
    }

    [Fact] // F-01
    public void Clipboard_CopyAfterCut_ReplacesContent()
    {
        var clipboard = new ClipboardService();
        clipboard.SetCut(["A"]);
        clipboard.SetCopy(["B"]);
        Assert.Equal("B", string.Join(",", clipboard.Current!.Paths));
    }

    [Fact] // S-02
    public void Tab_RestoredHistory_KeepsOrder()
    {
        var tab = new TabItem("/a");
        tab.NavigateTo("/b");
        tab.NavigateTo("/c");
        tab.NavigateTo("/d");
        var restored = new TabItem("/d", null, tab.BackStackSnapshot, tab.ForwardStackSnapshot);
        Assert.Equal("/c", restored.GoBack());
    }

    private sealed class NoRecycleBin : IRecycleBinService
    {
        public bool IsSupported => false;
        public Task<bool> RecycleAsync(string path, CancellationToken ct = default) => Task.FromResult(false);
    }
}
```
