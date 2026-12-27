# TERMINAR NEXUS EXPLORER: instrucciones finales

**Este documento sustituye a `AUDITORIA_4.md`** y reúne todo lo pendiente. Los pasos van en orden.

- **Base:** rama `fix/auditoria`, commit `cdc354d` + cambios locales sin commit (27/12/2026)
- **Parche:** `final.patch`, en la raíz del proyecto

| Paso | Quién | Qué |
|---|---|---|
| 1 | IA o propietario | Guardar lo que hay |
| 2 | IA | Aplicar `final.patch` |
| 3 | IA | Mejorar la terminal |
| 4 | IA o propietario | Compilar, pruebas y subir la rama |
| 5 | **Propietario** | Pruebas manuales en Windows |
| 6 | **Propietario** | Publicar la versión 1 |
| 7 | **Propietario decide** | Quitar el PDF del historial público |

## Instrucciones para la IA

> Lee este documento completo. Haz los pasos 1 a 4 en orden, con un commit por paso.
>
> 1. No apliques `ronda4.patch` ni el parche de `AUDITORIA_4.md`: `final.patch` ya los incluye.
> 2. Tras cada paso ejecuta `dotnet build NexusExplorer.slnx` y `dotnet test NexusExplorer.slnx`. No sigas si algo falla.
> 3. No desactives pruebas ni avisos para que compile. `TreatWarningsAsErrors` sigue activo.
> 4. Marca una casilla solo si cambiaste código **y** comprobaste su aceptación. Si no pudiste comprobarla, escribe "sin verificar".
> 5. No hagas nada de la lista "Fuera de la versión 1".
> 6. Los pasos 5, 6 y 7 son del propietario. No reescribas el historial de Git ni hagas `push --force`.
> 7. Al terminar, resume qué cambió, el resultado de las pruebas y qué quedó sin verificar.

## Paso 1. Guardar lo que hay

- [ ] Hecho

```powershell
cd C:\Users\Said\Documents\Project\NexusExplorer
git status
git add -A -- . ":!final.patch"
git commit -m "fix: resolve AUDITORIA_3 findings"
git push -u origin fix/auditoria
```

Antes del commit, revisa en `git status` que no haya archivos personales: el repositorio es público.

## Paso 2. Aplicar `final.patch`

- [ ] Hecho

```powershell
git apply --ignore-whitespace --check final.patch
git apply --ignore-whitespace final.patch
git rm src/NexusExplorer.App/ViewModels/Converters/PathToBitmapConverter.cs
Remove-Item final.patch
```

`git rm` retira el conversor antiguo, que el parche deja sin uso.

**Estado del parche:** se aplica limpio sobre los archivos actuales, pero **no se ha compilado**, porque el entorno donde se escribió no tiene Avalonia. Si aparece un error de compilación, corrígelo conservando el comportamiento de esta tabla.

| Punto | Qué cambia | Aceptación |
|---|---|---|
| **W-01** Terminal | La marca "en el prompt" se reinicia al cambiar de pestaña y se desactiva al escribir | Con `vim` o un comando a medio escribir, cambiar de carpeta o pestaña no inserta `Set-Location` |
| **W-02** Arrastre con Mayús | Nexus responde `None` a la aplicación de origen cuando mueve él mismo | Mover una carpeta grande desde el Explorador a otra unidad conserva todos los archivos |
| **W-03** Vista previa | La imagen se decodifica una sola vez y fuera del hilo de interfaz (`PreviewBitmapLoader`) | Pasar rápido por fotos de 20 MP no congela la ventana; un icono de 32 px no se ve ampliado |
| **S-04** Doble guardado | Se elimina `OnWindowClosing` de `MainWindow`; `App.axaml.cs` ya guarda al ocultar, salir y apagar | Mover la ventana, salir desde la bandeja y volver a abrir: conserva posición y pestañas |
| **F-10** Búsqueda | El estado final indica 5 niveles y carpetas de sistema omitidas | El aviso se ve con y sin resultados |
| **U-05** Soltar archivos | La barra lateral y las pestañas aceptan archivos; "This PC" y la papelera los rechazan | Soltar sobre una carpeta anclada o una pestaña copia o mueve **a esa carpeta**. Reordenar pestañas sigue funcionando |

### M-13. Posición al refrescar

- [ ] Hecho o no necesario

El refresco silencioso ya actualiza fila por fila (`MergeItems`), así que la lista podría conservar la posición. **Compruébalo antes de tocar código:** en una carpeta de más de 500 archivos, baja a la mitad y crea un archivo desde otro programa.

Si la lista salta, en `FileIconView` guarda `ScrollViewer.Offset` de `FileListBox` antes de la actualización y restáuralo después con `Dispatcher.UIThread.Post(..., DispatcherPriority.Loaded)`. Haz lo mismo en las demás vistas de la lista. No lo restaures al navegar a otra carpeta.

