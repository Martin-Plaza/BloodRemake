# Fundamentos de la simulación de Blood 1.21

## 1. Alcance, fuente y categorías de certeza

Este documento investiga los fundamentos temporales y espaciales de Blood 1.21 usando la instantánea local `references/NBlood` como referencia técnica. Se leyó también `docs/Agents.md`: el objetivo de compatibilidad es Blood 1.21 y las extensiones NBlood quedan fuera salvo aprobación. Por eso se priorizan los caminos vanilla y se señalan las ramas específicas del port cuando afectan la interpretación.

No se modificó ni ejecutó NBlood, no se instalaron dependencias y no se selecciona un motor gráfico.

Se usan tres categorías:

- **Hecho comprobado:** constante, tipo, fórmula, orden de llamadas o comentario verificable en el código.
- **Valor derivado:** resultado matemático obtenido a partir de hechos comprobados. Se documentan fórmula y supuestos.
- **Hipótesis pendiente:** interpretación que requiere medición contra Blood 1.21/NBlood en ejecución o inspección adicional de datos originales.

Las referencias `ruta:línea` corresponden a la instantánea local. No se dispone de un hash Git fiable por la limitación ya registrada en `docs/01-repository-analysis.md`.

## 2. Resumen ejecutivo

**Hechos comprobados**

- Build mantiene un reloj de **120 pulsos por segundo**: `CLOCKTICKSPERSECOND = 120` (`source/build/include/build.h:114`) y la documentación del motor especifica `seconds = totalclock / 120` (`build.h:1185-1191`).
- Blood avanza la simulación en pasos de **4 pulsos de reloj**: `kTicRate = 120`, `kTicsPerFrame = 4` (`source/blood/src/common_game.h:83-85`). Por tanto, la frecuencia nominal es **30 pasos de simulación por segundo** y `dt = 1/30 s`.
- El tick es fijo y separado del render. La cola de entrada se agenda con `gNetFifoClock += 4`, se ejecuta `ProcessFrame()` y el dibujo ocurre en otra rama del bucle (`source/blood/src/blood.cpp:1902-1960`).
- Las posiciones son enteros de 32 bits. `x` e `y` están en unidades horizontales Build; `z` tiene 4 bits fraccionales respecto de ellas. La documentación dice que `z` está desplazada 4 bits (`source/build/doc/buildinf.txt:217-222`) y `sepdist()` compara `dz >> 4` con `dx/dy` (`source/build/include/common.h:126-132`).
- El eje `z` crece hacia abajo: las caídas suman velocidad `z`, mientras saltar asigna una velocidad negativa (`actor.cpp:4600-4631`, `player.cpp:1746-1754`).
- Una vuelta completa tiene 2048 unidades angulares (`kAng360 = 2048`, `common_game.h:529-539`), con ángulos crecientes en sentido horario según la documentación del formato (`buildinf.txt:220-222`).
- Blood conserva velocidades globales enteras de 32 bits separadas de `spritetype`: `xvel[]`, `yvel[]`, `zvel[]` (`source/blood/src/db.cpp:54-60`). El desplazamiento horizontal usa `vel >> 12`; el vertical usa `zvel >> 8` sobre un `z` que está escalado por 16 (`actor.cpp:4456-4469`, `:4594-4595`).
- El jugador y los enemigos normales pasan por `MoveDude()`. La entrada del jugador se procesa antes de ese movimiento; la IA añade su aceleración después, al final de `actProcessSprites()` (`blood.cpp:1140-1159`, `actor.cpp:5861-5942`).

## 3. Frecuencia de actualización y tiempo real

### 3.1 Los tres contadores temporales relevantes

| Contador/constante | Semántica comprobada | Avance nominal |
|---|---|---:|
| `totalclock` | Reloj de Build inicializado a 120 Hz (`build.h:1185-1188`, `blood.cpp:1801`). | 120 unidades/s |
| `gFrameClock` | Tiempo lógico Blood usado por eventos; `evProcess(gFrameClock)` y luego suma `kTicsPerFrame` (`blood.cpp:1155-1172`). | +4/paso = 120 unidades/s |
| `gFrame` | Número de pasos de simulación; suma uno al final de `ProcessFrame()` (`blood.cpp:1171`). | 30/s |
| `gLevelTime` | Contador de pasos de nivel; suma uno por `ProcessFrame()` (`blood.cpp:1170`). La interfaz lo divide por `kTicsPerSec = 30` (`view.cpp:1344-1346`). | 30/s |

