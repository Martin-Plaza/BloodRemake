# Primer prototipo FPS en Godot 4 .NET

## 1. Alcance

Se construyó un primer prototipo FPS funcional sobre el proyecto Godot existente. El proyecto fuente quedó organizado en `game/`, usa Godot 4.7.2 .NET, C# y el renderizador Compatibility.

El objetivo de esta etapa es validar el ciclo mínimo de movimiento, cámara, colisión y observabilidad. No se implementaron armas, enemigos, inventario, carga de mapas Blood ni assets externos. Tampoco se copiaron algoritmos o código de `references/NBlood`.

Los parámetros espaciales son valores provisionales en unidades de Godot. No establecen una conversión definitiva entre unidades Build y metros ni implican compatibilidad exacta con Blood 1.21.

## 2. Estructura creada

```text
game/
  Assets/
    .gitkeep
  Resources/
    .gitkeep
  Scenes/
    Player/
      Player.tscn
    UI/
      DebugHUD.tscn
    Worlds/
      TestWorld.tscn
  Scripts/
    Player/
      PlayerController.cs
    UI/
      DebugHud.cs
  Blood Remake.csproj
  project.godot
```

`Assets/` y `Resources/` quedan preparados para contenido futuro y deliberadamente vacíos en este prototipo.

## 3. Escena del jugador

`game/Scenes/Player/Player.tscn` define una escena reutilizable con esta composición:

```text
Player (CharacterBody3D)
  CollisionShape3D (CapsuleShape3D)
  CameraPivot (Node3D)
    Camera3D
```

- `CharacterBody3D` concentra el cuerpo cinemático y llama a `MoveAndSlide()` para resolver colisiones.
- La cápsula tiene radio `0,35` y altura `1,8` unidades provisionales.
- `CameraPivot` separa el pitch de cámara de la rotación horizontal del cuerpo.
- La cámara usa FOV de 75 grados y near plane de 0,05.
- La escena pertenece al grupo `player`, lo que permite al HUD localizarla sin acoplarse al mundo concreto.

## 4. Controlador de movimiento

`game/Scripts/Player/PlayerController.cs` hereda de `CharacterBody3D` y mantiene toda mutación física en `_PhysicsProcess()`.

### 4.1 Comportamiento implementado

- Movimiento WASD relativo a la orientación del jugador.
- Caminata y carrera mediante dos velocidades objetivo.
- Aceleración y desaceleración progresivas en suelo.
- Control aéreo con aceleración independiente y reducida.
- Gravedad y salto.
- Colisión y detección de suelo mediante `CharacterBody3D`, `IsOnFloor()` y `MoveAndSlide()`.
- Rotación yaw sobre el cuerpo y pitch limitado sobre `CameraPivot`.
- Captura inicial del mouse.
- Escape libera el cursor; clic izquierdo vuelve a capturarlo.

El controlador expone estado de sólo lectura (`HorizontalSpeed`, `VerticalSpeed`, `IsGrounded`) para consumidores de presentación. No conoce al HUD ni modifica nodos UI.

### 4.2 Parámetros exportados iniciales

| Parámetro | Valor | Propósito |
|---|---:|---|
| `WalkSpeed` | 5,0 | Velocidad objetivo de caminata. |
| `SprintSpeed` | 8,0 | Velocidad objetivo al correr. |
| `GroundAcceleration` | 30,0 | Aproximación a la velocidad objetivo en suelo. |
| `GroundDeceleration` | 35,0 | Frenado sin entrada en suelo. |
| `AirAcceleration` | 8,0 | Control horizontal en el aire. |
| `Gravity` | 24,0 | Aceleración vertical descendente. |
| `JumpVelocity` | 8,0 | Impulso inicial de salto. |
| `FloorSnapDistance` | 0,3 | Adhesión a superficies transitables. |
| `MaxFloorAngleDegrees` | 50° | Ángulo máximo considerado suelo. |
| `MouseSensitivity` | 0,0025 | Radianes aproximados por unidad de movimiento del mouse. |
| `MaxLookPitchDegrees` | 88° | Límite vertical de la cámara. |

Todos estos valores pueden editarse desde el inspector de Godot. Son parámetros de prototipo y no valores derivados de NBlood.

## 5. Mundo de prueba

`game/Scenes/Worlds/TestWorld.tscn` es la escena principal configurada en `project.godot`. Contiene:

- piso de 30 × 30;
- cuatro paredes perimetrales;
- dos rampas con orientaciones distintas;
- tres plataformas de alturas 1, 2 y 3;
- un `DirectionalLight3D` con sombras;
- ambiente de color simple mediante `WorldEnvironment`;
- `Marker3D` denominado `PlayerSpawn`;
- instancia de `Player.tscn` en la posición de aparición;
- instancia de `DebugHUD.tscn`.

Toda la geometría se construye con `BoxMesh`, `BoxShape3D` y materiales de color incluidos en la propia escena. No hay texturas, modelos ni assets descargados. Esta elección reduce draw calls y uso de memoria, y resulta adecuada para una primera prueba en GPU integrada.

El marcador de spawn documenta el punto de aparición. La instancia del jugador se coloca explícitamente en la misma posición; todavía no existe un sistema de respawn o un cargador de niveles que consuma el marcador.

## 6. Debug HUD

`game/Scenes/UI/DebugHUD.tscn` y `game/Scripts/UI/DebugHud.cs` implementan una capa de presentación independiente de la simulación. Muestran:

- FPS reportados por `Engine.GetFramesPerSecond()`;
- velocidad horizontal;
- velocidad vertical;
- posición global;
- contacto con el suelo.