## Paso 3. Terminal (M-22)

Archivos en `src/NexusExplorer.App`: `Terminal/RichTerminalBuffer.cs`, `Terminal/TerminalCell.cs`, `Terminal/TerminalControl.cs`, `Views/TerminalView.axaml.cs`. Haz las partes en este orden, con pruebas unitarias del búfer.

### 3.1 Pantalla alternativa
- [ ] Hecho

`vim`, `less` y similares usan `ESC[?1049h` al entrar y `ESC[?1049l` al salir. Hoy se ignoran (`case 'h': case 'l'` en `ProcessCsi`).

- Al entrar: guardar pantalla, cursor y atributos, y mostrar una pantalla vacía. Al salir: restaurarlos.
- Mientras esté activa, `ScrollUp` no añade líneas al historial.
- `Resize` debe redimensionar también la pantalla guardada.
- `ParseArgs` elimina el `?` inicial: comprobar `parameters.StartsWith('?')` en `ProcessCsi` antes de tratarlo como modo 1049.

**Prueba:** escribir "abc", enviar `ESC[?1049h`, escribir "xyz" y enviar `ESC[?1049l` → se ve "abc" y el historial no creció.

### 3.2 Historial desplazable
- [ ] Hecho

El búfer ya guarda 5000 líneas (`ScrollbackCount`, `GetScrollbackRow`), pero `TerminalControl.Render` solo dibuja la pantalla actual.

- Añadir a `TerminalControl` un `_scrollOffset`: 0 es el final y su máximo es `ScrollbackCount`.
- En `Render`, calcular la fila absoluta de cada línea visible. Leer del historial si es menor que `ScrollbackCount` y de la pantalla en caso contrario.
- Las filas del historial pueden tener **otro ancho** que `_buffer.Columns`: limitar las columnas a `rowCells.Length`. Si no, fallará con un índice fuera de rango tras redimensionar.
- Rueda: 3 líneas por paso. Mayús+RePág y Mayús+AvPág: una página.
- Al escribir, volver a 0. Si llega salida mientras el usuario está arriba, mantener las mismas líneas a la vista.
- Dibujar el cursor solo con `_scrollOffset == 0`.
- Cambiar `_scrollback` a una cola circular: `RemoveAt(0)` desplaza 5000 elementos por cada línea nueva.

**Aceptación:** ejecutar `1..2000`, subir con la rueda hasta el principio, redimensionar la ventana y volver abajo escribiendo.

### 3.3 Selección y copia
- [ ] Hecho

- Arrastrar con el botón izquierdo selecciona celdas. Guardar inicio y fin en **filas absolutas**, para que la selección no se mueva al desplazarse, y normalizar el orden si se arrastra hacia arriba.
- Dibujar la selección con un fondo distinto.
- **Ctrl+C:** con selección, copia y la limpia; sin selección, sigue enviando `0x03`. Ctrl+Mayús+C siempre copia.
- Para el texto usar `GetPlainText` con filas absolutas y `scrollOffset` 0. Ahora solo recorta el espacio final del texto completo: debe recortar **cada línea**.
- Escribir en la terminal o cambiar de pestaña limpia la selección.

**Aceptación:** copiar tres líneas al Bloc de notas sin espacios sobrantes. Ctrl+C sin selección interrumpe `ping -t localhost`.

### 3.4 Colores
- [ ] Hecho

`TerminalCell` guarda el color en un `byte` donde 255 significa "por defecto", así que no caben los 256 colores.

- Cambiar los dos campos a `int`: `-1` = por defecto, `0-255` = paleta, `0x1000000 | RGB` = color directo.
- Actualizar **todas** las comparaciones con 255 en `RichTerminalBuffer`, `TerminalCell` y `TerminalControl`.
- `ProcessSgr`: guardar `38;5;n`, `48;5;n`, `38;2;r;g;b` y `48;2;r;g;b`. Limitar cada valor a 0-255.
- Paleta: 0-15 del tema. Para 16-231, con `n = índice - 16`, usar `n/36`, `(n/6)%6` y `n%6` sobre los niveles 0, 95, 135, 175, 215, 255. Para 232-255, gris `8 + 10*(índice-232)`.
- Aplicar también `Dim`, que hoy se lee y no se dibuja.
- Reutilizar pinceles con una caché por color: ahora se crea uno por celda en cada dibujado.

**Prueba:** `ESC[38;5;196m` produce #FF0000, y `ESC[38;2;10;20;30m` produce #0A141E.

## Paso 4. Compilar, probar y subir

