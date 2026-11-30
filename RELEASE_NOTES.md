# Notas de la versión

## Beta 4: 0.14.0-es.1

Versión del launcher: **0.14.0-es.1**. Para la corrección de zonas sin luz hay que **preparar una caché nueva**. Ponla junto a la anterior para que reutilice lo ya preparado.

### Novedades
- **Cinemáticas de Guardianes y créditos (H5-026):** la campaña usa cinco videos Bink que Forge no trae o trae distintos: la apertura (`cin_010`), la escena de las Pruebas (`cin_180`), el final (`cin_190`), el final Legendario (`cin_195`) y los créditos de la campaña. El launcher solo servía la apertura. Ahora sirve los cinco desde la caché, con verificación SHA-256 dentro de Forge. Los finales se verifican después de preparar la apertura, así que el inicio no se alarga.
- **Zonas sin luz (H5-019):** 30 mapas de luz del volcado (`structure_lightmap` de la capa x1) tienen todos sus datos vacíos, también en la versión de Xbox. Sus 240 texturas se escribían sin píxeles y Forge las mostraba en negro, por ejemplo en las rocas de Génesis y en zonas nevadas de Guardianes. Ahora la preparación anula esas referencias.
- **Teclas:** un toque corto de Shift (correr) o Bloq Mayús (propulsor) llega a Forge sostenido al menos 250 ms, para que no se pierda en una pausa de dibujo. El arreglo de teclas sigue activo aunque el inicio falle después de abrir Forge; antes, en ese caso, Alt dejaba de funcionar. Bloq Mayús queda en keys.log.
- **Salir de una misión (H5-014):** Forge se cierra y el launcher pide pulsar Jugar para elegir otra misión.
- **Diseño nuevo del launcher**, con ventana que se ajusta al tamaño y al DPI de la pantalla.

### Problemas conocidos
- **Manchas tipo vitrificado en Meridian:** suelos y paredes con manchas negras, blancas y azules. Siguen con la caché nueva; la causa no está confirmada.
- **Puertas negras en Equipo Azul:** sin causa encontrada. Sus texturas y su material vienen completos.
- **No uses «Volver al último punto de control».** No funciona (también falla en el original).
- El primer Jugar con una caché nueva verifica unos 65 GB; en un disco duro tarda 10 a 15 minutos.

### Pruebas
- Nativas: 8 de 8.
- C#: suite completa (396), sin pruebas omitidas.
- En juego (30/11/2026): caché nueva preparada y jugada; el helper de videos aceptó los cinco videos. Las manchas de Meridian siguen.

## Beta 3: 0.13.0-es.1

Versión del launcher: **0.13.0-es.1**. La caché ya preparada sigue sirviendo: no hay que prepararla de nuevo.

### Novedades
- **Launcher nuevo en español:** una sola ventana, con Opciones agrupadas por secciones y un asistente para preparar una caché nueva. Se puede cambiar a inglés en Opciones.
- **Apertura rápida:** no revisa el volcado al abrir si la caché ya está preparada.
- **Caras sin manchas negras en las cinemáticas (H5-019).** Verificado en la misión 3.
- **Precompilar gráficos** (desactivado por defecto): la primera partida en cada misión aprende y las siguientes crean los gráficos por adelantado. El 26/11, en Osiris, el 100 % de los tirones de más de 50 ms vino de gráficos creados por primera vez. Botón para borrar lo aprendido (con Forge cerrado).
- **Arreglo de teclas** (activado por defecto): Alt izquierdo agacha (Forge no recibe Alt) y Shift se vuelve a presionar si empiezas a moverte con él mantenido. keys.log solo anota Shift, Alt y W/A/S/D.
- **Arreglo al salir al menú** (en prueba, desactivado): suelta la retención de menús con la señal nativa de vuelta al menú principal.
- **Diagnóstico:**
  - play.log anota las opciones usadas y un resumen de la creación de gráficos.
  - `diag\pso.csv` guarda cada creación.
  - `diag\ui-retention.log` guarda el estado de la retención de menús.

