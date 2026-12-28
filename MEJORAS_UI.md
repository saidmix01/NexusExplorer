# MEJORAS DE INTERFAZ DE NEXUS EXPLORER

Plan para que una IA mejore la apariencia y el uso diario de Nexus.

- **Base:** rama `fix/auditoria`, commit `e1e7679` (27/12/2026)
- **Rutas:** relativas a `src/NexusExplorer.App/`, salvo que se indique otra cosa
- **Los números de línea son orientativos.** Busca por nombre.

| Fase | Qué cambia | Tamaño |
|---|---|---|
| 0 | Preparación y animación de la ventana | Pequeño |
| 1 | Iconos, colores, medidas y barra lateral | Mediano |
| 2 | Botones visibles, menú corto y limpieza | Mediano |
| 3 | Temas claro, oscuro y automático | Mediano |
| 4 | Español e inglés | Grande |
| 5 | Vista rápida y espacio en disco | Mediano |
| 6 | Dos carpetas lado a lado | Grande, **solo si el propietario lo pide** |

## Decisiones ya tomadas

El propietario puede cambiarlas antes de empezar. La IA no.

1. Quedan **un tema claro y uno oscuro**, con color de acento. Quien usaba un tema retirado conserva un acento parecido.
2. Idiomas: **español e inglés**. Por defecto, el de Windows.
3. No se elimina ninguna función: las poco usadas pasan a "Más opciones".
4. La columna Color y la sección Colores se ocultan por defecto y se pueden recuperar.

## Instrucciones para la IA

> Lee este documento completo. Haz **una fase por vez**, con un commit por punto, y detente al terminar cada fase para que el propietario la vea.
>
> 1. Tras cada punto ejecuta `dotnet build NexusExplorer.slnx` y `dotnet test NexusExplorer.slnx`. No sigas si algo falla.
> 2. **No cambies la lógica de copiar, mover, borrar ni deshacer.** Los botones y menús nuevos usan los comandos que ya existen.
> 3. No desactives avisos ni pruebas. Solo puedes actualizar una prueba cuando este documento lo indique.
> 4. Usa siempre recursos `Nexus*`. No escribas colores `#...` en vistas ni controles.
> 5. No añadas paquetes NuGet sin preguntar.
> 6. No animes tamaños: solo opacidad, transformaciones y color, con 200 ms como máximo. Todo va en `Themes/MotionStyles.axaml`.
> 7. No rompas la virtualización: nada de trabajo pesado, lectura de disco ni búsqueda de servicios por fila en el hilo de interfaz.
> 8. Marca una casilla solo si comprobaste su aceptación. Si no pudiste verlo en pantalla, escribe "sin verificar".
> 9. Al terminar una fase, resume los cambios, el resultado de las pruebas y qué debe mirar el propietario.

---

## Fase 0. Preparación

- [x] `git status` limpio y todo subido
- [x] Aplicar `ventana.patch` si todavía está en la raíz, y borrarlo después:

```powershell
git apply --ignore-whitespace --check ventana.patch
git apply --ignore-whitespace ventana.patch
Remove-Item ventana.patch
```

- [x] Crear la rama `feature/ui` a partir de `fix/auditoria`
- [x] Pedir al propietario capturas de "antes": vista de iconos, vista de detalles, clic derecho y Settings, en claro y oscuro

---

## Fase 1. Lo que más se nota

### 1.1 Carpetas con color
- [ ] Hecho (código listo, sin verificar en pantalla)

`Controls/FileIconControl.cs` ya sabe dibujar carpetas azules, pero todas las vistas usan `FlatStyle="True"`, que las pinta de gris `#475569`.

- Mantén el estilo plano y cambia el gris por un recurso nuevo, `NexusFolderIcon`. Si la carpeta tiene color propio, ese color manda.
- En Detalles y Lista, sube `IconSize` de 16 a 20 y ajusta `IconColumnWidth` y la columna de 32 de la cabecera.
- Retira el dibujo con degradado (`GetFolderDrawing`, `CreateFolderDrawing` y las versiones de color) solo si ya nadie lo usa.

**Aceptación:** las carpetas se distinguen de los archivos de un vistazo en los dos temas.

### 1.2 Iconos legibles en claro y oscuro
- [ ] Hecho (código listo, sin verificar en pantalla)

`GetIconForeground` usa colores fijos pensados para fondo claro, y crea un pincel por cada icono. Por eso `README.md` casi desaparece en oscuro.

