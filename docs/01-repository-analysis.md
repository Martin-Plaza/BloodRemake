# Análisis inicial del repositorio NBlood

## 1. Alcance y método

Este documento es un reconocimiento arquitectónico inicial del árbol local `references/NBlood`. Se inspeccionaron la estructura, el sistema de compilación, cabeceras, puntos de entrada y llamadas entre los subsistemas solicitados. No se modificó NBlood, no se compiló ni se instalaron dependencias.

Convenciones usadas:

- **Hecho comprobado:** observado directamente en una ruta, declaración o llamada del código local.
- **Hipótesis:** interpretación útil para orientar trabajo posterior, todavía no demostrada de forma exhaustiva.
- Las referencias `ruta:línea` corresponden a la instantánea local analizada; pueden cambiar en otra revisión.

No fue posible identificar de forma fiable el commit de la instantánea porque el archivo `.git` de `references/NBlood` apunta a metadatos externos no accesibles desde este entorno. Por ello, este informe no atribuye el análisis a un hash.

## 2. Estructura general

### 2.1 Raíz

**Hechos comprobados**

| Ruta | Responsabilidad observada |
|---|---|
| `references/NBlood/README.md` | Describe el conjunto NBlood/Rednukem/PCExhumed, los datos originales requeridos y remite a la documentación de compilación. |
| `references/NBlood/GNUmakefile` y `Common.mak` | Construcción, selección de plataformas, render, bibliotecas y objetos de cada juego. La lista del ejecutable NBlood comienza en `GNUmakefile:711`; el nombre `nblood`, dependencias directas y objetos están en `GNUmakefile:726-821`. |
| `references/NBlood/source/` | Código de motor compartido, juegos, audio y bibliotecas incorporadas. |
| `references/NBlood/platform/` | Proyectos, cabeceras/bibliotecas y recursos específicos de Apple, Windows y Wii. |
| `references/NBlood/package/` | Archivos comunes de distribución, SDK y binarios de depuración. |
| `references/NBlood/extras/` | Material auxiliar. |
| `references/NBlood/nblood.pk3` | Paquete de recursos propio de NBlood presente en el repositorio; su contenido no se auditó en esta fase. |

`source/` no contiene solamente Blood. Incluye, entre otros, `blood/`, `build/`, `audiolib/`, `mact/`, `libsmackerdec/`, `duke3d/`, `rr/`, `sw/`, `exhumed/`, `witchaven/`, `tekwar/`, `kenbuild/`, herramientas y bibliotecas de terceros. Esto concuerda con la descripción de `README.md:1-4`: son varios ports basados en tecnología y prácticas de EDuke32.

### 2.2 Componentes principales de NBlood

**Hechos comprobados**

- `source/build/`: infraestructura compartida del motor Build/EDuke32: representación de sectores, paredes y sprites; render; colisión espacial; visibilidad; entrada/ventana; VFS, caché, paleta y renderizadores. Ejemplos verificables: `drawrooms()` en `source/build/include/build.h:1286`, `clipmove()` en `source/build/src/clip.cpp:1481`, `getzrange()` en `clip.cpp:1991`, `hitscan()` en `clip.cpp:2836`, `cansee()` en `source/build/src/engine.cpp:12763` y `updatesector()` en `engine.cpp:13401`.
- `source/blood/src/`: reglas, datos en memoria y orquestación específicos de Blood. La lista efectiva de unidades del juego está declarada en `GNUmakefile:740-811`; las extensiones opcionales de mapas modernos se agregan con `NOONE_EXTENSIONS` en `GNUmakefile:813-821`.
- `source/audiolib/`: mezcla, música y controladores de audio compartidos. NBlood la declara como dependencia directa junto con `mact` y `libsmackerdec` en `GNUmakefile:726`; `enet` se agrega si está habilitado el código de red (`GNUmakefile:728-730`).
- `source/blood/rsrc/`: iconos, manifiestos y recursos de plataforma del ejecutable/editor.
- `source/blood/gpl-2.0.txt`: texto de GPL versión 2 asociado a la capa NBlood.

Otros subsistemas Blood relevantes, aunque no sean el foco central de esta fase, son `view.cpp`/`screen.cpp` (vista y presentación), `sound.cpp`/`sfx.cpp`/`asound.cpp` (sonido de juego), `network.cpp` (red), `loadsave.cpp` (persistencia), `seq.cpp` y `qav.cpp` (animación/secuencias), `resource.cpp` (recursos), y `controls.cpp`/`config.cpp` (entrada y configuración).