**Valor derivado**

```text
simulation_hz = kTicRate / kTicsPerFrame = 120 / 4 = 30 Hz
dt            = 1 / 30 = 0,033333... s
```

El nombre `kTicsPerSec` puede inducir a error: su valor es `120/4 = 30` y representa pasos lógicos por segundo, mientras `kTicRate`/`totalclock` usan 120 unidades por segundo (`common_game.h:83-85`).

### 3.2 Agendado, catch-up e interpolación

**Hechos comprobados**

- El bucle comprueba `totalclock >= gNetFifoClock`; cada paquete lógico incrementa `gNetFifoClock` en 4 y puede ejecutar varios `ProcessFrame()` si hay entradas acumuladas (`blood.cpp:1916-1940`).
- El render no define el `dt` de gameplay. `viewDrawScreen()` se llama después del procesamiento y está sujeto a `engineFPSLimit()` (`blood.cpp:1951-1960`).
- La vista calcula una fracción de interpolación a partir de `totalclock`, `gNetFifoClock` y `kTicsPerFrame` (`source/blood/src/view.cpp:3545`). Esa interpolación es visual; no cambia el paso lógico de 30 Hz.
- Eventos y secuencias usan la escala de 120: `evProcess(gFrameClock)` y `seqProcess(4)` (`blood.cpp:1155-1157`). Estados de IA y temporizadores restan 4 por paso (`ai.cpp:1385`, entre otros).
- Al pausar, el bucle evita avanzar predicción/simulación normal (`blood.cpp:1909`, `ProcessFrame()` también retorna en `blood.cpp:1133-1139`).

**Conclusión comprobada:** una reproducción fiel necesita un núcleo lógico de paso fijo a 30 Hz o una emulación equivalente que preserve exactamente el orden y las cantidades por paso. Renderizar a otra frecuencia es compatible con el diseño de referencia si se interpola la presentación.

### 3.3 Frecuencia interna de IA

**Hechos comprobados**

- `aiProcessDudes()` se llama cada paso de simulación (`actor.cpp:5941`). La función de movimiento del estado se ejecuta cada vez (`ai.cpp:1393-1394`).
- La función de pensamiento se escalona por sprite y sólo se ejecuta cuando `(gFrame & 3) == (nSprite & 3)` (`ai.cpp:1396-1397`).

**Valor derivado:** cada enemigo piensa nominalmente a `30/4 = 7,5 Hz`, aunque su función de movimiento y temporizadores se actualizan a 30 Hz.

## 4. Sistema de coordenadas y unidades espaciales

### 4.1 Convención Build

**Hechos comprobados**

- `spritetype` contiene `int32_t x, y, z`, `int16_t ang`, sector/estado y escalas de sprite (`source/build/include/buildtypes.h:170-209`).
- Las paredes almacenan puntos `x,y`; sectores almacenan `ceilingz/floorz` (`source/build/doc/buildinf.txt:251-266`, `:294-306`).
- Los `z` del mapa tienen 4 bits adicionales (`buildinf.txt:217-222`). `sepdist()` normaliza `dz` con `>> 4` antes de combinarlo con `dx` y `dy` (`source/build/include/common.h:126-132`).
- `z` positivo apunta hacia abajo: el suelo suele tener mayor `z` que el techo, la gravedad incrementa `zvel` y el salto usa `zvel < 0`.
- El formato documenta los ángulos como `0..2047`, en sentido horario (`buildinf.txt:220-222`). Las fórmulas de movimiento son `x += cos(angle)`, `y += sin(angle)` (`source/build/doc/buildinf.txt:530-540`), por lo que `0` apunta a `+x` y `512` a `+y`.

### 4.2 Unidad espacial normalizada para análisis

Para comparar los tres ejes sin seleccionar unidades físicas, este informe define una unidad auxiliar:

```text
B = “unidad Build isotrópica”
x_B = x_raw
y_B = y_raw
z_B = z_raw / 16
```

Esta normalización es un **valor derivado** directamente de `z >> 4`; no afirma que una unidad `B` sea un metro, centímetro o unidad de ningún motor futuro.

Para un sistema moderno con eje vertical positivo hacia arriba, una conversión abstracta posible sería:

```text
horizontal = (x_raw, y_raw) * S
vertical   = -(z_raw / 16) * S
```