Crea estos recursos en todos los temas. Los colores están calculados sobre la tarjeta de archivos, también con la fila seleccionada:

| Recurso | Claro | Oscuro | Símbolos |
|---|---|---|---|
| `NexusFolderIcon` | `#2F7FC4` | `#5AABEA` | Carpeta |
| `NexusIconImage` | `#2E7D32` | `#66BB6A` | Image |
| `NexusIconVideo` | `#7B1FA2` | `#CE93D8` | Video |
| `NexusIconAudio` | `#C2185B` | `#F48FB1` | MusicNote2 |
| `NexusIconPdf` | `#C62828` | `#EF8A8A` | DocumentPdf |
| `NexusIconCode` | `#1565C0` | `#64B5F6` | Code |
| `NexusIconData` | `#B45309` | `#FFB74D` | BracesVariable |
| `NexusIconArchive` | `#6D4C41` | `#BCAAA4` | FolderZip |
| `NexusIconSheet` | `#2E7D32` | `#81C784` | Table |
| `NexusIconDatabase` | `#00747F` | `#4DD0E1` | Database |
| `NexusIconText` | `#546E7A` | `#B0BEC5` | DocumentText, HardDrive, AppGeneric, WindowConsole |
| `NexusIconBook` | `#4527A0` | `#B39DDB` | BookOpen |
| `NexusIconCertificate` | `#A35F00` | `#FFCA28` | Certificate |
| `NexusIconLink` | `#4A5AB5` | `#9FA8DA` | Link |
| `NexusIconDefault` | `#5F6368` | `#B0B5BB` | El resto |

- Obtén el pincel del recurso con un enlace dinámico, para que cambie al cambiar de tema con la carpeta abierta.
- Los controles se reciclan al desplazarse: comprueba que un archivo no herede el color del anterior.

**Aceptación:** `README.md` se ve bien en oscuro, también seleccionado. Cambiar de tema actualiza los iconos sin recargar la carpeta.

### 1.3 Iconos reales de los programas
- [ ] Hecho (código listo, sin verificar en pantalla)

`Services/Thumbnails/WindowsShellIconExtractor.cs` ya tiene `ExtractIconForExtensionAsync(extensión, tamaño)`.

- Para archivos con un programa asociado, usa el icono de Windows. Las imágenes conservan su miniatura; `.exe`, `.lnk` y similares siguen usando el suyo.
- Si la extensión no tiene programa asociado, conserva el icono de Nexus. Windows devolvería una hoja en blanco.
- Guarda en memoria **un resultado por extensión y tamaño**, incluido "no tiene". Reutiliza la petición si varios archivos piden la misma extensión a la vez.
- Muestra primero el icono de Nexus y sustitúyelo cuando llegue el de Windows.
- Ten en cuenta la escala de pantalla (125 %, 150 %, 200 %) para que no se vea borroso.
- El bitmap guardado se comparte: no lo liberes al reciclar un control.

**Aceptación:** los `.docx` muestran el icono de Word si está instalado. Una carpeta con 5.000 archivos `.txt` hace **una** consulta a Windows.

### 1.4 Texto legible
- [x] Hecho (verificado con `ThemeContrastTests` >= 4,5 / 3,0)

| Recurso | Claro | Oscuro |
|---|---|---|
| `NexusTextSecondary` | `#475569` | `#B4C0D0` |
| `NexusTextTertiary` | `#566479` | `#A3B1C4` |

- Aplica los mismos valores a los recursos que copian esos grises: textos secundarios de archivos, cabecera de detalles, títulos de la barra lateral y etiquetas de la vista previa.
- Añade una prueba que lea los temas y exija un contraste de **4,5** para textos y **3** para iconos sobre su fondo. Mezcla antes los colores con transparencia.
- La barra de estado está sobre el fondo de la ventana, no sobre una tarjeta: compruébala aparte. Si no llega a 4,5, usa ahí el color secundario.

**Aceptación:** fecha, tamaño y barra de estado se leen sin esfuerzo.

### 1.5 Medidas comunes
- [ ] Hecho (código listo en `Metrics.axaml` + `FileDetailsView`, sin verificar en pantalla)

Hay 18 tamaños de letra y 15 formas de redondear esquinas. Crea `Themes/Metrics.axaml`, cárgalo en `App.axaml` y usa solo esto:

| Letra | Valor | Uso |
|---|---|---|
| `NexusFontCaption` | 11 | Etiquetas y datos menores |
| `NexusFontSmall` | 12 | Columnas, pestañas y botones |
| `NexusFontBody` | 13 | Nombres y texto normal |
| `NexusFontTitle` | 16 | Títulos de sección y de diálogos |
| `NexusFontHeading` | 24 | Título de ventana |

