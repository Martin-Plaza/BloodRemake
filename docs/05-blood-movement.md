# Movimiento inspirado en Blood 1.21

## 1. Alcance y estado

Este cambio adapta el prototipo FPS existente para reproducir la **estructura temporal y las recurrencias horizontales documentadas de Blood 1.21**, sin afirmar fidelidad exacta. El controlador anterior se conserva y puede compararse en ejecución con `F2`.

No se modificó `references/NBlood`, no se copió código de NBlood, no se añadieron dependencias y no se cambió el renderizador Compatibility ni la frecuencia global de físicas de Godot.

Clasificación usada en este documento:

- **Verificado:** constante o comportamiento respaldado por las referencias de código enumeradas en `docs/02-simulation-fundamentals.md`.
- **Derivado:** resultado matemático obtenido de valores verificados.
- **Provisional:** decisión de adaptación a Godot pendiente de medición contra Blood 1.21.

## 2. Arquitectura implementada

### 2.1 Perfil de datos

`game/Scripts/Player/BloodMovementProfile.cs` define el recurso `BloodMovementProfile`. La instancia editable está en `game/Resources/BloodMovementProfile.tres` y se asigna a `Player.tscn`.

El recurso separa dos grupos:

- constantes de la simulación de referencia: frecuencia, inputs, aceleraciones, drag, umbral, gravedad y velocidad inicial de salto;
- adaptación provisional: escala Build/Godot, aproximación del control aéreo, dimensiones del collider y transición al agacharse.

### 2.2 Simulación pura

`game/Scripts/Player/BloodMovementSimulation.cs` contiene el estado y las recurrencias de movimiento. No hereda de `Node`, no consulta `Input`, no controla la cámara y no ejecuta colisiones. Su punto de entrada es:

```csharp
Step(Vector2 worldInput, bool running, bool crouching, bool grounded, bool jump)
```

La clase devuelve velocidad y desplazamiento de un tick mediante `StepResult`. `ReconcileHorizontal()` incorpora correcciones producidas por `CharacterBody3D`, mientras que `Land()` y `HitCeiling()` sincronizan el estado vertical después de las colisiones.

### 2.3 Adaptador Godot

`game/Scripts/Player/PlayerController.cs` conserva el algoritmo anterior en `ProcessPrototypeMovement()` e integra el nuevo modelo en `ProcessBloodMovement()`.

El modo Blood usa un acumulador de tiempo y ejecuta pasos fijos de `1 / 30 s` dentro de `_PhysicsProcess()`. La física global de Godot permanece en su configuración existente; no se añadió `physics/common/physics_ticks_per_second` a `project.godot`. De esta forma las colisiones siguen siendo resueltas por `CharacterBody3D` a la frecuencia del proyecto, mientras la recurrencia de movimiento conserva su cadencia de referencia.

El acumulador se limita a cuatro pasos para evitar una espiral de recuperación después de una pausa larga. Esto es una protección **provisional** y puede descartar tiempo de simulación en un bloqueo prolongado.

### 2.4 Presentación

`game/Scripts/Player/CameraBob.cs` aplica balanceo únicamente a la posición local de `Camera3D`. No modifica `Velocity`, el collider ni el estado de la simulación. Amplitud, frecuencia, velocidad de referencia y suavizado son parámetros configurables y **provisionales**.

`game/Scripts/UI/DebugHud.cs` es de solo lectura. Presenta FPS, frecuencia de simulación, modo/estado, velocidad horizontal actual y objetivo, velocidad vertical, tiempo de aceleración, posición y contacto con el suelo.

## 3. Fórmulas y secuencia

### 3.1 Paso horizontal

Para cada eje, con `v` en unidades internas, input `i`, aceleración de postura `a`, drag aéreo `d_a` y drag de suelo `d_g`:

```text
incremento = (a * i) / 256
v_entrada  = v + incremento
v_mov      = v_entrada * (1 - d_a / 65536)
v_siguiente = v_mov * (1 - d_g / 65536)   [si está en el suelo]
```

El desplazamiento del tick usa `v_mov`; el drag de suelo prepara el estado del tick siguiente. La primera prueba descubrió y permitió corregir esta distinción.

