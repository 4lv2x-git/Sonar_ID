# trabajo.md — Reparto de trabajo por hitos

Documento operativo para dos personas (o dos agentes) trabajando en paralelo sobre Sonar Submarine Crew.
Última actualización: 2026-12-01.

- `README.md` es la especificación de producto.
- `AGENTS.md` contiene las decisiones técnicas, la arquitectura y los hitos oficiales (0–7).
- Este archivo **reparte** esos hitos entre dos frentes y fija los contratos, la propiedad de archivos y el estado.

## 1. Cómo lo usa un agente

1. Lee `README.md`, `AGENTS.md` (§3.1 incluida) y este archivo, en ese orden.
2. Comprueba `git status` y `git log --oneline -5`.
3. Elige **una persona** (A o B). No mezcles ambas en la misma rama ni en el mismo commit.
4. Toma el hito pendiente más bajo de tu persona cuyas dependencias estén cumplidas. No adelantes hitos.
5. Al cerrar un hito: cumple su criterio de "hecho" (§7), actualiza la tabla de estado (§1) y haz un commit pequeño en español.
6. No hagas push salvo que se pida explícitamente.

Reglas de convivencia:

- Un hito no está "hecho" por compilar: exige la prueba o checklist que dice `AGENTS.md` §6.
- Los archivos compartidos (`GameEvents`, `ServiceLocator`) solo admiten cambios **aditivos** y se anuncian en el mensaje del commit.
- Las escenas y el prefab del proxy los toca una sola persona a la vez. Se trabaja con escenas aditivas y prefabs para no bloquearse (§6).
- Nada de `FindObjectOfType`/`GameObject.Find` en `Update`; comunicación por eventos o referencias inyectadas.
- Si una decisión del `AGENTS.md` estorba, no se cambia en silencio: se anota en §9 de `AGENTS.md` y se pregunta.

### Estado actual

| Hito | Persona | Estado | Nota |
|---|---|---|---|
| 0 — Base | A + B | Hecho (`260f1aa`) | `Bootstrap` con 4 slots, cámaras divididas, tripulante y casco estático |
| 1 — Submarino | A | Hecho | `SubmarineProxy`, `SubmarineFrame`, `ISubmarinePose`, rebase, confines y sonda en coordenadas de mapa; herramienta de Editor de montaje |
| 2 — Estaciones y salas | B | Hecho (`8e311fd`, en `main` por `4ada732`) | `StationBase`, `PowerSystem`, las cinco salas, las nueve estaciones y HUD por jugador; herramienta de Editor `SubmarineInteriorBuilder` |
| 3 — Navegación | A | Hecho (`df3202a`, integrado en `Hito-6b` el 2026-12-01) | El PR #3 se fusionó a `feat/hito-1`, no a `main`; `Hito-6b` trae el merge (6f5d610) y monta `SonarSystem`/`NavigationSystem` en el casco con `Hito3Setup` adaptado |
| 4 — Objetivo | B | Hecho (`9d6c387`, en `main` por `4e65095`) | Gancho con cabestrante y vista, tesoro único, victoria y reinicio. Desde `Hito-5` el cable, la punta y la cámara cuelgan del casco (`GrappleSetup`) y el objetivo es la perla del mapa en `TreasureSpot` (`TreasureSetup`) |
| 5 — Daños | B | Hecho (`049ec98`, integrado en `main`) | `DamageSystem` (impulso y punto → sala y severidad), `IntegrityState`, los cinco efectos por sala, 50/50 de máquinas, `FloodingSystem` con los dos modos y bloqueo del ajuste, chapas con reparación sostenida (5 s), derrota, agua visible, fugas con **chorro de agua** y `IntegrityHUD`; `Hito5Setup` (parchea el interior, no lo regenera) y `Hito5Validation` (73/73) |
| 6a — Entorno | A | Hecho (`feat/hito-6-a`) | Hazards cableados y validados en `OceanMap`; sondas de juego 3/3 (corriente lateral 1,57 m/s, vertical 1,14 m/s, mina detona); el mapa ya se carga solo al jugar |
| 6b — Pulido, HUD y audio | B | Hecho en rama `Hito-6b` | `HudStyle` (paneles, contorno, colores por jugador), HUD grande, banner de ocupación con color de jugador, pantalla de sónar con blips, vista de águila en `IntegrityHUD`, audio procedural (`Hito6bAudioSetup` + `HudAudio`), sensores y mapa con posición real. `Hito6bValidation` 35/35; el marcador del mapa de papel queda a la espera del cierre del mapa de A |
| 7a — PlayMode y playtest | A | Pendiente | |
| 7b — EditMode de reglas | B | Pendiente | |
| Extra — Cuerpos de tripulante (modelos y animaciones) | A (montaje) | Hecho (sin commitear) | 4 cuerpos humanoides con locomoción; ver notas del extra en §3 |