donde `S` es una escala física todavía sin validar. El intercambio o signo de los ejes horizontales depende de la convención del motor elegido y queda fuera de esta fase.

### 4.3 No existe una conversión métrica canónica comprobada

**Hecho comprobado:** las fuentes inspeccionadas no definen “1 unidad Build = N metros”.

Puede expresarse cualquier magnitud de forma paramétrica:

```text
distancia_m = distancia_B * S_metros_por_B
velocidad_m_s = velocidad_B_s * S_metros_por_B
aceleración_m_s2 = aceleración_B_s2 * S_metros_por_B
```

**Hipótesis ilustrativa, no calibración:** si se decidiera que la altura de ojos de pie (`352 B`, §6.2) representa `1,70 m`, entonces `S = 1,70/352 = 0,0048295 m/B`. Esta elección haría que otras magnitudes clásicas parezcan exageradas (por ejemplo, el `walldist` del jugador sería `~0,927 m` y la carrera ideal `~27,8 m/s`). Esto demuestra que no conviene deducir una escala física sólo de la cámara; hace falta medir geometría, colisiones y movimiento contra mapas originales.

## 5. Posiciones, velocidades, ángulos y punto fijo

### 5.1 Posición y velocidad

**Hechos comprobados**

- Posición: `vec3_t` es un vector de tres `int32_t` (`source/build/include/vec.h:89-101`); `spritetype` incorpora esos tres enteros (`buildtypes.h:170-180`).
- Velocidad Blood: arrays `int xvel[kMaxSprites]`, `yvel[]`, `zvel[]` (`source/blood/src/db.cpp:60`, declaración en `db.h:297`). No debe confundirse con los campos `int16_t xvel/yvel/zvel` históricos de `spritetype`, que Blood reutiliza mediante uniones para otros significados (`buildtypes.h:189-207`).
- Integración horizontal de dudes: `ClipMove(..., xvel >> 12, yvel >> 12, ...)` (`actor.cpp:4456-4469`). El wrapper vuelve a escalar el vector para la API Build (`gameutil.cpp:822-837`).
- Integración vertical: `pSprite->z += zvel >> 8` (`actor.cpp:4594-4595`). Como `z_raw/16 = z_B`, ambos casos equivalen operacionalmente a `vel/4096` unidades `B` por paso, antes de correcciones adicionales.

**Valor derivado**

```text
delta_x_B_por_paso = xvel / 4096
delta_y_B_por_paso = yvel / 4096
delta_z_B_por_paso = zvel / 4096       (parte de velocidad)

velocidad_B_s = vel * 30 / 4096
```

Los desplazamientos reales usan shifts enteros y colisión, de modo que hay truncamiento y deslizamiento; las ecuaciones anteriores expresan la escala, no garantizan el desplazamiento final.

### 5.2 Ángulos

**Hechos comprobados y valores derivados**

| Representación | Hecho | Conversión |
|---|---|---|
| Ángulo Build entero | 2048 unidades por vuelta (`common_game.h:529-539`). | `degrees = angle * 360/2048`; 1 unidad = `0,17578125°`. |
| `spritetype::ang` | Entero de 16 bits (`buildtypes.h:188`). | Normalmente enmascarado con `2047`. |
| `PLAYER::q16ang`, `q16look`, `q16horiz` | `fix16_t` (`player.h:166-168`, `:238`). | Formato 16.16; `q16ang / 65536` produce unidades angulares Build. |
| Máscara de `q16ang` | `0x7ffffff` (`player.cpp:1702-1704`). | Equivale al rango de una vuelta `2048 << 16`. |

`fix16_t` es `int32_t`, con `1.0 = 0x00010000`; las conversiones están en `source/build/include/fix16.h:29-59`.

### 5.3 Aritmética fija y tablas trigonométricas

**Hechos comprobados**

- `mulscaleN(a,b)` calcula esencialmente `(int64(a)*b) >> N` (`source/build/include/pragmas.h:215-228`). Blood añade variantes redondeadas como `mulscale16r()` (`source/blood/src/common_game.h:841-860`).
- La tabla Build `sintable[2048]` usa aproximadamente Q14: la documentación da `sin(angle)*16383` (`source/build/include/build.h:1201-1209`).
- Blood carga `costable` desde el recurso `cosine.dat` (`source/blood/src/trig.cpp:55-77`) y sus `Sin()`/`Cos()` están en `trig.h:34-41`. El código multiplica esos resultados con `mulscale30`, por ejemplo al acelerar (`ai.cpp:309-310`, `player.cpp:1659-1667`), por lo que operacionalmente se tratan como factores Q30.
- Movimiento, drag, gravedad, daño y muchas interpolaciones permanecen en enteros/fijo. Hay flotantes en presentación y entrada moderna, pero la simulación sincronizada consume un `GINPUT` cuantizado con `int16_t forward/strafe` y `fix16_t q16turn` (`controls.h:90-95`).

