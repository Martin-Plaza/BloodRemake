# Análisis del formato de mapas de Blood 1.21

## 1. Alcance, método y categorías de certeza

Este documento evalúa la viabilidad de un importador independiente que transforme mapas de Blood 1.21 en un modelo intermedio y, después, en geometría tridimensional. La fuente técnica principal es la instantánea local `references/NBlood`; también se tuvieron en cuenta `docs/Agents.md`, `docs/01-repository-analysis.md` y `docs/02-simulation-fundamentals.md`.

No se modificó NBlood, no se ejecutó ni compiló su código, no se instalaron dependencias y no se selecciona un motor gráfico. El reconocimiento se concentra en la arquitectura del formato y no pretende documentar exhaustivamente cada bit de gameplay.

Se usan cuatro categorías:

- **Hecho comprobado:** observado directamente en una estructura, función o flujo del código local.
- **Valor derivado:** consecuencia matemática o estructural de hechos comprobados; se explicita la fórmula.
- **Hipótesis pendiente:** interpretación razonable que todavía necesita una prueba con mapas o una comparación de ejecución.
- **Propuesta:** decisión de diseño recomendada para un importador nuevo; no describe necesariamente el comportamiento actual de NBlood.

Las referencias `ruta:línea` son relativas a `references/NBlood` y corresponden a esta instantánea. Como ya registra `docs/01-repository-analysis.md`, no se dispone de un hash Git fiable para fijarla.

## 2. Conclusión ejecutiva de viabilidad

**Conclusión:** es técnicamente viable desarrollar un parser independiente y convertir automáticamente la geometría estática principal, pero un exportador puramente geométrico no basta para representar un nivel jugable de Blood.

**Hechos comprobados**

- La geometría base usa las estructuras Build v7 de 40 bytes por sector, 32 por pared y 44 por sprite (`source/build/include/buildtypes.h:38-58`, `:74-94`, `:170-209`).
- Blood envuelve esos datos con la firma `BLM\x1a`, versiones propias, cifrado por bloques y registros extendidos `XSECTOR`, `XWALL` y `XSPRITE` (`source/blood/src/db.cpp:788-1317`).
- Un sector puede ser cóncavo y contener varios contornos; Build diferencia contornos exteriores e interiores por orientación (`source/build/include/editor.h:256-260`) y detecta los bucles mediante las cadenas `point2` (`source/build/src/engine.cpp:14474-14489`).
- Los portales laterales se expresan con pares `nextwall`/`nextsector`, mientras el room-over-room de Blood se arma con sprites marcadores enlazados y desplazamientos entre sectores (`source/blood/src/warp.cpp:43-180`, `source/blood/src/mirrors.cpp:491-535`).
- Puertas, ascensores, sectores rotatorios, deslizantes y de recorrido modifican paredes y planos durante el juego; no son sólo metadatos decorativos (`source/blood/src/triggers.cpp:856-1021`, `:1023-1063`, `:1357-1492`).
- Los identificadores de imagen del mapa no contienen los píxeles. `picnum`/`overpicnum` se resuelven contra archivos ART externos y la semántica de superficie se carga desde `SURFACE.DAT` (`source/blood/src/tile.cpp:87-109`).

Por tanto, el pipeline propuesto debe conservar dos productos separados:

```text
.MAP -> Parser binario -> Intermediate Map Model
                              |              |
                              |              +-> lógica, enlaces, movers y triggers
                              +-> malla estática/dinámica + referencias de materiales
```

La malla estática puede generarse automáticamente. Room-over-room, geometría móvil, sprites con significado de gameplay, animaciones de materiales y el grafo RX/TX requieren una capa de interpretación adicional.

## 3. Relación entre el formato Build y el formato Blood

### 3.1 Núcleo geométrico Build

**Hechos comprobados**

Blood usa los aliases `sectortype = sectortypev7`, `walltype = walltypev7` y `spritetype = spritetypev7` cuando no se activa el formato extendido experimental de EDuke32 (`source/build/include/build.h:330-350`). Sus tamaños serializados son:

| Registro | Tamaño | Responsabilidad geométrica principal |
|---|---:|---|
| `sectortypev7` | 40 bytes | Rango de paredes, alturas/pendientes, superficies de piso y techo, flags y `extra`. |
| `walltypev7` | 32 bytes | Vértice 2D, siguiente vértice, portal lateral, material, flags y `extra`. |
| `spritetypev7` | 44 bytes | Posición 3D, orientación, aspecto visual, sector, tipo y `extra`. |

Las declaraciones completas y sus comentarios de bits están en `source/build/include/buildtypes.h:20-209`.

### 3.2 Envoltura y extensiones Blood

**Hechos comprobados**

El archivo Blood no comienza con el entero `7` de un mapa Build convencional. Empieza con `MAPSIGNATURE`, estructura empaquetada de seis bytes: cuatro bytes de firma y un `int16` de versión (`source/blood/src/db.h:47`, `:249-252`). `dbLoadMap()` exige la firma `BLM\x1a` y acepta familias `0x06xx` y `0x07xx` (`source/blood/src/db.cpp:842-881`).

Cada registro base cuyo campo `extra` sea positivo lleva inmediatamente a continuación un registro Blood de bits:

- sector -> `XSECTOR`;
- pared -> `XWALL`;
- sprite -> `XSPRITE`.

Esto se comprueba en los tres bucles de lectura (`source/blood/src/db.cpp:968-1091`, `:1093-1166`, `:1168-1302`). No son tres tablas X independientes al final del archivo.