## 2. Contratos compartidos

El hito 0 ya dejó parte del contrato. Lo que falta se enumera aquí; es lo primero que se cierra si alguien se incorpora tarde.

| Contrato | Estado | Dueño | Consumidor | Nota |
|---|---|---|---|---|
| `IStation` | Existe | B | `CrewController` | Solo `TryOccupy`/`Release`/estado de ocupación |
| `StationBase` + ocupación única | Pendiente (hito 2) | B | A | Bloqueo por sala dañada y por falta de energía |
| `IPowerState` | Existe | A | `SubmarineMotor` | `HasPower` + `PowerChanged` |
| `PowerStateStub` | Existe | A | — | Siempre con energía; B lo sustituye en el hito 2 por `PowerSystem` |
| `PowerSystem` | Pendiente (hito 2) | B | A, estaciones | Implementa `IPowerState` |
| `GameEvents` | Existe | Compartido | Ambos | Solo cambios aditivos; hoy tiene jugador, estación, `HullImpacted`, fugas, alarma y `TreasureRecovered` (hito 4) |
| `TreasureCollectible` + `GameEvents.TreasureRecovered` | Existe (hito 4) | B | `GrappleHook`, `GameFlow` | Tesoro único: la perla `Perla_Tesoro` de `OceanMap` en `TreasureSpot`, capa `World` y sin collider; cuelga de `MapRoot` y se registra en el `ServiceLocator` para que el gancho lo resuelva |
| `HullZone` / `DamageLevel` | Existen (`Core/GameTypes.cs`) | B | `DamageSystem`, A | No mover de sitio; A los lee |
| `SonarContact` + evento de contactos | Existe (hito 3, integrado en `Hito-6b`) | A | B (HUD) | Struct + lista inmutable por emisión |
| `ISubmarinePose` | Existe | A | B (2, 4, 6b) | `MapPosition`, `Yaw`, `Velocity`, `WorldToSubmarine`, `SubmarineToWorld` |
| `SubmarineFrame` + `WorldRoot` | Existe | A | B | Pose inversa y rebase; única autoridad del `WorldRoot` |
| `SubmarineProxy` con collider por sala | Existe | A | B (hito 5) | Cada collider hijo con su `HullZone` |
| Capas `Interior`, `HullProxy`, `World`, `Hazard` | Existe | A | Ambos | En `ProjectSettings/TagManager.asset` |

Regla de oro: B nunca lee el `transform` del proxy ni del motor; usa `ISubmarinePose`. A nunca escribe en `Stations/` ni en `UI/`.

## 3. Persona A — vehículo, percepción y entorno

Hitos oficiales: **1, 3, 6a, 7a**. Orden interno obligatorio: **1 → 3 → 6a → 7a**.