No se normaliza el vector diagonal en el modo Blood. Por ello dos ejes simultáneos producen una magnitud aproximada de `sqrt(2)` veces la magnitud axial. El modo Prototype conserva su normalización original.

El límite estable de un eje en suelo se calcula como:

```text
v_estable_mov = incremento * r_a / (1 - r_a * r_g)
r_a = 1 - d_a / 65536
r_g = 1 - d_g / 65536
```

### 3.2 Conversión de velocidad

La conversión implementada es:

```text
velocidad_Build_por_segundo = velocidad_interna * SimulationHz / 4096
velocidad_Godot_por_segundo = velocidad_Build_por_segundo * S
```

`S = BuildUnitsToGodotUnits` es configurable. El perfil usa provisionalmente `S = 1/512`, no una equivalencia oficial entre unidades Build y metros.

Con ese valor y la recurrencia exacta implementada, los límites matemáticos aproximados son:

| Estado | Eje, unidades Godot/s | Diagonal, unidades Godot/s |
|---|---:|---:|
| caminar erguido | 5,647 | 7,986 |
| correr erguido | 11,294 | 15,972 |
| caminar agachado | 2,823 | 3,993 |
| correr agachado | 5,647 | 7,986 |

Estos valores son **derivados** de constantes verificadas y una escala provisional; no son metros por segundo verificados.

### 3.3 Vertical

La simulación conserva la convención interna Build de Z positivo hacia abajo y la invierte al exponer `Vector3.Y` de Godot:

```text
zvel = zvel - zvel * 128 / 65536
zvel = zvel + 58254
GodotY = -InternalToGodot(zvel)
```

El salto inicia con `zvel = -0xBAAAA`. Con `S = 1/512`, su velocidad inicial derivada es aproximadamente `10,94` unidades Godot/s hacia arriba. La altura ideal sin colisiones, según la derivación de la investigación anterior, sería aproximadamente `1,84` unidades Godot. Ambos valores dependen de la escala provisional y requieren medición práctica.

### 3.4 Control aéreo

NBlood documenta una atenuación dependiente de la altura respecto del suelo hasta un umbral Build. `CharacterBody3D` no ofrece directamente esa magnitud con semántica Build. La adaptación actual concede control completo durante un paso después de abandonar el suelo y luego usa `HighAirControlFactor`, cuyo valor por defecto es cero. Esta es una **aproximación provisional**, no una reproducción verificada de la fórmula por altura.

## 4. Parámetros

### 4.1 Verificados en la investigación

| Parámetro | Valor |
|---|---:|
| Frecuencia de simulación | 30 Hz |
| Input caminar / correr | 1024 / 2048 |
| Aceleración erguido / agachado | `0x4000` / `0x2000` |
| Drag aéreo | 128 |
| Drag de suelo | `0x2A00` = 10752 |
| Umbral de parada | `0x1000` = 4096 |
| Gravedad interna | 58254 |
| Impulso normal de salto | `-0xBAAAA` = -764586 |

Las rutas y funciones de NBlood que respaldan estos valores están inventariadas en `docs/02-simulation-fundamentals.md`, especialmente `source/blood/src/player.cpp`, `source/blood/src/nnexts.cpp`, `source/blood/src/actor.cpp` y los componentes Build indicados allí.

### 4.2 Derivados y comprobados por las pruebas locales

- 13 ticks (`0,433 s`) para alcanzar al menos el 90 % de la velocidad estable de caminata.
- 26 ticks (`0,867 s`) para detenerse desde caminata estable con el umbral discreto implementado.
- relación diagonal/axial `1,414214`.
- relación de velocidad agachado/erguido `0,5`.

La investigación matemática anterior estimaba aproximadamente 25 ticks de frenado; la diferencia de un tick procede del punto exacto de muestreo y del orden discreto aplicado. Debe cotejarse con trazas del ejecutable original.

### 4.3 Provisionales

- escala `1 unidad Godot = 512 unidades Build`;
- cápsula erguida de `1,8` y agachada de `1,2` unidades Godot;
- offsets de cámara `0,65` y `0,10`;
- transición de agachado de `8 unidades/s`;
- aproximación del control aéreo;
- todos los parámetros de balanceo de cámara;
- límite de recuperación de cuatro pasos fijos.