| Esquina | Valor | Uso |
|---|---|---|
| `NexusRadiusSmall` | 6 | Botones, campos y filas |
| `NexusRadiusMedium` | 10 | Menús, diálogos y miniaturas |
| `NexusRadiusLarge` | 16 | Tarjetas principales |

- Excepciones: esquinas a 0 con la ventana maximizada, pestañas (solo arriba), barras de progreso y botones unidos en grupo.
- Los tamaños de `SymbolIcon` son iconos, no letra: usa 12, 16 y 20, más los tamaños grandes de vistas vacías.
- Haz primero una vista y comprueba el resultado antes de cambiar el resto.

### 1.6 Barra lateral
- [ ] Hecho (código listo, sin verificar en pantalla)

- **Marca la carpeta actual:** fondo `NexusSelection` y una barra de 3 px con `NexusAccent` a la izquierda. Compara la ruta normalizada y sin distinguir mayúsculas. Incluye This PC, papelera, red y colores.
- Si la misma ruta aparece en dos grupos, marca solo la primera.
- Baja el alto de fila de unos 38 px a unos 30.
- `NavigationItem` no avisa de sus cambios: usa un valor calculado en la vista o un modelo de vista. No reconstruyas los grupos en cada navegación.
- El elemento debe poder usarse con Tab y Enter; hoy solo responde al ratón.
- Corrige el alto en la zona de soltar archivos: debe seguir funcionando.

**Aceptación:** al cambiar de carpeta o pestaña, la marca se mueve y no parpadea.

### Revisión de la fase 1
- [ ] Capturas de "después", con las mismas carpetas
- [ ] Una carpeta con 10.000 archivos abre y se desplaza igual de rápido que antes

---

## Fase 2. Uso diario

### 2.1 Barra de acciones
- [ ] Hecho

Hoy las acciones comunes solo están en el clic derecho o en un icono poco claro. Añade una barra fija de unos 40 px arriba de la lista, dentro de su tarjeta.

| Izquierda | Comando |
|---|---|
| **Nuevo ▾** | Los elementos de `NewMenuItems` |
| Cortar, Copiar, Pegar | `CutSelectedCommand`, `CopySelectedCommand`, `PasteCommand` |
| Renombrar, Eliminar | `StartRenameCommand`, `DeleteSelectedCommand` |
| **Derecha** | |
| Ordenar ▾ | `SetSortModeCommand`, `SetSortDirectionCommand` y agrupar |
| Ver ▾ | Vistas, vista previa, archivos ocultos e información |

- La barra **no aparece ni desaparece** al seleccionar: los botones se desactivan. Así la lista no salta.
- Renombrar solo con un elemento seleccionado. Pegar solo si hay algo en el portapapeles.
- En la papelera muestra Restaurar y Vaciar. En This PC desactiva las acciones sobre archivos.
- Icono y texto en Nuevo; solo icono con ayuda y atajo en los demás. Si falta ancho, oculta primero los de la derecha en un botón "…".
- Al terminar, retira el icono "Actions", que queda duplicado. Los modos de terminal siguen en su botón.

**Aceptación:** se puede crear, copiar, pegar, renombrar y borrar sin usar el clic derecho ni el teclado.

### 2.2 Clic derecho corto
- [ ] Hecho

El mismo menú está copiado en `FileIconView`, `FileListView` y `FileDetailsView`, y cada fila crea el suyo.

**Primero, unifícalo:** un único menú en su propio archivo, asociado a la lista y no a cada fila. El clic derecho sobre un elemento sin seleccionar lo selecciona; sobre uno ya seleccionado conserva la selección múltiple; sobre un hueco abre el menú de la carpeta.

**Después, ordénalo así:**

1. Abrir · Abrir con… (archivos) · Abrir en pestaña nueva (carpetas)
2. Cortar · Copiar · Copiar ruta · Pegar dentro (carpetas)
3. Renombrar · Eliminar
4. Comprimir, o Extraer aquí si es un comprimido
5. **Más opciones ▸**: Duplicar, Mover a, Copiar a, Terminal, Editor, Proyecto, Color, Fijar, Grupo, WinRAR y Mostrar en el Explorador
6. Propiedades

- WinRAR solo aparece si está instalado.
- La papelera muestra solo Restaurar, Eliminar permanentemente y Propiedades.
- Muestra los atajos de teclado a la derecha.