**Advertencia comprobada:** las estructuras C++ en memoria no son una especificación binaria segura. Por ejemplo, `db.h` contiene bitfields y punteros de ejecución (`XSPRITE::aiState`), mientras `dbLoadMap()` reconstruye explícitamente el registro desde 56 bytes y omite el valor de puntero almacenado (`source/blood/src/db.h:51-127`, `source/blood/src/db.cpp:1217-1281`). Un parser independiente debe reproducir el orden de bits leído por `BitReader`, no hacer `memcpy(sizeof(XSPRITE))`.

## 4. Estructura binaria del `.MAP`

### 4.1 Orden de bloques

**Hecho comprobado**

El orden consumido por `dbLoadMap()` es:

```text
MAPSIGNATURE                         6 bytes
MAPHEADER                           37 bytes
[MAPHEADER2]                       128 bytes, sólo familia v7
pskyoff[1 << pskybits]               2 bytes por entrada

repetir numsectors:
    sectortypev7                    40 bytes
    [XSECTOR serializado]           si sector.extra > 0

repetir numwalls:
    walltypev7                      32 bytes
    [XWALL serializado]             si wall.extra > 0

repetir numsprites:
    spritetypev7                    44 bytes
    [XSPRITE serializado]           si sprite.extra > 0

CRC-32                               4 bytes
```

Las lecturas están en `source/blood/src/db.cpp:842-1317`; los tamaños Build están en `source/build/include/buildtypes.h:40`, `:74` y `:170`. El escritor confirma la misma intercalación en `dbSaveMap()` (`source/blood/src/db.cpp:1434-1470`, `:1532-1695`).

**Valor derivado**

Para un mapa v7, el inicio de la tabla de cielo queda en:

```text
offset_sky = 6 + 37 + 128 = 171
```

Los offsets siguientes no pueden calcularse sólo con los contadores: dependen de qué registros base tengan `extra > 0` y de los tamaños X declarados en `MAPHEADER2`.

### 4.2 Cabeceras

`MAPHEADER` ocupa 37 bytes porque está bajo `#pragma pack(push, 1)` (`source/blood/src/db.h:47`, `:254-268`). Sus campos comprobados son:

| Offset | Tamaño | Campo en código | Interpretación observada |
|---:|---:|---|---|
| `0x00` | 4 | `at0` | Posición inicial `x`. |
| `0x04` | 4 | `at4` | Posición inicial `y`. |
| `0x08` | 4 | `at8` | Posición inicial `z`. |
| `0x0c` | 2 | `atc` | Ángulo inicial. |
| `0x0e` | 2 | `ate` | Sector inicial. |
| `0x10` | 2 | `at10` | `pskybits`; cantidad de tiles de cielo = `1 << pskybits`. |
| `0x12` | 4 | `at12` | Visibilidad. |
| `0x16` | 4 | `at16` | Campo histórico llamado `song id`; NBlood lo usa también para las marcas `Matt`/`ttaM`. |
| `0x1a` | 1 | `at1a` | `parallaxtype`. |
| `0x1b` | 4 | `at1b` | Revisión del mapa. |
| `0x1f` | 2 | `at1f` | Número de sectores. |
| `0x21` | 2 | `at21` | Número de paredes. |
| `0x23` | 2 | `at23` | Número de sprites serializados. |

La declaración está en `source/blood/src/db.h:254-268` y la asignación a estado de ejecución en `source/blood/src/db.cpp:908-943`.

En familia v7 aparece `MAPHEADER2` de 128 bytes. Contiene 64 bytes iniciales y, en `0x40`, `0x44` y `0x48`, los tamaños serializados de XSPRITE, XWALL y XSECTOR; quedan 52 bytes de relleno (`source/blood/src/db.h:270-276`). `dbSaveMap()` coloca allí el nombre de la aplicación y los tamaños (`source/blood/src/db.cpp:1513-1521`).

### 4.3 Versiones y tamaños extendidos

**Hechos comprobados**

- Se aceptan todas las versiones cuyo byte alto sea `0x06` o `0x07`; otras se rechazan (`source/blood/src/db.cpp:854-881`).
- El escritor de NBlood produce `0x603` para el camino v6 y `0x700` para v7 (`source/blood/src/db.cpp:1473-1484`).
- En v6 los tamaños X son fijos: XSECTOR 60, XSPRITE 56 y XWALL 24 bytes (`source/blood/src/db.cpp:782-786`, `:1000-1007`, `:1121-1128`, `:1208-1215`).
- En v7 se leen esos tamaños desde `MAPHEADER2`, con una aserción de que no superen los máximos conocidos (`source/blood/src/db.cpp:1004-1009`, `:1125-1130`, `:1212-1217`).
- Al terminar, `dbLoadMap()` aplica ajustes de compatibilidad para revisiones v6 menores 0, 1 y 2 (`source/blood/src/db.cpp:1361-1407`).

**Propuesta:** el parser debe aceptar explícitamente sólo combinaciones verificadas, rechazar tamaños negativos o mayores que 60/24/56 y conservar bytes desconocidos cuando el tamaño sea menor o haya campos no interpretados. No debe tratar los `assert` de NBlood como validación suficiente para entrada hostil.

### 4.4 Cifrado y verificación

`dbCrypt()` aplica XOR byte a byte con una clave que se incrementa después de cada byte (`source/blood/src/db.cpp:201-207`):

```text
salida[i] = entrada[i] XOR ((clave_inicial + i) & 0xff)
```

