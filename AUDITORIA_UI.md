# AUDITORÍA DE LAS MEJORAS DE INTERFAZ

- **Revisado:** rama `feature/ui`, commit `2a1b77a` (27/12/2026), los registros de Nexus y una captura
- **Parche:** `arreglos_ui.patch`, en la raíz del proyecto

| # | Gravedad | Problema | ¿En el parche? |
|---|---|---|---|
| U-01 | 🔴 Alta | La terminal no funciona | Sí, falta verificar |
| U-02 | 🔴 Alta | Dos paneles: una acción puede afectar al panel equivocado | Se oculta; falta rehacerlo |
| U-03 | 🟠 Media | Seleccionar miles de archivos congela la ventana | Sí |
| U-04 | 🟠 Media | Fechas y números ignoran el formato de Windows | Sí |
| U-05 | 🟠 Media | Traducción incompleta | No |
| U-06 | 🟡 Baja | Algunos archivos muestran una hoja en blanco | No |
| U-07 | 🟡 Baja | El disco actual pierde su marca al conectar un USB | Sí |
| U-08 | 🟡 Baja | Clic derecho incompleto respecto al plan | No |
| U-09 | 🟡 Baja | La terminal no deja rastro cuando falla | No |

## Instrucciones para la IA

> Lee este documento completo. Haz los pasos en orden, con un commit por paso.
>
> 1. Tras cada paso ejecuta `dotnet build NexusExplorer.slnx` y `dotnet test NexusExplorer.slnx`. No sigas si algo falla.
> 2. **No vuelvas a mostrar el botón de dos paneles** hasta cumplir todo el U-02 y tener el visto bueno del propietario.
> 3. No cambies la lógica de copiar, mover, borrar ni deshacer.
> 4. Marca una casilla solo si comprobaste su aceptación. Si no pudiste verlo en pantalla, escribe "sin verificar".
> 5. **No abras Nexus con la salida redirigida para probar la terminal.** Pide al propietario que lo abra con doble clic.

## Paso 1. Aplicar el parche

- [ ] Hecho

```powershell
cd C:\Users\Said\Documents\Project\NexusExplorer
git apply --ignore-whitespace --check arreglos_ui.patch
git apply --ignore-whitespace arreglos_ui.patch
Remove-Item arreglos_ui.patch
```

El parche encaja con el commit `2a1b77a`. La parte de la terminal en `Platform` compila; lo demás **no se ha compilado**.

## Paso 2. Comprobar la terminal (U-01, propietario)

- [ ] Verificado

**Causa probable.** El 27/12 Nexus se abrió a las 17:08:52, cuatro segundos después del último commit de la IA. Todo indica que lo inició ella. Un programa iniciado así tiene su salida conectada a quien lo abrió, y PowerShell la hereda: escribe allí en vez de en la terminal de Nexus. El resultado es una terminal vacía que no responde.

`ConPtyProcess.StartProcess` no lo evitaba. El parche añade `STARTF_USESTDHANDLES` con identificadores no válidos, la misma solución que usan otras terminales con este fallo.

**Cómo comprobarlo**
1. En la bandeja, clic derecho en Nexus → **Salir**. Cerrar la ventana no basta, porque sigue abierto y se reutiliza.
2. Compilar.
3. Abrir con doble clic `src\NexusExplorer.App\bin\Debug\net10.0\NexusExplorer.App.exe`.
4. Abrir la terminal, escribir `dir` y pulsar Enter.
5. Repetir iniciando Nexus con `dotnet run --project src/NexusExplorer.App`.

**Si sigue sin funcionar**, haz primero el U-09 y anota cuál de estos casos ocurre:

| Qué se ve | Dónde buscar |
|---|---|
| Mensaje de error rojo | El texto indica la causa: `CreateProcessW`, `CreatePseudoConsole` o carpeta |
| Panel vacío, sin cursor | Tamaño del panel y foco: `ArrangeOverride`, `AttachControl` |
| Aparece el prompt, pero no se puede escribir | Foco: `FocusTerminal`, `OnKeyDown`, `IsSessionActive` |
| `[Process exited with code …]` | PowerShell se cierra al iniciar. Probar sin perfil: `-NoProfile` |