| Hito | Contenido | Depende de | Entrega a B |
|---|---|---|---|
| 1 | `SubmarineProxy` (Rigidbody sin gravedad, collider hijo por sala con `HullZone`), `SubmarineFrame`, `WorldRoot`, `ISubmarinePose`, rebase, confines y sonda de terreno en coordenadas de mapa, motor y timón/palancas sobre el proxy | 0 | Pose de mapa y proxy con colliders por sala |
| 3 | `SonarSystem` (`SphereCast`/`OverlapSphere` con máscara `World`/`Hazard`), `SonarContact`, altitud y coordenadas de `MapPosition` | 1 | Evento de contactos para HUD y mapa |
| 6a | Rocas, columnas, arcos estrechos, corrientes laterales/verticales y minas, todo bajo `WorldRoot` y en capas `World`/`Hazard` | 1 y 3 | Hazards reales que el sónar ya detecta |
| 7a | PlayMode: arranque, 4 slots con gamepad, rebase, corrientes y minas, cadena colisión→fuga con los sistemas de B; checklist manual con 1 y 4 gamepads | 0–6a y los hitos 2, 4 y 5 de B | — |

Notas del hito 1 (cerrado el 2026-11-26):

- El objeto `Submarine` de `Bootstrap` pasa a ser el `SubmarineProxy`; conserva `Rigidbody`, `Capsule` y `SubmarineMotor`.
- Añadir un collider hijo por sala (cinco) con su `HullZone`; son el punto de contacto que B mapea a daño.
- `SubmarineFrame` copia la pose inversa completa al `WorldRoot` en `FixedUpdate`; el interior no se toca.
- `ISubmarinePose.MapPosition` acumula recorrido y **no** se rebasa: confines, sonda, sónar y mapa lo usan. `SubmarineMotor` ya limita con `MapPosition`, no con la posición del `Rigidbody`, que se rebasa.
- Rebase cada `rebaseDistance` (2000 m por defecto) con interpolación apagada durante el salto.

Notas del hito 3: el sónar no pinta HUD; entrega contactos y posición. El mapa de papel y los *blips* son de B (6b).

Notas del hito 6a (cerrado el 2026-12-01, rama `feat/hito-6-a`):

- Las jambas de las puertas de minas (`Hito_Puerta_A/B/C`) ahora son sólidas (World + MeshCollider): definían el paso y el casco las atravesaba. El resto del vestuario pasa a capa World sin collider: no ensucia el sónar (no hay collider que detectar) y la cámara del gancho (máscara `World|Hazard|HullProxy`, hito 4) sí lo dibuja.
- Bug corregido en `SnapMinToFloor` (r18): usaba la Y del padre inmediato como origen del sistema de diseño y enterraba decenas de metros a los hijos de hijos (las bases de los arcos). Ahora usa la Y de la raíz del mapa.
- `MapSceneLoader` (en `Bootstrap`, WorldRoot) carga `OceanMap` en aditivo al arrancar si no hay mapa abierto; `OceanMap` está en Build Settings; el reinicio de `GameFlow` ya no deja la partida sin mapa. Menú «SonarCrew/Mapa OceanMap (persona A)/6. Montar partida»: normaliza los colliders del proxy a `HullProxy` (el `Capsule` visual quedó en Default y sus contactos no valían para minas/corrientes), añade el loader y abre la partida.
- «3. Validar escena» ahora valida el hito 6a: config/máscara/trigger de las corrientes, config/máscara/collider de las minas, capas de todo lo sólido y visible del mapa, terreno en World con collider, sin raíces fuera de MapRoot y sin props hundidos bajo la malla (por huella). La validación de juego añade sondas: corrientes lateral y vertical empujan al casco (1,57 y 1,14 m/s) y una mina detona al contacto y queda desactivada.
- Revisión visual con subagentes de visión sobre las 20 capturas: arcos apoyados, columna del eslalom plantada, sin props bajo la malla; guijarros RPG y corales retocados (leían como placeholders blancos y cajas grises); encuadres 02/03/10/13 rehechos. Pendiente para 6b (B): las corrientes no se perciben (las motas de sedimento son deliberadamente sutiles); el daño/alarma de las minas llega con el hito 5.
- El cofre del hito 4 (`TreasureCollectible`) no está en ninguna escena ahora mismo y `Hito4Setup` lo cuelga 6 m bajo el casco en el punto de aparejo, no en el `TreasureSpot` del mapa: B debe recolocarlo para que la partida del OceanMap sea completable. **Nota (B, 2026-12-01)**: en la rama `Hito-6b` el objetivo sigue siendo la perla `Perla_Tesoro` (§9.8 de AGENTS: el cofre de pruebas se retiró): tras fusionar `main`, la perla con su `TreasureCollectible` está en `OceanMap` sobre `TreasureSpot`, así que la partida es completable; lo confirma `TreasureSetup` si hay duda.
- **Aviso a A (B, 2026-12-01, rama `Hito-6b`)**: el merge de `origin/main` en `feat/hito-6-a` (15d93e4) descartó los cambios de `Bootstrap.unity` del propio 6a (2c04441): el `MapSceneLoader` del WorldRoot y el `Capsule` del proxy en capa HullProxy no llegaron a `main`, así que las minas y corrientes no detectaban al casco y el reinicio se quedaba sin mapa. La rama `Hito-6b` los restaura con la herramienta «6. Montar partida» (commit 88bc40a). Al integrar de vuelta en `main`, que no se vuelvan a perder.