## 3. Frontera entre Build y Blood

### 3.1 Motor Build/EDuke32 compartido

**Hechos comprobados**

El estrato compartido vive principalmente en `source/build/`. Expone tipos y estado globales (`sectortype`, `walltype`, `spritetype`, sectores/paredes/sprites) a través de `build.h`, y primitivas de render y geometría. `source/build/src/engine.cpp:1-7` conserva el aviso de Build Engine, señala modificaciones de JonoF y EDuke32, y remite a `BUILDLIC.TXT`.

Funciones representativas de esa capa:

- Render espacial: `drawrooms()` (`source/build/include/build.h:1286`); Blood lo llama desde `source/blood/src/view.cpp:3801`.
- Colisión y consulta geométrica: `clipmove()`, `pushmove()`, `getzrange()` y `hitscan()` (`source/build/src/clip.cpp:1481`, `:1833`, `:1991`, `:2836`).
- Visibilidad y pertenencia espacial: `cansee()` y `updatesector()` (`source/build/src/engine.cpp:12763`, `:13401`).
- Servicios transversales del árbol `build/`: caché/VFS (`cache1d.cpp`, `vfs.cpp`), tiles/paleta (`tiles.cpp`, `palette.cpp`), plataforma (`sdlayer.cpp`, `winlayer.cpp`) y renderizadores (`polymost.cpp`, `polymer.cpp`).

### 3.2 Lógica específica de Blood

**Hechos comprobados**

La capa Blood vive principalmente en `source/blood/src/`. Sus archivos llevan encabezados que identifican el código como parte de NBlood y lo licencian bajo GPL v2; por ejemplo `blood.cpp:1-21` y `player.cpp:1-21`. Esta capa define:

- El arranque y bucle de simulación (`blood.cpp`).
- Estructuras extendidas de mapas Blood (`XSPRITE`, `XWALL`, `XSECTOR`) y su carga (`db.h`, `db.cpp`).
- Jugador, inventario, daño y postura (`player.*`).
- Armas y sus estados/ataques (`weapon.*`).
- Actores, proyectiles, daño y movimiento específico (`actor.*`).
- IA genérica y por especie (`ai.*`, `ai*.cpp`).
- Sistema de eventos, callbacks y triggers (`eventq.*`, `callback.*`, `triggers.*`, `trig.*`).
- Metadatos de episodios/niveles y transiciones (`levels.*`).

La frontera no es una API aislada ni un ECS desacoplado: los archivos Blood incluyen directamente `build.h` y operan sobre arrays/tipos globales de Build. Esto se ve, por ejemplo, en los includes de `player.cpp:25-28`, `weapon.cpp:26-31`, `ai.cpp:23-27`, `eventq.cpp:26-30` y `db.cpp:23-36`.

## 4. Archivos responsables por dominio

### 4.1 Jugador

**Hechos comprobados**

Archivos primarios: `source/blood/src/player.cpp` y `player.h`.

- Estado global: `gPlayer`, `gMe`, `gView` y perfiles se definen en `player.cpp:58-64`.
- Ciclo de vida: `playerStart()` (`player.cpp:826`), `playerReset()` (`:1001`) y `playerInit()` (`:1060`).
- Entrada y simulación: `ProcessInput()` (`:1565`) y `playerProcess()` (`:1972`).
- Daño: `playerDamageArmor()` (`:2213`) y `playerDamageSprite()` (`:2264`).
- El procesamiento de entrada llama a `WeaponProcess()` en `player.cpp:1602` y `:1919`.
- El empuje/recuperación de una posición válida usa la primitiva Build `pushmove_old()` en `player.cpp:1988`.

Archivos relacionados: `controls.cpp` traduce controles; `view.cpp` dibuja/predice la vista; `network.cpp` transporta entradas; `loadsave.cpp` persiste estado; `warp.cpp` gestiona enlaces/teletransporte.

### 4.2 Armas

**Hechos comprobados**

Archivos primarios: `source/blood/src/weapon.cpp` y `weapon.h`.