**Aceptación:** el menú es igual en las tres vistas, tiene 10 opciones o menos a la vista y conserva todas las funciones anteriores.

### 2.3 Quitar ruido
- [ ] Columna **Color**: oculta por defecto. Clic derecho en la cabecera permite mostrarla. Guarda la elección y conserva Ordenar por color
- [ ] Selector **Files / Project**: visible solo si la carpeta es un proyecto o si ya se está en ese modo. La detección va en segundo plano y se cancela al navegar; nunca retrasa la apertura
- [ ] Sección **Colores**: plegada la primera vez. Respeta lo guardado por quien ya la usa
- [ ] Barra de estado: "3 seleccionados · 12 MB" cuando haya selección

### 2.4 Texto incorrecto en Settings
- [ ] Hecho

`SettingsWindow.axaml` dice que el atajo por defecto es `Ctrl + Alt + E`, pero el código usa `Ctrl+Shift+Space` (`DefaultGlobalHotkey`). Muestra el valor del código en vez de escribirlo a mano.

---

## Fase 3. Temas

### 3.1 Claro, Oscuro y Automático
- [ ] Hecho

- En Settings: **Usar el de Windows · Claro · Oscuro**.
- `RefinedMinimalismTheme` pasa a ser el claro y `ContextualDarkTheme` el oscuro.
- `ThemeMode.System` ya existe y `ThemeService` lo resuelve, pero `NormalizeTheme` en `MainWindowViewModel.SearchAndSort.cs` lo convierte en claro. Corrígelo.
- Guarda la elección del usuario (`System`), no el tema resultante.
- Escucha `PlatformSettings.ColorValuesChanged` y cambia en vivo solo en modo automático. Vuelve al hilo de interfaz antes de aplicar.
- Aplica el tema antes de mostrar la ventana, para que no haya un destello blanco al abrir en oscuro.
- `ToggleTheme` alterna solo entre claro y oscuro.
- Instalaciones nuevas: `System`. Quien ya tiene un tema guardado lo conserva. Puedes actualizar las pruebas de `ThemeTests.cs` que fijan el valor por defecto.

### 3.2 Color de acento
- [ ] Hecho

| Nombre | Claro | Oscuro |
|---|---|---|
| Azul | `#2563EB` | `#60A5FA` |
| Índigo | `#4F46E5` | `#818CF8` |
| Turquesa | `#0F766E` | `#2DD4BF` |
| Verde | `#15803D` | `#4ADE80` |
| Ámbar | `#B45309` | `#FBBF24` |
| Rosa | `#BE185D` | `#F472B6` |

- Localiza en los temas todos los recursos derivados del acento: unos 17 en el claro y 18 en el oscuro. Calcúlalos a partir del elegido, conservando su transparencia.
- El texto sobre un botón de acento debe llegar a 4,5: blanco u oscuro según el color.
- Muestra los colores como círculos, con nombre para lectores de pantalla.

### 3.3 Retirar dos temas
- [ ] Hecho

- `ModernPastel` guardado → Claro con acento Ámbar. `AdvancedHierarchy` guardado → Claro con acento Turquesa.
- **No borres ni renumeres los valores del enum `ThemeMode`**: hay configuraciones guardadas con ellos.
- Convierte una sola vez al cargar y añade una prueba por cada caso.
- Después elimina los dos archivos de tema.

**Aceptación de la fase:** cambiar Windows entre claro y oscuro cambia Nexus sin reiniciar. Reiniciar conserva tema y acento.

---

## Fase 4. Español e inglés

Hay unos 200 textos en las vistas y más de 60 mensajes de estado en el código, además de los errores de los servicios.

### 4.1 Antes de traducir: código que depende del texto en inglés
- [ ] Hecho

Traducir sin corregir esto **rompe funciones**:

- `App.axaml.cs`: el menú de la bandeja compara `item.Header == "Show Nexus Explorer"`, `"Settings"` y `"Exit"`. Traducido, dejaría de funcionar **y no se podría salir desde ese menú**. Identifica cada opción por un valor fijo.
- `NavigationNameToIconConverter` y `NavigationNameToColorConverter`: eligen icono y color según el nombre visible ("Home", "Downloads"). Añade un identificador a `NavigationItem` y usa ese.
- `SidebarSectionConverter` y los grupos del sistema: conserva `SidebarGroupIds` como identidad y traduce solo el nombre.
- Busca otras comparaciones con textos visibles, incluidos los grupos de `FileGroupingHelper`.