## Paso 3. Dos paneles (U-02)

- [ ] Botón oculto (lo hace el parche)
- [ ] Rehecho y verificado

La fase 6 estaba reservada para cuando el propietario la pidiera. El resto de la app sigue pensando que hay un solo panel, y mezcla ambos:

1. **Hacer clic en un archivo del panel derecho no activa ese panel.** `ListBoxItem` marca el clic como gestionado, así que `SecondaryPane_PointerPressed` no se ejecuta. Si pulsas Supr, se ofrece borrar **lo seleccionado en el panel izquierdo**.
2. Con el panel derecho activo y nada seleccionado en él, `GetDeletableSelectedPaths` usa `SelectedItem`, que pertenece al izquierdo.
3. `Items` apunta al panel activo, pero `CurrentPath` siempre es el del izquierdo. **Pegar** y **Nueva carpeta** actúan en la carpeta izquierda.
4. Con el derecho activo, `LoadDirectory` escribe los archivos de la carpeta izquierda en la lista derecha. Además, la vista izquierda pasa a mostrar los del derecho.
5. Al refrescar el panel derecho, `LoadPaneDirectoryAsync` vacía la lista con elementos seleccionados. El registro `crash.log` recoge un cierre inesperado por ese mismo patrón en la búsqueda (16:42).
6. `CopyBetweenPanesAsync` y `MoveBetweenPanesAsync` omiten los conflictos sin avisar y no muestran progreso. Ningún botón los usa.
7. Las pruebas de `DualPaneTests` llaman a esos métodos directamente, así que no detectan nada de lo anterior.

**Cómo rehacerlo**
- `FilePaneViewModel` es el dueño de ruta, elementos, selección, orden, carga y vigilancia. `MainWindowViewModel` deja de tener copias propias.
- Cada vista se enlaza **a su panel**, nunca a "el activo". Ambos lados usan la misma `FileView`, con sus menús y arrastre.
- Activar el panel al recibir el foco y al pulsar, con `handledEventsToo: true`.
- Cada comando recibe el panel como parámetro y guarda rutas y destino **antes** del primer `await`.
- Copiar y mover pasan por `IFileOperationManager`, con conflictos, progreso y deshacer.

**Pruebas obligatorias, desde los comandos reales**
- [ ] Seleccionar A a la izquierda y B a la derecha, y pulsar Supr: se ofrece borrar solo B
- [ ] Panel derecho activo sin selección: Supr no hace nada
- [ ] Pegar y Nueva carpeta actúan en el panel activo
- [ ] Un cambio externo a la izquierda no altera la lista derecha
- [ ] Refrescar con varios elementos seleccionados no cierra la app

## Paso 4. Selección grande (U-03)

- [ ] Verificado

Cada archivo que entra en `SelectedItems` volvía a recorrer toda la selección varias veces. En una prueba aislada, 5.000 elementos tardaron 1,7 segundos, y el tiempo crece con el cuadrado de la cantidad. El parche lo calcula una vez al final.

**Aceptación:** Ctrl+A en una carpeta de 10.000 archivos responde sin congelarse, y los botones y la barra de estado se actualizan.

## Paso 5. Idioma y formatos

### U-04. Formatos de Windows
- [ ] Verificado

`ApplyStartupLanguage` cambiaba también `CurrentCulture`: con la interfaz en inglés, las fechas pasaban a mes/día/año aunque Windows esté configurado para Colombia. El parche cambia solo el idioma. El automático usa ahora el idioma de pantalla del usuario, no el de instalación de Windows.

**Aceptación:** cambiar entre español e inglés no altera el formato de fechas ni decimales.

### U-05. Terminar la traducción
- [ ] Hecho