Riesgo descubierto en el 6a para el hito 3 (ver `§8`): al viajar, `WorldRoot` sigue la pose inversa del proxy, así que el casco recorre el diseño al doble de ritmo que `MapPosition` acumula (vista del interior y colisionas coinciden entre sí; `MapPosition` queda a la mitad de la coordenada de diseño real del proxy). El sónar y el marcador del mapa de papel tienen que decidir la coordenada canónica (convertir con `MapRoot.worldToLocal` o ajustar la acumulación del frame); verificarlo en el playtest del 7a. **Nota (B, 2026-12-01, rama `Hito-6b`)**: en el código fusionado el mundo es estático (AGENTS §3.1): `MapRootAttachment` coloca el mapa una sola vez y NADIE mueve el `WorldRoot` en partida (el `SubmarineFrame` de esta rama no copia ninguna pose inversa; comprobado sobre el árbol fusionado). El `SonarSystem` montado aquí emite en `ISubmarinePose.MapPosition` directamente y no usa `MapRoot.worldToLocal`. Si el síntoma del doble de ritmo reaparece en el 7a, probablemente sea velocidad del motor o de corrientes, no el marco de referencia.

Notas del hito 6a: las corrientes aplican fuerza al proxy; las minas aplican impulso al proxy. Ninguna malla del mapa puede quedar fuera del `WorldRoot`.

Notas del extra — cuerpos de tripulante (cerrado el 2026-12-01, sin commitear):

- Un modelo visible por slot con animaciones de locomoción: Floreswa `male01_3`/`male02_3`/`male03_1`/`male03_2` reimportados como Humanoid (mapeo automático válido, 23 huesos), escalados a 1,8 m (los FBX miden 2,73 m) y orientados a +Z. Animaciones: clips humanoides de Kevin Iglesias "Human Animations" (Idle, Walk/Run en 8 direcciones, Sprint en 5, Jump, Fall), con loopTime activado; el blend es 2D cartesiano libre por SpeedX/SpeedY en m/s medidos con los gemelos [RM].
- Nuevos archivos: `Scripts/Multiplayer/CrewBodyDriver.cs` (runtime: velocidad del `CharacterController` del walker → Animator en `LateUpdate`; `CrewController` queda intacto) y `Editor/CrewModelsSetup.cs` (menú «SonarCrew/Modelos de tripulante»: preparar FBX, montar y validar, capturas, sonda en play). Assets generados: `Animation/Crew/CrewLocomotion.controller`, `Prefabs/CrewBody_0..3`, capas `Crew0..Crew3` (índices 12-15) y montaje en `Bootstrap` (cuerpo `Cuerpo` bajo cada `PlayerSlot_i`, pies al fondo de la cápsula).
- El propio jugador no ve su cuerpo: cada `PlayerCamera_i` excluye su capa `CrewN`; el resto de la tripulación sí lo ve. Los cuerpos no llevan colliders: el walker sigue siendo el único volumen del jugador.
- Sonda en play (`PlayProbeCli`): activa los 4 slots sin mandos destruyendo el `GameFlow` de la sonda y camina con `InputRouter.simulatedInput`; verificados walk real en 3/4 slots y FPV limpia (nada del cuerpo propio, tripulantes ajenos visibles). Pendiente conocido y preexistente: el walker del slot 2 (spawn (-2,1,2)) choca con la máquina al caminar hacia +Z; es cosa del interior (B), no del cuerpo.
- Revisión visual con subagentes de visión sobre `Captures/crew` (9 poses de editor + 5 de play): retarget correcto, mallas íntegras, cero píxeles magenta, pies apoyados.