**Conclusión comprobada:** reproducir sólo los valores continuos sin conservar orden de operaciones, redondeo, saturación y truncamiento puede introducir divergencias, especialmente para demos/red/checksums.

## 6. Dimensiones y colisiones del jugador

### 6.1 Volumen horizontal

**Hechos comprobados**

- La plantilla humana normal fija `clipdist = 0x30 = 48` (`source/blood/src/dude.cpp:1573-1603`). `playerSetRace()` copia esa plantilla y actualiza `pSprite->clipdist` (`player.cpp:752-763`).
- `MoveDude()` usa `wd = clipdist << 2`, y `playerProcess()` usa la misma cantidad con `pushmove_old()` (`actor.cpp:4447-4451`, `player.cpp:1980-1989`).
- La documentación de Build describe `clipdist`/`walldist` como tamaño/distancia del cuadrado de clipping, no como un capsule collider (`source/build/doc/buildinf.txt:351-370`, `:530-544`).

**Valor derivado:** para el humano normal, `walldist = 48 * 4 = 192 B`. No debe etiquetarse automáticamente como “radio de cápsula”: Build resuelve una caja/huella mediante `clipmove`, paredes, sprites bloqueantes y máscaras.

`CLIPMASK0 = (1 << 16) + 1` combina el bit bloqueante de paredes y el bit bloqueante de sprites (`source/build/include/build.h:225`; semántica de máscara en `buildinf.txt:545-547`).

### 6.2 Extensión vertical, ojos y arma

**Hechos comprobados**

- No hay una altura de collider constante independiente del arte. `GetSpriteExtents()` obtiene `top/bottom` desde la altura del tile, su offset y `yrepeat` (`source/blood/src/db.h:325-335`).
- `seq.cpp` puede cambiar `picnum`, `xrepeat` y `yrepeat` al avanzar una secuencia (`source/blood/src/seq.cpp:93-127`), por lo que los extents pueden variar con la animación.
- `MoveDude()` pasa `ceildist = (z-top)/4` y `flordist = (bottom-z)/4` a `ClipMove()` (`actor.cpp:4447-4469`). Antes de procesar entrada, el jugador además ejecuta `pushmove_old()` con los mismos extents (`player.cpp:1980-1999`).
- Para consultas verticales de `GetZRange()`, el jugador suma 16 a `wd` (`actor.cpp:4592-4597`). Esto no cambia el `wd` ya usado por el `ClipMove()` horizontal anterior.

Offsets de postura humana normal, tomados de `gPostureDefaults` (`player.cpp:129-143`) y normalizados con `/16`:

| Postura | `eyeAboveZ` raw | Ojos sobre `sprite.z` | `weaponAboveZ` raw | Arma sobre `sprite.z` |
|---|---:|---:|---:|---:|
| De pie | `0x1600 = 5632` | `352 B` | `0x1200 = 4608` | `288 B` |
| Nadando | `0x1400 = 5120` | `320 B` | `0x1000 = 4096` | `256 B` |
| Agachado | `0x0800 = 2048` | `128 B` | `0x0600 = 1536` | `96 B` |

`playerResetInertia()` coloca la vista y arma en `sprite.z - offset` (`player.cpp:781-786`); luego `playerProcess()` las acerca con resortes/interpolación (`player.cpp:2002-2016`). Estos offsets son de cámara/arma, no una altura de collider.

**Hipótesis pendiente:** para definir un collider moderno equivalente hacen falta los tiles, repeats y secuencias reales del jugador, más pruebas en puertas, escaleras y techos. Sustituir la huella Build por una cápsula de radio `192 B` y altura fija sería una aproximación todavía no validada.

## 7. Desplazamiento, aceleración e inercia

### 7.1 Entrada y aceleración del jugador

**Hechos comprobados**