- [ ] `dotnet build NexusExplorer.slnx` sin errores ni avisos
- [ ] `dotnet test NexusExplorer.slnx` sin fallos. Total de pruebas: ____
- [ ] `git push`
- [ ] Integración continua en verde en la pestaña **Actions** de GitHub

## Paso 5. Pruebas manuales (propietario)

Usa una carpeta de prueba con **copias** de archivos, nunca originales. Si una falla, anota qué hiciste, qué esperabas y qué pasó.

**Archivos: si falla una de estas, no publiques**
- [ ] Copiar y pegar en la misma carpeta; cortar y pegar en la misma carpeta
- [ ] Copiar con Skip, Replace y Keep Both, y deshacer cada una
- [ ] Borrar permanentemente una carpeta que contiene una junction: el destino de la junction queda intacto. Para crearla: `cmd /c mklink /J enlace C:\ruta\destino`
- [ ] Copiar en el Explorador y pegar en Nexus, y al revés
- [ ] Mover una carpeta entre dos unidades y cancelar a la mitad: ningún archivo se pierde
- [ ] Dos copias simultáneas, ambas con conflictos
- [ ] Mover con Mayús una carpeta grande desde el Explorador a otra unidad
- [ ] Soltar archivos en la barra lateral y en otra pestaña
- [ ] Renombrar un acceso directo y cambiar solo mayúsculas en un nombre

**Sistema**
- [ ] Desconectar un USB mientras se ve su contenido
- [ ] Escribir € con AltGr+E en otro programa
- [ ] Reiniciar Windows con Nexus en la bandeja: el apagado no se bloquea
- [ ] Primer arranque: cierra Nexus, **renombra** `%LOCALAPPDATA%\NexusExplorer`, abre pestañas, termina el proceso y comprueba que se restauran. Después recupera la carpeta original
- [ ] Papelera: los elementos muestran su nombre original y no `$R...` (M-19)

**Interfaz y terminal**
- [ ] Escribir `exit` en la terminal
- [ ] Las aceptaciones de los pasos 2 y 3

Si la papelera muestra `$R...`, en la lectura del nombre usa `System.ItemNameDisplay` en lugar de `System.FileName`. Si oculta la extensión, añádela a partir del nombre del archivo real `$R...`.

## Paso 6. Publicar la versión 1 (propietario)

- [ ] En GitHub, crear un Pull Request de `fix/auditoria` a `main` y fusionarlo con las pruebas en verde
- [ ] Etiquetar la versión:

```powershell
git checkout main
git pull
git tag v1.0.0
git push origin v1.0.0
```

- [ ] Usarla una semana **junto al** Explorador antes de ponerla como explorador predeterminado

## Paso 7. PDF en el historial público (propietario)

`media/Evaluacion_Matematicas_5to_Primaria.pdf` está en el commit inicial de un repositorio público. Borrarlo en un commit nuevo **no** lo quita del historial. Ábrelo y decide:

- **Sin datos personales:** no hace falta nada más.
- **Con nombres, notas u otros datos:** hay que reescribir el historial.

Hazlo después del paso 6, con todo subido y una copia de seguridad de la carpeta. Si los datos son delicados, pon antes el repositorio en privado desde la configuración de GitHub.

```powershell
pip install git-filter-repo
cd C:\Users\Said\Documents\Project
git clone --mirror https://github.com/saidmix01/NexusExplorer.git limpieza.git
cd limpieza.git
git filter-repo --invert-paths --path media/Evaluacion_Matematicas_5to_Primaria.pdf
git push --force --all https://github.com/saidmix01/NexusExplorer.git
git push --force --tags https://github.com/saidmix01/NexusExplorer.git
```

**Esto no se puede deshacer en GitHub.** Cambian los identificadores de todos los commits, así que después hay que clonar de nuevo y no volver a subir desde la carpeta antigua. GitHub puede conservar copias en caché o en los Pull Requests; para eliminarlas hay que pedirlo a su soporte. Las copias que otros hayan descargado no se pueden retirar.

## Fuera de la versión 1

No bloquean el cierre:

- Dividir `MainWindowViewModel` en clases independientes: hoy son varios archivos de una misma clase
- Copiar y mover con `IFileOperation` de Windows
- Quitar código sin referencias: `NavigationService`, `ContextMenuService`, `Strings`, y los comandos `ToggleSplitOrientation`, `ClearClipboard`, `RemoveFolderColor` y `SetExplorerOnly`
- Menú contextual nativo de Windows, iconos reales por aplicación e interfaz en español

## Terminado cuando

- [ ] Pasos 1 a 4 completos y con las pruebas en verde
- [ ] Todas las pruebas del paso 5 pasan
- [ ] `v1.0.0` publicada
- [ ] Decisión tomada sobre el PDF
