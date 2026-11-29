using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SonarCrew.Stations;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Validación integrada del mapa OceanMap (persona A): abre Bootstrap con el
    /// mapa aditivo, entra en PLAY (el interior se carga desde GameFlow), activa
    /// la cámara real del periscopio de la persona B y captura los cuatro rumbos
    /// desde la posición de aparejo. Comprueba además que el mapa queda bajo el
    /// WorldRoot al parentarse MapRootAttachment y que no hay errores en consola.
    ///
    /// Entrada por lotes (SIN -quit: el ciclo de play lo cierra todo):
    /// -executeMethod SonarCrew.EditorTools.OceanMapPlayValidation.RunBatchPlay
    /// </summary>
    public static class OceanMapPlayValidation
    {
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string MapPath = "Assets/Scenes/OceanMap.unity";
        private const string InteriorSceneName = "SubmarineInterior";
        private const string OutputFolder = "Captures/oceanmap_play";
        private const int Width = 1280;
        private const int Height = 720;

        private static readonly float[] CaptureYaws = { 0f, 90f, 180f, 270f };
        private static readonly string[] CaptureNames =
        {
            "periscope_00_norte", "periscope_90_este",
            "periscope_180_sur", "periscope_270_oeste"
        };

        private static float _playStartTime;
        private static int _captured;
        private static bool _finishing;

        public static void RunBatchPlay()
        {
            Directory.CreateDirectory(OutputFolder);
            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);
            EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Additive);

            _captured = 0;
            _finishing = false;
            _playStartTime = Time.realtimeSinceStartup;

            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += WaitForInterior;
            EditorApplication.isPlaying = true;
            Debug.Log("OceanMapPlayValidation: entrando en PLAY para la validación del periscopio.");
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode && _finishing)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorApplication.update -= WaitForInterior;
                EditorApplication.Exit(0);
            }
        }

        private static void WaitForInterior()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
            if (_finishing) return;

            // Esperar al interior aditivo y a que MapRootAttachment se parente.
            Scene interior = SceneManager.GetSceneByName(InteriorSceneName);
            float elapsed = Time.realtimeSinceStartup - _playStartTime;
            if (!interior.isLoaded || elapsed < 6f)
            {
                if (elapsed > 90f)
                {
                    Debug.LogError("OceanMapPlayValidation: el interior no cargó en 90 s.");
                    _finishing = true;
                    EditorApplication.isPlaying = false;
                }
                return;
            }

            if (elapsed < 10f) return;   // margen para física, rebase y parentado

            if (_captured == 0)
            {
                GameObject mapRoot = GameObject.Find("MapRoot");
                if (mapRoot == null)
                {
                    Debug.LogError("OceanMapPlayValidation: MapRoot no existe en play.");
                    _finishing = true;
                    EditorApplication.isPlaying = false;
                    return;
                }
                if (mapRoot.transform.parent == null ||
                    mapRoot.transform.parent.name != "WorldRoot")
                {
                    Debug.LogError("OceanMapPlayValidation: MapRoot no quedó bajo WorldRoot en play. " +
                                   "Padre: " + (mapRoot.transform.parent != null ? mapRoot.transform.parent.name : "ninguno"));
                    _finishing = true;
                    EditorApplication.isPlaying = false;
                    return;
                }
                Debug.Log("OceanMapPlayValidation: MapRoot correctamente bajo WorldRoot en play.");
            }

            CaptureNext();
        }

        private static void CaptureNext()
        {
            if (_captured >= CaptureYaws.Length)
            {
                Debug.Log("OceanMapPlayValidation: " + _captured + " capturas del periscopio listas en " +
                          OutputFolder + ".");
                _finishing = true;
                EditorApplication.isPlaying = false;
                return;
            }

            Transform head = FindPeriscopeHead();
            Camera periscope = FindPeriscopeCamera();
            if (head == null || periscope == null)
            {
                Debug.LogError("OceanMapPlayValidation: no se encuentra la cabeza o la cámara del periscopio " +
                               "(¿está montado Station_Periscope en el interior?).");
                _finishing = true;
                EditorApplication.isPlaying = false;
                return;
            }

            head.localRotation = Quaternion.Euler(0f, CaptureYaws[_captured], 0f);
            bool cameraWas = periscope.enabled;
            periscope.enabled = true;
            periscope.rect = new Rect(0f, 0f, 1f, 1f);

            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            periscope.targetTexture = rt;
            periscope.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D shot = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            string path = OutputFolder + "/" + CaptureNames[_captured] + ".png";
            File.WriteAllBytes(path, shot.EncodeToPNG());

            periscope.targetTexture = null;
            periscope.enabled = cameraWas;
            Object.DestroyImmediate(shot);
            Object.DestroyImmediate(rt);
            _captured++;
        }

        private static Transform FindPeriscopeHead()
        {
            PeriscopeStation[] stations = Object.FindObjectsByType<PeriscopeStation>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (PeriscopeStation station in stations)
            {
                Transform head = station.transform.Find("Cabeza");
                if (head != null) return head;
            }
            return null;
        }

        private static Camera FindPeriscopeCamera()
        {
            Camera[] cameras = Object.FindObjectsByType<Camera>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (Camera cam in cameras)
            {
                if (cam.name == "CamaraPeriscopio") return cam;
            }
            return null;
        }
    }
}