- Teclado produce `forward/strafe = 1024` al caminar y `2048` al correr: `keyMove = (1 + run) << 10` (`source/blood/src/controls.cpp:465-485`). Las entradas finales se limitan a `[-2048, 2048]` (`controls.cpp:576-579`).
- Para movimiento terrestre, `ProcessInput()` calcula:

```text
forward_accel = (posture.frontAccel * input.forward) >> 8
strafe_accel  = (posture.sideAccel  * input.strafe)  >> 8
xvel += proyección Q30 sobre Cos/Sin
yvel += proyección Q30 sobre Cos/Sin
```

  Evidencia: `player.cpp:1670-1697` y definición de `mulscale8` en `pragmas.h:217-228`.
- La postura de pie usa `frontAccel = sideAccel = backAccel = 0x4000`; nadar usa `0x1200`; agacharse usa `0x2000` (`player.cpp:129-143`; orden de posturas en `player.h:47-53`).
- No se normaliza explícitamente la combinación forward+strafe en `ProcessInput()`.

**Valores derivados por paso**

| Postura/modo | Input | Incremento por eje de velocidad |
|---|---:|---:|
| De pie, caminar | 1024 | `(0x4000*1024)>>8 = 65536` |
| De pie, correr | 2048 | `131072` |
| Agachado, caminar | 1024 | `32768` |
| Agachado, correr | 2048 | `65536` |
| Nadar, caminar | 1024 | `18432` |
| Nadar, correr | 2048 | `36864` |

### 7.2 Drag e inercia

**Hechos comprobados**

1. Antes de `MoveDude()`, todo dude recibe `actAirDrag()` con coeficiente `128` fuera del agua o `5376` bajo el agua (`actor.cpp:5896-5903`). Sin viento:

```text
v <- v - ((v * coefficient) >> 16)
```

   (`actor.cpp:4231-4255`).
2. Al final de `MoveDude()`, si está cerca del suelo, se resta drag horizontal `gDudeDrag = 0x2a00 = 10752` (`actor.cpp:2359`, `:4903-4930`). El drag disminuye linealmente con `XSPRITE::height` hasta desaparecer a `height >= 256`.
3. Si la velocidad aproximada baja de `0x1000`, se fuerza a cero (`actor.cpp:4929-4930`).

En suelo plano y sin viento, las retenciones continuas aproximadas son:

```text
r_air    = 1 - 128/65536   = 0,998046875
r_ground = 1 - 10752/65536 = 0,8359375
r_total  = r_air * r_ground = 0,8343048096
```

### 7.3 Velocidades ideales derivadas

Se simuló matemáticamente la recurrencia entera observada, en línea recta, sobre suelo plano, sin viento, colisiones, pendiente, agua ni plataforma móvil. Orden usado: entrada -> air drag -> desplazamiento `>>12` -> ground drag redondeado. No se ejecutó el juego.

| Caso | Desplazamiento estable entero | Velocidad ideal | Tiempo aprox. a 90% |
|---|---:|---:|---:|
| De pie, caminar | `96 B/paso` | `2880 B/s` | `13 pasos = 0,433 s` |
| De pie, correr | `192 B/paso` | `5760 B/s` | `13 pasos = 0,433 s` |
| Agachado, caminar | `48 B/paso` | `1440 B/s` | `~14 pasos = 0,467 s` |
| Agachado, correr | `96 B/paso` | `2880 B/s` | `~13 pasos = 0,433 s` |

**Valores derivados adicionales**

- Carrera diagonal ideal: cada eje puede llegar a `192 B/paso`; la magnitud euclídea es `192*sqrt(2)*30 ~= 8145,9 B/s`. Esto confirma la ausencia de normalización en el fragmento inspeccionado.
- Desde velocidad estable y soltando entrada, la simulación entera tarda aproximadamente `25 pasos = 0,833 s` en forzar a cero una caminata, recorriendo otros `468 B`; desde carrera, `29 pasos = 0,967 s` y `952 B`.
- Bajo agua, sin viento ni flotación lateral, el único drag horizontal principal observado es `5376/65536`. La recurrencia ideal da aproximadamente `50 B/paso = 1500 B/s` caminando y `100 B/paso = 3000 B/s` corriendo. Son aproximaciones enteras; profundidad, corrientes y transición de medio alteran el resultado.

### 7.4 Control aéreo

**Hechos comprobados**