- Inicialización y precarga: `WeaponInit()` (`weapon.cpp:227`) y `WeaponPrecache()` (`:251`).
- Presentación/estado: `WeaponDraw()` (`:260`), `WeaponRaise()` (`:504`), `WeaponLower()` (`:656`), `WeaponUpdateState()` (`:834`) y `WeaponProcess()` (`:2055`).
- Ataques concretos: `FirePitchfork()` (`:1054`), `FireShotgun()` (`:1207`), `FireTommy()` (`:1255`), `FireFlare()` (`:1398`), `FireVoodoo()` (`:1438`), `FireTesla()` (`:1609`), `FireNapalm()` (`:1655`) y `FireLifeLeech()` (`:1705`).
- Selección: `WeaponIsEquipable()` (`:1769`), `WeaponUpgrade()` (`:1802`) y `WeaponFindNext()` (`:1813`).

Dependencias directas comprobadas por includes en `weapon.cpp:28-53`: Build, actor, base de datos Blood, callbacks/eventos, efectos, utilidades geométricas, jugador, QAV/secuencias, audio, warp y vista. La puntería consulta `cansee()` en `weapon.cpp:398-457`; la materialización de impactos/proyectiles se apoya en funciones de `actor.cpp`, como `actFireVector()` (`actor.cpp:6416`) y el procesamiento de misiles/daño.

### 4.3 Enemigos e IA

**Hechos comprobados**

- Núcleo común: `source/blood/src/ai.cpp` y `ai.h`. Define transiciones (`aiNewState()`, `ai.cpp:105`), dirección/movimiento (`aiChooseDirection()`, `:256`; `aiMoveForward()`, `:299`), activación (`aiActivateDude()`, `:348`), objetivos (`aiSetTarget()`, `:863`/`:871`), daño (`aiDamageSprite()`, `:889`) y actualización global (`aiProcessDudes()`, `:1375`).
- IA por tipo: `aibat.*`, `aibeast.*`, `aiboneel.*`, `aiburn.*`, `aicaleb.*`, `aicerber.*`, `aicult.*`, `aigarg.*`, `aighost.*`, `aigilbst.*`, `aihand.*`, `aihound.*`, `aiinnoc.*`, `aipod.*`, `airat.*`, `aispid.*`, `aitchern.*`, `aizomba.*` y `aizombf.*`. Que todas estas unidades forman parte del ejecutable queda confirmado por `GNUmakefile:743-762`.
- Datos/arquetipos compartidos: `dude.cpp`/`dude.h`.
- Integración con actores: `actProcessSprites()` termina invocando `aiProcessDudes()` en `actor.cpp:5941`.
- Percepción: `aiThinkTarget()`/`aiLookForTarget()` (`ai.cpp:1273`, `:1312`) llaman a `cansee()` en `ai.cpp:1293` y `:1332`; otras consultas pasan por `HitScan()` de `gameutil.cpp` (`ai.cpp:143`).

Con `NOONE_EXTENSIONS`, `aicdud.*`, `aipatrol.*` y varios `nnext*.cpp` amplían IA y tipos modernos (`GNUmakefile:813-821`). No se asume que esas extensiones pertenezcan a las mecánicas originales de Blood 1.21.

### 4.4 Física, colisión y movimiento

**Hecho comprobado:** no existe un único módulo llamado “physics”. La responsabilidad está repartida en dos capas:

1. **Primitivas Build:** `source/build/src/clip.cpp` implementa desplazamiento con colisión (`clipmove()`), separación (`pushmove()`), rangos verticales (`getzrange()`) y rayos (`hitscan()`). `engine.cpp` aporta visibilidad, pendientes, pertenencia a sectores y geometría.
2. **Reglas Blood:** `source/blood/src/gameutil.cpp` adapta esas primitivas mediante `HitScan()` (`:389`), `GetZRange()` (`:709`), `GetZRangeAtXYZ()` (`:754`) y `ClipMove()` (`:822`), añadiendo conocimiento de enlaces/room-over-room. `actor.cpp` aplica velocidad, gravedad/arrastre, rebotes, impactos y daño: `actWallBounceVector()` (`:2679`), `actFloorBounceVector()` (`:2690`), `actAirDrag()` (`:4231`) y `actProcessSprites()` (`:5284`). `player.cpp` añade postura, inercia y reglas del jugador (`playerResetInertia()`, `:781`; `playerCorrectInertia()`, `:789`; `playerProcess()`, `:1972`).

Ejemplos de dependencia: `actor.cpp` llama a `ClipMove()` en `:4274` y a `GetZRange()` en `:4304`; el wrapper Blood llama a `clipmove_old()` en `gameutil.cpp:828`. `warp.cpp` aporta `CheckLink()` (`warp.cpp:183` y `:253`) para conexiones especiales de Blood.

### 4.5 Mapas y niveles

**Hechos comprobados**

