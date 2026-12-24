# Halo5OnPC — versión modificada no oficial (voces en español de México)

> **Esta es una versión modificada y NO oficial de [Halo5OnPC](https://github.com/danielmccluskey/halo5onpc), creado por Daniel McCluskey.**
> Todo el mérito del proyecto original es suyo. Para la versión oficial, sus versiones publicadas, soporte e
> issues, usa el repositorio original: **https://github.com/danielmccluskey/halo5onpc**
>
> **Sobre el permiso y la licencia:** esta versión se basa en el trabajo de Daniel McCluskey ([repositorio original](https://github.com/danielmccluskey/halo5onpc)), y todo el crédito del launcher original es suyo. El repositorio original no declara ninguna licencia, y esta versión se publica sin su permiso explícito. Si Daniel McCluskey lo solicita, este repositorio se retirará.

<p align="center">
  <a href="https://github.com/Australfix2026/halo5onpc-Spanish/issues/new/choose"><img src=".github/imagenes/boton-reportar-error.svg" alt="Reportar un error" width="300" height="56"></a>
  &nbsp;
  <a href="https://github.com/Australfix2026/halo5onpc-Spanish/releases"><img src=".github/imagenes/boton-descargar.svg" alt="Descargar el launcher" width="300" height="56"></a>
</p>

<p align="center"><strong>¿Encontraste un error? <a href="https://github.com/Australfix2026/halo5onpc-Spanish/issues/new/choose">Sube una captura y cuéntanos qué pasó</a>.</strong></p>

## English summary

Unofficial modified version of [Halo5OnPC by Daniel McCluskey](https://github.com/danielmccluskey/halo5onpc),
based on upstream commit `957da43` (launcher 0.12.0). Current version 0.15.0-es.1. It adds Spanish (Mexico) voice support, the Guardians ending movies, the opening movie's voices mixed to stereo and several
stability and speed fixes (helper path length 0x800700CE, Forge installed on another drive, difficulty-change
crash, faster Play with an already verified cache, optional in-Forge monitoring, menu start order).
No game files, caches, dumps or binaries are included; you need your own extracted
Halo 5: Guardians 1.1.31695.21 files.
Please report problems with this version here, not in the upstream repository. Bug reports (with screenshots): https://github.com/Australfix2026/halo5onpc-Spanish/issues/new/choose

## Qué es

Un launcher que prepara y ejecuta la campaña de Halo 5: Guardians en PC a través de Halo 5: Forge. Esta copia
parte del código de Halo5OnPC (commit `957da43fd232f26bab7a05c67c105cb1a1079e47`, versión 0.12.0) y añade los
cambios listados más abajo. Los errores de esta versión modificada se deben reportar aquí y no en el repositorio
original.

## Archivos del juego: no incluidos

Este repositorio **no contiene** archivos del juego, volcados, cachés preparadas, bancos de audio, videos,
módulos, texturas, volcados de shaders, partidas guardadas, logs ni binarios publicados. No se pidan ni se
compartan.

Necesitas:

- Windows x64 y una unidad NTFS local para la caché.
- Halo 5: Forge **1.194.6192.2** x64 (Microsoft Store) y la app Halo (companion app). Es la única versión de Forge soportada.
- Tus propios archivos extraídos de **Halo 5: Guardians 1.1.31695.21** para preparar la caché.

`audio-profiles.json` solo contiene recetas de conversión: ediciones numéricas acotadas (desplazamiento, bytes
antes/después) y hashes SHA-256. No contiene audio.

## Guía paso a paso

### 1. Requisitos

- Windows 10 u 11 de 64 bits.
- Una cuenta Xbox.
- Halo 5: Forge **1.194.6192.2** y la app Halo (companion app), desde la
  [Microsoft Store](https://apps.microsoft.com/detail/9nblggh4v0fr).
- Tus propios archivos extraídos de **Halo 5: Guardians 1.1.31695.21**.
- Un disco NTFS local con bastante espacio libre, idealmente un SSD. En el equipo de prueba, la parte jugable
  de la caché ocupó unos 64 GB.

### 2. Instalar Forge e iniciar sesión

- Instala Halo 5: Forge y la app Halo desde la Microsoft Store.
- Abre Forge una vez e inicia sesión con tu cuenta Xbox.
- Si el inicio de sesión falla, instala la app **Xbox** y **Xbox Identity Provider** desde la Microsoft Store.
- Esta versión admite Forge instalado en otra unidad (correcciones de 0x800700CE y de las junctions). Aun así,
  la instalación en C: es la más probada.

### 3. Desactivar las actualizaciones automáticas de la Store

Solo se admite Forge 1.194.6192.2. Para que no se actualice solo: Microsoft Store > tu perfil > Configuración >
desactiva **Actualizaciones de aplicaciones**.

### 4. Elegir el idioma de Windows

Forge pide las voces en el primer idioma de Windows. Ese idioma debe coincidir con el de la caché.

- Voces en español: pon primero **Spanish (Mexico)** u otro español de América (por ejemplo Español (Chile), probado).
  El español de España (es-ES) no sirve: Forge usa con él sus voces de España.
- Voces en inglés: pon **English (United States)** como primer idioma.
- Usa una carpeta de caché distinta para cada idioma.
- Al pulsar Play, el launcher compara el primer idioma de Windows con el de la caché. Si no coinciden, avisa antes
  de abrir Forge y ofrece **Open language settings** y **Continue anyway** (por si el aviso fuera un falso positivo).

### 5. Obtener el launcher

Descarga el ZIP más reciente desde la página [Releases](https://github.com/Australfix2026/halo5onpc-Spanish/releases)
de este repositorio y descomprímelo completo en una carpeta propia. También se puede compilar desde el código
(ver [Compilar](#compilar)).

Mantén junta toda la carpeta publicada, no solo el `.exe`: el launcher necesita el worker, las DLL nativas y el
runtime de .NET que están a su lado.

### 6. Preparar las carpetas

- **Archivos del juego:** descomprimidos en una carpeta. El launcher no lee archivos ZIP.
- **Caché:** una carpeta vacía, idealmente en un SSD y separada de los archivos originales del juego.

### 7. Preparar la caché

1. Cierra Forge y abre `h5sololauncher.exe`.
2. Pulsa **Preparar una caché nueva…**. Se abre un asistente de 4 pasos:
   1. La carpeta de los archivos del juego (la que tiene `deploy`, `sound` y `bink`). Debe decir «Volcado válido».
   2. La carpeta de la caché: una carpeta vacía. El launcher crea dentro `h5sololauncher-cache`.
   3. El idioma de las voces.
   4. **Preparar**.
3. Si ya tenías otra caché del mismo volcado, pon la nueva **junto a ella** (en la misma carpeta padre): así reutiliza
   lo ya preparado y termina mucho antes.

- La primera vez tarda entre 1 y 3 horas. Puede abrir Forge solo durante el proceso: no lo toques.
- **Pausar** conserva las etapas terminadas. Para seguir, pulsa **Preparar y jugar** (o Opciones → Herramientas →
  **Solo preparar la caché**). Siempre recorre los pasos desde el primero, pero los ya hechos pasan rápido.
- Si se detiene con «Forge is waiting at sign-in or its title screen», completa el inicio de sesión de Xbox en Forge,
  ciérralo y vuelve a pulsar **Preparar y jugar**.
- El primer **Jugar** con una caché nueva verifica todos sus archivos (unos 65 GB): en un disco duro tarda 10 a 15
  minutos. Las siguientes veces ese paso tarda alrededor de un segundo.
- Antes de cada Play se copian tus partidas de Forge en `%LOCALAPPDATA%\h5sololauncher\backups\<fecha-hora>`
  (con manifiesto SHA-256; se guardan las 5 últimas). Se desactiva con la casilla "Back up campaign saves before Play".
  Si la copia falla, Play sigue igual y el aviso queda bajo la casilla.

### 8. Jugar

1. En Forge, entra en **Solo**.
2. Elige una misión y la dificultad.
3. Pulsa **Start New Mission**.

- Al empezar hay un tirón de unos 25-30 s mientras se publican los shaders. Es normal.
- No minimices Forge ni lo mandes a segundo plano con Alt+Tab mientras juegas.
- **Agacharse con Alt:** Forge nunca recibe la tecla Alt. Con el arreglo de teclas (activado por defecto), Alt izquierdo
  funciona como Ctrl izquierdo: en Forge, asigna **Agacharse** a **Ctrl izquierdo** y juega con Alt.
- Al salir de una misión, Forge se cierra y el launcher muestra «Misión terminada. Presiona Jugar para elegir otra».
- Las siguientes veces basta con elegir la misma caché y pulsar **Jugar**.

## Errores comunes

- **0x800700CE.** Corregido en esta versión. Si aparece `FORGE_HELPER_PATH_TOO_LONG`, instala Forge en C:.
- **`CAMPAIGN_AUDIO_LANGUAGE` o "Wwise result 22".** El primer idioma de Windows no coincide con el idioma de
  la caché. Cámbialo (paso 4), cierra Forge y vuelve a pulsar Play.
- **Forge no aparece.** Búscalo con Alt+Tab o Win+Tab.
- **Pantalla negra al iniciar Osiris.** Espera unos 2 minutos antes de cerrar nada.
- **Tirones al jugar.** Pon la caché en un SSD. Si notas tirones o el mouse se traba cada pocos minutos,
  desactiva la casilla "Check campaign status inside Forge every 5 minutes while playing".
- **Antes de reintentar tras un error,** cierra Forge, la app Halo y el launcher. Si `halo5forge.exe` sigue en el
  Administrador de tareas, finalízalo. No juegues en un Forge que quedó abierto tras un arranque fallido.
- **Forge se queda en el inicio de sesión al preparar.** Completa el inicio de sesión de Xbox en Forge, ciérralo y
  vuelve a pulsar **Preparar y jugar**: continúa donde quedó.
- **"Volver al último punto de control"** funcionó en la prueba del 06/12/2026 con 0.14.0-es.1. Si te falla, repórtalo (ver [Reportar errores](#reportar-errores)).
- **Otros errores:** pulsa **Copy details** en el launcher y abre un issue en **este** repositorio, no en el
  original.

## Reportar errores

Si encuentras un error, repórtalo aquí: **https://github.com/Australfix2026/halo5onpc-Spanish/issues/new/choose**. Elige «Reportar un error» (o «Tengo una solución o una idea»), cuenta qué pasó y dónde, y arrastra tus capturas o un video corto. No hace falta saber usar GitHub, pero sí tener una cuenta gratuita.

- Los reportes son **públicos**. No subas archivos del juego, volcados, cachés, partidas ni enlaces para descargarlos.
- «Copiar detalles» del launcher incluye rutas como `C:\Users\<tu usuario>\...`. Antes de pegarlo, borra tu nombre de usuario.

Ya conocidos (no hace falta reportarlos de nuevo, pero sí sirven capturas nuevas o pasos para repetirlos):

- Forge puede cerrarse en plena partida (visto 2 veces el 07/12/2026, poco después de una cinemática; causa sin confirmar).
- Si Jugar da error, cierra Forge antes de reintentar: ese Forge queda con la campaña a medias.
- Puertas negras en Equipo Azul.
- Zonas y rocas negras (por ejemplo en Génesis y Guardianes).
- Manchas tipo vitrificado en suelos y paredes de Meridian.
- Al salir de una misión, el launcher cierra Forge y pide pulsar Jugar.

## Idiomas de voz

- English (US), como en el original.
- **Spanish (Mexico)**, nuevo en esta versión.

Si el primer idioma de Windows no coincide con el de la caché, el launcher informa `CAMPAIGN_AUDIO_LANGUAGE`
(ver paso 4).

## Cambios respecto al original

Referencias H5-0xx: registro de errores interno del proyecto.

**Novedades de la versión 0.15.0-es.1** (no hace falta preparar una caché nueva)
- **Mensajes claros cuando no se abre la campaña (H5-027):** inicio de sesión de Xbox pendiente, app Halo que no abrió Forge, antivirus, Forge abierto dos veces o a medias, ruta demasiado larga o caché cambiada. Los demás errores muestran «Código: X».
- **Voces de la cinemática de apertura (H5-028):** el canal central (voces) iba solo al parlante izquierdo; con salida estéreo ahora va a los dos.
- **Audio de Windows a 44,1 kHz:** el reloj de audio de la apertura también se alinea con esa salida.
- **La vigilancia de Forge sigue aunque falle el ayudante del video.**
- **Precompilar gráficos** (activado por defecto en instalaciones nuevas): hilos de baja prioridad crean por adelantado lo aprendido, y una biblioteca en la carpeta de datos de Forge guarda los gráficos ya compilados para la sesión siguiente.
- **«Guardar datos para preparar más rápido» desactivado por defecto** en instalaciones nuevas (unos 88 GB menos por caché). Opciones muestra cuánto ocupan.
- **Launcher más liviano:** solo trae las traducciones de WPF/.NET en español e inglés.

**Novedades de la versión 0.13.0-es.1**
- **Launcher nuevo, en español y más simple:** una sola ventana con la caché, las voces, el último respaldo y un botón Jugar con pasos claros. Opciones agrupadas por secciones, asistente para preparar una caché nueva y avisos de error en frases simples (el código técnico queda en "Copiar detalles"). También está en inglés.
- **Apertura rápida:** con una caché ya preparada no se revisa el volcado del juego al abrir. Se revisa en Opciones, en el asistente o al elegir una caché sin preparar.
- **Caras sin manchas negras en las cinemáticas (H5-019):** barrera tras la deformación facial, para que la piel no lea los vértices antes de que terminen de escribirse.
- **Precompilar gráficos (opción, desactivada por defecto):** aprende los gráficos (PSO) que Forge crea al jugar y en las partidas siguientes los crea por adelantado, para reducir los tirones de la primera vez. Se puede apagar y borrar lo aprendido desde Opciones. Lo aprendido se guarda en la carpeta de datos de Forge y nunca en el repositorio.
- **Arreglo de teclas (activado por defecto):** Forge, al ser una app UWP, nunca recibe la tecla Alt. Con Forge al frente, Alt izquierdo funciona como Ctrl izquierdo (Agacharse). Si empiezas a moverte con Shift ya presionado, el launcher lo vuelve a presionar para que el juego registre la carrera.
- **Arreglo al salir al menú (opción en prueba, desactivada por defecto, H5-014):** suelta la retención de los menús de pausa cuando Forge vuelve al menú principal.
- **Medición de tirones:** play.log anota cuántos gráficos se crearon y cuánto tardaron, para diagnosticar.
**Voces en español (México)**
- `CampaignLanguages` define English (US) y Spanish (Mexico); se usa en la preparación, la caché jugable y el selector de la interfaz.
- El selector ofrece los idiomas soportados aunque la caché nueva aún no esté indexada (antes Prepare caía en inglés sin avisar). El plan sigue comprobando que el volcado tenga el paquete de voces elegido.
- 41 recetas de audio para los bancos en español (745 en total; las 704 anteriores no cambian). No se relajaron las comprobaciones de `AudioConverter`.

**Errores corregidos**
- **0x800700CE / H5-009:** los helpers se copian en `LocalState\h5sololauncher\bridge\<16 primeros hex del SHA-256>` (ruta de unos 205 caracteres en lugar de 253). Si la ruta supera 240 caracteres se rechaza con `FORGE_HELPER_PATH_TOO_LONG`. La copia se sigue comparando con el SHA-256 completo antes de cargarse.
- **Forge en otra unidad / H5-003:** se resuelve solo la junction raíz de WindowsApps/LocalState, sin enumerar la carpeta padre protegida. `NoLinks` sigue siendo estricto para las cachés.
- **Película de apertura con Forge en otra unidad / H5-011:** el video se reconoce por el final de la ruta (`bink\cin_010_halsey_60.bk2`) con cualquier raíz; el log registra las aperturas pedidas.
- **Cierre al cambiar la dificultad / H5-013:** los sonidos de dificultad y calaveras del menú de campaña no existen en Forge. Ahora se enlazan al sonido nativo de selección de Forge (`snd! 0005fc00`), también en el XAML del menú.
- **Menú de inicio / H5-020 y H5-021:** los controles se preparan mientras Forge sigue en el menú principal, las imágenes del menú se cargan antes de retenerlo y Solo se abre al final.
- Si el jugador ya salió del menú principal, el Play termina en Ready con el aviso de abrir Solo a mano y el monitoreo sí arranca.
- **Selección de idioma vacía / H5-008:** un valor vacío temporal ya no borra el resultado ni la caché preparada. El resultado de cada preparación se guarda en `logs/index.log` de la caché.
- **Preferencias / H5-001:** las escrituras simultáneas de `settings.json` se serializan para no perder campos.
- **Suspensión de Forge / H5-006 y H5-007:** el paquete se mantiene activo (IPackageDebugSettings) durante la preparación, el arranque y el monitoreo, con un control compartido que se libera al terminar.

**Velocidad**
- **Play más rápido con una caché ya verificada:** tras una revisión completa, `ContentTrust` guarda por archivo volumen, ID NTFS, tamaño, fecha de escritura y USN. Forge omite el SHA-256 solo si todo coincide; ante cualquier diferencia hace el hash completo. Botón nuevo "Full file check on next Play".
- La ACL de la caché ya no se vuelve a propagar en cada Play si todas las entradas ya heredan el permiso (eso cambiaba el USN de cada archivo).
- Medido en el equipo de prueba (caché en SSD): revisión de archivos 0,8 s (antes ~133 s); arranque hasta Solo 37 s (antes 166-178 s).
- **Preparación más rápida con cachés vecinas:** reutiliza análisis, el plan completo, packs de assets y módulos de otra caché del mismo volcado, siempre con verificación SHA-256 completa y un módulo de control construido localmente que debe coincidir byte a byte. El módulo compartido de shaders se construye siempre.

**Monitoreo dentro de Forge**
- Las consultas a los helpers dentro de Forge pasan de cada ~5 s a cada 5 minutos (causaban tirones del mouse).
- Casilla nueva "Check campaign status inside Forge every 5 minutes while playing" (`InForgeChecks`, activada por defecto). Al desactivarla se conservan la protección contra suspensión y la vigilancia de salida.

**Antes de cada Play (Beta 2, en preparación)**
- Aviso de idioma: compara el primer idioma preferido de Windows con el de la caché (English(US) ↔ en-US,
  Spanish(Mexico) ↔ español de México o de América como es-MX, es-419 o es-CL, pero no es-ES) antes de abrir Forge. Si no coinciden, muestra el idioma que debe ir primero, un botón a
  `ms-settings:regionlanguage` y **Continue anyway**. El resultado queda en `play.log` (evento `Preflight`).
- Respaldo automático de partidas: casilla "Back up campaign saves before Play" (`BackupSaves`, activada por defecto).
  Copia LocalState, Settings, RoamingState y SystemAppData\wgs del paquete de Forge (sin `LocalState\h5sololauncher\bridge`)
  a `%LOCALAPPDATA%\h5sololauncher\backups\<fecha-hora>` con `MANIFEST.sha256`; guarda las 5 últimas. Si Forge ya está
  abierto se omite; si falla, Play continúa y queda una advertencia.
- Versión propia `0.12.0-es.1` (más el sello de compilación local) en el título de la ventana, en **Copy details** y
  en `play.log`.

**Diagnóstico**
- El resultado 22 de Wwise se informa como `CAMPAIGN_AUDIO_LANGUAGE`, con el idioma de la caché.
- Cada Play registra un evento `Session` (build, caché, ID jugable e idioma) y la dirección base de Forge.
- `play.log` escribe un JSON válido aunque la entrada sea muy larga. Las pruebas ya no escriben en los logs reales (`H5SOLO_LOG_DIR`).

**Experimental**
- `MissingReferences`: las referencias a recursos que no existen ni en el volcado ni en Forge se vacían y solo se reconvierten los módulos afectados. No está confirmado que corrija las superficies negras.

Notas de la versión y problemas conocidos: [RELEASE_NOTES.md](RELEASE_NOTES.md).

Más detalles en la [guía del launcher](src/h5sololauncher/README.md) (en inglés, del proyecto original).

## Compilar

Requiere Windows x64, .NET 10 SDK, CMake y Visual C++ build tools.

```powershell
cmake -S src/h5sololauncher.ForgeReader -B artifacts/forge-reader-build -A x64
cmake --build artifacts/forge-reader-build --config Release
ctest --test-dir artifacts/forge-reader-build -C Release --output-on-failure
dotnet test h5sololauncher.slnx -c Release
dotnet publish src/h5sololauncher -c Release -r win-x64 --self-contained true -o artifacts/h5sololauncher-0.15.0
```

El launcher queda en `artifacts/h5sololauncher-0.15.0`. Copia esa carpeta completa.

## Licencia

El repositorio original no incluye licencia y esta versión tampoco añade una: esa decisión corresponde a su autor.

## Aviso

Proyecto de fans no oficial y sin fines comerciales, sin relación con Microsoft, Xbox, 343 Industries ni Halo Studios.
