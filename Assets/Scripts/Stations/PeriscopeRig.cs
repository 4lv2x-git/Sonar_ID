using UnityEngine;
using SonarCrew.Core;

namespace SonarCrew.Stations
{
    /// <summary>
    /// Periscopio montado en el casco: el mástil y su cámara cuelgan del
    /// <c>SubmarineProxy</c>, por encima del casco y a poca altura, así que la vista
    /// sale de la posición real del submarino (y hereda su rumbo) en
    /// vez de la sala estática. La estación de la sala de mandos sigue siendo el
    /// puesto de mando: le pasa el giro y le cede la pantalla al ocupante, igual que
    /// el gancho.
    /// La cámara no ve el interior estático ni el propio mástil: solo mundo y
    /// hazards. Es la única cámara de una pieza móvil del juego (§9 de AGENTS.md).
    /// </summary>
    public class PeriscopeRig : MonoBehaviour
    {
        [Header("Montaje")]
        [Tooltip("Cabeza que gira con el mando. El mástil que la sostiene no gira.")]
        [SerializeField] private Transform head;
        [SerializeField] private Camera viewCamera;

        [Header("Visión")]
        [Tooltip("Capas que ve el periscopio. El interior se descarta siempre.")]
        [SerializeField] private LayerMask worldMask;

        public Transform Head => head;
        public Camera ViewCamera => viewCamera;
        public bool CameraEnabled => viewCamera != null && viewCamera.enabled;

        private void Awake()
        {
            ServiceLocator.Register(this);

            if (viewCamera == null) return;

            int mask = worldMask.value;
            if (mask == 0) mask = MaskOf("World") | MaskOf("Hazard");
            // El interior estático nunca entra en la vista del periscopio.
            viewCamera.cullingMask = mask & ~MaskOf("Interior");
            viewCamera.enabled = false;
        }

        /// <summary>Orienta la cabeza en el marco del casco (0 = proa del submarino).</summary>
        public void SetLook(float yaw, float pitch)
        {
            if (head == null) return;
            head.localRotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        /// <summary>La estación enciende la vista solo mientras alguien mira por ella.</summary>
        public void SetCameraEnabled(bool enabled)
        {
            if (viewCamera != null)
                viewCamera.enabled = enabled;
        }

        /// <summary>
        /// Coloca la vista en el rect de pantalla del ocupante (pantalla dividida).
        /// </summary>
        public void SetCameraRect(Rect rect, float depth)
        {
            if (viewCamera == null) return;
            viewCamera.rect = rect;
            viewCamera.depth = depth;
        }

        private static int MaskOf(string layerName)
        {
            int layer = LayerMask.NameToLayer(layerName);
            return layer >= 0 ? 1 << layer : 0;
        }
    }
}