- `db.cpp`/`db.h`: base de datos de mapa Blood y estructuras extendidas. Gestiona sprites (`InsertSprite()`, `db.cpp:332`; `DeleteSprite()`, `:372`), registros extendidos (`dbInsertXSprite()`, `:448`; `dbInsertXWall()`, `:473`; `dbInsertXSector()`, `:495`) y carga el mapa con `dbLoadMap()` (`:788`). Los wrappers `qloadboard()`/`qsaveboard()` están en `:1790`/`:1797`.
- `levels.cpp`/`levels.h`: metadatos INI, episodios, nombre/autor, secretos, música y transición. Funciones clave: `levelInitINI()` (`levels.cpp:67`), `levelGetFilename()` (`:192`), `levelSetupOptions()` (`:236`), `levelLoadMapInfo()` (`:246`), `levelEndLevel()` (`:384`) y `levelRestart()` (`:425`).
- `blood.cpp`: coordinación de carga. `StartLevel()` comienza en `blood.cpp:606`, prepara opciones, llama a `dbLoadMap()` en `:678`, inicializa efectos/warp/actores/eventos en `:748-751`, crea jugadores en `:762-766` e inicializa triggers en `:799`.
- `sectorfx.cpp`: iluminación/panning y listas de efectos sectoriales (`DoSectorLighting()`, `:116`; `DoSectorPanning()`, `:265`; `InitSectorFX()`, `:352`).
- `warp.cpp`: enlaces de sectores y teletransporte.
- `mapedit.cpp`, `map2d.cpp`, `m32*.cpp` y `mapster32.h`: herramientas/editor y vista 2D; no constituyen por sí mismos la ruta principal de carga en tiempo de juego.

### 4.6 Eventos, triggers y secuencias

**Hechos comprobados**

- `eventq.cpp`/`eventq.h`: cola temporal y distribución por canales. `evInit()` (`eventq.cpp:263`), `evSend()` (`:352`), las dos variantes de `evPost()` (`:527`, `:544`), `evProcess()` (`:554`) y `evKill()` (`:595-610`).
- `triggers.cpp`/`triggers.h`: recibe eventos para sectores, paredes y sprites con `trMessageSector()` (`triggers.cpp:1913`), `trMessageWall()` (`:1934`) y `trMessageSprite()` (`:1956`); activa objetos con `trTriggerSector()`/`Wall()`/`Sprite()` (`:1841`, `:1865`, `:1889`); actualiza movimiento ocupado con `trProcessBusy()` (`:2091`) e inicializa con `trInit()` (`:2164`).
- `callback.cpp`/`callback.h`: callbacks diferidos concretos. La tabla `gCallback` está en `callback.cpp:758`; ejemplos son `Respawn()` (`:228`), `CounterCheck()` (`:370`) y `LeechStateTimer()` (`:589`).
- `trig.cpp`/`trig.h`: inicialización del recurso de triggers (`trigInit()`, `trig.cpp:55`).
- `seq.cpp`/`seq.h`: secuencias temporizadas; `seqSpawn()` (`seq.cpp:404`) y `seqProcess()` (`:516`). QAV de armas/interfaz se gestiona en `qav.cpp`.

La dependencia bidireccional evento-trigger está comprobada por los includes: `eventq.cpp:29-35` incluye callbacks, DB y triggers; `triggers.cpp:31-52` incluye IA, actores, eventos, niveles, jugador, secuencias, arma y otros sistemas. `evSend()` distribuye comandos, mientras `evProcess()` despacha eventos vencidos y callbacks.

## 5. Flujo y dependencias entre subsistemas

### 5.1 Inicialización de nivel

**Hecho comprobado**, resumido de `StartLevel()` (`blood.cpp:606-811`):

```text
levels/INI -> StartLevel
                 |
                 +-> dbLoadMap -> sectores/paredes/sprites + XSECTOR/XWALL/XSPRITE
                 +-> InitSectorFX / warpInit
                 +-> actInit -> aiInit
                 +-> evInit
                 +-> playerInit / playerStart
                 +-> trInit
```

`actInit()` se define en `actor.cpp:2458` y llama a `aiInit()` en `actor.cpp:2631`, lo que demuestra la dependencia actores -> IA durante la inicialización.

### 5.2 Tick de juego

**Hecho comprobado**, resumido de `ProcessFrame()` (`blood.cpp:1076-1170`):