### Problemas conocidos
- **Al abandonar una misión Forge puede cerrarse** (H5-014): el arreglo está en prueba. Para jugar otra misión, usa Jugar de nuevo.
- **Superficies o texturas negras en algunos lugares:** en estudio.
- **Revisión cada 5 minutos:** la que el launcher hace dentro de Forge puede causar un tirón corto. Se puede desactivar en Opciones.

### Pruebas
- Nativas: 8 de 8.
- C#: suite completa, sin pruebas omitidas.

## Beta 2, en preparación

Versión del launcher: **0.12.0-es.1** (las compilaciones locales agregan `+local.<sello>`). Sin cambios en el código
nativo ni en la preparación de la caché: una caché ya preparada sigue sirviendo.

### Novedades

- **Aviso de idioma antes de Play.** Antes de preparar o abrir Forge, el launcher compara el primer idioma preferido de
  Windows con el idioma de voces de la caché. Una caché English (US) acepta cualquier inglés (`en-*`; Forge no trae
  otro inglés). Una caché Spanish (Mexico) acepta el español de México y de América (`es-MX`, `es-419`, `es-CL`,
  `es-AR`…), pero no el de España (`es-ES`), porque Forge trae voces Spanish (Spain) aparte. Probado en un PC real:
  con `es-CL` primero, Forge registró las voces Spanish (Mexico) (resultado Wwise 1). Si no coinciden, muestra qué
  idioma debe ir primero, un botón **Open language settings** y la opción **Continue anyway**. Antes el error solo
  aparecía tarde, como `CAMPAIGN_AUDIO_LANGUAGE` (Wwise 22), con Forge ya abierto.
- **Respaldo automático de partidas antes de cada Play.** Casilla "Back up campaign saves before Play", activada por
  defecto y guardada en `settings.json`. Copia LocalState, Settings, RoamingState y SystemAppData\wgs de Forge (las
  mismas carpetas que `Respaldar-Partidas.ps1`) a `%LOCALAPPDATA%\h5sololauncher\backups\<fecha-hora>` con
  `MANIFEST.sha256`, y conserva las 5 últimas. Los archivos que Windows guarda cifrados (datos de Forge en otra
  unidad) se copian descifrados, como hace robocopy en el script. Si un archivo no se puede leer, se anota en
  `backup.json` y el respaldo queda marcado como incompleto. Si Forge ya está abierto se omite. Si falla, Play
  continúa y queda una advertencia bajo la casilla.
- **Versión visible.** `0.12.0-es.1` aparece en el título de la ventana, en **Copy details** y en `play.log`.
- `play.log` registra un evento `Preflight` con la versión, el resultado de la comparación de idioma (y si se eligió
  "Continue anyway") y el resultado del respaldo.

### Pruebas

- Pruebas nuevas para la comparación de idiomas, el respaldo (copia, manifiesto, rotación, fallos), el flujo de Play
  con aviso y la versión.
- Las pruebas con worker real `RealWorkerPersistsFailedPreparationResultInItsOwnedCache` y `WorkerRecoveryTests`
  ahora informan en el propio fallo el resultado del worker y el tiempo de cada paso. Su fallo intermitente no se
  reprodujo en esta ronda (ver Problemas conocidos).

### Problemas conocidos (además de los de Beta 1)

- Las dos pruebas anteriores fallaron una vez cada una el 22/11/2026 en suites completas. No volvieron a fallar en
  19 ejecuciones con carga ni en las 5 corridas completas de esta versión (335/335). La causa no está confirmada.

## Beta 1 — voces en español (México)