### 4.2 Textos
- [ ] Hecho

- Crea `Resources/Strings.resx` (inglés) y `Resources/Strings.es.resx`. La clase `Resources/Strings.cs` actual no se usa: sustitúyela.
- Frases completas con parámetros (`"{0} de {1} disponibles"`). No unas trozos.
- Singular y plural por separado: "1 elemento" y "3 elementos".
- Los servicios fuera de App no conocen el idioma: devuelven un código o tipo de error y App lo traduce. Los registros siguen en inglés.
- Traduce también ayudas, nombres para lectores de pantalla, diálogos, bandeja y ventana de Propiedades.
- No traduzcas nombres de archivos, rutas ni salida de la terminal.

### 4.3 Idioma y formatos
- [ ] Hecho

- Settings: **Usar el de Windows · Español · English**. Un cambio pide reiniciar Nexus.
- Lee la preferencia y fija el idioma **antes** de crear la primera ventana.
- Fechas y números con el formato de Windows. Ahora la fecha está fija como `yyyy-MM-dd HH:mm`.
- Guardar y leer configuración siempre con `InvariantCulture`: el español usa coma decimal y podría corromper valores.
- El español ocupa más: revisa botones y diálogos a 800 px de ancho.

### 4.4 Pruebas
- [ ] Los dos archivos tienen las mismas claves y los mismos parámetros `{0}`
- [ ] Guardar y cargar la sesión funciona con la cultura `es-CO`
- [ ] El menú de la bandeja funciona en ambos idiomas

**Aceptación:** recorrer toda la app en español sin encontrar textos en inglés, salvo nombres propios.

---

## Fase 5. Funciones nuevas

### 5.1 Vista rápida con la barra espaciadora
- [ ] Hecho

- Con un archivo seleccionado, Espacio abre una vista grande sobre la ventana. Espacio o Escape la cierran. Las flechas pasan al archivo siguiente.
- Reutiliza `IPreviewService` y `PreviewBitmapLoader`. Permite un ancho de decodificación mayor que 800 para esta vista.
- Cancela la carga anterior al cambiar de archivo.
- **No la abras** si se está escribiendo, renombrando, en la terminal o con un diálogo abierto. Si el usuario está buscando por teclado un nombre con espacios, el espacio pertenece a la búsqueda.
- `Ctrl+Espacio` conserva su función de selección.
- Formatos sin vista: icono grande, nombre, tamaño y botón Abrir.

### 5.2 Espacio en disco en la barra lateral
- [ ] Hecho

- Bajo cada disco, una barra de 3 px y una ayuda con "120 GB disponibles de 500 GB".
- Lee el espacio en segundo plano y con límite de tiempo: una unidad de red desconectada no puede congelar la app.
- Actualiza al conectar o quitar un disco y al terminar una operación, no en cada navegación.
- Color de aviso por debajo del 10 % libre. Reutiliza `DriveUsageBrushConverter` si sirve.

---

## Fase 6. Dos carpetas lado a lado

**No la empieces sin que el propietario lo pida.** `MainWindowViewModel` tiene unas 5.000 líneas y una sola lista de archivos. Ponerle una segunda lista encima duplicaría estados y podría hacer que una acción se ejecute en la carpeta equivocada.

Orden obligatorio:

1. Extraer `FilePaneViewModel`: ruta, elementos, selección, orden, carga, búsqueda y vigilancia de cambios.
2. Usarlo con **un solo panel**, sin cambios visibles y con todas las pruebas en verde. Commit aparte.
3. Añadir el segundo panel. Un borde de acento señala el activo, y F6 cambia entre ellos.
4. Cada acción recibe su panel de forma explícita y fija origen y destino **al empezar**, no al terminar.
5. Pruebas: copiar, mover, borrar y deshacer desde cada panel; ambos en la misma carpeta; cerrar uno durante una copia.

---

## Revisión final (propietario)

- [ ] Claro y oscuro, con dos acentos distintos
- [ ] Pantalla al 100 % y al 150 %
- [ ] Ventana al tamaño mínimo y maximizada
- [ ] Usar la app solo con teclado: se ve siempre dónde está el foco
- [ ] Carpeta de 10.000 archivos: abre y se desplaza con fluidez
- [ ] Efectos de animación desactivados en Windows: Nexus los respeta
- [ ] Español completo
- [ ] Las pruebas de archivos del paso 5 de `TERMINAR.md` siguen pasando
- [ ] Capturas nuevas para `packaging/StoreListing`