```text
entradas de red
    -> playerProcess (por jugador)
         -> ProcessInput / WeaponProcess
    -> trProcessBusy
    -> evProcess
    -> seqProcess
    -> DoSectorPanning
    -> actProcessSprites
         -> movimiento/colisión/daño -> aiProcessDudes
    -> actPostProcess
    -> audio, vista y efectos
```

El orden es relevante: jugadores se procesan en `blood.cpp:1140-1154`, triggers/eventos/secuencias en `:1155-1157`, sectores en `:1158`, actores en `:1159-1160`, y sonido/vista después (`:1164-1169`).

### 5.3 Matriz de dependencias comprobadas

| Origen | Destino | Evidencia concreta |
|---|---|---|
| Orquestación | Jugador | `ProcessFrame()` -> `playerProcess()`, `blood.cpp:1144`. |
| Jugador | Armas | `WeaponProcess()`, `player.cpp:1602` y `:1919`. |
| Armas | Actor/geometría/eventos | Includes en `weapon.cpp:28-53`; consultas `cansee()` en `:398-457`; ataques definidos desde `:1054`. |
| Actor | IA | `aiProcessDudes()`, `actor.cpp:5941`; `aiInit()`, `:2631`. |
| IA | Build y jugador | `cansee()` en `ai.cpp:1293/:1332`; includes `player.h` y `build.h` en `ai.cpp:23/:59`. |
| Jugador/actor/IA/armas | Build | Todos incluyen `build.h`; wrappers y llamadas geométricas documentadas en §4.4. |
| Mapa | Todos los sistemas de runtime | `StartLevel()` carga DB y luego inicializa sector FX, warp, actores/IA, eventos, jugadores y triggers (`blood.cpp:678-799`). |
| Eventos | Triggers/callbacks | Includes en `eventq.cpp:29-35`; `evSend()`/`evProcess()` en `:352/:554`. |
| Triggers | Actor/IA/jugador/arma/nivel | Includes explícitos en `triggers.cpp:31-52`. |
| Secuencias | Sprites/paredes/sectores | `UpdateSprite/Wall/Floor/Ceiling()` en `seq.cpp:93/:181/:275/:291`. |

**Conclusión comprobada:** hay alto acoplamiento por estado global y tipos Build compartidos. Las dependencias no forman capas estrictamente unidireccionales; eventos/triggers y actor/IA presentan colaboración circular a nivel de compilación y ejecución.

## 6. Licencias y restricciones relevantes

Esta sección es un inventario técnico, no asesoramiento jurídico.

### 6.1 Código NBlood

**Hechos comprobados**

- Los encabezados de los archivos Blood inspeccionados declaran “GNU General Public License version 2”; ejemplos: `source/blood/src/blood.cpp:3-20`, `player.cpp:3-20` y `weapon.cpp:3-20`.
- El texto completo de GPL v2 está en `source/blood/gpl-2.0.txt`.
- Esos encabezados no contienen la fórmula “or any later version”; por prudencia, el informe lo denomina **GPL v2**, no “GPL-2.0-or-later”.
- Una distribución de una obra derivada cubierta por GPL v2 activa obligaciones de fuente y licencia de la GPL. El alcance exacto sobre una recreación nueva depende de cuánto código se copie/derive y requiere revisión jurídica.

### 6.2 Código Build de Ken Silverman

**Hechos comprobados**

`source/build/buildlic.txt` impone condiciones propias, distintas de la GPL:

- Derivados distribuibles solamente por Internet (`BUILDLIC.TXT`, cláusula 2).
- Distribución completamente gratuita y sin explotación comercial (cláusula 3).
- Inclusión del aviso, del propio `BUILDLIC.TXT` y de un aviso en archivos modificados (cláusula 4).
- Uso comercial sujeto a un acuerdo de licencia separado (cláusula 5).

Los avisos están presentes, por ejemplo, en `source/build/src/engine.cpp:1-7` y `clip.cpp:1-7`. Otra copia de la licencia se incluye en `package/common/buildlic.txt`.

**Restricción relevante:** no debe suponerse que todo `source/build/` puede reutilizarse comercialmente sólo porque la capa `source/blood/` sea GPL v2. Tampoco se infiere aquí cómo los mantenedores resolvieron históricamente la convivencia de licencias. Antes de copiar código o distribuir un derivado, hace falta un inventario archivo por archivo y asesoramiento jurídico.

### 6.3 Datos y propiedad intelectual del Blood original

**Hechos comprobados**