El `& 0xff` es un **valor derivado** de que el resultado se almacena en un `char`; conviene expresarlo de forma explícita en una implementación portable.

**Hechos comprobados para v7**

| Bloque | Clave inicial usada por `dbLoadMap()` |
|---|---|
| `MAPHEADER` | `0x7474614D` (`kMapHeaderNew`) si el campo `at16` leído no parece `0`, `Matt` o `ttaM`. |
| `MAPHEADER2` | `numwalls`. |
| `pskyoff` | `gSkyCount * 2`, es decir, su tamaño en bytes. |
| cada `sectortype` | `gMapRev * sizeof(sectortype)` = `gMapRev * 40`. |
| cada `walltype` | `(gMapRev * 40) OR 0x7474614D`. |
| cada `spritetype` | `(gMapRev * 44) OR 0x7474614D`. |

Referencias: `source/blood/src/db.cpp:44-45`, `:883-887`, `:944-975`, `:1093-1100`, `:1168-1177`.

Los registros X se leen como bitstreams sin una llamada adicional a `dbCrypt()` (`source/blood/src/db.cpp:995-1011`, `:1116-1132`, `:1203-1219`). La firma y la versión tampoco se cifran.

Los enteros se interpretan como little-endian; las ramas `B_BIG_ENDIAN` convierten cabeceras y registros (`source/blood/src/db.cpp:845-847`, `:890-903`, `:976-990`, `:1101-1113`, `:1178-1194`). Los últimos cuatro bytes son un CRC-32 del archivo completo salvo ese mismo CRC; una discrepancia aborta la carga (`source/blood/src/db.cpp:1310-1323`).

**Hipótesis pendiente:** la autodetección de cifrado de `MAPHEADER` por `at16` puede tener casos ambiguos construidos artificialmente. Debe validarse con mapas v6/v7 legítimos y pruebas sintéticas, no suponerse infalible.

## 5. Registros geométricos Build

### 5.1 `Sector`

**Hechos comprobados**

`sectortypev7` contiene:

- `wallptr` y `wallnum`: intervalo contiguo de paredes del sector;
- `ceilingz`/`floorz`;
- `ceilingstat`/`floorstat`;
- `picnum`, `heinum`, shade, paleta y panning independientes para techo y piso;
- visibilidad, tipo/tag y `extra` (`source/build/include/buildtypes.h:40-58`).

Los bits comprobados de `ceilingstat`/`floorstat` incluyen parallax, pendiente, intercambio de ejes, escalado de textura, flips, alineación con la primera pared y variantes enmascaradas (`source/build/include/buildtypes.h:20-36`).

### 5.2 `Wall`

Cada pared almacena el punto inicial `(x,y)`; el extremo es el punto de `wall[point2]`. También contiene `nextwall`, `nextsector`, `cstat`, `picnum`, `overpicnum`, shade, paleta, repetición, panning, tipo/tags y `extra` (`source/build/include/buildtypes.h:74-94`).

`redwallp()` comprueba la invariancia esperada de un portal lateral: `nextwall >= 0` y `nextsector >= 0` (`source/build/include/build.h:1469-1473`). Los flags de pared distinguen bloqueo, alineación inferior, máscara, one-way, translucencia y flips (`source/build/include/buildtypes.h:60-72`, `:147-167`).

**Valor derivado:** una arista compartida se representa dos veces, una por cada sector, con direcciones opuestas y referencias cruzadas. El modelo intermedio puede deduplicar la arista geométrica, pero debe conservar ambas “caras Build” porque pueden tener materiales, flags y panning distintos.

### 5.3 `Sprite`

`spritetypev7` guarda `(x,y,z)`, `ang`, `sectnum`, `statnum`, `picnum`, `cstat`, escala/repetición, offsets, `clipdist`, `owner`, velocidades reutilizadas, `type`, `flags` y `extra` (`source/build/include/buildtypes.h:170-209`).

Los bits de alineación distinguen sprite facing/billboard, wall sprite y floor sprite; también existen one-sided, centrado, bloqueo, translucencia e invisibilidad (`source/build/include/buildtypes.h:96-145`). Por ello, no todos los sprites deben convertirse a un modelo 3D: algunos son planos visuales y otros son marcadores invisibles o entidades de gameplay.

### 5.4 Coordenadas y orientación

De acuerdo con `docs/02-simulation-fundamentals.md`, las coordenadas son enteras, `z` tiene una escala 16 veces más fina y crece hacia abajo; una vuelta son 2048 unidades angulares.

**Valores derivados**

```text
x_B = x_raw
y_B = y_raw
z_B = z_raw / 16
grados = ang_raw * 360 / 2048
```

`B` es una unidad Build isotrópica de análisis, no un metro. Para un espacio moderno con vertical positiva hacia arriba, una transformación abstracta posible es:

```text
X =  x_raw * S
Y = -(z_raw / 16) * S
Z =  y_raw * S
```

`S` queda deliberadamente sin fijar. Esta conversión es una **propuesta**, y su handedness/orientación final debe comprobarse con un mapa asimétrico y marcadores de ángulo conocidos.

## 6. Pisos, techos y pendientes

### 6.1 Planos horizontales y slopes

Sin el bit 1 (`stat & 2`), la altura es simplemente `ceilingz` o `floorz`. Con pendiente, Build toma como eje de referencia la primera pared del sector y calcula (`source/build/src/engine.cpp:14295-14353`):