## 4. Persona B — estaciones, estado y UI

Hitos oficiales: **2, 4, 5, 6b, 7b**. Orden interno obligatorio: **2 → 4 → 5 → 6b → 7b**.

| Hito | Contenido | Depende de | Entrega a A |
|---|---|---|---|
| 2 | `StationBase` + ocupación única por proximidad y liberación, `PowerSystem` real, las cinco salas con sus estaciones | 0 | `IPowerState` real (sustituye al stub) |
| 4 | Un único tesoro, `GrappleStation` + gancho estático + cámara de baja calidad (`RenderTexture`), victoria y reinicio en `GameFlow` | 2 · `ISubmarinePose` (1 de A) | Estado objetivo→victoria |
| 5 | `DamageSystem` (impulso y punto de contacto del proxy → `HullZone`/severidad), `IntegrityState`, los cinco efectos por sala, fallo 50/50 de máquinas, inundación en ambos modos con bloqueo del ajuste, chapas y derrota | 2 · proxy con colliders (1 de A) | `IntegrityState` y eventos para el HUD |
| 6b | HUD de integridad, `MapHUD` con marcador y *blips*, `AlarmHUD`, alarmas y audio, feedback visual | 5 · hito 3 de A | — |
| 7b | EditMode: daño punto→sala, los cinco efectos, 50/50, inundación en ambos modos y bloqueo, arbitraje de ocupación, transición a victoria | 2, 4 y 5 | — |

Notas del hito 2: `CrewController` ya detecta estación cercana y pide ocupación; `StationBase` debe ser quien arbitre el dueño único y libere al alejarse. `PowerSystem` implementa `IPowerState` y decide qué estaciones quedan sin energía.

Notas del hito 4: el gancho (`GrappleHook`) es equipo del casco y cuelga por debajo del centro del proxy, junto a la estación que lo manda (§3.1). La captura se mide en el mundo físico entre la punta y el tesoro. La estación manda en remoto (stick derecho ajusta el cable, `[X]` suelta/iza del todo) y **cede la vista al ocupante como el periscopio**: cámara fija bajo el casco, sin rotación, con máscara `World`/`Hazard`/`HullProxy` para verse el propio gancho. El objetivo es la perla que el mapa dibuja en `TreasureSpot` (con `TreasureCollectible`, sin collider), no un cofre de pruebas: `TreasureSetup` la repone, valida el montaje y comprueba en Play que recuperarla da la victoria. El reinicio recarga la escena de arranque, así que `Bootstrap` debe estar en Build Settings (lo añade la herramienta).

Notas del hito 5 (integrado con el mapa interior de A el 2026-12-01): `DamageSystem` vive en el objeto `Submarine` de `Bootstrap`, no en el prefab del proxy. `Hito5Setup` **parchea** `SubmarineInterior` (no la regenera, es artefacto manual de A): añade `Integridad`, `Inundacion`, el plano de agua y una `Fuga` por sala con su **chorro de agua** (`LeakJet`), colocado a partir de los bounds de cada sala, así que sigue cuadrando si A cambia el tamaño de las salas. El periscopio se queda como en `Hito-5` (mástil y cámara en el casco, `PeriscopeRig`), y el aparejo del gancho que dibujaba el interior se retira (`GrappleSetup`): con la pieza en el casco habría dos ganchos y el de la sala ganaría el registro del localizador sin moverse con el submarino. Las fugas solo abren con daño grave y se cierran con chapa manteniendo `[Y]` 5 s; el chorro se corta en el mismo instante en que se cierra. Los cinco efectos se gatean desde `DamageSystem`/`IntegrityState`, no desde cada estación.