- `README.md` exige al usuario aportar archivos de Blood 1.21 como `BLOOD.RFF`, `GUI.RFF`, `SOUNDS.RFF`, mapas y tiles; no afirma que esos datos estén relicenciados con el código.
- El repositorio incluye `nblood.pk3`, pero este reconocimiento no determinó la procedencia/licencia individual de cada recurso dentro del paquete.

**Conclusión prudente:** la licencia del port no concede por sí sola derechos sobre mapas, arte, audio, personajes, marcas ni otros activos del juego original. La futura recreación debe mantener separado el análisis de código del análisis de derechos de contenido.

### 6.4 Terceros

**Hechos comprobados**

- `source/libsmackerdec/COPYING`: LGPL v2.1.
- `source/mimalloc/LICENSE`: MIT.
- `source/voidwrap/license.txt`: MIT.
- `source/audiolib/gpl-2.0.txt`: GPL v2; varios archivos de audiolib también llevan encabezados GPL v2.
- El árbol incorpora o referencia otras bibliotecas/plataformas (SDL, ENet, GLAD, libxmp-lite, códecs y bibliotecas de sistema). Este reconocimiento no auditó todas sus licencias ni la forma de enlace.

**Acción necesaria antes de reutilizar o distribuir:** producir un SBOM/inventario de licencias completo, incluyendo archivos empaquetados, proyectos de plataforma, bibliotecas estáticas/dinámicas y recursos.

## 7. Hechos consolidados frente a hipótesis

### 7.1 Hechos consolidados

1. NBlood es una aplicación Blood sobre tecnología de motor compartida derivada de Build/EDuke32, no un motor autónomo aislado (`README.md:1-7`, `source/build/`, `source/blood/`).
2. `blood.cpp` coordina tanto la carga (`StartLevel`) como el tick (`ProcessFrame`).
3. La simulación del jugador, armas, actores/IA, mapas y eventos está en módulos Blood identificables, pero todos dependen de tipos y primitivas compartidas de Build.
4. La física se divide entre geometría/colisión Build y reglas de movimiento/daño Blood.
5. Los mapas Blood amplían el modelo sector/pared/sprite con registros X y un sistema de canales/eventos.
6. Hay múltiples regímenes de licencia; la licencia Build contiene restricciones de distribución y uso comercial especialmente relevantes.

### 7.2 Hipótesis de trabajo (no decisiones)

1. **Hipótesis:** para conservar mecánicas con fidelidad, los límites más útiles para futuras pruebas de compatibilidad serían `ProcessFrame()`, `playerProcess()`, `WeaponProcess()`, `actProcessSprites()`, `aiProcessDudes()`, `evProcess()` y la carga `dbLoadMap()`. Falta instrumentación y comparación de partidas para demostrarlo.
2. **Hipótesis:** el formato de mapas y su red de RX/TX/eventos será una de las superficies de compatibilidad más costosas, porque conecta DB, triggers, callbacks, sectores, actores e IA. Falta catalogar tipos de objeto y comandos.
3. **Hipótesis:** una recreación limpia podría separar datos de mapa, simulación determinista y presentación 3D, pero NBlood no ofrece actualmente esas fronteras como interfaces independientes; habría que especificarlas sin copiar código restringido.
4. **Hipótesis:** las extensiones `NOONE_EXTENSIONS` deben tratarse como un perfil opcional separado de la compatibilidad Blood 1.21. Falta definir el alcance de producto.
5. No se formula ninguna hipótesis ni recomendación sobre motor gráfico; esa selección queda explícitamente fuera de esta tarea.

## 8. Límites del reconocimiento y próximos análisis sugeridos

No se analizaron exhaustivamente todas las funciones ni se validó comportamiento ejecutando el juego. Tampoco se descompusieron todos los formatos binarios, estados de IA, comandos de trigger, reglas multijugador, serialización, determinismo o contenido de paquetes.

Para una siguiente fase de investigación, sin elegir aún tecnología gráfica, convendría:

1. Documentar estructuras `PLAYER`, `GAMEOPTIONS`, `XSPRITE`, `XWALL`, `XSECTOR`, `AISTATE` y `EVENT` con invariantes observables.
2. Catalogar el formato de mapa y la semántica RX/TX/comandos desde `db.cpp`, `eventq.cpp` y `triggers.cpp`.
3. Levantar una tabla de armas/proyectiles/daños y otra de estados de IA por enemigo.
4. Identificar variables que participan en checksum, demo y sincronización para definir el núcleo determinista.
5. Realizar un inventario jurídico y SBOM separado antes de decidir qué puede copiarse, adaptarse o sólo usarse como referencia conductual.