```text
d = wall[point2].xy - wall[wallptr].xy
longitud_escalada = |d| * 32
cruz = d.x * (y - wall0.y) - d.y * (x - wall0.x)
z(x,y) = z_base + heinum * cruz / longitud_escalada
```

La expresión es una formulación matemática equivalente del camino normal de `scale()`; la implementación de compatibilidad puede introducir detalles de redondeo entero. Un importador de geometría puede evaluar el plano en cada vértice usando esta fórmula, pero un modo de fidelidad debería reproducir el redondeo de Build o comparar contra `getzsofslope()`.

### 6.2 Triangulación propuesta

**Propuesta**

1. Reconstruir todos los bucles del intervalo `[wallptr, wallptr + wallnum)` siguiendo `point2` y validar que cierren dentro del sector.
2. Clasificar el contorno exterior y los huecos por orientación Build; el editor documenta clockwise como exterior y counter-clockwise como interior (`source/build/include/editor.h:256-260`).
3. Normalizar orientación sólo dentro del triangulador, conservando el orden original en el modelo fuente.
4. Triangular el polígono 2D con huecos mediante un algoritmo robusto que acepte concavidad.
5. Evaluar `z(x,y)` de piso o techo en cada vértice generado. Invertir el winding de una de las dos superficies para orientar sus normales al volumen visible.
6. Mantener índices de procedencia `sectorId`, `surfaceKind` y paredes fuente para depuración y reconstrucción de UV.

`map2stl` aporta una prueba de concepto: `sect2trap()` descompone la sección en trapezoides y luego emite triángulos, evaluando la pendiente en cada vértice (`source/tools/src/map2stl.cpp:83-158`, `:259-299`). No obstante, no debe copiarse sin revisar licencia ni asumirse que cubre toda la semántica Blood.

**Casos a rechazar o diagnosticar:** bucles abiertos, `point2` fuera de rango, menos de tres vértices, aristas de longitud cero, autointersecciones y pendientes cuya primera pared sea degenerada.

## 7. Paredes, portales y geometría compleja

### 7.1 Generación de paredes

**Propuesta derivada de la representación comprobada**

- Pared sin `nextsector`: generar el paño entre techo y piso del sector, evaluando ambos planos en los dos extremos.
- Pared con portal: no cerrar todo el paño. Generar, cuando existan, el tramo superior entre los techos de ambos sectores y el inferior entre ambos pisos. Las alturas deben evaluarse en cada extremo porque cualquiera de los cuatro planos puede estar inclinado.
- Si la pared está enmascarada, generar además una superficie media separada usando `overpicnum`, con sus flags de one-way/translucencia.
- Procesar cada par de portal una sola vez para la malla física, pero preservar materiales/flags direccionales por lado.
- Recortar o subdividir un quad cuando los planos se cruzan a lo largo de la arista. `map2stl::wallclip()` muestra que este caso puede producir triángulos en lugar de un quad (`source/tools/src/map2stl.cpp:192-228`, `:301-335`).

### 7.2 Concavidad, huecos y límites de la representación

**Hechos comprobados**

- El motor itera todas las paredes del sector y usa `point2` para cada segmento (`source/build/src/engine.cpp:1838-1849`).
- `loopnumofsector()` incrementa el número de bucle cuando una cadena vuelve a un índice anterior (`source/build/src/engine.cpp:14474-14489`).
- El editor reconoce explícitamente bucles exteriores e interiores (`source/build/include/editor.h:256-275`).

**Conclusión derivada:** un sector puede representar polígonos cóncavos y huecos mediante múltiples bucles. No puede representar dentro de un único sector un piso no plano, un techo no plano ni un overhang arbitrario: cada superficie del sector es un plano. La complejidad se construye subdividiendo sectores, superponiéndolos en XY, usando sprites y usando enlaces verticales.

**Hipótesis pendiente:** mapas dañados o creados por herramientas no originales pueden violar el winding esperado aun cuando NBlood los tolere. La clasificación debe combinar orientación, contención y diagnósticos, no depender sólo del signo del área.

## 8. Room-over-room y enlaces entre sectores

**Hechos comprobados**

- Los tipos de sprite `kMarkerLowLink`, `kMarkerUpLink`, agua, stack y goo están definidos en `source/blood/src/common_game.h:211-225`.
- `warpInit()` llena `gUpperLink`/`gLowerLink`, oculta los marcadores y empareja upper/lower cuyo `XSPRITE.data1` coincida; el vínculo recíproco se guarda en `sprite.owner` (`source/blood/src/warp.cpp:43-180`).
- `CheckLink()` cambia el sector y traslada las coordenadas por la diferencia entre ambos marcadores al cruzar el plano enlazado (`source/blood/src/warp.cpp:183-210`, y continuación en la misma función).
- El render de ROR construye offsets `(x,y,z)` entre los dos marcadores y prepara pares de superficie floor/ceiling (`source/blood/src/mirrors.cpp:491-535`); además recorre pilas verticales aplicando esos offsets (`source/blood/src/mirrors.cpp:741-774`).

**Conclusión:** ROR no debe inferirse como una simple vecindad de paredes. Es un portal vertical explícito entre dos sectores, con una transformación de traslación definida por marcadores.

**Propuesta:** el modelo intermedio debe conservar un `VerticalLink` con sector origen/destino, superficie de cruce, tipo (link/water/stack/goo), IDs de marcadores, desplazamiento y dirección. Para una malla de visualización pueden colocarse copias en un espacio 3D coherente; para gameplay debe mantenerse el portal y su transformación. No se debe fusionar irrevocablemente una pila ROR en una sola malla mundial.

