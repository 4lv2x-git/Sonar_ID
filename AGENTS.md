# AGENTS.md — Sonar Submarine Crew

## 1. Fuente de verdad y alcance

- `README.md` es la especificación de producto. Léelo completo antes de escribir código; `AGENTS.md` contiene las decisiones técnicas y el plan.
- **Decisiones confirmadas para la versión inicial**: cooperativo local con gamepads, roles libres y tripulación que se mueve por el submarino, cinco salas concretas, mapa estático sin fauna y regla del agua configurable.
- **Mundo estático (decidido)**: el mapa no se mueve; el que navega es el `SubmarineProxy` con su `Rigidbody`, y la sala estática se queda quieta en un lateral, fuera del perímetro del mapa (§3.1). Las coordenadas de diseño se leen con `ISubmarinePose.MapPosition`. No se reabre sin petición explícita.
- `trabajo.md` recoge el reparto de trabajo entre las dos personas y el estado de cada hito; es el punto de partida para cualquier agente que se incorpore.
- **Versión inicial (todo lo que hay que construir ahora)**: 1-4 jugadores locales, un submarino, un mapa hecho a mano con hazards estáticos, sónar, mapa de papel y sensores, periscopio, timón/palancas, gancho recolector, pantalla de integridad, colisiones con daños leve/grave/extremo, inundación configurable, reparación con chapas metálicas y victoria al recuperar el tesoro.
- **Fuera de alcance, no implementar**: roguelike, modificadores permanentes, ciclo de misiones, torpedos, sala de carga y lanzador, multijugador online, fauna/enemigos/peces y cualquier red casera. Son visión de versiones futuras.

## 2. Estado real del repositorio

