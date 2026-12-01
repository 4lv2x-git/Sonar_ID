using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using SonarCrew.Core;
using SonarCrew.Multiplayer;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Montaje de los cuerpos de la tripulante: un modelo humanoide por slot con
    /// animaciones de locomoción retargeteadas.
    ///
    /// - Modelos: 4 FBX del pack Floreswa (male01_3, male02_3, male03_1, male03_2),
    ///   reimportados como Humanoid para aceptar clips ajenos.
    /// - Animaciones: clips humanoides "Human Basic Motions" de Kevin Iglesias
    ///   (Idle, Walk/Run en 8 direcciones, Sprint en 5, Jump y Fall), en el sitio
    ///   (sin root motion); la velocidad de cada clip se mide con su gemelo [RM].
    /// - El cuerpo cuelga del walker del PlayerSlot (capa CrewN propia); su cámara
    ///   excluye su capa: el jugador no se ve a sí mismo, el resto de la tripulación sí.
    /// - `CrewBodyDriver` alimenta el Animator con la velocidad del
    ///   CharacterController; `CrewController` no se toca.
    ///
    /// Menú: SonarCrew > Modelos de tripulante. Entradas para -executeMethod:
    /// PrepareModelsCli, MountCli, CapturePosesCli y PlayProbeCli (play mode).
    /// </summary>
    public static class CrewModelsSetup
    {
        private const int SlotCount = 4;
        private const string FbxRoot = "Assets/Floreswa/Models";
        private const string KevinRoot = "Assets/Kevin Iglesias/Human Animations/Animations/Male";
        private const string ControllerPath = "Assets/Animation/Crew/CrewLocomotion.controller";
        private const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";
        private const string BodyName = "Cuerpo";
        private const string CaptureFolder = "Captures/crew";
        private const int Width = 1280;
        private const int Height = 720;

        private static readonly string[] ModelFiles =
        {
            "male01_3.fbx", "male02_3.fbx", "male03_1.fbx", "male03_2.fbx"
        };

        private static readonly string[] LayerNames = { "Crew0", "Crew1", "Crew2", "Crew3" };

        private static readonly string[] MoveDirs =
        {
            "Forward", "Backward", "Left", "Right",
            "ForwardLeft", "ForwardRight", "BackwardLeft", "BackwardRight"
        };

        private static readonly string[] SprintDirs = { "Forward", "ForwardLeft", "ForwardRight", "Left", "Right" };

        private const string SpeedXId = "SpeedX";
        private const string SpeedYId = "SpeedY";
        private const string GroundedId = "Grounded";
        private const string JumpId = "Jump";

        private const string IdleClip = "Idles/HumanM@Idle01.fbx";
        private const string JumpClip = "Movement/Jump/HumanM@Jump01.fbx";
        private const string FallClip = "Movement/Jump/HumanM@Fall01.fbx";

        // ---------------------------------------------------------- paso 1: FBX

        [MenuItem("SonarCrew/Modelos de tripulante/1. Preparar modelos (Humanoid)", false, 50)]
        public static void PrepareModelsMenu() => PrepareModels();

        private static string ModelPath(int slot) => FbxRoot + "/" + ModelFiles[slot];

        private static string PrefabPath(int slot) => "Assets/Prefabs/CrewBody_" + slot + ".prefab";

        /// <summary>
        /// Reimporta los 4 FBX como Humanoid y valida el Avatar generado
        /// (existencia, validez, huesos obligatorios). Vuelca el mapeo hueso→humano
        /// al log para revisar el retarget.
        /// </summary>
        private static int PrepareModels()
        {
            int fails = 0;
            foreach (string file in ModelFiles)
            {
                string path = FbxRoot + "/" + file;
                ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                {
                    Debug.LogError("[Tripulante] No hay ModelImporter para " + path);
                    fails++;
                    continue;
                }

                if (importer.animationType == ModelImporterAnimationType.Human)
                {
                    Debug.Log("[Tripulante] " + file + " ya era Humanoid.");
                }
                else
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.SaveAndReimport();
                    Debug.Log("[Tripulante] " + file + " reimportado como Humanoid.");
                }
            }

            foreach (string file in ModelFiles)
            {
                if (!ValidateAvatar(FbxRoot + "/" + file, out string report))
                {
                    Debug.LogError("[Tripulante] Avatar de " + file + ": " + report);
                    fails++;
                }
                else
                {
                    Debug.Log("[Tripulante] Avatar de " + file + ": " + report);
                }
            }

            Debug.Log("[Tripulante] Preparación terminada · fallos: " + fails);
            return fails;
        }

        private static Avatar LoadAvatar(string fbxPath)
        {
            return AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Avatar>().FirstOrDefault();
        }

        private static bool ValidateAvatar(string fbxPath, out string report)
        {
            Avatar avatar = LoadAvatar(fbxPath);
            if (avatar == null)
            {
                report = "sin sub-asset Avatar";
                return false;
            }
            if (!avatar.isValid || !avatar.isHuman)
            {
                report = "Avatar inválido o no humanoide (mapeo de huesos incompleto)";
                return false;
            }

            HumanBone[] human = avatar.humanDescription.human;
            List<string> mapped = human.Select(b => b.humanName).ToList();
            string[] required =
            {
                "Hips", "Head", "Chest",
                "LeftUpperArm", "RightUpperArm", "LeftLowerArm", "RightLowerArm",
                "LeftHand", "RightHand",
                "LeftUpperLeg", "RightUpperLeg", "LeftLowerLeg", "RightLowerLeg",
                "LeftFoot", "RightFoot"
            };
            List<string> missing = required.Where(bone => !mapped.Contains(bone)).ToList();

            string mapping = string.Join(", ", human
                .OrderBy(b => b.humanName)
                .Select(b => b.humanName + "=" + b.boneName));
            Debug.Log("[Tripulante] Mapeo humanoid de " + Path.GetFileName(fbxPath) + ":\n" + mapping);

            report = human.Length + " huesos mapeados" +
                     (missing.Count == 0 ? string.Empty : " · faltan: " + string.Join(", ", missing));
            return missing.Count == 0;
        }

        // ------------------------------------------- clips de Kevin Iglesias

        /// <summary>
        /// Carga el clip principal de un FBX de Kevin. El importer genera además una
        /// copia "__preview__" por clip que no respeta el loopTime: se descarta.
        /// </summary>
        private static AnimationClip LoadKevinClip(string relative)
        {
            string path = KevinRoot + "/" + relative;
            string expected = Path.GetFileNameWithoutExtension(relative);
            List<AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimationClip>()
                .Where(clip => !clip.name.StartsWith("__preview__"))
                .ToList();
            AnimationClip match = clips.FirstOrDefault(clip => clip.name == expected);
            if (match == null) match = clips.FirstOrDefault();
            if (match == null)
                Debug.LogError("[Tripulante] Clip no encontrado: " + path);
            return match;
        }

        /// <summary>
        /// Velocidad (X, Z) de un clip medida con su gemelo [RM] (root motion real);
        /// los clips en el sitio no se desplazan y no sirven para dimensionar el blend.
        /// </summary>
        private static Vector2 MeasuredSpeed(string rmRelative, string label)
        {
            AnimationClip rm = LoadKevinClip(rmRelative);
            if (rm == null) return Vector2.zero;
            Vector2 speed = new Vector2(rm.averageSpeed.x, rm.averageSpeed.z);
            Debug.Log("[Tripulante] Velocidad de " + label + ": " + speed.ToString("F2") + " m/s");
            return speed;
        }

        /// <summary>Fija el loop de los clips de locomoción (los FBX vienen sin loop).</summary>
        private static int ApplyLoopSettings()
        {
            List<string> looping = new List<string> { IdleClip, FallClip };
            foreach (string dir in MoveDirs)
            {
                looping.Add("Movement/Walk/HumanM@Walk01_" + dir + ".fbx");
                looping.Add("Movement/Run/HumanM@Run01_" + dir + ".fbx");
            }
            foreach (string dir in SprintDirs)
                looping.Add("Movement/Sprint/HumanM@Sprint01_" + dir + ".fbx");

            int fails = 0;
            foreach (string relative in looping)
            {
                if (!SetLoopTime(relative, true)) fails++;
            }
            if (!SetLoopTime(JumpClip, false)) fails++;
            return fails;
        }

        private static bool SetLoopTime(string relative, bool loop)
        {
            string path = KevinRoot + "/" + relative;
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError("[Tripulante] Sin importer para " + path);
                return false;
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
            {
                Debug.LogError("[Tripulante] " + relative + " no declara clipAnimations; no se puede fijar el loop.");
                return false;
            }

            if (clips.Length == 1 && clips[0].loopTime == loop)
                return true; // ya estaba

            for (int i = 0; i < clips.Length; i++)
                clips[i].loopTime = loop;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            return true;
        }

        // -------------------------------------------------- paso 2: montaje

        [MenuItem("SonarCrew/Modelos de tripulante/2. Montar cuerpos y validar", false, 51)]
        public static void MountBodiesMenu()
        {
            int fails = MountAll();
            Debug.Log(fails == 0
                ? "[Tripulante] Montaje correcto."
                : "[Tripulante] Montaje con " + fails + " fallo(s).");
        }

        private static int MountAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[Tripulante] Sal del modo Play antes de montar.");
                return 1;
            }

            int fails = 0;
            fails += ApplyLoopSettings();

            int preparation = PrepareModels();
            fails += preparation;
            if (preparation > 0)
            {
                Debug.LogError("[Tripulante] Avatares humanoides no válidos; montaje abortado.");
                return fails;
            }

            AnimatorController controller = BuildController();
            if (controller == null) return fails + 1;

            fails += EnsureLayers();

            for (int slot = 0; slot < SlotCount; slot++)
            {
                GameObject prefab = BuildBodyPrefab(slot, controller);
                if (prefab == null) fails++;
            }

            fails += MountInBootstrap();
            fails += ValidateMount();
            AssetDatabase.SaveAssets();
            return fails;
        }

        private static int EnsureLayers()
        {
            int fails = 0;
            foreach (string layerName in LayerNames)
            {
                if (EnsureLayer(layerName) < 0) fails++;
            }
            return fails;
        }

        private static int EnsureLayer(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0) return existing;

            Object asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset").FirstOrDefault();
            if (asset == null)
            {
                Debug.LogError("[Tripulante] No se encuentra TagManager.asset.");
                return -1;
            }

            SerializedObject tagManager = new SerializedObject(asset);
            SerializedProperty layers = tagManager.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                SerializedProperty entry = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(entry.stringValue)) continue;
                entry.stringValue = layerName;
                tagManager.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();
                int created = LayerMask.NameToLayer(layerName);
                Debug.Log("[Tripulante] Capa '" + layerName + "' creada en el índice " + created + ".");
                return created;
            }

            Debug.LogError("[Tripulante] No quedan capas libres en TagManager para " + layerName);
            return -1;
        }

        /// <summary>
        /// Controlador de locomoción: blend tree 2D cartesiano libre con SpeedX/SpeedY
        /// (velocidad local del cuerpo en m/s), Idle en el origen, anillos de Walk/Run
        /// en 8 direcciones y Sprint en las 5 que trae el pack, más Jump y Fall.
        /// </summary>
        private static AnimatorController BuildController()
        {
            Directory.CreateDirectory("Assets/Animation/Crew");
            if (File.Exists(ControllerPath))
                AssetDatabase.DeleteAsset(ControllerPath);

            AnimatorController controller =
                AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter(SpeedXId, AnimatorControllerParameterType.Float);
            controller.AddParameter(SpeedYId, AnimatorControllerParameterType.Float);
            controller.AddParameter(GroundedId, AnimatorControllerParameterType.Bool);
            controller.AddParameter(JumpId, AnimatorControllerParameterType.Trigger);

            // Grounded por defecto a true: el tripulante arranca en el suelo y el
            // driver lo corrige en el primer LateUpdate; en false saltaría al
            // estado Fall el primer frame.
            SerializedObject serialized = new SerializedObject(controller);
            SerializedProperty parameters = serialized.FindProperty("m_ControllerParameters");
            if (parameters != null)
            {
                for (int i = 0; i < parameters.arraySize; i++)
                {
                    SerializedProperty parameter = parameters.GetArrayElementAtIndex(i);
                    if (parameter.FindPropertyRelative("m_Name").stringValue != GroundedId) continue;
                    parameter.FindPropertyRelative("m_DefaultBool").boolValue = true;
                }
                serialized.ApplyModifiedProperties();
            }

            AnimatorControllerLayer layer = controller.layers[0];
            layer.name = "Locomotion";
            AnimatorStateMachine machine = layer.stateMachine;

            List<ChildMotion> children = new List<ChildMotion>
            {
                new ChildMotion { motion = LoadKevinClip(IdleClip), position = Vector2.zero, timeScale = 1f }
            };

            foreach (string dir in MoveDirs)
            {
                Vector2 walkSpeed = MeasuredSpeed(
                    "Movement/Walk/RootMotion/HumanM@Walk01_" + dir + " [RM].fbx", "Walk " + dir);
                children.Add(new ChildMotion
                {
                    motion = LoadKevinClip("Movement/Walk/HumanM@Walk01_" + dir + ".fbx"),
                    position = walkSpeed, timeScale = 1f
                });
            }

            foreach (string dir in MoveDirs)
            {
                Vector2 runSpeed = MeasuredSpeed(
                    "Movement/Run/RootMotion/HumanM@Run01_" + dir + " [RM].fbx", "Run " + dir);
                children.Add(new ChildMotion
                {
                    motion = LoadKevinClip("Movement/Run/HumanM@Run01_" + dir + ".fbx"),
                    position = runSpeed, timeScale = 1f
                });
            }

            foreach (string dir in SprintDirs)
            {
                Vector2 sprintSpeed = MeasuredSpeed(
                    "Movement/Sprint/RootMotion/HumanM@Sprint01_" + dir + " [RM].fbx", "Sprint " + dir);
                children.Add(new ChildMotion
                {
                    motion = LoadKevinClip("Movement/Sprint/HumanM@Sprint01_" + dir + ".fbx"),
                    position = sprintSpeed, timeScale = 1f
                });
            }

            if (children.Any(c => c.motion == null))
            {
                Debug.LogError("[Tripulante] Faltan clips de locomoción; controlador abortado.");
                return null;
            }

            // El convenio de Kevin: +Z es adelante. Si el gemelo [RM] de "Walk Forward"
            // no avanza hacia +Z, todo el blend está girado y hay que parar.
            ChildMotion walkForward = children.First(c =>
                c.motion != null && c.motion.name == "HumanM@Walk01_Forward");
            if (walkForward.position.y < 0.5f)
            {
                Debug.LogError("[Tripulante] El clip Walk01_Forward [RM] no avanza hacia +Z (velocidad " +
                               walkForward.position.ToString("F2") + "); convención de ejes inesperada.");
                return null;
            }

            BlendTree tree = new BlendTree
            {
                name = "LocomotionBlend",
                blendType = BlendTreeType.FreeformCartesian2D,
                blendParameter = SpeedXId,
                blendParameterY = SpeedYId
            };
            tree.children = children.ToArray();
            AssetDatabase.AddObjectToAsset(tree, controller);

            AnimatorState locomotion = machine.AddState("Locomotion", new Vector3(60f, 0f, 0f));
            locomotion.motion = tree;
            machine.defaultState = locomotion;

            AnimatorState jump = machine.AddState("Jump", new Vector3(420f, -40f, 0f));
            jump.motion = LoadKevinClip(JumpClip);
            AnimatorState fall = machine.AddState("Fall", new Vector3(420f, 40f, 0f));
            fall.motion = LoadKevinClip(FallClip);

            AnimatorStateTransition toJump = locomotion.AddTransition(jump);
            toJump.hasExitTime = false;
            toJump.duration = 0.05f;
            toJump.AddCondition(AnimatorConditionMode.If, 0f, JumpId);

            AnimatorStateTransition toFall = locomotion.AddTransition(fall);
            toFall.hasExitTime = false;
            toFall.duration = 0.1f;
            toFall.AddCondition(AnimatorConditionMode.IfNot, 0f, GroundedId);

            AnimatorStateTransition jumpToFall = jump.AddTransition(fall);
            jumpToFall.hasExitTime = true;
            jumpToFall.exitTime = 0.45f;
            jumpToFall.duration = 0.05f;
            jumpToFall.AddCondition(AnimatorConditionMode.IfNot, 0f, GroundedId);

            AnimatorStateTransition jumpToLocomotion = jump.AddTransition(locomotion);
            jumpToLocomotion.hasExitTime = false;
            jumpToLocomotion.duration = 0.1f;
            jumpToLocomotion.AddCondition(AnimatorConditionMode.If, 0f, GroundedId);

            AnimatorStateTransition fallToLocomotion = fall.AddTransition(locomotion);
            fallToLocomotion.hasExitTime = false;
            fallToLocomotion.duration = 0.15f;
            fallToLocomotion.AddCondition(AnimatorConditionMode.If, 0f, GroundedId);

            AssetDatabase.SaveAssets();
            Debug.Log("[Tripulante] Controlador creado en " + ControllerPath +
                      " con " + children.Count + " clips de locomoción.");
            return controller;
        }

        // ------------------------------------------------ prefabs de cuerpo

        /// <summary>
        /// Construye el prefab CrewBody_N a partir del FBX del modelo: orientación a
        /// +Z (convención de los clips), capa CrewN, Animator con el controller y el
        /// avatar del FBX, driver de locomoción y sin colliders (el walker es el único
        /// volumen del jugador).
        /// </summary>
        private static GameObject BuildBodyPrefab(int slot, AnimatorController controller)
        {
            string fbx = ModelPath(slot);
            GameObject modelRoot = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (modelRoot == null)
            {
                Debug.LogError("[Tripulante] No se encuentra el modelo " + fbx);
                return null;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(modelRoot);
            instance.name = "CrewBody_" + slot;

            // Orientación: el modelo debe mirar a +Z (los clips avanzan hacia +Z).
            // Se mide el eje izquierda→derecha en bind pose con las manos (los pies
            // como respaldo): adelante = derecha × arriba. El dedo del pie no vale:
            // el vector pie→dedo mide centímetros y su ángulo es ruido.
            Transform handL = FindBone(instance.transform, "hand.L");
            Transform handR = FindBone(instance.transform, "hand.R");
            Transform footL = FindBone(instance.transform, "foot.L");
            Transform footR = FindBone(instance.transform, "foot.R");
            Vector3 right = Vector3.zero;
            if (handL != null && handR != null) right = handR.position - handL.position;
            if (right.sqrMagnitude < 0.0025f && footL != null && footR != null)
                right = footR.position - footL.position;
            right.y = 0f;

            if (right.sqrMagnitude < 1e-6f)
            {
                Debug.LogError("[Tripulante] " + fbx + " sin manos ni pies para medir la orientación.");
                Object.DestroyImmediate(instance);
                return null;
            }

            Vector3 facing = Vector3.Cross(right, Vector3.up).normalized;
            float yaw = Vector3.SignedAngle(facing, Vector3.forward, Vector3.up);
            instance.transform.rotation = Quaternion.AngleAxis(-yaw, Vector3.up);
            Debug.Log("[Tripulante] " + ModelFiles[slot] + " miraba a " + facing.ToString("F3") +
                      " (derecha " + right.ToString("F2") + "); rotación aplicada: " +
                      (-yaw).ToString("F1") + "°.");

            // Escala: los FBX miden ~2,5 m y el tripulante debe medir como su cápsula
            // (1,8 m). La escala uniforme de la raíz no afecta al retarget humanoid
            // ni al avatar; los clips se muestrean en espacio de músculos.
            Bounds meshBounds = MeshBounds(instance);
            float height = meshBounds.size.y;
            if (height > 0.05f)
            {
                float scale = TargetCrewHeight / height;
                instance.transform.localScale = Vector3.one * scale;
                Debug.Log("[Tripulante] " + ModelFiles[slot] + " medía " + height.ToString("F2") +
                          " m de alto; escala aplicada: " + scale.ToString("F3") + ".");
            }

            int layer = LayerMask.NameToLayer(LayerNames[slot]);
            if (layer < 0)
            {
                Debug.LogError("[Tripulante] Falta la capa " + LayerNames[slot] + ".");
                Object.DestroyImmediate(instance);
                return null;
            }
            SetLayerRecursive(instance, layer);

            foreach (Collider stray in instance.GetComponentsInChildren<Collider>(true))
            {
                Debug.LogWarning("[Tripulante] Collider inesperado en el cuerpo (" +
                                  stray.name + "); eliminado.");
                Object.DestroyImmediate(stray);
            }

            Animator animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.avatar = LoadAvatar(fbx);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            if (instance.GetComponent<CrewBodyDriver>() == null)
                instance.AddComponent<CrewBodyDriver>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath(slot));
            Object.DestroyImmediate(instance);
            Debug.Log("[Tripulante] Prefab " + PrefabPath(slot) + " guardado.");
            return prefab;
        }

        private static Transform FindBone(Transform root, string boneName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == boneName) return t;
            return null;
        }

        /// <summary>Altura objetivo del tripulante: la de su cápsula de CharacterController.</summary>
        private const float TargetCrewHeight = 1.8f;

        /// <summary>Bounds del mundo de todas las mallas del cuerpo.</summary>
        private static Bounds MeshBounds(GameObject root)
        {
            bool any = false;
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (SkinnedMeshRenderer renderer in
                     root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!any) { bounds = renderer.bounds; any = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
            return bounds;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        /// <summary>Altura del punto más bajo de la malla con la raíz en el origen.</summary>
        private static float MeasureFeetMinY(GameObject prefab)
        {
            GameObject probe = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            probe.hideFlags = HideFlags.HideAndDontSave;
            probe.transform.position = Vector3.zero;
            probe.transform.rotation = Quaternion.identity;

            bool any = false;
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (SkinnedMeshRenderer renderer in
                     probe.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!any) { bounds = renderer.bounds; any = true; }
                else bounds.Encapsulate(renderer.bounds);
            }

            Object.DestroyImmediate(probe);
            if (!any)
            {
                Debug.LogError("[Tripulante] " + prefab.name + " no tiene SkinnedMeshRenderer.");
                return float.NaN;
            }
            return bounds.min.y;
        }

        // ------------------------------------------- montaje en Bootstrap

        private static int MountInBootstrap()
        {
            Scene scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);
            int fails = 0;

            for (int slot = 0; slot < SlotCount; slot++)
            {
                GameObject slotGo = FindInScene("PlayerSlot_" + slot);
                if (slotGo == null)
                {
                    Debug.LogError("[Tripulante] No existe PlayerSlot_" + slot + " en Bootstrap.");
                    fails++;
                    continue;
                }

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(slot));
                if (prefab == null)
                {
                    Debug.LogError("[Tripulante] Falta el prefab " + PrefabPath(slot));
                    fails++;
                    continue;
                }

                // Idempotente: el montaje anterior se descarta.
                Transform old = slotGo.transform.Find(BodyName);
                if (old != null)
                    Object.DestroyImmediate(old.gameObject);

                GameObject body = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                body.name = BodyName;

                CharacterController walker = slotGo.GetComponent<CharacterController>();
                if (walker == null)
                {
                    Debug.LogError("[Tripulante] PlayerSlot_" + slot + " sin CharacterController.");
                    fails++;
                }

                float feetMin = MeasureFeetMinY(prefab);
                body.transform.SetParent(slotGo.transform, false);
                // Pies en el fondo de la cápsula del walker: el casco del tripulante.
                // La rotación y la escala locales se respetan: las del prefab ya
                // orienta el modelo a +Z y lo normaliza a la altura de la cápsula.
                body.transform.localPosition = new Vector3(
                    0f, walker.center.y - walker.height * 0.5f - feetMin, 0f);

                GameObject camGo = FindInScene("PlayerCamera_" + slot);
                Camera cam = camGo != null ? camGo.GetComponent<Camera>() : null;
                if (cam != null)
                {
                    int crewBit = 1 << LayerMask.NameToLayer(LayerNames[slot]);
                    cam.cullingMask &= ~crewBit;
                }
                else
                {
                    Debug.LogError("[Tripulante] No se encuentra PlayerCamera_" + slot + ".");
                    fails++;
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Tripulante] Bootstrap montado: 4 cuerpos y máscaras de cámara. Fallos: " + fails);
            return fails;
        }

        private static GameObject FindInScene(string objectName)
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                Transform found = FindDeep(root.transform, objectName);
                if (found != null) return found.gameObject;
            }
            return null;
        }

        private static Transform FindDeep(Transform current, string objectName)
        {
            if (current.name == objectName) return current;
            foreach (Transform child in current)
            {
                Transform found = FindDeep(child, objectName);
                if (found != null) return found;
            }
            return null;
        }

        // ------------------------------------------------------ validación

        [MenuItem("SonarCrew/Modelos de tripulante/5. Validar montaje", false, 54)]
        public static void ValidateMountMenu()
        {
            int fails = ValidateMount();
            Debug.Log(fails == 0
                ? "[Tripulante] Validación en verde."
                : "[Tripulante] Validación con " + fails + " fallo(s).");
        }

        private static int ValidateMount()
        {
            int fails = 0;

            for (int slot = 0; slot < SlotCount; slot++)
            {
                if (LayerMask.NameToLayer(LayerNames[slot]) < 0)
                {
                    Debug.LogError("[Tripulante] Falta la capa " + LayerNames[slot] + " en TagManager.");
                    fails++;
                }
                if (!ValidateAvatar(ModelPath(slot), out string report))
                {
                    Debug.LogError("[Tripulante] Avatar del slot " + slot + ": " + report);
                    fails++;
                }
            }

            AnimatorController controller =
                AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                Debug.LogError("[Tripulante] Falta " + ControllerPath);
                fails++;
            }
            else
            {
                string[] paramNames = controller.parameters.Select(p => p.name).ToArray();
                foreach (string needed in new[] { SpeedXId, SpeedYId, GroundedId, JumpId })
                    if (!paramNames.Contains(needed))
                    {
                        Debug.LogError("[Tripulante] El controlador no tiene el parámetro " + needed);
                        fails++;
                    }

                AnimatorState[] states = controller.layers[0].stateMachine.states
                    .Select(s => s.state).ToArray();
                AnimatorState locomotion = states.FirstOrDefault(s => s.name == "Locomotion");
                if (locomotion == null)
                {
                    Debug.LogError("[Tripulante] El controlador no tiene estado Locomotion.");
                    fails++;
                }
                else if (locomotion.motion is BlendTree tree)
                {
                    int expected = 1 + MoveDirs.Length * 2 + SprintDirs.Length;
                    if (tree.children.Length != expected)
                    {
                        Debug.LogError("[Tripulante] El blend de locomoción tiene " + tree.children.Length +
                                       " clips, se esperaban " + expected + ".");
                        fails++;
                    }
                    foreach (ChildMotion child in tree.children)
                    {
                        AnimationClip clip = child.motion as AnimationClip;
                        if (clip == null || !AnimationUtility.GetAnimationClipSettings(clip).loopTime)
                        {
                            Debug.LogError("[Tripulante] " +
                                           (clip != null ? clip.name : "un motion") + " no está en loop.");
                            fails++;
                        }
                    }
                }
                else
                {
                    Debug.LogError("[Tripulante] Locomotion no es un blend tree.");
                    fails++;
                }

                foreach (string stateName in new[] { "Jump", "Fall" })
                    if (states.All(s => s.name != stateName))
                    {
                        Debug.LogError("[Tripulante] El controlador no tiene estado " + stateName);
                        fails++;
                    }
            }

            if (SceneManager.GetActiveScene().path != BootstrapPath)
                EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            for (int slot = 0; slot < SlotCount; slot++)
            {
                GameObject slotGo = FindInScene("PlayerSlot_" + slot);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(slot));
                if (slotGo == null || prefab == null)
                {
                    fails++;
                    continue;
                }

                Transform body = slotGo.transform.Find(BodyName);
                if (body == null)
                {
                    Debug.LogError("[Tripulante] PlayerSlot_" + slot + " sin cuerpo '" + BodyName + "'.");
                    fails++;
                    continue;
                }

                if (PrefabUtility.GetCorrespondingObjectFromSource(body.gameObject) != prefab)
                {
                    Debug.LogError("[Tripulante] El cuerpo del slot " + slot + " no es instancia de " +
                                    PrefabPath(slot));
                    fails++;
                }

                Animator animator = body.GetComponent<Animator>();
                if (animator == null || animator.runtimeAnimatorController == null ||
                    animator.avatar == null)
                {
                    Debug.LogError("[Tripulante] Cuerpo del slot " + slot + " sin Animator completo.");
                    fails++;
                }

                if (body.GetComponent<CrewBodyDriver>() == null)
                {
                    Debug.LogError("[Tripulante] Cuerpo del slot " + slot + " sin CrewBodyDriver.");
                    fails++;
                }

                int crewLayer = LayerMask.NameToLayer(LayerNames[slot]);
                if (body.gameObject.layer != crewLayer)
                {
                    Debug.LogError("[Tripulante] El cuerpo del slot " + slot + " no está en la capa " +
                                   LayerNames[slot]);
                    fails++;
                }
                foreach (SkinnedMeshRenderer renderer in
                         body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (renderer.gameObject.layer != crewLayer)
                    {
                        Debug.LogError("[Tripulante] " + renderer.name + " del slot " + slot +
                                        " fuera de la capa " + LayerNames[slot]);
                        fails++;
                    }

                foreach (Collider stray in body.GetComponentsInChildren<Collider>(true))
                {
                    Debug.LogError("[Tripulante] Collider inesperado en el cuerpo del slot " + slot +
                                   " (" + stray.name + ").");
                    fails++;
                }

                CharacterController walker = slotGo.GetComponent<CharacterController>();
                float expectedY = walker.center.y - walker.height * 0.5f - MeasureFeetMinY(prefab);
                if (Mathf.Abs(body.localPosition.y - expectedY) > 0.06f)
                {
                    Debug.LogError("[Tripulante] Altura del cuerpo del slot " + slot + ": " +
                                   body.localPosition.y.ToString("F3") + " ≠ " + expectedY.ToString("F3"));
                    fails++;
                }

                GameObject camGo = FindInScene("PlayerCamera_" + slot);
                Camera cam = camGo != null ? camGo.GetComponent<Camera>() : null;
                if (cam == null)
                {
                    fails++;
                    continue;
                }
                if ((cam.cullingMask & (1 << crewLayer)) != 0)
                {
                    Debug.LogError("[Tripulante] PlayerCamera_" + slot + " no excluye su capa " +
                                   LayerNames[slot]);
                    fails++;
                }
                for (int other = 0; other < SlotCount; other++)
                {
                    if (other == slot) continue;
                    int otherBit = 1 << LayerMask.NameToLayer(LayerNames[other]);
                    if (otherBit > 0 && (cam.cullingMask & otherBit) == 0)
                    {
                        Debug.LogError("[Tripulante] PlayerCamera_" + slot + " no ve la capa " +
                                       LayerNames[other] + " (los demás tripulantes).");
                        fails++;
                    }
                }
            }

            Debug.Log("[Tripulante] Validación estática terminada · fallos: " + fails);
            return fails;
        }

        // ------------------------------------------- paso 3: capturas

        [MenuItem("SonarCrew/Modelos de tripulante/3. Capturar poses (revisión)", false, 52)]
        public static void CapturePosesMenu()
        {
            int fails = CapturePoses();
            Debug.Log(fails == 0
                ? "[Tripulante] Capturas generadas en " + CaptureFolder + "."
                : "[Tripulante] Capturas con " + fails + " fallo(s).");
        }

        /// <summary>
        /// Capturas en modo Editor para revisión visual: los 4 modelos en fila
        /// muestreados con Idle/Walk/Run/Sprint/Jump (AnimationMode) y un retrato
        /// de cuerpo entero por modelo. Los PNG van a Captures/crew/.
        /// </summary>
        private static int CapturePoses()
        {
            Directory.CreateDirectory(CaptureFolder);
            foreach (string stale in Directory.GetFiles(CaptureFolder, "*.png"))
                File.Delete(stale);

            // Escena temporal (no se guarda): suelo, luz y los 4 cuerpos en fila.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.position = Vector3.zero;
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null)
            {
                Material floorMat = new Material(lit);
                floorMat.color = new Color(0.32f, 0.35f, 0.38f);
                floor.GetComponent<Renderer>().sharedMaterial = floorMat;
            }
            Object.DestroyImmediate(floor.GetComponent<Collider>());

            GameObject lightGo = new GameObject("Luz");
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.shadows = LightShadows.None;
            lightGo.transform.rotation = Quaternion.Euler(55f, -35f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);

            int fails = 0;
            GameObject[] bodies = new GameObject[SlotCount];
            float[] feetMin = new float[SlotCount];
            for (int slot = 0; slot < SlotCount; slot++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(slot));
                if (prefab == null)
                {
                    Debug.LogError("[Tripulante] Falta " + PrefabPath(slot) + "; ejecuta antes el montaje.");
                    fails++;
                    continue;
                }
                feetMin[slot] = MeasureFeetMinY(prefab);
                bodies[slot] = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                bodies[slot].name = "Cuerpo" + slot;
                bodies[slot].transform.position =
                    new Vector3((slot - 1.5f) * 1.2f, -feetMin[slot], 0f);
            }

            (string label, string clipPath, float fraction)[] poses =
            {
                ("idle", IdleClip, 0.5f),
                ("walk", "Movement/Walk/HumanM@Walk01_Forward.fbx", 0.5f),
                ("run", "Movement/Run/HumanM@Run01_Forward.fbx", 0.5f),
                ("sprint", "Movement/Sprint/HumanM@Sprint01_Forward.fbx", 0.5f),
                ("jump", JumpClip, 0.55f)
            };

            Vector3 bindFoot = bodies.All(b => b != null)
                ? FindBone(bodies[0].transform, "foot.L").position
                : Vector3.zero;

            AnimationMode.StartAnimationMode();
            foreach ((string label, string clipPath, float fraction) in poses)
            {
                AnimationClip clip = LoadKevinClip(clipPath);
                if (clip == null)
                {
                    fails++;
                    continue;
                }
                float time = clip.length * fraction;

                // El render va DENTRO del bloque de muestreo: EndSampling restaura
                // la pose anterior y las capturas salían en reposo (revisión r2).
                AnimationMode.BeginSampling();
                foreach (GameObject body in bodies)
                {
                    if (body != null)
                        AnimationMode.SampleAnimationClip(body, clip, time);
                }

                Vector3 sampledFoot = FindBone(bodies[0].transform, "foot.L").position;
                if (label != "idle" && (sampledFoot - bindFoot).magnitude < 0.01f)
                {
                    Debug.LogError("[Tripulante] El muestreo de " + label +
                                    " no movió la pose (foot.L sin cambio).");
                    fails++;
                }

                if (!RenderCapture(
                        new Vector3(0f, 1.3f, 5.2f),
                        new Vector3(0f, 0.95f, 0f),
                        42f, "pose_" + label + ".png", 60f))
                    fails++;
                AnimationMode.EndSampling();
            }

            // Retrato de cuerpo entero por modelo, en idle: encuadre por bounds y
            // con los otros tres cuerpos ocultos (revisión r2: cabezas cortadas y
            // modelos ajenos en el cuadro).
            AnimationClip idleClip = LoadKevinClip(IdleClip);
            for (int slot = 0; slot < SlotCount; slot++)
            {
                if (bodies[slot] == null || idleClip == null) continue;

                AnimationMode.BeginSampling();
                foreach (GameObject body in bodies)
                    if (body != null)
                        AnimationMode.SampleAnimationClip(body, idleClip, idleClip.length * 0.5f);

                for (int other = 0; other < SlotCount; other++)
                    if (other != slot && bodies[other] != null)
                        bodies[other].SetActive(false);

                Bounds bounds = MeshBounds(bodies[slot]);
                float dist = Mathf.Max(2.2f, bounds.size.y * 1.6f);
                Vector3 center = bounds.center;
                bool captured = RenderCapture(
                    new Vector3(center.x, center.y, bounds.max.z + dist),
                    new Vector3(center.x, center.y, bounds.min.z),
                    45f, "model_slot" + slot + ".png", 30f);
                AnimationMode.EndSampling();

                if (!captured) fails++;

                for (int other = 0; other < SlotCount; other++)
                    if (other != slot && bodies[other] != null)
                        bodies[other].SetActive(true);
            }
            AnimationMode.StopAnimationMode();

            Debug.Log("[Tripulante] Capturas escritas en " + CaptureFolder +
                      " · fallos: " + fails);

            // Volver a Bootstrap: la escena temporal se descarta sin guardar.
            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);
            return fails;
        }

        /// <summary>Render de una cámara desechable a PNG; devuelve false si falla.</summary>
        private static bool RenderCapture(Vector3 position, Vector3 lookAt, float fov,
            string fileName, float far)
        {
            GameObject camGo = new GameObject("CamCaptura");
            Camera cam = camGo.AddComponent<Camera>();
            cam.transform.position = position;
            cam.transform.LookAt(lookAt);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = far;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.05f, 1f);

            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D shot = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;

            string path = CaptureFolder + "/" + fileName;
            File.WriteAllBytes(path, shot.EncodeToPNG());

            cam.targetTexture = null;
            Object.DestroyImmediate(shot);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo);
            return File.Exists(path);
        }

        // ------------------------------------------- paso 4: sonda en play

        [MenuItem("SonarCrew/Modelos de tripulante/4. Sonda en play (capturas)", false, 53)]
        public static void PlayProbeMenu() => RunBatchPlay();

        private static int _playFails;
        private static bool _playFinishing;
        private static float _playStart;
        private static float _phaseStart;
        private static int _probePhase;
        private static PlayerSlot[] _slots;

        /// <summary>
        /// Sonda en play mode (patrón de OceanMapPlayValidation): activa los 4 slots
        /// sin mandos (destruye el GameFlow de la sonda para que nadie los desactive),
        /// camina con InputRouter.simulatedInput, comprueba que los cuerpos animen
        /// (SpeedY > 1), captura a cada tripulante caminando y la vista en primera
        /// persona del slot 0 (su propio cuerpo fuera de cámara, el resto visible).
        /// Entrada para -executeMethod.
        /// </summary>
        public static void PlayProbeCli() => RunBatchPlay();

        private static void RunBatchPlay()
        {
            Directory.CreateDirectory(CaptureFolder);
            EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Single);

            _playFails = 0;
            _playFinishing = false;
            _probePhase = 0;
            _playStart = Time.realtimeSinceStartup;

            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += PlayProbeUpdate;
            EditorApplication.isPlaying = true;
            Debug.Log("[Tripulante] Sonda: entrando en PLAY.");
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode && _playFinishing)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorApplication.update -= PlayProbeUpdate;
                EditorApplication.Exit(_playFails == 0 ? 0 : 1);
            }
        }

        private static void FinishProbe(string reason)
        {
            if (_playFinishing) return;
            _playFinishing = true;
            InputRouter.simulatedInput = null;
            Debug.Log("[Tripulante] Sonda terminada: " + reason + " · fallos: " + _playFails);
            EditorApplication.isPlaying = false;
        }

        private static void PlayProbeUpdate()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;
            if (_playFinishing) return;

            float elapsed = Time.realtimeSinceStartup - _playStart;
            Scene interior = SceneManager.GetSceneByName("SubmarineInterior");
            if (!interior.isLoaded || elapsed < 10f)
            {
                if (elapsed > 90f)
                {
                    _playFails++;
                    FinishProbe("el interior no cargó en 90 s");
                }
                return;
            }

            switch (_probePhase)
            {
                case 0:
                    SetupSlots();
                    return;
                case 1:
                    if (Time.realtimeSinceStartup - _phaseStart >= 0.8f) WalkCaptures();
                    return;
                case 2:
                    if (Time.realtimeSinceStartup - _phaseStart >= 0.5f) FpvCapture();
                    return;
                default:
                    FinishProbe("sonda completa");
                    return;
            }
        }

        private static void SetupSlots()
        {
            _phaseStart = Time.realtimeSinceStartup;

            GameFlow gameFlow = Object.FindObjectsByType<GameFlow>(FindObjectsInactive.Include)
                .FirstOrDefault();
            if (gameFlow != null)
                Object.Destroy(gameFlow); // sin GameFlow nadie desactiva slots por no haber mandos

            PlayerSlot[] slots = Object.FindObjectsByType<PlayerSlot>(FindObjectsInactive.Include)
                .OrderBy(slot => slot.name)
                .ToArray();
            if (slots.Length != SlotCount)
            {
                _playFails++;
                FinishProbe("se esperaban " + SlotCount + " PlayerSlot, hay " + slots.Length);
                return;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].Setup(i, null);
                slots[i].SetActive(true);

                CrewBodyDriver driver = slots[i].GetComponentInChildren<CrewBodyDriver>(true);
                GameObject body = driver != null ? driver.gameObject : null;
                if (driver == null)
                {
                    Debug.LogError("[Tripulante] Slot " + i + " sin cuerpo con CrewBodyDriver.");
                    _playFails++;
                    continue;
                }
                int crewLayer = LayerMask.NameToLayer(LayerNames[i]);
                if (body.layer != crewLayer)
                {
                    Debug.LogError("[Tripulante] El cuerpo del slot " + i + " no está en " + LayerNames[i]);
                    _playFails++;
                }
                Animator animator = body.GetComponent<Animator>();
                if (animator == null || animator.runtimeAnimatorController == null)
                {
                    Debug.LogError("[Tripulante] Slot " + i + " sin Animator operativo.");
                    _playFails++;
                }
            }

            _slots = slots;
            InputRouter.simulatedInput = new InputRouter.SimulatedInput
            {
                move = new Vector2(0f, 0.35f)
            };
            _probePhase = 1;
            Debug.Log("[Tripulante] Sonda: 4 slots activos, caminando con entrada simulada.");
        }

        private static void WalkCaptures()
        {
            _phaseStart = Time.realtimeSinceStartup;

            for (int i = 0; i < _slots.Length; i++)
            {
                CrewBodyDriver driver = _slots[i].GetComponentInChildren<CrewBodyDriver>(true);
                if (driver == null) continue;
                Animator animator = driver.GetComponent<Animator>();

                float speedY = animator.GetFloat(SpeedYId);
                if (speedY < 1f)
                {
                    Debug.LogError("[Tripulante] El cuerpo del slot " + i + " camina con SpeedY=" +
                                   speedY.ToString("F2") + " (se esperaba > 1).");
                    _playFails++;
                }

                Transform walker = _slots[i].transform;
                // Cámara hacia el centro del interior: con offset lateral puro, en los
                // spawns de +X (slots 1 y 3) acababa fuera del casco y la captura
                // salía en niebla vacía. Distancia y FOV cubren del suelo a la cabeza.
                Vector3 toCenter = new Vector3(-walker.position.x, 0f, -walker.position.z);
                if (toCenter.sqrMagnitude < 0.01f) toCenter = -walker.forward;
                Vector3 camPos = walker.position + toCenter.normalized * 3.4f;
                camPos.y = walker.position.y + 1.05f;
                if (!RenderCapture(camPos, walker.position + Vector3.up * 0.8f,
                        60f, "play_walk_slot" + i + ".png", 60f))
                    _playFails++;
            }

            // Fase FPV: el tripulante 1 camina hacia el 0 y la cámara del 0 lo ve,
            // pero no ve su propio cuerpo (capa Crew0 excluida). El yaw del walker lo
            // fija CrewController con la mirada y pisa cualquier rotación del
            // teleport, así que no se le puede girar hacia el 0: en su lugar se camina
            // hacia atrás, hacia la cámara del 0. De paso se ejercita el clip Backward.
            if (_slots.Length > 1)
            {
                Transform w0 = _slots[0].transform;
                Transform w1 = _slots[1].transform;
                w1.position = w0.position + w0.forward * 2.2f;
                InputRouter.simulatedInput = new InputRouter.SimulatedInput
                {
                    move = new Vector2(0f, -0.35f)
                };
            }
            _probePhase = 2;
        }

        private static void FpvCapture()
        {
            _phaseStart = Time.realtimeSinceStartup;
            GameObject camGo = GameObject.Find("PlayerCamera_0");
            Camera cam = camGo != null ? camGo.GetComponent<Camera>() : null;
            if (cam == null)
            {
                _playFails++;
                FinishProbe("no se encuentra PlayerCamera_0");
                return;
            }

            for (int i = 0; i < SlotCount; i++)
            {
                int bit = 1 << LayerMask.NameToLayer(LayerNames[i]);
                bool seesAliens = true;
                for (int j = 0; j < SlotCount; j++)
                {
                    if (j == i) continue;
                    if ((cam.cullingMask & (1 << LayerMask.NameToLayer(LayerNames[j]))) == 0)
                        seesAliens = false;
                }
                if (i == 0)
                {
                    if ((cam.cullingMask & bit) != 0)
                    {
                        Debug.LogError("[Tripulante] PlayerCamera_0 no excluye Crew0: el jugador se vería a sí mismo.");
                        _playFails++;
                    }
                    if (!seesAliens)
                    {
                        Debug.LogError("[Tripulante] PlayerCamera_0 no ve los cuerpos del resto de la tripulación.");
                        _playFails++;
                    }
                }
            }

            bool wasEnabled = cam.enabled;
            Rect previousRect = cam.rect;
            cam.enabled = true;
            cam.rect = new Rect(0f, 0f, 1f, 1f);

            RenderTexture rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D shot = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            shot.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            shot.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(CaptureFolder + "/play_fpv_slot0.png", shot.EncodeToPNG());

            cam.targetTexture = null;
            cam.rect = previousRect;
            cam.enabled = wasEnabled;
            Object.Destroy(shot);
            Object.Destroy(rt);

            _probePhase = 3;
            Debug.Log("[Tripulante] Sonda: capturas de caminar y FPV listas.");
        }

        // ------------------------------------------------ entradas batch

        public static void PrepareModelsCli()
        {
            int fails = PrepareModels();
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }

        public static void MountCli()
        {
            int fails = MountAll();
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }

        public static void CapturePosesCli()
        {
            int fails = CapturePoses();
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }
    }
}