**Hipótesis pendiente:** hay que comprobar con mapas reales si todos los pares ROR pueden incrustarse globalmente sin ciclos de traslación inconsistentes. Un importador debe detectar ciclos y no asumirlo.

## 9. Registros extendidos Blood

### 9.1 Principio de serialización

Los tamaños máximos en disco son 60 bytes para XSECTOR, 24 para XWALL y 56 para XSPRITE (`source/blood/src/db.cpp:782-786`). `dbLoadMap()` consume campos con anchos explícitos y orden LSB-first administrado por `BitReader`: `readBit()` avanza del bit 0 al 7 de cada byte y `readUnsigned()` coloca el primer bit en el bit 0 del resultado (`source/blood/src/common_game.h:936-979`). La lista completa y autoritativa está en:

- XSECTOR: `source/blood/src/db.cpp:1010-1089`;
- XWALL: `source/blood/src/db.cpp:1130-1164`;
- XSPRITE: `source/blood/src/db.cpp:1217-1281`.

**Propuesta:** implementar lectores de campos explícitos y pruebas de vectores binarios. No depender del layout ABI de los bitfields declarados en `db.h`.

### 9.2 `XSECTOR`

**Hechos comprobados**

Agrupa, entre otros:

- estado y progreso `state`/`busy`;
- `txID`, `rxID`, `command`, trigger on/off, tiempos y curvas;
- luz, shade y panning;
- underwater, depth, wind y daño;
- eventos enter/push/exit/wall-push;
- alturas OFF/ON de techo y piso;
- `marker0`/`marker1`, crush, bobbing y bloqueo (`source/blood/src/db.h:129-213`).

Estas alturas y marcadores son esenciales para geometría móvil; no deben descartarse después de generar la malla inicial.

### 9.3 `XWALL`

Incluye estado/busy, `data`, RX/TX/command, tiempos, panning animado, flags de push/vector/touch, bloqueo y fracciones de panning (`source/blood/src/db.h:215-247`). Es principalmente lógica y animación de superficie, no una nueva primitiva geométrica.

### 9.4 `XSPRITE`

Incluye estado/busy, RX/TX/command, tiempos, filtros de dificultad/modo, triggers de push/vector/impact/pickup/touch/sight/proximity, cuatro campos `data`, vida, destino de IA y temporizadores (`source/blood/src/db.h:51-127`). En disco, varios campos de ejecución se leen pero luego se normalizan; por ejemplo `aiState` queda `NULL` después de saltar 32 bits (`source/blood/src/db.cpp:1274-1280`).

**Conclusión:** un importador de mapas debe conservar los valores de autoría, pero no convertir ciegamente estado transitorio o punteros serializados en componentes modernos.

## 10. Entidades, texturas y materiales

### 10.1 Ubicación y orientación de entidades

**Hechos comprobados**

La colocación está en `spritetype`: posición, sector, ángulo, `picnum`, repeticiones, offsets, alineación y tipo. `warpInit()` usa exactamente posición, sector y ángulo de sprites de inicio para crear zonas de spawn (`source/blood/src/warp.cpp:61-109`). Los marcadores ROR y de movimiento también son sprites, aunque sean invisibles en juego.

**Propuesta de clasificación**

1. Marcadores/editor: conservar como nodos lógicos, no renderizar.
2. Actores, ítems y objetos: convertir a instancias de entidad con transform y tipo Blood.
3. Facing sprites: billboard visual opcional.
4. Wall/floor sprites: planos geométricos con material y flags.
5. Decoración que tenga sustituto 3D futuro: conservar simultáneamente el sprite fuente y una referencia de reemplazo todavía no resuelta.

### 10.2 Identificación de materiales

**Hechos comprobados**

- Piso/techo: `floorpicnum`/`ceilingpicnum`, shade, paleta y panning.
- Pared: `picnum`; pared enmascarada: `overpicnum`; además shade, paleta, repeats y panning.
- Sprite: `picnum`, shade, paleta, repeats y offsets (`source/build/include/buildtypes.h:40-58`, `:74-94`, `:170-209`).
- Los tiles se cargan de `TILES%03i.ART`; `SURFACE.DAT` llena `surfType[]` y `VOXEL.DAT` aporta asociaciones de voxel (`source/blood/src/tile.cpp:83-109`).
- El arranque de nivel carga las tablas de paleta después del mapa (`source/blood/src/blood.cpp:722-723`).

**Conclusión:** el `.MAP` por sí solo identifica tiles y parámetros de aplicación, pero no contiene la imagen, la paleta completa ni la clase física de superficie. Un convertidor de geometría puede emitir `MaterialRef(tileId, palette, shade, ...)`; para producir texturas necesita archivos de una copia legítima del juego.

**Hipótesis pendiente:** la reproducción exacta de UV exige contrastar los flags de alineación, tamaño real de cada tile ART, repeats, panning, offsets y las reglas de parallax con mapas sintéticos. `map2stl` no exporta materiales y no valida esta parte.

## 11. RX/TX, triggers y eventos

**Hechos comprobados**