## 5. Agachado y colisiones

`Player.tscn` incorpora `CrouchClearance`, un `RayCast3D` vertical. El controlador interpola la altura de `CapsuleShape3D`, corrige su centro para mantener estable la base y bloquea el retorno a postura erguida cuando el raycast detecta techo.

El raycast central es deliberadamente simple: no equivale a comprobar todo el volumen superior de la cápsula. Techos inclinados, bordes y geometría estrecha requieren pruebas específicas; si aparecen falsos negativos deberá reemplazarse por una consulta de forma, sin mezclar esa decisión con la recurrencia de movimiento.

## 6. Controles

| Acción | Control |
|---|---|
| Movimiento | `W`, `A`, `S`, `D` |
| Correr | `Shift izquierdo` |
| Saltar | `Espacio` |
| Agacharse | `Ctrl izquierdo` |
| Comparar Prototype/Blood | `F2` |
| Liberar cursor | `Escape` |
| Recapturar cursor | clic izquierdo |

## 7. Archivos

### Creados

- `game/Scripts/Player/BloodMovementProfile.cs`
- `game/Scripts/Player/BloodMovementSimulation.cs`
- `game/Scripts/Player/CameraBob.cs`
- `game/Resources/BloodMovementProfile.tres`
- `game/Scripts/Tests/MovementTestRunner.cs`
- `game/Scenes/Tests/MovementTests.tscn`
- `docs/05-blood-movement.md`

### Modificados

- `game/Scripts/Player/PlayerController.cs`
- `game/Scripts/UI/DebugHud.cs`
- `game/Scenes/Player/Player.tscn`
- `game/Scenes/UI/DebugHUD.tscn`
- `game/project.godot`

No se rediseñó `TestWorld.tscn`.

## 8. Validación ejecutada

Fecha: 27 de noviembre de 2026.

### Compilación

```text
dotnet build --no-restore
Compilación correcta.
0 advertencias, 0 errores
```

Se utilizó el caché local ya existente del proyecto; no se instalaron paquetes.

### Pruebas de simulación

Se ejecutó Godot 4.7.2 .NET en modo headless con `Scenes/Tests/MovementTests.tscn`. Resultado: `PASS (0 failures)`.

Casos ejecutados:

- límite estable de caminata: esperado `5,646929`, observado `5,646928`;
- aceleración al 90 %: 13 ticks;
- frenado monótono y parada: 26 ticks;
- diagonal: `1,414214`;
- agachado/erguido: `0,500000`;
- distancia tras dos segundos alimentando el acumulador desde hosts de 30, 60 y 144 Hz: `20,315742` en los tres casos.

La prueba de independencia de frecuencia valida la simulación pura y el acumulador matemático. No demuestra por sí sola que una secuencia con colisiones complejas produzca idéntico resultado bajo toda frecuencia de físicas de Godot.

### Carga de escena principal

La escena principal configurada se ejecutó durante diez frames en Godot headless. No produjo errores de carga de recursos, nodos o scripts.

## 9. Validaciones pendientes

- Comparar aceleración, frenado, salto, altura máxima y control aéreo contra capturas o telemetría de Blood 1.21 obtenido legítimamente.
- Determinar una escala espacial mediante dimensiones conocidas del mapa o mediciones reproducibles; hasta entonces las unidades Godot no deben llamarse metros.
- Validar en ejecución interactiva la sensación del balanceo, agachado bajo techos, rampas, escalones, bordes y choques laterales.
- Probar secuencias con colisiones a distintas frecuencias globales de física antes de afirmar independencia completa del framerate.
- Medir el comportamiento de salto y gravedad; las pruebas automáticas actuales se concentran en la recurrencia horizontal.
- Sustituir la aproximación temporal del control aéreo por una medición equivalente a la altura Build si los experimentos lo justifican.

En consecuencia, el resultado debe describirse como un **perfil de movimiento inspirado y trazable a la simulación documentada de Blood**, no como compatibilidad exacta con Blood 1.21.