- En tierra/aire, la entrada sólo añade aceleración si `XSPRITE::height < 256` (`player.cpp:1670-1698`).
- Entre `height = 0` y `255`, la aceleración se multiplica por `1 - height/256` en fijo 16.16 (`player.cpp:1672-1695`).
- `height` se calcula como la separación entre suelo y parte inferior del sprite, desplazada `>>8` (`actor.cpp:4903-4905`).
- El drag de suelo se reduce con la misma altura y desaparece a `height >= 256` (`actor.cpp:4921-4927`).

**Conclusión comprobada:** hay control aéreo parcial muy cerca del suelo y ninguno por entrada terrestre por encima del umbral. La velocidad ya acumulada persiste y sólo sufre air drag mientras no haya contacto.

## 8. Gravedad y salto

### 8.1 Integración vertical exacta observada

**Hechos comprobados**

Para un dude con `kPhysGravity`, fuera de agua y sin contacto con suelo, `MoveDude()` usa `vc = 58254` (`actor.cpp:4600-4631`). Antes, `actAirDrag(...,128)` amortigua también `zvel` (`actor.cpp:4252-4255`, `:5896-5903`). El paso vertical relevante es:

```text
zvel <- zvel - ((zvel * 128) >> 16)   // air drag normal
z_raw <- z_raw + (zvel >> 8)
z_raw <- z_raw + ((2 * 58254) >> 8)   // expresión ((vc*4)/2)>>8
zvel <- zvel + 58254
```

La gravedad se anula o modifica con suelo, agua/profundidad y flotación (`actor.cpp:4602-4626`). Por ello no es correcto reemplazar sin más esta lógica por una aceleración continua estándar.

**Valores derivados de escala**

- El incremento `58254` equivale a `58254/4096 = 14,22217 B/paso` en la escala de velocidad.
- Si se expresa sólo ese incremento como aceleración continua equivalente a 30 Hz: `14,22217 * 30^2 = 12799,95 B/s²` hacia abajo.
- La corrección posicional adicional `((vc*4)/2)>>8` hace que la trayectoria discreta no sea idéntica a integrar esa aceleración con Euler convencional.

### 8.2 Inicio del salto

**Hechos comprobados**

- Se puede iniciar salto de pie si `cantJump == false`, el botón está activo y `XSPRITE::height == 0` (`player.cpp:1731-1755`). Soltar el botón limpia `cantJump`, evitando repetición automática mientras se mantiene pulsado.
- Salto humano normal: `normalJumpZ = -0xbaaaa = -764586` (`player.cpp:133`, aplicado en `:1752-1754`).
- Botas de salto: `pwupJumpZ = -0x175555 = -1529173` (`player.cpp:133`).
- Al salir de agua manteniendo salto se asigna `zvel = -0x6aaaa` (`actor.cpp:4671-4681`).
- Al nadar, salto/agacharse no fijan una velocidad inicial: restan/suman `normalJumpZ = 0x5b05` cada paso (`player.cpp:1734-1740`, fila swim en `:134`).

### 8.3 Trayectorias ideales derivadas

La siguiente tabla reproduce aritméticamente las operaciones enteras anteriores, incluyendo air drag y la corrección posicional de gravedad. Supone espacio libre, gravedad normal constante, sin techo/suelo durante el ascenso, sin corrientes y sin cambios de medio. La “altura” se mide desde el punto inicial hasta el `z` mínimo discreto.

| Impulso | `zvel` inicial | Velocidad inicial por escala | Tick de altura máxima | Altura ideal |
|---|---:|---:|---:|---:|
| Salto normal | `-764586` | `-5599,995 B/s` | 11 (`0,367 s`) | `940,75 B` |
| Botas de salto | `-1529173` | `-11199,998 B/s` | 24 (`0,800 s`) | `4200,5625 B` |
| Salida de agua | `-436906` | `-3199,995 B/s` | 6 (`0,200 s`) | `252,8125 B` |

Estas cifras son **valores derivados**, no mediciones. Colisión vertical, extents animados, pendientes y agua pueden reducirlas. También deben contrastarse con Blood 1.21, porque NBlood contiene ramas `VanillaMode()` y correcciones del port en otros puntos del movimiento.

### 8.4 Aterrizaje

**Hechos comprobados**