- `XSECTOR`, `XWALL` y `XSPRITE` tienen `rxID`, `txID` y `command` (`source/blood/src/db.h:60-68`, `:134-145`, `:218-229`).
- `evInit()` recorre sectores, paredes y sprites con `rxID > 0`, construye `rxBucket`, lo ordena por canal y llena `bucketHead` para canales 0..1023 (`source/blood/src/eventq.cpp:261-324`).
- `evSend()` trata algunos canales reservados y después entrega el evento a los objetos del bucket del `rxId` (`source/blood/src/eventq.cpp:352-441`, `:498-524`).
- Los canales de usuario documentados van de 100 a 1023; existen canales reservados por debajo y extensiones NBlood por separado (`source/blood/src/eventq.h:26-71`).
- Los triggers de sector/pared/sprite llaman `evSend()` con su `txID` y comando según estado y flags (`source/blood/src/triggers.cpp:100-153`).

**Propuesta:** representar esta capa como un grafo dirigido separado de la malla:

```text
TriggerSource(objectId, condition, command, txChannel)
Channel(channelId)
Receiver(objectId, rxChannel)
```

El grafo debe conservar comandos, tiempos, curvas, llaves, estado inicial y condiciones. No conviene materializar una arista por cada emisor/receptor hasta después de resolver canales reservados y reglas de dispatch.

**Hipótesis pendiente:** el primer importador puede visualizar y validar el grafo sin ejecutarlo. La equivalencia jugable completa exige documentar posteriormente cada `command`, tipo de objeto y callback; queda fuera de este reconocimiento.

## 12. Puertas y geometría móvil

**Hechos comprobados**

- Los tipos de sector incluyen movimiento Z, path, rotate-step, slide y rotate (`source/blood/src/common_game.h:467-475`).
- `PropagateMarkerReferences()` convierte sprites `Off`, `On`, `Axis` y `WarpDest` en `XSECTOR.marker0/marker1` según `sprite.owner` (`source/blood/src/db.cpp:680-715`).
- `TranslateSector()` parte de `baseWall`, interpola traslación/rotación y llama `DragPoint()`; en modos marcados puede mover sólo paredes señaladas por bits de `cstat` (`source/blood/src/triggers.cpp:856-928`).
- `ZTranslateSector()` interpola `offFloorZ/onFloorZ` y `offCeilZ/onCeilZ`, y desplaza sprites soportados por el piso (`source/blood/src/triggers.cpp:1023-1063`).
- `HDoorBusy`, `RDoorBusy`, `StepRotateBusy` y `PathBusy` actualizan la geometría usando marcadores y `busy` de 0 a 65536 (`source/blood/src/triggers.cpp:1357-1492`).
- `trProcessBusy()` avanza cada mover y luego ejecuta `ProcessMotion()` y `AlignSlopes()` (`source/blood/src/triggers.cpp:2091-2121`).

**Conclusión:** “hornear” todos los sectores en una malla estática perdería puertas, ascensores, trenes/plataformas y partes móviles. Algunos movimientos son rígidos; los sectores marcados pueden deformar sólo un subconjunto de vértices, por lo que no todo mover se reduce a un único transform.

**Propuesta:** el modelo intermedio debe distinguir:

- geometría estática;
- `RigidSectorMover` para traslación/rotación completa;
- `PlaneMover` para techo/piso;
- `VertexSubsetMover` para paredes marcadas;
- `PathMover` para secuencias entre marcadores;
- estado lógico y curva temporal separados de la malla base.

La clasificación exacta debe derivarse de `sector.type`, `XSECTOR`, marcadores y flags de pared, conservando siempre el estado fuente para permitir correcciones.

## 13. Flujo real de `dbLoadMap()`

**Hechos comprobados**

El flujo relevante es:

1. Limpia arrays de sprites, velocidades y estructuras X (`source/blood/src/db.cpp:788-807`).
2. Localiza el recurso MAP y lee firma/versión (`:813-881`).
3. Lee/descifra `MAPHEADER`, extrae posición inicial y contadores y reinicia las freelists X (`:883-943`).
4. Lee `MAPHEADER2` v7 y cielo (`:944-967`).
5. Lee sectores + XSECTOR, paredes + XWALL y sprites + XSPRITE (`:968-1309`).
6. Verifica CRC (`:1310-1324`).
7. Propaga marcadores, aplica compatibilidad v6, actualiza reachability y termina (`:1325-1419`).

`qloadboard()` es sólo un adaptador hacia `dbLoadMap()` (`source/blood/src/db.cpp:1790-1795`).

La carga jugable continúa fuera de esa función: `StartLevel()` llama `dbLoadMap()`, ajusta filtros de dificultad/modo, calcula el spawn sobre el piso e inicializa efectos, warp, actores, eventos y triggers (`source/blood/src/blood.cpp:678-799`).

**Conclusión:** el parser independiente debe terminar en un modelo sin mutaciones de gameplay. La resolución de marcadores, ROR, eventos y movers debe ser una fase semántica posterior y reproducible, no un efecto lateral oculto de la lectura binaria.

## 14. Modelo intermedio independiente del motor

**Propuesta**

```text
MapDocument
  sourceMetadata
    signature, version, revision, crc32
    startTransform, startSector
    visibility, parallaxType, skyOffsets
    raw/unknown bytes and diagnostics

  sectors[]: SectorRecord
    id, sourceWallRange, loops[]
    floor: PlaneSurface
    ceiling: PlaneSurface
    baseTags, extra: BloodSectorLogic?

  walls[]: WallSideRecord
    id, startVertex2D, point2
    oppositeWall?, adjacentSector?
    primaryMaterial, overlayMaterial?
    flags, baseTags, extra: BloodWallLogic?

  entities[]: MapEntity
    id, transformRaw, sectorId
    visual: SpriteVisual?
    bloodType, status, owner, flags
    extra: BloodSpriteLogic?

  materials[]: MaterialRef
    tileId, palette, shade
    repeat, pan, flip, alignment, translucency
    externalAssetStatus

  horizontalPortals[]: WallPortal
  verticalLinks[]: VerticalLink
  movers[]: GeometryMover
  eventGraph: channels, sources, receivers
```

