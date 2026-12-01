using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Environment;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Cableado funcional del hito 6a (persona A): esta parte parcial de
    /// `OceanMapSetup` añade (1) el pase que reafirma máscaras y capas de
    /// corrientes y minas tras construirlas, (2) la unificación de capas de
    /// todo lo visible del mapa, (3) la validación 6a que comprueba ese
    /// cableado, y (4) el menú que monta la partida jugable.
    ///
    /// Reglas del hito (trabajo.md §3, notas del 6a):
    /// - las corrientes aplican fuerza al proxy y las minas impulso al detonar;
    /// - todo el mapa cuelga de MapRoot (→ WorldRoot en play) y lo sólido
    ///   queda en capas World/Hazard para que el sónar (hito 3) lo detecte;
    /// - el vestuario sin collider puede quedar en World: no ensucia el sónar
    ///   (no hay collider que detectar) y la cámara del gancho del hito 4
    ///   (máscara World|Hazard|HullProxy) sí lo renderiza.
    /// </summary>
    public static partial class OceanMapSetup
    {
        private const string MapSceneName = "OceanMap";

        // ------------------------------------------------------- cableado

        /// <summary>
        /// Reafirma el cableado de las corrientes y minas recién colocadas:
        /// máscara de casco (HullProxy), trigger en las corrientes y capa
        /// Hazard en las minas. Idempotente y a prueba de prefabs rotos: el
        /// cableado deja de depender de que el prefab conserve sus valores.
        /// Lo llama Generate() justo después de BuildMines.
        /// </summary>
        internal static void WireHazards(Transform mapRoot, int hullLayer, int hazardLayer)
        {
            int hullMaskBits = 1 << hullLayer;

            foreach (Transform child in mapRoot)
            {
                string n = child.name;
                if (n.StartsWith("Corriente_"))
                {
                    CurrentVolume volume = child.GetComponent<CurrentVolume>();
                    if (volume == null) continue;   // ValidateScene lo reporta.

                    BoxCollider box = child.GetComponent<BoxCollider>();
                    if (box != null) box.isTrigger = true;

                    SerializedObject serialized = new SerializedObject(volume);
                    serialized.FindProperty("hullMask.m_Bits").intValue = hullMaskBits;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                else if (n.StartsWith("Mina_"))
                {
                    Mine mine = child.GetComponent<Mine>();
                    if (mine == null) continue;       // ValidateScene lo reporta.

                    SetLayerRecursive(child.gameObject, hazardLayer);

                    SerializedObject serialized = new SerializedObject(mine);
                    serialized.FindProperty("hullMask.m_Bits").intValue = hullMaskBits;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        /// <summary>
        /// Unifica la capa de todo lo que se ve del mapa: los renderers en capa
        /// Hazard (las minas) se quedan como están y el resto pasa a World.
        /// Motivo: los colliders ya se repartían bien (World/Hazard), pero el
        /// vestuario quedaba en Default y la cámara del gancho (hito 4, máscara
        /// World|Hazard|HullProxy) no lo dibujaba: por su mira faltaban rocas,
        /// kelp y cadenas enteras. Al mapa solo lo une el parenting: TODO cuelga
        /// de MapRoot (→ WorldRoot en play); la capa no cambia el parenting.
        /// Lo llama Generate() tras el último pase de vestido.
        /// </summary>
        internal static void UnifyMapLayers(GameObject mapRoot, int worldLayer, int hazardLayer)
        {
            foreach (Renderer renderer in mapRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.gameObject.layer != hazardLayer)
                    renderer.gameObject.layer = worldLayer;
            }
        }

        // ------------------------------------------------------ validación

        /// <summary>
        /// Comprobaciones del hito 6a sobre la escena generada, más estrictas
        /// que el conteo por nombre de ValidateScene: cableado de corrientes y
        /// minas (config, máscara, trigger), capas de TODO lo sólido y visible
        /// del mapa, terreno en World con collider, sin raíces fuera de MapRoot
        /// y sin props hundidos bajo la malla del terreno.
        /// </summary>
        private static void ValidateHazards6a(Transform mapRoot, List<string> problems)
        {
            int worldLayer = LayerMask.NameToLayer("World");
            int hazardLayer = LayerMask.NameToLayer("Hazard");
            int hullLayer = LayerMask.NameToLayer("HullProxy");
            if (worldLayer < 0 || hazardLayer < 0 || hullLayer < 0)
            {
                problems.Add("Faltan las capas World/Hazard/HullProxy en TagManager.");
                return;
            }

            int hullMaskBits = 1 << hullLayer;

            foreach (Transform child in mapRoot)
            {
                string n = child.name;
                if (n.StartsWith("Corriente_"))
                {
                    CurrentVolume volume = child.GetComponent<CurrentVolume>();
                    if (volume == null) continue;   // ya reportado por ValidateScene

                    if (volume.Force.sqrMagnitude < 0.0001f)
                        problems.Add("Corriente '" + n + "' sin config o con fuerza nula.");

                    SerializedObject serialized = new SerializedObject(volume);
                    if (serialized.FindProperty("config").objectReferenceValue == null)
                        problems.Add("Corriente '" + n + "' sin CurrentConfig.");
                    if (serialized.FindProperty("hullMask.m_Bits").intValue != hullMaskBits)
                        problems.Add("Corriente '" + n + "' con hullMask != solo HullProxy.");

                    BoxCollider box = child.GetComponent<BoxCollider>();
                    if (box == null) problems.Add("Corriente '" + n + "' sin BoxCollider.");
                    else if (!box.isTrigger) problems.Add("Corriente '" + n + "' con collider sólido (debe ser trigger).");
                }
                else if (n.StartsWith("Mina_"))
                {
                    Mine mine = child.GetComponent<Mine>();
                    if (mine == null) continue;     // ya reportado por ValidateScene

                    SerializedObject serialized = new SerializedObject(mine);
                    if (serialized.FindProperty("config").objectReferenceValue == null)
                        problems.Add("Mina '" + n + "' sin MineConfig.");
                    if (serialized.FindProperty("hullMask.m_Bits").intValue != hullMaskBits)
                        problems.Add("Mina '" + n + "' con hullMask != solo HullProxy.");

                    Collider mineCollider = child.GetComponent<Collider>();
                    if (mineCollider == null) problems.Add("Mina '" + n + "' sin collider de detonación.");
                    else if (mineCollider.isTrigger) problems.Add("Mina '" + n + "' con collider trigger (debe ser sólido).");
                }
            }

            // Regla genérica de capas: nada sólido fuera de World/Hazard y ningún
            // trigger fuera de World (AGENTS.md §3.1: las máscaras de sónar,
            // gancho y sonda de terreno filtran por World/Hazard).
            foreach (Collider collider in mapRoot.GetComponentsInChildren<Collider>(true))
            {
                int layer = collider.gameObject.layer;
                if (collider.isTrigger)
                {
                    if (layer != worldLayer)
                        problems.Add("Collider trigger '" + collider.name + "' en capa " +
                                     LayerMask.LayerToName(layer) + " (esperada World).");
                }
                else if (layer != worldLayer && layer != hazardLayer)
                {
                    problems.Add("Collider sólido '" + collider.name + "' en capa " +
                                 LayerMask.LayerToName(layer) + " (esperada World o Hazard).");
                }
            }

            // Regla de render: lo visible del mapa en World/Hazard, o la cámara
            // del gancho (máscara World|Hazard|HullProxy) no lo dibuja.
            foreach (Renderer renderer in mapRoot.GetComponentsInChildren<Renderer>(true))
            {
                int layer = renderer.gameObject.layer;
                if (layer != worldLayer && layer != hazardLayer)
                    problems.Add("Renderer '" + renderer.name + "' en capa " +
                                 LayerMask.LayerToName(layer) + ": invisible para la cámara del gancho.");
            }

            // Terreno: capa World y con collider (la sonda de terreno del motor
            // filtra por World|Hazard; en Default el fondo no existiría).
            Terrain terrain = Object.FindAnyObjectByType<Terrain>();
            if (terrain != null)
            {
                if (terrain.gameObject.layer != worldLayer)
                    problems.Add("Terreno en capa " + LayerMask.LayerToName(terrain.gameObject.layer) +
                                 " (esperada World).");
                if (terrain.GetComponent<TerrainCollider>() == null)
                    problems.Add("Terreno sin TerrainCollider.");
            }

            // Ninguna malla fuera de MapRoot: solo las utilidades de preview viven
            // en la raíz de la escena (cámara y luz, deshabilitadas en play).
            Scene scene = mapRoot.gameObject.scene;
            foreach (GameObject rootObject in scene.GetRootGameObjects())
            {
                if (rootObject.name != "MapRoot" &&
                    rootObject.name != "PreviewCamera_Editor" &&
                    rootObject.name != "PreviewLight_Editor")
                {
                    problems.Add("Objeto raíz '" + rootObject.name + "' fuera de MapRoot " +
                                 "(AGENTS.md §3.1: todo el mapa bajo WorldRoot).");
                }
            }

            // Props hundidos bajo la malla: si el punto más bajo de un renderer
            // queda a más de 8 m bajo el MÍNIMO del terreno bajo su huella
            // (centro y esquinas XZ), está flotando en el vacío. Muestrear solo
            // la esquina mínima daba falsos positivos junto a paredes: una roca
            // apoyada en el llano junto a un muro de +40 m "parecía" hundida.
            // Las rocas hundidas a propósito no bajan de ~7,8 m de hundimiento.
            // La falda del terreno cuelga por diseño y se excluye.
            if (terrain != null && terrain.terrainData != null)
            {
                Vector3 terrainBase = terrain.transform.position;
                Vector3 terrainSize = terrain.terrainData.size;
                foreach (Renderer renderer in mapRoot.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.name.StartsWith("Falda")) continue;

                    Bounds bounds = renderer.bounds;
                    // Las motas de corriente (4-10 cm) pueden caer dentro del
                    // relieve sin importar: son invisibles y sin collider.
                    if (bounds.size.sqrMagnitude < 0.25f) continue;
                    float footprintFloor = float.MaxValue;
                    bool anySample = false;
                    Vector3[] samples =
                    {
                        new Vector3(bounds.center.x, 0f, bounds.center.z),
                        new Vector3(bounds.min.x, 0f, bounds.min.z),
                        new Vector3(bounds.max.x, 0f, bounds.min.z),
                        new Vector3(bounds.min.x, 0f, bounds.max.z),
                        new Vector3(bounds.max.x, 0f, bounds.max.z)
                    };
                    foreach (Vector3 sample in samples)
                    {
                        if (sample.x < terrainBase.x || sample.x > terrainBase.x + terrainSize.x ||
                            sample.z < terrainBase.z || sample.z > terrainBase.z + terrainSize.z) continue;
                        footprintFloor = Mathf.Min(footprintFloor,
                            terrain.SampleHeight(sample) + terrainBase.y);
                        anySample = true;
                    }
                    if (!anySample) continue;

                    if (bounds.min.y < footprintFloor - 8f)
                        problems.Add("Renderer '" + renderer.name + "' con su base a " +
                                     (footprintFloor - bounds.min.y).ToString("0.0") +
                                     " m BAJO el terreno de su huella (flotando en el vacío).");
                }
            }
        }

        // --------------------------------------------------------- montaje

        /// <summary>
        /// Monta la partida jugable del mapa oceánico (hito 6a): abre Bootstrap,
        /// deja todo collider del proxy en HullProxy (el Capsule visual quedó en
        /// Default y sus contactos no valían para minas ni corrientes), añade el
        /// MapSceneLoader al WorldRoot, asegura el mapa en Build Settings, guarda
        /// y abre el mapa en aditivo. Después basta pulsar Play.
        /// </summary>
        [MenuItem("SonarCrew/Mapa OceanMap (persona A)/6. Montar partida (Bootstrap + OceanMap)")]
        public static void MountPlayScene()
        {
            if (!RequireCleanScenes("OceanMapSetup/Montar")) return;

            int hullLayer = LayerMask.NameToLayer("HullProxy");
            if (hullLayer < 0)
            {
                Debug.LogError("OceanMapSetup: falta la capa HullProxy en TagManager. Abortado.");
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            GameObject submarine = GameObject.Find("Submarine");
            if (submarine == null)
            {
                Debug.LogError("OceanMapSetup: no hay un objeto 'Submarine' en Bootstrap. Abortado.");
                return;
            }

            int fixedColliders = 0;
            foreach (Collider collider in submarine.GetComponentsInChildren<Collider>(true))
            {
                if (collider.gameObject.layer != hullLayer)
                {
                    collider.gameObject.layer = hullLayer;
                    fixedColliders++;
                }
            }

            GameObject worldRoot = GameObject.Find("WorldRoot");
            if (worldRoot == null)
            {
                Debug.LogError("OceanMapSetup: no hay WorldRoot en Bootstrap (ejecuta 'Hito 1/Montar escena Bootstrap'). Abortado.");
                return;
            }

            MapSceneLoader loader = worldRoot.GetComponent<MapSceneLoader>();
            if (loader == null) loader = worldRoot.AddComponent<MapSceneLoader>();
            SerializedObject loaderSerialized = new SerializedObject(loader);
            loaderSerialized.FindProperty("mapSceneName").stringValue = MapSceneName;
            loaderSerialized.ApplyModifiedPropertiesWithoutUndo();

            EnsureSceneInBuildSettings(ScenePath);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

            Debug.Log("OceanMapSetup: partida montada (Bootstrap + OceanMap). Colliders del proxy en " +
                      "HullProxy: " + fixedColliders + " corregido(s). MapSceneLoader en WorldRoot y " +
                      "'" + MapSceneName + "' en Build Settings. Pulsa Play.");
        }

        /// <summary>Añade la escena a Build Settings si no está (idempotente).</summary>
        private static void EnsureSceneInBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes =
                new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (EditorBuildSettingsScene existing in scenes)
            {
                if (existing.path == scenePath) return;
            }
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
