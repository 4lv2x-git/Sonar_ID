using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Core;
using SonarCrew.Submarine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Alinea `Bootstrap.unity` (escena de la persona A) con el nuevo mapa del
    /// interior (`SubmarineInteriorBuilder`):
    ///
    /// 1. Retira el casco de pruebas del hito 0 (HullFloor y HullWall_*): el
    ///    interior ya trae su propio forjado y mamparos, y quedarse ambos deja
    ///    dos suelos coincidentes y paredes fantasma alrededor del casco real.
    /// 2. Reordena los volúmenes HullZone del proxy para que sigan el orden de
    ///    las salas de proa a popa: Mandos, Sensores, Maquinas (centro),
    ///    Informacion, Gancho. El hito 5 mapea punto de contacto -> sala con
    ///    estos volúmenes, así que el orden debe coincidir con el interior.
    /// 3. Apaga la colisión física Interior x HullProxy: el interior estático
    ///    nunca debe interactuar con el cuerpo físico del submarino (si el
    ///    proxy desciende cerca del origen atravesaría el casco dibujado).
    ///
    /// Es idempotente. En lote:
    /// -executeMethod SonarCrew.EditorTools.InteriorMapAlign.AlignBootstrap
    /// </summary>
    public static class InteriorMapAlign
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";

        /// <summary>Placeholders del hito 0 que el interior real reemplaza.</summary>
        private static readonly string[] PlaceholderNames =
        {
            "HullFloor", "HullWall_E", "HullWall_W", "HullWall_N", "HullWall_S"
        };

        /// <summary>
        /// Orden de las zonas en el proxy, de proa (+z) a popa (-z), igual que
        /// las salas del interior. La cápsula del proxy mide 2 m a lo largo de
        /// z y cada volumen la tee en tramos de 0,4 m.
        /// </summary>
        private static readonly (string name, HullZone zone, float localZ)[] ProxyZoneOrder =
        {
            ("HullZone_Mandos", HullZone.Mandos, 0.8f),
            ("HullZone_Sensores", HullZone.Sensores, 0.4f),
            ("HullZone_Maquinas", HullZone.Maquinas, 0f),
            ("HullZone_Informacion", HullZone.Informacion, -0.4f),
            ("HullZone_Gancho", HullZone.Gancho, -0.8f)
        };

        [MenuItem("SonarCrew/Mapa interior (persona A)/2. Alinear Bootstrap (limpieza y zonas)", false, 21)]
        public static void AlignBootstrap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Mapa interior] Sal del modo Play antes de alinear Bootstrap.");
                return;
            }

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            Scene previousScene = EditorSceneManager.GetActiveScene();
            bool reopened = previousScene.path != BootstrapPath;
            if (reopened)
                EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            try
            {
                int removed = RemoveHullPlaceholders();
                int aligned = AlignProxyZones();
                bool matrix = DisableInteriorProxyCollision();
                bool sun = ExcludeInteriorFromSun();

                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());

                Debug.Log("[Mapa interior] Bootstrap alineada: " + removed +
                          " placeholders del hito 0 retirados, " + aligned + "/5 zonas del proxy reordenadas, " +
                          "colisión Interior x HullProxy " + (matrix ? "desactivada." : "sin cambios (no encontrada).") +
                          " Sol excluido del interior: " + (sun ? "sí." : "no (sin luces direccionales que tocar)."));
            }
            finally
            {
                if (reopened && previousScene.IsValid() && !string.IsNullOrEmpty(previousScene.path))
                    EditorSceneManager.OpenScene(previousScene.path, OpenSceneMode.Single);
            }
        }

        /// <summary>El sol de Bootstrap no debe iluminar el interior: rompe el
        /// mood y, sobre todo, sus sombras entran dentadas con el shadow map
        /// bajo del directional. Se le quita la capa Interior del culling mask.</summary>
        private static bool ExcludeInteriorFromSun()
        {
            int layer = LayerMask.NameToLayer("Interior");
            if (layer < 0) return false;

            int changed = 0;
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type != LightType.Directional) continue;
                if ((light.cullingMask & (1 << layer)) == 0) continue;
                light.cullingMask &= ~(1 << layer);
                EditorUtility.SetDirty(light);
                changed++;
            }
            return changed > 0;
        }

        private static int RemoveHullPlaceholders()
        {
            int removed = 0;
            foreach (string name in PlaceholderNames)
            {
                GameObject placeholder = GameObject.Find(name);
                if (placeholder == null) continue;

                // Solo los objetos raíz de Bootstrap: por coincidencia de nombre
                // no se toca nada dentro del proxy o del WorldRoot.
                if (placeholder.transform.parent != null) continue;

                Object.DestroyImmediate(placeholder);
                removed++;
            }
            return removed;
        }

        private static int AlignProxyZones()
        {
            GameObject submarine = GameObject.Find("Submarine");
            if (submarine == null)
            {
                Debug.LogWarning("[Mapa interior] No hay objeto 'Submarine' en Bootstrap; zonas sin tocar.");
                return 0;
            }

            int aligned = 0;
            foreach ((string name, HullZone zone, float localZ) in ProxyZoneOrder)
            {
                Transform marker = submarine.transform.Find(name);
                if (marker == null)
                {
                    Debug.LogWarning("[Mapa interior] Falta el volumen '" + name + "' en el proxy.");
                    continue;
                }

                HullZoneMarker identity = marker.GetComponent<HullZoneMarker>();
                if (identity != null && identity.Zone != zone)
                {
                    Debug.LogWarning("[Mapa interior] '" + name + "' lleva la zona " + identity.Zone +
                                     "; no se reordena para no falsear el mapeo del hito 5.");
                    continue;
                }

                marker.localPosition = new Vector3(0f, 0f, localZ);
                aligned++;
            }
            return aligned;
        }

        /// <summary>
        /// Interior y HullProxy no deben colisionar jamás: son el mismo casco en
        /// dos marcos distintos. Se apaga el par en la matriz de colisión de
        /// capas (ProjectSettings/Physics).
        /// </summary>
        private static bool DisableInteriorProxyCollision()
        {
            int interior = LayerMask.NameToLayer("Interior");
            int hull = LayerMask.NameToLayer("HullProxy");
            if (interior < 0 || hull < 0)
            {
                Debug.LogWarning("[Mapa interior] Faltan las capas Interior/HullProxy; matriz sin tocar.");
                return false;
            }

            Object physicsManager = UnityEditor.Unsupported.GetSerializedAssetInterfaceSingleton("PhysicsManager");
            if (physicsManager == null)
            {
                Debug.LogWarning("[Mapa interior] No se pudo abrir el PhysicsManager; matriz sin tocar.");
                return false;
            }

            SerializedObject serialized = new SerializedObject(physicsManager);
            SerializedProperty matrix = serialized.FindProperty("m_LayerCollisionMatrix");
            if (matrix == null)
            {
                Debug.LogWarning("[Mapa interior] No se encontró m_LayerCollisionMatrix; matriz sin tocar.");
                return false;
            }

            int bits = matrix.intValue;
            int cleared = bits;
            cleared &= ~(1 << (interior * 32 + hull));
            cleared &= ~(1 << (hull * 32 + interior));
            if (cleared == bits) return true;

            matrix.intValue = cleared;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return true;
        }
    }
}