Principios recomendados:

- IDs estables separados de índices de arrays de ejecución.
- Campos raw exactos junto con valores normalizados; nunca perder `cstat`, tags o bytes desconocidos.
- Coordenadas fuente enteras y una vista convertida de precisión doble. La conversión a unidades del motor debe ser configurable.
- Topología, presentación y gameplay en capas diferentes.
- Errores estructurales como diagnósticos con offset de archivo e ID de objeto.
- Una versión de esquema propia para evolucionar el modelo sin cambiar el parser binario.

## 15. Pipeline independiente propuesto

### Fase A: lectura segura

1. Verificar longitud mínima, firma y familia de versión.
2. Leer `MAPHEADER` con little-endian y detección controlada de cifrado.
3. Validar contadores, `pskybits`, tamaños X y aritmética de offsets antes de reservar memoria.
4. Leer y descifrar cada bloque; decodificar X por bits.
5. Verificar que queden exactamente cuatro bytes y comprobar CRC.

### Fase B: normalización y validación

1. Validar rangos de `wallptr/wallnum`, `point2`, `nextwall`, `nextsector`, `sectnum` y `extra`.
2. Reconstruir bucles y pares de portales.
3. Resolver referencias X por el registro base, no confiar sólo en `reference` serializado.
4. Identificar marcadores, ROR, canales y movers sin modificar la fuente.
5. Emitir diagnósticos y conservar objetos no reconocidos.

### Fase C: generación geométrica

1. Triangular piso/techo por sector con soporte de huecos.
2. Generar paredes sólidas y spans superior/inferior de portales.
3. Generar superficies enmascaradas y wall/floor sprites en capas separadas.
4. Separar lotes por material y por movilidad; no fusionar vértices a través de límites semánticos.
5. Producir colisión a partir de topología/flags, no necesariamente de la malla renderizada.

### Fase D: producto lógico

Exportar entidades, ROR, movers y grafo de eventos como datos, sin exigir todavía un runtime concreto. Esto permite inspeccionar un nivel aunque el futuro motor sólo consuma inicialmente la malla estática.

## 16. Qué puede automatizarse y qué necesita interpretación

| Área | Conversión automática razonable | Interpretación adicional necesaria |
|---|---|---|
| Pisos/techos | Topología, pendientes, shade/pal/panning como metadata. | Parallax, animación y equivalencia visual exacta. |
| Paredes | Paños sólidos, aberturas de portal, superficies enmascaradas. | UV exactas, one-way, translucencia y efectos especiales. |
| Sprites | Transform, alineación, tile y tamaño visual. | Reemplazo por modelo, clase de entidad y comportamiento. |
| Materiales | Referencias a tile/paleta y parámetros. | Extracción legítima de ART, paletas, animación y materiales PBR. |
| ROR | Detección de pares y offsets. | Embedding visual, recursión, ciclos y comportamiento de agua/goo. |
| Movers | Detección y descripción de endpoints/marcadores. | Runtime fiel, colisión dinámica, deformación y sincronía de eventos. |
| RX/TX | Construcción del grafo por canales. | Semántica completa de comandos/callbacks. |
| Gameplay | Conservación de tipos, flags y X records. | Traducción a componentes y reglas futuras. |

## 17. Herramientas de exportación existentes

### 17.1 `map2stl`

**Hechos comprobados**

`source/tools/src/map2stl.cpp` existe y figura como herramienta en `GNUmakefile:457`. Su ayuda declara `Build .MAP (v7)` (`map2stl.cpp:399-411`). `loadmap()` exige que los primeros cuatro bytes sean el entero little-endian `7`, salta a offset 20 y lee estructuras Build v7 sin la envoltura Blood (`map2stl.cpp:344-395`).

Por ello, **no puede cargar directamente un `.MAP` Blood** cuya cabecera comienza `BLM\x1a`. Tampoco procesa X records, sprites, materiales, triggers, ROR ni movers. Sí demuestra:

- descomposición de sectores cóncavos en trapezoides (`map2stl.cpp:83-158`);
- evaluación de slopes (`:77-80`, `:364-390`);
- construcción de paredes entre planos y clipping de casos cruzados (`:160-228`, `:301-335`).

**Conclusión:** es una referencia algorítmica útil y una posible herramienta de comparación para mapas Build v7 sintéticos, no una base funcional suficiente para el importador Blood.

## 18. Validación recomendada

### 18.1 Mapas sintéticos

Crear con una herramienta autorizada, sin incluir assets propietarios en el repositorio cuando no corresponda:

1. Sector rectangular horizontal, con coordenadas y winding conocidos.
2. Sector cóncavo.
3. Sector con un hueco y varios bucles.
4. Dos sectores unidos por portal con pisos/techos iguales.
5. Portal con distintas alturas en ambos lados.
6. Piso inclinado, techo inclinado y ambos inclinados.
7. Pared masked/one-way/translucent y wall/floor sprites.
8. Coordenadas negativas y límites razonables de rango.
9. Par de ROR con offset no nulo; agua, stack y goo por separado.
10. Puerta Z, slide, rotate, marked y path.
11. Cadena RX/TX mínima, múltiples receptores y canales reservados.
12. Variantes v6 y v7, cabecera cifrada y CRC incorrecto.
13. Archivos malformados: índices fuera de rango, bucle abierto, pared degenerada y tamaño X inválido.