Notas del hito 6b (cerrado el 2026-12-01 en rama `Hito-6b`): los *blips* del sónar consumen el evento de A en una pantalla circular por jugador (proa arriba, terreno cian, hazards rojos, estados AVERIADO/SIN ENERGÍA/SIN SEÑAL); con los ajustes de UI del 2026-12-01 **solo se ve mientras el jugador ocupa la estación de sónar, y su ping solo suena entonces** (antes estaba siempre visible). La **vista de águila de `IntegrityHUD` se consulta en la mesa de la sala de información**: solo se muestra mientras alguien la ocupa; la barra de agua y el contador de chapas siguen siendo globales y comparten la fila inferior (barra donde estaba el contador, contador a su lado derecha, aviso de las estaciones del HUD por jugador por encima, y=110). El **marcador del mapa de papel queda pendiente del cierre del mapa de A** (§9.3: sin tamaño definitivo no hay alineamiento sobre el papel); de momento la mesa del mapa informa de coordenadas y cota reales en su informe (con daño grave, desviadas un *drift* aleatorio por informe). El audio es procedural: `Hito6bAudioSetup` sintetiza 9 WAV en `Assets/Resources/Audio` y `HudAudio` los dispara desde `GameEvents` (ocupar/soltar con tono por jugador, alarma, ping de sónar solo con contactos y con la estación en uso, impacto por severidad, fuga, chapa, victoria y derrota). El banner de ocupación confirma con color de jugador que se ha tomado la estación y se retira al soltar. `Hito6bValidation` comprueba todo esto en PLAY sin mando (46/46), incluida la apertura/cierre del sónar y del águila por ocupación; con el hito 5 de 73/73. El hito 3 se trajo antes a esta rama con el merge de `feat/hito-1` porque sus scripts nunca estuvieron en `main` (el PR #3 se fusionó a esa rama).

## 5. Integración y bloqueos

| Punto | Cuándo | Qué necesita |
|---|---|---|
| `ISubmarinePose` disponible | Al cerrar el hito 1 de A | B puede empezar el 4 y preparar el 5 |
| Colliders por sala en el proxy | Al cerrar el hito 1 de A | B puede cerrar el 5; sin ellos, usa el prefab proxy con colliders de prueba |
| `SonarContact` | Cerrado: hito 3 de A integrado en `Hito-6b` (2026-12-01) | B cierra los *blips* y el mapa del 6b |
| Hazards reales | Al cerrar el 6a de A | Sónar útil y minas que dañan |
| `PowerSystem` real | Al cerrar el hito 2 de B | A quita el stub y el motor respeta el fallo eléctrico |

Un hito de B no se cierra si depende de un contrato de A que aún no existe; se deja el consumo detrás de la interfaz y se prueba con un stub propio.

## 6. Propiedad de archivos y escenas

| Ruta | Dueño | Regla |
|---|---|---|
| `Assets/Scenes/Bootstrap.unity` | A | B no la edita; entrega prefabs y A los instancia |
| `Assets/Scenes/SubmarineTest.unity` | A | Mapa a mano |
| `Assets/Scenes/SubmarineInterior.unity` | B | Casco y salas; se carga aditiva desde `Bootstrap`. B añade los sistemas del hito 5 con `Hito5Setup`, que parchea la escena sin regenerarla |
| `Assets/Scripts/Core/GameEvents.cs` | Compartido | Solo aditivo; anunciar el cambio |
| `Assets/Scripts/Core/GameTypes.cs` | B | `HullZone`, `DamageLevel`; A solo lee |
| `Assets/Scripts/Core/GameFlow.cs` | B | Victoria, derrota y reinicio |
| `Assets/Scripts/Core/ServiceLocator.cs` | Compartido | Solo aditivo |
| `Assets/Scripts/Multiplayer/PlayerSlot.cs`, `InputRouter.cs`, `CameraRig.cs` | A | Entrada y cámaras |
| `Assets/Scripts/Multiplayer/CrewController.cs` | B | Desde el hito 2; A no lo toca salvo bug del hito 0 |
| `Assets/Scripts/Submarine/SubmarineMotor.cs`, `SubmarineMotorConfig.cs`, `SubmarineProxy.cs`, `SubmarineFrame.cs`, `ISubmarinePose.cs`, `PowerStateStub.cs` | A | Physics, pose y proxy |
| `Assets/Scripts/Submarine/PowerSystem.cs`, `DamageSystem.cs`, `FloodingSystem.cs`, `IntegrityState.cs` | B | Estado y reglas |
| `Assets/Scripts/Stations/*` | B | `IStation`, `StationBase`, timón, palancas, periscopio, gancho y estación de sónar |
| `Assets/Scripts/Submarine/SonarSystem.cs` | A | Detección; su HUD es de B |
| `Assets/Scripts/Environment/*` | A | Rocas, columnas, arcos, corrientes y minas |
| `Assets/Scripts/Environment/TreasureCollectible.cs` | B | Excepción: pertenece al objetivo (hito 4) |
| `Assets/Scripts/UI/*` | B | Todo el HUD |
| `Assets/Data/` | A: motor, sónar, rebase · B: daño, inundación/agua, energía, estaciones | Un ScriptableObject no se toca sin avisar |
| `Assets/Prefabs/SubmarineProxy.prefab` | A | B añade componentes en ventana acordada |
| `Assets/Prefabs/Station_*`, `Treasure` | B | |
| `Assets/Prefabs/Rock`, `Column`, `TerrainArch`, `Current`, `Mine` | A | |
| `ProjectSettings/TagManager.asset` | A | Capas y etiquetas |
| `Assets/Tests/EditMode/*` | A: pose, rebase, sónar · B: daño, inundación, energía, ocupación, victoria | |
| `Assets/Tests/PlayMode/*` | A | B añade casos de estación previa coordinación |

Escenas: como Unity no fusiona escenas, se trabaja en escenas aditivas (`SubmarineInterior` para B) y con prefabs. Si hay que tocar la escena del otro, se hace cuando esa persona no la tenga abierta y se avisa antes.

- **`SubmarineInterior.unity` es ya un artefacto manual**: la vestimenta canónica convive con ajustes del dueño hechos a mano encima (luces de alarma recolocadas, parches de chapa en paredes). `InteriorMapCapture.RunBatch` NO regenera la escena; la única vía de regeneración es el menú «SonarCrew/Mapa interior (persona A)/3b. Regenerar y capturar (pisa la escena)», que pide confirmación y destruye esos ajustes. No lanzarlo salvo petición expresa del dueño.

## 7. Definición de "hecho" por hito

Copiada de `AGENTS.md` §6 para tenerla a mano:

| Hito | Hecho cuando |
|---|---|
| 0 | Arranca con 1 y 4 gamepads; cada jugador se mueve de forma independiente y ninguna cámara cuelga de un transform móvil |
| 1 | Manejo estable en `FixedUpdate` sin atravesar el suelo; el interior no se mueve; el mundo cruza el umbral de rebase sin deriva ni jitter y conserva `MapPosition` |
| 2 | Cualquier jugador llega a cualquier estación libre; no se puede arrebatar una ocupada; la sala dañada aplica su efecto y la falta de energía desactiva las estaciones dependientes |
| 3 | Contactos visibles en HUD y marcador coherente con la posición de mapa, también tras un rebase |
| 4 | Partida completable en el mapa a mano con un único tesoro |
| 5 | Leve/grave/extremo cumplen la spec; en "nunca baja" el agua se mantiene; por defecto baja sin daños; bloqueo del ajuste tras el inicio |
| 6 | Partida legible, sin fauna, sin placeholders de texto y con todo el mapa bajo `WorldRoot` |
| 7 | Tests en verde y checklist manual completado con 1 y 4 gamepads |

## 8. Riesgos conocidos

- **Escenas de Unity**: no se fusionan. Si ambos editan `Bootstrap.unity`, el conflicto es manual; por eso la escena es de A y B trabaja en `SubmarineInterior` y prefabs.
- **Coordenadas después del rebase**: cualquier código que use `transform.position` del proxy se rompe en silencio al rebasar. Solo `MapPosition` es estable.
- **Contrato de daño**: si B empieza el hito 5 sin los cinco colliders por sala, el mapeo punto→sala hay que repetirlo. Es la primera entrega del hito 1.
- **Física y pose**: mover el `WorldRoot` con interpolación activa produce jitter; el rebase va en `FixedUpdate` y sin interpolación durante el salto.
- **UI antes de tiempo**: el HUD del hito 6b no debe adelantarse al evento `SonarContact` del hito 3; mientras no exista, B usa datos falsos solo en tests.
- **Mandos fantasma**: algunos drivers reconectan el mando cada pocos frames y `Gamepad.all` cambia de tamaño. `GameFlow` exige que el número de mandos se mantenga `playerSettleTime` (1,5 s) antes de partir o juntar la pantalla. `InputRouter` **no crea `InputAction` por slot**: lee los controles del `Gamepad` asignado, porque las acciones creadas en cada reconexión se acumulaban en el estado global del Input System y lanzaban `Control count per binding cannot exceed byte.MaxValue` (que además dejaba los mandos sin actualizar). Si vuelve a aparecer un jugador de más, el log `[SonarCrew] Jugadores en partida` da nombre e id de cada mando.
- **Ojo por encima de los dinteles (defecto del paso 1 del mapa interior, corregido 2026-12-01)**: el pivote de cámara a +1,6 sobre un `CharacterController` con center (0,0,0) y altura 1,8 dejaba el ojo a ~2,54 con el walker en reposo a ~0,94: por encima de los dinteles (~2,3), el jugador veía por encima del mamparo al cruzar puertas. Corregido a +0,65 en las 4 cámaras de `Bootstrap` (ojo ~1,59, la altura a la que se validó visualmente el interior). Ninguna estación depende del pivote: el sondeo de `CrewController` usa walker+0,9. Las `play_vista_*` no se ven afectadas: las genera la validación con cámaras temporales propias a 1,6 m fijos.
- **Cota del tesoro (resuelto 2026-12-01)**: el monumento se movió a mano a `TreasureZ` = 1201,5 y el generador lo respeta; el objetivo es la perla del mapa, así que no hay que recolocar ningún cofre. `TreasureSetup` valida la pieza y `MapPlaySetup` deja el casco con diseño (0, 8,3, 0) aunque la escena del mapa se regenere.
- **Dos ganchos (resuelto 2026-12-01)**: el interior que dibuja A trae su propio `GanchoRecolector` bajo el forjado. Con la pieza en el casco había dos `GrappleHook` y el de la sala ganaba el registro del `ServiceLocator`, así que el gancho no se movía con el submarino. `GrappleSetup` lo retira del interior; la estación se queda como mando en remoto.
- **Inundación tras cambiar la estructura del interior**: el agua y las fugas se colocan ahora a partir de los `BoxCollider` de sala (`Hito5Setup`), no de coordenadas fijas del casco anterior. El chorro de la fuga (`LeakJet`) entra desde la banda de babor hacia el eje y cae dentro de la sala; se enciende solo con daño grave y se corta al completar la reparación. Verificado en `Hito5Validation` (73/73, con los cinco chorros) y `InteriorMapStationValidation` (9 estaciones en verde).