El HUD intenta resolver el jugador mediante el `NodePath` exportado `../Player` y usa el grupo `player` como fallback. Sólo lee estado; no controla movimiento ni física. También incluye una cruz central generada con texto, sin assets externos.

## 7. Controles e InputMap

Las acciones se declararon en `game/project.godot`:

| Acción | Control |
|---|---|
| `move_forward` | W |
| `move_backward` | S |
| `move_left` | A |
| `move_right` | D |
| `jump` | Espacio |
| `sprint` | Shift izquierdo |
| `release_cursor` | Escape |
| Capturar cursor | Clic izquierdo cuando el cursor está libre |

## 8. Física, render y rendimiento

- El movimiento ocurre exclusivamente en `_PhysicsProcess()`.
- `physics/common/physics_ticks_per_second` se fijó inicialmente en 60 Hz en `project.godot`. Sigue siendo una propiedad configurable del proyecto y no está embebida en el controlador.
- El controlador usa el `delta` físico; cambiar la frecuencia no cambia intencionalmente las velocidades expresadas por segundo.
- Se mantuvo `renderer/rendering_method="gl_compatibility"` y su equivalente mobile.
- Sólo hay una luz direccional, materiales simples y geometría primitiva.
- No se añadieron postprocesado, iluminación volumétrica, GI, partículas ni assets de alta resolución.

La referencia Blood investigada avanza gameplay nominalmente a 30 Hz, pero este prototipo usa 60 Hz para probar un controlador moderno. Esto es una decisión provisional, no una afirmación de equivalencia. La frecuencia puede cambiarse en Project Settings sin reescribir el controlador.

## 9. Decisiones técnicas

### Separación de responsabilidades

- `PlayerController` contiene locomoción, contacto y entrada de cámara requerida por el prototipo.
- La cámara es un nodo hijo separado y el pitch no altera el collider.
- `DebugHud` es presentación de sólo lectura.
- `TestWorld` compone las escenas y no implementa reglas de jugador.

Esta separación evita que UI o geometría de prueba se conviertan en dependencias del movimiento.

### Aceleración basada en velocidad objetivo

La velocidad horizontal se aproxima con `Vector3.MoveToward()` a una velocidad objetivo. Hay parámetros distintos para aceleración, frenado y aire. Es una solución simple, estable con paso físico variable y fácil de ajustar desde el editor.

### Framework .NET

`Blood Remake.csproj` usa `Godot.NET.Sdk/4.7.2` y `net10.0`. La máquina de validación sólo dispone del SDK y targeting pack .NET 10; no se instaló .NET 8 porque la tarea prohíbe instalar dependencias. El proyecto compiló y Godot 4.7.2 Mono cargó la escena con ese target. Si el entorno de distribución futuro estandariza .NET 8, deberá cambiarse el `TargetFramework` y validarse allí.

## 10. Ejecución

Desde el editor:

1. Abrir `game/project.godot` con Godot 4.7.2 .NET o una versión compatible.
2. Esperar la importación y compilación C#.
3. Ejecutar el proyecto con F6/F5; `TestWorld.tscn` ya es la escena principal.
4. Usar WASD, Shift, Espacio, mouse, Escape y clic izquierdo según la tabla de controles.

Desde consola, con Godot y .NET correctamente configurados:

```powershell
cd game
dotnet build "Blood Remake.csproj"
godot --path .
```

La instalación portable usada para validar incluye los paquetes de Godot bajo `GodotSharp/Tools/nupkgs`. No se dejó una ruta absoluta a esa instalación dentro del proyecto.

## 11. Validación realizada

### Compilación .NET

Se ejecutó `dotnet build` sobre `game/Blood Remake.csproj`, usando exclusivamente los paquetes locales incluidos con Godot 4.7.2. Resultado final:

```text
Compilación correcta.
0 Advertencia(s)
0 Errores
```

Después se retiró la configuración temporal de origen local y se repitió `dotnet build --no-restore`; también terminó con 0 advertencias y 0 errores.

### Validación de Godot

Se ejecutó Godot 4.7.2 Mono en modo headless:

```text
godot --headless --editor --path . --quit
godot --headless --path . --quit-after 5
```

La primera ejecución escaneó el proyecto, registró las clases C#, importó `icon.svg` y cargó el editor sin errores. La segunda cargó la escena principal durante cinco frames sin errores ni warnings.

### Validaciones pendientes

- No se realizó una sesión interactiva controlando al jugador con teclado y mouse; la carga headless no prueba la sensación del movimiento ni la captura real del cursor.
- No se midió rendimiento en una GPU AMD Radeon integrada. La escena está deliberadamente simplificada, pero falta registrar FPS y frametime en el hardware objetivo.
- No hay pruebas automatizadas de pendientes, bordes de plataforma, salto contra techo o cambios de frecuencia física.
- Los parámetros de movimiento necesitan una sesión posterior de tuning y no representan todavía Blood 1.21.

## 12. Limitación de migración de carpeta

El proyecto proporcionado estaba realmente en `blood-remake/`, no en `game/`. Windows mantuvo bloqueado el directorio generado `blood-remake/.godot`, por lo que no fue posible renombrar atómicamente la carpeta completa sin cerrar procesos ajenos o forzar el borrado de caché.

Se movieron los archivos fuente y las carpetas del proyecto a `game/` y se repitieron allí todas las validaciones. En `blood-remake/` sólo quedó el caché generado `.godot`; ya no contiene `project.godot`, scripts ni escenas y no es un segundo proyecto funcional. Puede eliminarse cuando Windows libere el bloqueo, pero no se forzó su eliminación durante esta tarea.