Cada caso debe comparar: modelo parseado, conteo/topología de triángulos, alturas calculadas, normales, portales, entidades y diagnósticos.

### 18.2 Mapas originales obtenidos legítimamente

**Hecho comprobado:** NBlood indica que el usuario debe aportar desde Blood 1.21 `BLOOD.RFF`, `SURFACE.DAT`, `TILES*.ART` y otros datos; los mapas de Cryptic Passage también se copian desde la instalación del juego (`README.md:7-29`).

Usar localmente una selección de mapas legítimos para validar:

- variedad real de versiones/revisiones y tamaños X;
- concavidad, huecos y geometría degenerada tolerada;
- ROR anidado y offsets;
- combinación de pendientes con portales;
- puertas y sectores móviles reales;
- catálogo de tipos de sprites, canales y comandos;
- mapeo de tiles, paletas, repeats y panning;
- estabilidad del CRC y equivalencia con la carga de NBlood.

No deben incorporarse esos `.MAP`, ART ni otros datos originales al repositorio ni a fixtures redistribuibles sin autorización.

## 19. Riesgos y limitaciones

- **Escala física:** no hay equivalencia canónica a metros. `S` debe permanecer configurable.
- **UV/materiales:** el mapa no basta; se necesitan dimensiones de ART, paletas y reglas Build.
- **ROR:** una malla mundial única puede ser imposible o inconveniente ante ciclos y offsets.
- **Movers:** la geometría marcada puede deformarse; no todo sector móvil es un rigid body.
- **Fidelidad numérica:** slopes, panning y transforms usan enteros/fijo; float puede introducir diferencias en bordes.
- **Datos históricos:** v6 tiene conversiones posteriores a la lectura.
- **Extensiones:** NBlood reconoce revisiones modernas opcionales en el minor de v7 (`source/blood/src/db.cpp:858-873`, `:1286-1300`). Conforme a `docs/Agents.md`, deben detectarse y diagnosticarse, pero quedan fuera del objetivo Blood 1.21 hasta aprobación.
- **Entrada hostil:** `dbLoadMap()` fue escrito para datos de juego; un conversor independiente necesita límites, overflow checks y errores recuperables más estrictos.

## 20. Licencias y restricciones

**Hechos comprobados**

- `db.cpp` y `db.h`, que contienen la carga Blood y las estructuras X, declaran GPL versión 2 (`source/blood/src/db.cpp:1-21`, `source/blood/src/db.h:1-20`); el texto de la licencia está en `source/blood/gpl-2.0.txt`.
- El código Build del repositorio tiene términos propios en `source/build/buildlic.txt`: derivados sólo por Internet, gratuitos/no comerciales, con avisos y copia de la licencia; el uso comercial requiere un acuerdo.
- `map2stl.cpp` no contiene en su cabecera visible una licencia específica, aunque la ayuda atribuye la herramienta a Ken Silverman (`source/tools/src/map2stl.cpp:399-404`). No debe suponerse por ello que sea código sin restricciones.
- NBlood no entrega los datos originales: su README exige que el usuario aporte una copia de Blood 1.21 y enumera RFF, ART y `SURFACE.DAT` (`README.md:7-29`).

**Implicaciones prudentes, no asesoramiento legal**

- Copiar o adaptar código de `db.cpp`, `BitReader`, las fórmulas Build o `map2stl` puede crear obligaciones GPL, Build o ambas, según la procedencia concreta.
- Un parser independiente debe escribirse desde una especificación documentada y pruebas propias, sin copiar código restringido. Que una reimplementación sea jurídicamente independiente es una **hipótesis legal que requiere revisión profesional**, no una conclusión técnica de este informe.
- Los números de tile, nombres de tipos y hechos del formato pueden documentarse, pero los assets y mapas originales no deben redistribuirse por defecto.
- Una malla exportada que incorpore texturas o reproduzca sustancialmente un mapa original puede seguir estando sujeta a derechos sobre los datos del juego. La herramienta debería operar sobre archivos aportados por el usuario y separar exportación geométrica de extracción de assets.
- Antes de reutilizar cualquier código de `source/build/` o `source/tools/`, debe realizarse una auditoría archivo por archivo; la ubicación en el mismo repositorio no garantiza una licencia uniforme.

## 21. Próximos pasos de investigación, sin implementación

1. Crear una especificación de bits completa y versionada para XSECTOR/XWALL/XSPRITE a partir de los `BitReader`, con offsets de bit verificados.
2. Documentar UV Build para pisos, techos, paredes y sprites usando mapas sintéticos.
3. Construir un corpus de hashes y métricas de mapas legítimos que no redistribuya sus bytes.
4. Validar slopes y triangulación contra consultas de NBlood en puntos y portales difíciles.
5. Catalogar tipos de sector/marcador utilizados por Blood 1.21 y separar extensiones NBlood.
6. Auditar licencias de las unidades concretas que pudieran inspirar algoritmos del futuro importador.

La recomendación arquitectónica final es mantener el parser binario pequeño y verificable, producir un modelo intermedio sin pérdidas y colocar triangulación, materiales, ROR, movers y gameplay en transformaciones posteriores independientes. Esa separación permite avanzar hacia una representación 3D moderna sin confundir geometría visible con las reglas que hacen que el mapa sea jugable.