Los archivos `.resx` están bien: 173 claves en cada uno. El problema es que muchos textos no los usan:

| Archivo | Qué falta |
|---|---|
| `MainWindow.axaml` | Diálogos de borrar, conflicto, cierre, crear y grupos; menú de pestañas; ayudas de los botones |
| `SettingsWindow.axaml` | Inicio con Windows, explorador predeterminado y atajos |
| `PropertiesWindow.axaml` y `PropertiesViewModel.cs` | Todo |
| `TerminalView.axaml` y `TerminalViewModel.cs` | Todo |
| `ProjectExplorerView.axaml` | Todo |
| `MainWindowViewModel*.cs` | Unos 50 mensajes de estado, error y confirmación |
| `DefaultGlobalHotkeyDescription`, `DriveSpaceInfoConverter` | Texto fijo en inglés |

- Usa frases completas con singular y plural separados.
- Los mensajes de **borrar** y de **conflicto** van primero: el usuario decide según lo que dicen.
- Añade una prueba que recorra los `.axaml` y falle si `Text`, `Content`, `Header`, `ToolTip.Tip`, `Watermark` o `AutomationProperties.Name` tienen texto fijo, con una lista corta de excepciones como "Nexus Explorer".

## Paso 6. Detalles

### U-06. Hojas en blanco
- [ ] Hecho

En la captura, `AUDITORIA_COPYFY.md` aparece como una hoja en blanco. `HasAssociatedProgram` solo comprueba que exista un programa, y no cuál.

- Lee la ruta completa y trata `OpenWith.exe` como "sin programa".
- Si el icono obtenido es igual al genérico de Windows, conserva el de Nexus. Para compararlos, usa el índice `iIcon` de una extensión inventada, por ejemplo `.nexusxyz`.
- Verifica también archivos `.json`, `.txt`, `.yml` y sin extensión.

### U-07. Marca del disco actual
- [ ] Verificado: con `C:\` abierto, conectar un USB no quita la marca

### U-08. Clic derecho
- [ ] Hecho

- El menú está en un solo archivo, pero **cada fila sigue creando su copia**. Asócialo a la lista, como pedía el plan. Conserva la selección múltiple al hacer clic derecho sobre ella.
- **Abrir con…** debe estar a la vista para archivos, y **Extraer aquí** para comprimidos. Hoy están dentro de "Más opciones".

### U-09. Registros de la terminal
- [ ] Hecho

El registro no contiene ninguna línea sobre sesiones de terminal, ni buenas ni malas. Registra: ruta del programa, carpeta, tamaño, identificador del proceso, primera salida recibida, cierre con su código y cualquier excepción. **No registres lo que se escribe ni lo que se imprime**, porque puede contener contraseñas.

### Otros
- [ ] `Metrics.axaml` solo se usa en parte de las vistas. Aplicarlo al resto, como pedía el punto 1.5

## Paso 7. Subir

- [ ] `dotnet test` sin fallos. Total: ____
- [ ] `git push -u origin feature/ui`. **La rama no está en GitHub**: los 24 commits de la interfaz solo existen en este PC
- [ ] Actions en verde

## Qué quedó bien

- Los colores de iconos y textos cumplen el contraste pedido, con pruebas que lo vigilan.
- La barra lateral marca la carpeta actual y es más compacta.
- Tema automático, acentos y migración de los temas antiguos.
- La bandeja ya no depende de los textos en inglés.
- La vista rápida cancela la carga anterior y respeta la búsqueda por teclado.
- El espacio en disco se lee en segundo plano y con límite de tiempo.

## Capturas que faltan (propietario)

La captura recibida muestra **una versión anterior**: aún tiene la columna Color, el botón Actions y Files / Project, y no tiene la barra de acciones. Sal de Nexus desde la bandeja, abre la versión nueva y captura:

- [ ] Detalles e iconos, en claro y oscuro
- [ ] El clic derecho sobre un archivo y sobre una carpeta
- [ ] Settings
- [ ] La terminal abierta