- Unity `6000.6.7f1`, URP `17.6.0`, Input System `1.20.1`, uGUI `2.6.0`. No actualizar paquetes ni el editor sin permiso explícito.
- La plantilla URP conserva `Assets/Scenes/SampleScene.unity`, pero ya hay base jugable: `Bootstrap` con 4 `PlayerSlot`, cámaras divididas y casco estático; `Scripts/` con `Core`, `Multiplayer`, `Stations` (solo `IStation`) y `Submarine` (`SubmarineMotor`, `SubmarineMotorConfig`, `IPowerState` + `PowerStateStub`). El hito 1 está en curso: el motor mueve el proxy `Submarine` y faltan `SubmarineFrame`, `ISubmarinePose` y `WorldRoot`.
- `activeInputHandler: 1` → Input System activo. No hay paquetes de red: el online está **diferido**, así que no añadir Netcode/Relay/Lobby en esta versión.
- Cambios ya presentes en el working tree que **no se deben revertir**: `com.unity.ai.assistant` y `com.unity.ai.inference` en `Packages/manifest.json`, la eliminación de `Assets/Editor/HubForceResolve.cs(.meta)` y el trabajo del hito 1 sin commitear (`Assets/Scripts/Submarine/`, `Assets/SubmarineMotorConfig.asset`, `Assets/Scripts/Core/GameTypes.cs` y los cambios en `Bootstrap.unity`, `GameEvents.cs` e `InputRouter.cs`).
- No editar `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `.vs/` ni los `.csproj`/`.slnx` generados. Son artefactos.

## 3. Arquitectura de multijugador (decidida, no reabrir)

- **Local** de 1 a 4 jugadores con **un gamepad por jugador** y pantalla dividida (`Camera.rect`). Sin soporte de teclado como control de juego en la versión inicial.
- Cada `PlayerSlot` posee un gamepad y una cámara en primera persona. `InputRouter` reparte dispositivos por índice; `CameraRig` aplica el rect correspondiente.
- **Roles libres**: no hay puestos fijos. El tripulante se desplaza por el interior del submarino y usa cualquier mando cercano pulsando interactuar. Una estación solo puede ser ocupada por un jugador a la vez; al alejarse o soltarla se libera.
- El interior del submarino es **estático**: ningún jugador, cámara ni estación cuelga de un transform móvil, así que el movimiento interno es trivialmente relativo al casco. El mundo (terreno y hazards) cuelga de un único `WorldRoot` que nadie mueve en partida: el que navega es el `SubmarineProxy` (§3.1).
- Aislar entrada, ocupación de estaciones y cámaras detrás de interfaces. El online posterior se añadirá sobre esas interfaces, nunca con un parche de red improvisado.

### 3.1 Marco de referencia: mapa estático y casco que navega

- `SubmarineProxy`: `Rigidbody` **sin gravedad**, con un collider hijo por sala etiquetado con su `HullZone`. Es lo único que se mueve y lo que recibe `SubmarineMotor`, corrientes y colisiones. En la escena actual el proxy es el objeto `Submarine` con su `Capsule`.
- El **mapa es estático**: terreno, rocas, columnas, corrientes, minas y tesoro cuelgan de un único `WorldRoot` que **nadie mueve en partida**. El mástil y la cámara del periscopio, y el cable, la punta y la cámara del gancho, cuelgan del casco, para operar desde donde está el submarino.
- La **sala estática** donde vive la tripulación va en un lateral, **fuera del perímetro jugable del mapa**: `MapPlaySetup` aparta la escena del mapa un desfase lateral y mueve el casco con ella para conservar las coordenadas de diseño. El `CharacterController` de la tripulación no hereda velocidad ni rotación de nada, y ninguna cámara cuelga de un transform móvil.
- **Sin cámara de proa**: la ayuda de pruebas del hito 5 (cámara fija al frente cedida a palancas y timón) se retiró al cerrar el hito (§9.7). Pilotar y probar colisiones se hace desde las cámaras de los tripulantes o desde el periscopio.
- `SubmarineFrame` es la única fuente de `ISubmarinePose`. `MapPosition` es la posición del casco **en coordenadas de diseño del mapa** (transform del proxy − posición de la raíz del mapa). Como el mapa no se mueve, esa coordenada coincide con la pose física del casco: vista, colisión, sonda de terreno y sónar apuntan al mismo sitio.
- **Sin rebase**: con el mundo quieto no hay deriva de coordenadas que corregir. `MapPosition` no se corrige nunca y los confines del mapa y la sonda de terreno se evalúan en ella.
- API para el resto de sistemas: `ISubmarinePose { MapPosition, Yaw, Velocity, WorldToSubmarine, SubmarineToWorld }`.
- Capas en `ProjectSettings/TagManager.asset`: `Interior`, `HullProxy`, `World`, `Hazard`. Las máscaras de sónar, gancho y sonda de terreno excluyen `Interior`.

## 4. Estructura y salas del submarino

```text
Assets/
  Scenes/            # Bootstrap.unity (arranque y sistemas), SubmarineInterior.unity (casco y salas, aditiva), SubmarineTest.unity (mapa a mano)
  Prefabs/           # SubmarineInterior, SubmarineProxy, CrewPlayer, Station_*, Rock, Column, TerrainArch, Current, Mine (el tesoro no es prefab: es la perla del mapa)
  Data/              # ScriptableObjects de balance (daño, inundación, sónar, motor, agua)
  Scripts/
    Core/            # GameFlow, GameEvents, GameTypes (HullZone, DamageLevel), ServiceLocator mínimo
    Submarine/       # SubmarineMotor, SubmarineProxy, SubmarineFrame, ISubmarinePose, PowerSystem, DamageSystem, FloodingSystem, IntegrityState, RepairPoint, LeakJet
    Stations/        # IStation, StationBase, Wheel, Levers, Sonar, Periscope, Grapple
    Environment/     # Rock, Column, TerrainArch, Current, Mine, TreasureCollectible (sin fauna ni IA)
    UI/              # HUD por jugador, MapHUD, IntegrityHUD, AlarmHUD
    Multiplayer/     # PlayerSlot, InputRouter, CameraRig, CrewController
  Tests/             # EditMode y PlayMode