Primera beta de la versión modificada no oficial de [Halo5OnPC](https://github.com/danielmccluskey/halo5onpc)
(Daniel McCluskey). Basada en el commit `957da43` del original (launcher 0.12.0).

No incluye archivos del juego, cachés ni volcados. Necesitas Halo 5: Forge 1.194.6192.2 y tus propios archivos
extraídos de Halo 5: Guardians 1.1.31695.21.

### Novedades

- **Voces en español (México).** 41 recetas de audio nuevas para los bancos en español (745 en total; las 704
  existentes no cambian). El selector de idioma ofrece English (US) y Spanish (Mexico) desde una caché nueva.
  Probado en juego solo en **Osiris** (primera misión). El resto de la campaña en español está probado solo en parte.
  Windows debe tener Spanish (Mexico) como primer idioma para que Forge pida esas voces.
- **Play más rápido con una caché ya preparada.** Los archivos verificados por completo en una sesión anterior
  se reconocen por volumen, ID NTFS, tamaño, fecha y USN (ContentTrust) y no se vuelven a calcular. La ACL de la
  caché ya no se vuelve a propagar si ya está heredada. En una prueba real con la caché en SSD: 37 s hasta Solo (antes 166-178 s).
  El botón "Full file check on next Play" fuerza la revisión completa.
- **Monitoreo opcional dentro de Forge.** Las consultas dentro de Forge se hacen cada 5 minutos en lugar de cada
  pocos segundos. Se pueden desactivar con la casilla "Check campaign status inside Forge every 5 minutes while
  playing".
- **Preparación más rápida** reutilizando, con verificación completa, el trabajo de otra caché preparada del mismo
  volcado (por ejemplo, la inglesa al preparar la española).

### Correcciones

- **Error 0x800700CE (H5-009).** La carpeta bridge de los helpers usa los primeros 16 hex del SHA-256 en lugar del
  hash completo. La ruta queda en ~205 caracteres (antes 253, por encima del límite del cargador de DLL). Si la ruta
  supera 240 caracteres, el launcher se detiene con `FORGE_HELPER_PATH_TOO_LONG`.
- **Forge instalado en otra unidad (H5-003).** Se resuelven las junctions de WindowsApps y LocalState sin enumerar
  la carpeta protegida.
- **Película de apertura con Forge en otra unidad (H5-011).** El video se reconoce por el final de la ruta, con
  cualquier raíz de instalación.
- **Cierre al cambiar la dificultad (H5-013).** Los sonidos de dificultad y calaveras del menú, que no existen en
  Forge, se enlazan al sonido de selección de Forge. Verificado en juego.
- **Menús (H5-020 y H5-021).** Los controles se preparan con Forge aún en el menú principal, las imágenes del menú se
  cargan antes de retenerlo y Solo se abre al final.
- Si el jugador ya salió del menú principal, el arranque termina igualmente en Ready y pide abrir Solo a mano.
- Una selección de idioma vacía ya no borra la caché preparada (H5-008).
- Guardado simultáneo de preferencias (H5-001) y suspensión de Forge durante la lectura (H5-006, H5-007).
- Diagnóstico: el idioma de audio incorrecto se informa como `CAMPAIGN_AUDIO_LANGUAGE`; `play.log` siempre escribe
  JSON válido; las pruebas no escriben en los logs reales.

### Experimental

- Las referencias a recursos que no existen ni en el volcado ni en Forge se vacían (`MissingReferences`). No está
  confirmado que corrija las superficies negras.

### Problemas conocidos

- **Revertir al último punto de control no funciona** (también en el original, H5-002).
- **Texturas negras** en puertas y zonas del mapa, y **manchas negras en la piel** de las caras de algunos
  personajes (H5-019). Causa sin confirmar.
- **Al elegir la misión 3 puede cargarse el punto de control de la misión 2** (H5-017). Sin corregir.
- **Faltan cinemáticas** al iniciar algunas misiones (H5-018). Sin corregir.
- Al abandonar una misión y volver al menú, Forge a veces se cuelga o se cierra. En investigación.
- Solo se admite **Halo 5: Forge 1.194.6192.2**.
- El idioma de voces depende del primer idioma de Windows; debe coincidir con el de la caché.
- Pendiente de validar en español: radio, mezcla, idioma de la cinemática, subtítulos y sincronía labial.
- Dos pruebas automáticas que usan el worker real (`PreparationFlowTests` y `WorkerRecoveryTests`) fallan a veces
  en la suite completa y pasan al ejecutarse solas.