- `GetZRange()` obtiene techo/suelo considerando la huella; si la parte inferior alcanza el suelo, `MoveDude()` corrige `z`, calcula rebote/impacto y puede producir sonido/daño (`actor.cpp:4814-4856`).
- Una velocidad vertical relativa menor que `0x10000` se ajusta a la velocidad del suelo y limpia el estado de caída (`actor.cpp:4847-4853`).
- El daño de caída se deriva de la magnitud devuelta por `actFloorBounceVector()` y aplica un umbral posterior (`actor.cpp:4830-4846`). Este reconocimiento no convierte ese resultado a energía física: la función usa escalas internas, no masa/metros/segundos SI.

## 9. Diferencias entre movimiento de actores y jugador

### 9.1 Camino compartido

**Hechos comprobados**

- Jugadores y enemigos son dudes y pasan por `MoveDude()` cuando tienen movimiento, gravedad, velocidad o sectores móviles (`actor.cpp:5861-5903`).
- Comparten `ClipMove()`, `GetZRange()`, gravedad, agua, drag, interacción con suelo/techo, enlaces de sectores y triggers (`actor.cpp:4434-4932`).
- El tamaño horizontal procede de `DUDEINFO::clipdist`; velocidad/aceleración de enemigos procede de `DUDEINFO::frontSpeed`, `sideSpeed`, `angSpeed` (`source/blood/src/dude.h:26-53`).

### 9.2 Diferencias comprobadas

| Aspecto | Jugador | Enemigo/actor IA |
|---|---|---|
| Fuente de aceleración | `GINPUT` + `POSTURE`, en `ProcessInput()` (`player.cpp:1565-1760`). | `AISTATE::moveFunc`, por ejemplo `aiMoveForward()` (`ai.cpp:299-310`). |
| Momento del tick | `playerProcess()` ocurre antes de `actProcessSprites()` (`blood.cpp:1140-1159`), por lo que la nueva aceleración entra en el movimiento del mismo paso. | `MoveDude()` ocurre antes de `aiProcessDudes()` (`actor.cpp:5861-5942`), por lo que una aceleración añadida por IA afecta principalmente al paso siguiente. |
| Giro | Entrada `q16turn` 16.16 y ángulo del jugador (`player.cpp:1699-1730`). | Giro limitado por `DUDEINFO::angSpeed` y `goalAng` (`ai.cpp:299-319`). |
| Salto/posturas | Estados stand/swim/crouch, salto y botas (`player.h:47-53`, `player.cpp:1731-1760`). | No usa `POSTURE`; comportamientos de vuelo/nado/salto dependen de cada estado/tipo. |
| Vista/arma | Resortes `zView`/`zWeapon`, bob y sway (`player.cpp:2002-2048`). | No tiene esas variables de presentación. |
| Recuperación de solape | `playerProcess()` llama a `pushmove_old()` antes de entrada (`player.cpp:1980-1999`). | `MoveDude()` usa `pushmove_old()` sólo en sectores móviles/path/rotate (`actor.cpp:4477-4484`). |
| Noclip | Rama especial sólo si es jugador (`actor.cpp:4458-4464`). | Usa siempre colisión normal. |
| Pensamiento | No aplica. | `thinkFunc` escalonada a 7,5 Hz; `moveFunc` a 30 Hz (`ai.cpp:1375-1405`). |

`MoveThing()` y `MoveMissile()` son caminos distintos: objetos rebotan y frenan según `THINGINFO` (`actor.cpp:4257-4431`); misiles integran vectores y resuelven impactos con su propia rutina (`actor.cpp:4934` en adelante). Por tanto, “actor” no equivale a una única física homogénea.

## 10. Dependencias respecto del motor Build

### 10.1 Dependencias duras comprobadas

| Mecánica | Dependencia Build |
|---|---|
| Reloj base | `timerInit(120)`, `totalclock`, `ClockTicks` (`build.h:114`, `blood.cpp:1801`). |
| Mundo | Arrays/tipos sector-wall-sprite, sectores actuales y extents (`buildtypes.h`, `build.h`). |
| Colisión horizontal | `clipmove()`/`pushmove()` y `CLIPMASK0` (`source/build/src/clip.cpp`, wrappers en `build.h:1754-1795`). |
| Suelo/techo/pendientes | `getzrange()`, `getflorzofslope()`, `getceilzofslope()`. |
| Topología | `updatesector()`, cambio de sector y paredes con `nextsector`. |
| Escala de sprites | Tiles, `xrepeat/yrepeat`, offsets y `cstat`; determinan extents verticales. |
| Ángulos/trigonometría | Convención 2048/vuelta y tablas enteras. |
| Aritmética | `mulscaleN`, `divscaleN`, shifts y aproximaciones enteras. |