```

Jerarquía en runtime: `Bootstrap` carga `SubmarineInterior` de forma aditiva; todo el mapa cuelga de `WorldRoot`; el `SubmarineProxy` queda fuera del `WorldRoot` y el interior nunca se parenta a él.

Salas y contenido obligatorio:

| Sala | Estaciones / elementos |
|---|---|
| Sala de mandos | Timón (yaw) y periscopio |
| Sala de sensores | Sónar y sensores |
| Sala de máquinas | Motor del submarino y suministro eléctrico |
| Sala de información/documentación | Mapa en papel e información del submarino |
| Sala del gancho recolector | Puesto del cabestrante y cámara del gancho cedida al ocupante (el cable y la punta cuelgan del casco) |

- Namespace `SonarCrew.<Modulo>`. Un `.asmdef` por módulo es opcional; si se añade, actualizar referencias y no romper los Tests.
- Configuración numérica (umbrales de daño, velocidades, radio de sónar, capacidad de chapas, modo de agua) en `ScriptableObject`, nunca literal repetido.

## 5. Sistemas y responsabilidades

| Sistema | Responsabilidad | Dependencias |
|---|---|---|
| `CrewController` | Movimiento en primera persona dentro del submarino, detección de estación cercana, liberación al alejarse. | `PlayerSlot`, `InputRouter` |
| `StationBase` / `IStation` | Dueño único, *prompt*, `TryOccupy`/`Release`, bloqueo si la sala está dañada o sin energía. | `CrewController`, `HullZone` |
| `PlayerSlot` / `InputRouter` / `CameraRig` | 4 *slots*, un gamepad por slot, rects de cámara, arbitraje de ocupación. | Input System |
| `SubmarineMotor` | Empuje avance/retroceso, ascenso/descenso, timón (yaw) y arrastre sobre el `Rigidbody` del **proxy**; confines y sonda de terreno en coordenadas de mapa. Solo física en `FixedUpdate`. | `SubmarineProxy`, mandos de la sala de mandos, `PowerSystem` |
| `SubmarineProxy` / `SubmarineFrame` / `ISubmarinePose` | Collider hijo por sala, pose de mapa y conversiones; el resto de sistemas leen solo la interfaz. | `SubmarineMotor`, `TagManager` |
| `PowerSystem` | Suministro eléctrico de la sala de máquinas; decide qué estaciones quedan sin energía. | `HullZone` |
| `SonarSystem` | `SphereCast`/`OverlapSphere` desde la pose del proxy, filtrado por capas (`World`/`Hazard`, nunca `Interior`); lista de contactos y *blips* en HUD. Detecta terreno y hazards estáticos; sin fauna. | `GameEvents`, `PowerSystem`, `ISubmarinePose` |
| `NavigationSystem` | Coordenadas y altitud desde `ISubmarinePose.MapPosition`; marcador sobre el mapa de papel de la sala de información. | `ISubmarinePose` |
| `PeriscopeStation` + `PeriscopeRig` | El puesto con el ocular vive en la sala de mandos; el mástil y su cámara cuelgan del casco a 1,9 m del centro y giran 360º sobre su eje; cesión temporal de la vista al ocupante. | `CameraRig`, `PowerSystem`, `ISubmarinePose` |
| `GrappleStation` + `GrappleHook` | El cable, la punta y su cámara cuelgan del casco (`GrappleHook`, arranque a 1,05 m bajo el centro); la estación de la sala solo acciona el cabestrante y cede la vista al ocupante. Con daño grave se retrae y queda fuera de servicio. | `TreasureCollectible`, `ISubmarinePose` |
| `DamageSystem` | Mapear `OnCollisionEnter` de los colliders hijo del proxy (impulso y punto de contacto) a `HullZone`/sala y a nivel leve/grave/extremo; emitir eventos. | `IntegrityState`, `SubmarineProxy` |
| `TreasureCollectible` | Único objetivo: la perla `Perla_Tesoro` del mapa, en `TreasureSpot` sobre el pedestal (`MapRoot`, capa `World`, sin collider). El gancho la captura por distancia a su superficie y avisa con `GameEvents.TreasureRecovered`. | `GrappleHook`, `GameFlow` |
| `FloodingSystem` | Apertura de fugas por sala dañada, reparación con chapas y derrota. Respeta el modo de agua configurado. | `DamageSystem` |
| `IntegrityHUD` | Vista de águila esquemática, salas marcadas, alarmas y funcionalidades perdidas. | `IntegrityState`, `PowerSystem` |
| `GameFlow` | Objetivo → victoria; daño extremo o inundación → derrota; reinicio de partida. | Todos |

### Reglas de estado

- Daño **leve**: solo alarma, sin pérdida de integridad. Daño **grave**: alarma + fuga + pérdida de función según la sala. Daño **extremo**: derrota inmediata.
- Una sala con daño grave sin reparar aplica **exactamente** este efecto:

| Sala dañada | Efecto funcional |
|---|---|
| Sala de mandos | Se pierde el control del timón: imposible girarlo y el submarino queda quieto. El periscopio se puede usar, pero **no se puede rotar la cámara**. |
| Sala de sensores | El sónar deja de funcionar; los sensores dan datos **erróneos y aleatorios**. |
| Sala de máquinas | Al producirse el daño se elige al azar (50%/50%): **paro completo del motor** (el submarino deja de acelerar) o **fallo eléctrico** (pierden energía las estaciones dependientes). |
| Sala de información/documentación | El mapa muestra daños **falsos**, suenan alarmas ocasionalmente y la información mostrada no es precisa. |
| Sala del gancho recolector | El gancho se retrae automáticamente y deja de funcionar. |

- Reparar cierra la fuga y restaura la función de esa sala, y **no es instantáneo**: hay que mantener el botón de interactuar `RepairSeconds` (5 s por defecto, campo de `RepairPoint`) junto a la fuga; al soltarlo se pierde el avance y se consume una chapa al completar. Si se dañan varias salas a la vez se aplican todos sus efectos; no hay precedencia definida entre ellos.
- La fuga se ve como un **chorro de agua** (`LeakJet`) que entra en la sala desde el boquete de babor y cae al suelo; solo emite con daño grave y se corta al cerrar la fuga con la chapa. Es la marca que guía a la tripulación, no un cartel de interfaz.
- **Agua** (`WaterConfig.aguaNuncaBaja`):
  - **Valor por defecto: desactivado** → el nivel baja lentamente mientras el submarino no tenga daños activos.
  - **Activado**: el nivel nunca baja, incluso cuando no hay daños ni fugas.
  - El modo se configura **antes de empezar la partida y queda bloqueado durante la misma**; no se puede alternar en caliente.
  - Reparar una chapa cierra la fuga y restaura la función; **no reduce el agua por sí mismo**. La reducción, si la hay, la decide únicamente el modo configurado.
- La colisión debe influir en trayectoria mediante el impulse físico, no con animaciones falsas: el impulso se aplica al `Rigidbody` del proxy. El casco **no cabecea ni escora**: el `Rigidbody` lleva `FreezeRotationX|Z`, así que ni las colisiones ni las explosiones lo vuelcan y la única rotación es la guiñada del timón.
- El entorno de la versión inicial es estático: **rocas, columnas, arcos estrechos de terreno, corrientes laterales/verticales que empujan el submarino y minas**. **No crear peces, ballenas ni IA de fauna.**

## 6. Orden de implementación y definición de "hecho"

1. **Hito 0 — Base**: escena `Bootstrap`, iluminación/agua/niebla URP, interior estático placeholder con `SubmarineProxy` de prueba, 4 `PlayerSlot` con gamepad, 4 `CameraRig` con `Camera.rect` y `CrewController` caminando dentro del casco. *Hecho*: arranca con 1 y 4 gamepads; cada jugador se mueve de forma independiente y ninguna cámara cuelga de un transform móvil.
2. **Hito 1 — Submarino**: `SubmarineMotor` + `SubmarineProxy` + `SubmarineFrame` + `ISubmarinePose` + timón/palancas + confines del mapa. *Hecho*: manejo estable en `FixedUpdate` sin atravesar el suelo; el interior no se mueve y el mapa tampoco; el casco navega por el mapa con `MapPosition` cuadrando con su pose física.
3. **Hito 2 — Estaciones y salas**: framework `IStation`, ocupación por proximidad y liberación, cinco salas del §4 y `PowerSystem`. *Hecho*: cualquier jugador llega a cualquier estación libre; una estación ocupada no puede ser arrebatada; la sala dañada aplica el efecto del §5 y la falta de energía desactiva las estaciones dependientes.
4. **Hito 3 — Navegación**: sónar de terreno/hazards desde la pose del proxy, mapa de papel, altitud y coordenadas de `ISubmarinePose.MapPosition`. *Hecho*: contactos visibles en HUD y marcador coherente con la posición de mapa, también con el casco lejos del origen del mapa.
5. **Hito 4 — Objetivo**: **un único tesoro** + gancho + cámara de baja calidad + victoria. *Hecho*: partida completable con el mapa a mano (varios objetivos quedan para versiones futuras).
6. **Hito 5 — Daños**: zonas/salas, umbrales, alarmas, los cinco efectos por sala, fallo 50/50 de máquinas, inundación en **ambos modos** con bloqueo tras el inicio, chapas y derrota. *Hecho*: leve/grave/extremo cumplen la spec; en modo "nunca baja" el agua se mantiene; con el modo por defecto baja sin daños.
7. **Hito 6 — Entorno y pulido**: rocas, columnas, arcos estrechos, corrientes laterales/verticales y minas, todos bajo `WorldRoot`; HUD de integridad por salas, alarmas y audio, feedback visual. *Hecho*: partida legible, sin fauna y sin placeholders de texto; ninguna pieza del mapa fuera del `WorldRoot`.
8. **Hito 7 — Verificación**: tests y playtest con 1 y 4 gamepads. *Hecho*: tests en verde y checklist manual completado.

No avanzar al hito siguiente si el anterior no cumple su "hecho".

## 7. Convenciones de código

- C# con `namespace SonarCrew.*`, PascalCase para tipos/métodos, `_camelCase` para campos privados, `[SerializeField]` para referencias de escena.
- Comunicación entre sistemas con eventos C# (`GameEvents`) o referencias inyectadas; **nada de** `FindObjectOfType`/`GameObject.Find` dentro de `Update`.
- Física del submarino en `FixedUpdate`; movimiento/interacción del tripulante y UI en `Update` o callbacks del Input System.
- El `WorldRoot` no se mueve en partida: lo que navega es el `SubmarineProxy`. Prohibido mover el interior o parentar tripulación al proxy. Las coordenadas de diseño del mapa son las de `ISubmarinePose.MapPosition` (posición del casco − raíz del mapa).
- Las capas `Interior`, `HullProxy`, `World` y `Hazard` se documentan en `ProjectSettings/TagManager.asset`; el interior nunca entra en las máscaras de sónar, gancho ni sonda de terreno.
- Un gamepad por `PlayerSlot`; no asumir teclado. Usar `InputAction` por jugador con `PlayerInput` o un `InputRouter` explícito.
- Usar `LayerMask` para sónar/colisiones; documentar etiquetas y capas en `ProjectSettings/TagManager.asset` si se crean nuevas.
- UI con uGUI. No asumir TextMeshPro disponible sin verificarlo en el manifest.
- Los `.meta` los genera Unity: no editar GUIDs a mano; mover/renombrar archivos desde el Editor o con `AssetDatabase`.
- No editar escenas/`.asset` a mano salvo que sea imprescindible; si se hace, conservar YAML y referencias intactas y revisar el diff.
- Commits pequeños y en español, incluyendo siempre los `.meta`. **No hacer commit ni push salvo que se pida explícitamente.**

## 8. Pruebas

- **EditMode**: conversión mundo↔submarino y `MapPosition` relativa a la raíz del mapa, daño por impulse y mapeo punto→sala, los cinco efectos por sala (incluido periscopio sin rotación, datos aleatorios de sensores, mapa con daños falsos y gancho retraído), elección aleatoria 50/50 del fallo de máquinas, ambos modos de agua y bloqueo del ajuste tras iniciar partida, filtro de sónar, arbitraje de ocupación, transición objetivo→victoria.
- **PlayMode**: arranque de escena, 4 slots con gamepad, mapa cargado y quieto con el casco navegando, sala estática fuera del perímetro, colisión→alarma→fuga→reparación→restauración de función→estado final, cambio de jugador de estación, corrientes que empujan y minas que dañan, y recuperar el tesoro del mapa con el gancho del casco (`TreasureSetup.RunBatchPlay`).
- **Manual**: partida con 1 y con 4 gamepads; recorrer las cinco salas y provocar un daño en cada una; periscopio, gancho, sónar y mapa; colisión leve, grave y extrema; comprobar el único tesoro, los dos modos de agua y que el ajuste no cambia en partida; comprobar que solo se mueve el casco y que mapa y sónar cuadran con la posición real.

## 9. Decisiones pendientes (no bloquean empezar)

1. ¿Hay límite de tiempo en la partida? (El número de objetivos ya está cerrado: uno en la versión inicial.)
2. Arte y audio: usar primitivas/placeholders o importar assets propios.
3. Tamaño definitivo del mapa y colocación lateral de la sala estática: la escena del mapa se aparta 600 m en X con `MapPlaySetup` hasta cerrar el mapa a mano.
4. Balanceo de cabina ante impactos: al ser la sala una pieza estática, el balanceo, si se quiere, es solo cosmético sobre la raíz visual del interior en el hito 6.

5. **Periscopio en el casco (cerrada el 2026-11-30)**: el mástil y la cámara cuelgan del `SubmarineProxy` (`PeriscopeRig`, a 1,9 m sobre el centro del casco) para que la vista salga de la posición real del submarino y herede su rumbo; la sala de mandos conserva el ocular y el puesto de mando. Se monta con `SonarCrew > Periscopio > Montar en el casco` (`PeriscopeSetup`) y se comprueba con `Validar montaje`.
6. **Gancho en el casco (cerrada el 2026-11-30)**: al sacar la sala estática fuera del mapa, el cable, la punta y la cámara del gancho pasaron del interior al `SubmarineProxy` (`GrappleHook`, arranque a 1,05 m bajo el centro). La estación de la sala del gancho queda como mando en remoto y cede la vista al ocupante; con daño grave el gancho se retrae y la estación queda fuera de servicio. Se monta con `SonarCrew > Gancho > Montar en el casco` (`GrappleSetup`) y se comprueba con `Validar montaje`.
7. **Cámara de proa (temporal, retirada el 2026-12-01 al cerrar el hito 5)**: `BowViewRig` era una cámara fija a 1,1 m por delante del casco que se cedía al ocupante de las palancas o del timón. Se borraron `Assets/Scripts/Stations/BowViewRig.cs` y `Assets/Editor/BowSetup.cs`, el objeto `CamaraProa` de `Bootstrap` y las propiedades `BowView` de `LeversStation` y `WheelStation` con sus llamadas en `OnOccupied`/`OnReleased`. No queda ninguna referencia: si hace falta una vista de pilotaje, se usa la cámara del tripulante o el periscopio.
8. **Tesoro del mapa (cerrada el 2026-11-30)**: el objetivo es la perla que `OceanMap` ya dibuja en `TreasureSpot` (`Perla_Tesoro` sobre el pedestal, ahí está el `TreasureCollectible`), no un cofre de pruebas. Se borraron el prefab y el material del placeholder y su herramienta; la perla no tiene collider (el obstáculo es el pedestal) y el gancho mide la distancia a su superficie (`TreasureCollectible.DistanceTo`) para capturarla. `SonarCrew/Tesoro` (`TreasureSetup`) la repone si falta, valida el montaje y comprueba en Play que recuperarla da la victoria.
9. **Interior de A y hito 5 (cerrada el 2026-12-01)**: `SubmarineInterior` pasa a ser **artefacto manual** (vestimenta de A más ajustes a mano), así que `Hito5Setup` **parchea** la escena —integridad, inundación, plano de agua y una `Fuga` con chorro por sala— en vez de regenerarla; el agua y las fugas se colocan con los `BoxCollider` de cada sala, no con coordenadas fijas. El aparejo del gancho que dibujaba el interior se retira (`GrappleSetup`): con la pieza en el casco habría dos `GrappleHook` y el de la sala ganaría el registro del `ServiceLocator` sin moverse con el submarino. El periscopio se queda como en `Hito-5` (mástil y cámara en el casco) y los mandos del timón y las palancas son los de `main`; la cámara de proa temporal se retiró al cerrar el hito (§9.7).

10. **Hito 3 integrado desde `feat/hito-1` (cerrada el 2026-12-01, rama `Hito-6b`)**: los scripts del sónar y la navegación (`SonarSystem`, `SonarContact`, `SonarConfig`, `NavigationSystem`, `Hito3Setup`, `SubmarineTestSetup`) nunca llegaron a `main` porque el PR #3 se fusionó a `feat/hito-1`. A petición explícita, `Hito-6b` los trae con un merge (6f5d610) y las adaptaciones al mundo estático: `SubmarineFrame` conserva su versión sin rebase más `WorldToMap`/`MapToWorld`, el `SonarSystem` no emite con daño grave en la sala de sensores (lee `IntegrityState`) y `Hito3Setup` carga el `SonarConfig` después de abrir la escena (cargado antes, en batch perdía la referencia). El `SonarSystem` vive en el objeto `Submarine` de `Bootstrap` con máscara `World|Hazard`. El *marcador del mapa de papel* del 6b sigue pendiente del cierre del mapa de A (§9.3).

El resto de decisiones (multijugador, roles, salas, efectos de daño, agua, tesoro y hazards) están cerradas; no reabrirlas sin petición explícita.

## 10. Primer paso del agente

1. Leer `README.md` y este `AGENTS.md`; respetar las decisiones confirmadas en §3.
2. Comprobar `git status` y no tocar los cambios del usuario reseñados en §2.
3. Comprobar en `trabajo.md` el estado real: si el hito 0 ya está cerrado (lo está), continuar por el hito pendiente más bajo de la persona elegida con sus dependencias cumplidas; verificar compilación y tests antes de seguir.
