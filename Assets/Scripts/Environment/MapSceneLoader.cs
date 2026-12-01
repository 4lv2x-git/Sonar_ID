using UnityEngine;
using UnityEngine.SceneManagement;

namespace SonarCrew.Environment
{
    /// <summary>
    /// Carga la escena del mapa oceánico de forma aditiva al arrancar la partida
    /// (hito 6a). `Bootstrap` no referencia el mapa: hasta ahora solo se jugaba
    /// abriéndolo a mano junto a Bootstrap en el editor, y el reinicio de
    /// `GameFlow` (que recarga la escena de arranque en Single) descargaba el
    /// mapa y dejaba una partida sin mundo.
    ///
    /// Vive en `Bootstrap` (lo añade la herramienta "6. Montar partida") y es
    /// idempotente: si el mapa configurado ya está abierto no hace nada, y si
    /// hay OTRO mapa abierto (p. ej. `SubmarineTest` en las pruebas del hito 1)
    /// tampoco, para no duplicar mapa ni romper los montajes manuales.
    /// Find de escena por nombre una sola vez en Awake (§7).
    /// </summary>
    [DisallowMultipleComponent]
    public class MapSceneLoader : MonoBehaviour
    {
        [Tooltip("Escena del mapa oceánico que se carga en modo aditivo (hito 6a).")]
        [SerializeField] private string mapSceneName = "OceanMap";

        [Tooltip("Escenas de mapa alternativas: si alguna ya está abierta, no se carga nada (montaje manual o pruebas).")]
        [SerializeField] private string[] otherMapScenes = { "SubmarineTest" };

        private void Awake()
        {
            if (string.IsNullOrEmpty(mapSceneName)) return;

            if (SceneManager.GetSceneByName(mapSceneName).isLoaded) return;

            if (otherMapScenes != null)
            {
                foreach (string other in otherMapScenes)
                {
                    if (string.IsNullOrEmpty(other)) continue;
                    if (SceneManager.GetSceneByName(other).isLoaded)
                    {
                        Debug.Log("MapSceneLoader: '" + other + "' ya está abierta; no se carga " +
                                  mapSceneName + ".", this);
                        return;
                    }
                }
            }

            if (!Application.CanStreamedLevelBeLoaded(mapSceneName))
            {
                Debug.LogWarning("MapSceneLoader: '" + mapSceneName + "' no está en Build Settings; " +
                                 "el juego arrancaría sin mapa. Ejecuta 'SonarCrew/Mapa OceanMap (persona A)/" +
                                 "6. Montar partida' para añadirla.", this);
                return;
            }

            SceneManager.LoadSceneAsync(mapSceneName, LoadSceneMode.Additive);
            Debug.Log("MapSceneLoader: cargando '" + mapSceneName + "' en modo aditivo.", this);
        }
    }
}