### 10.2 Reglas que pertenecen a Blood

**Hechos comprobados**

- `kTicsPerFrame = 4`, orden de `ProcessFrame()`, temporizadores y eventos.
- Tablas `POSTURE`, entrada, salto, drag `gDudeDrag`, gravedad `58254`, agua y daño de caída.
- Arrays de velocidad de 32 bits de Blood y wrappers `ClipMove()`/`GetZRange()` con soporte de enlaces room-over-room (`gameutil.cpp:709-837`).
- IA, `DUDEINFO`, triggers de entrada/salida de sector y comportamiento por tipo.

**Conclusión comprobada:** Build aporta la representación espacial y las consultas/colisiones; Blood define las fuerzas discretas, el orden del tick y las reglas. Una recreación que cambie el backend espacial todavía debe reproducir los resultados observables de ambos estratos.

## 11. Fórmulas de conversión recomendadas para futuras pruebas

Estas fórmulas no eligen arquitectura; sirven para construir tablas y comparar trazas:

```text
seconds_from_build_clock = clock120 / 120
seconds_from_game_steps  = steps / 30

x_B = x_raw
y_B = y_raw
z_B = z_raw / 16

angle_degrees = angle_build * 360 / 2048
angle_build   = angle_degrees * 2048 / 360

velocity_B_per_step = velocity_internal / 4096
velocity_B_per_sec  = velocity_internal * 30 / 4096

position_modern = axis_remap(x_B, y_B, -z_B) * S
```

Para validar una conversión métrica futura, `S` debería estimarse con varios observables a la vez: altura de cámara, ancho de puertas, huella de colisión, tiempo para recorrer una sala, altura de salto y velocidades de proyectiles. Ajustarlo con una sola dimensión produciría una escala engañosa.

## 12. Incertidumbres y validaciones pendientes

1. **Altura efectiva del jugador:** depende de tiles/SEQ/repeats originales. Se necesita registrar `top`, `bottom`, `picnum`, `yrepeat`, postura y tick durante juego real.
2. **Escala métrica:** no existe una equivalencia oficial encontrada. Debe calibrarse contra varios elementos del juego, no sólo la cámara.
3. **Velocidades observadas:** los valores ideales de §7 deben medirse en un mapa plano con y sin diagonal, crouch, agua y pendientes; la cuantización de entrada y colisión puede alterar promedios.
4. **Saltos:** las alturas derivadas deben contrastarse con una traza de `z`, `zvel`, `top/bottom`, `height` y contacto durante Blood 1.21/NBlood vanilla.
5. **Compatibilidad exacta:** falta comparar ramas `VanillaMode()` que corrigen comportamiento del port, especialmente enlaces de sectores, predicción y view inertia.
6. **Aritmética de plataforma:** para determinismo bit a bit deben confirmarse semántica de shifts negativos, overflow y rutas ASM/C en las plataformas objetivo.
7. **Colisión moderna equivalente:** una cápsula convencional puede no reproducir la caja `walldist`, extents animados, `getzrange`, escalones y sector links. Requiere una especificación conductual antes de diseñarla.

## 13. Conclusiones comprobadas

1. Blood usa una simulación determinista de paso fijo nominal a 30 Hz sobre un reloj de 120 Hz.
2. Su espacio es entero y anisotrópico en almacenamiento: `z_raw` tiene escala 16 respecto de `x/y` y crece hacia abajo.
3. Velocidades Blood comparten una escala coherente de `1/4096 B` por paso tras normalizar `z`.
4. Ángulos usan 2048 unidades por vuelta; varias variables finas usan formato fijo 16.16.
5. El jugador no posee un collider vertical fijo independiente del arte: la huella horizontal parte de `clipdist`, mientras altura y separación vertical se derivan del frame del sprite.
6. Movimiento, inercia, gravedad y salto son recurrencias enteras ordenadas, no parámetros de física continua aislados.
7. Jugador e IA comparten `MoveDude()`, pero difieren en origen y momento de aplicación de aceleración, giro, posturas y recuperación de colisión.
8. Las mecánicas dependen profundamente de Build para espacio, sectores, colisión, pendientes y escalas; Blood añade las reglas y constantes que producen su identidad de movimiento.
