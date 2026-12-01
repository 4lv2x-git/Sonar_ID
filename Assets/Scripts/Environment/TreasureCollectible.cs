using System;
using UnityEngine;
using SonarCrew.Core;

namespace SonarCrew.Environment
{
    /// <summary>
    /// Único tesoro de la versión inicial (hito 4). Es la pieza que el mapa ya
    /// dibuja en `TreasureSpot` (la perla del pedestal, `Perla_Tesoro`), así que
    /// cuelga de `MapRoot` y se coloca en coordenadas de diseño. Lo recoge el
    /// gancho cuando su punta entra en el radio de captura y entonces avisa a la
    /// partida (victoria en `GameFlow`).
    /// </summary>
    public class TreasureCollectible : MonoBehaviour
    {
        [SerializeField] private string displayName = "Perla del tesoro";

        private Renderer[] _renderers;

        /// <summary>Se lanza una sola vez, cuando el gancho captura el tesoro.</summary>
        public event Action<TreasureCollectible> Recovered;

        public string DisplayName => displayName;
        public bool IsRecovered { get; private set; }

        /// <summary>
        /// Distancia de un punto a la superficie del tesoro (0 si cae dentro de
        /// sus mallas). La perla del mapa mide 3,5 m y su pivote está en el
        /// centro: medir al pivote dejaría la punta del gancho enterrada antes
        /// de capturar, así que se mide contra los bounds de lo que se ve.
        /// </summary>
        public float DistanceTo(Vector3 point)
        {
            if (_renderers == null || _renderers.Length == 0)
                _renderers = GetComponentsInChildren<Renderer>(true);

            bool any = false;
            Bounds bounds = default;
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer renderer = _renderers[i];
                if (renderer == null) continue;
                if (!any)
                {
                    bounds = renderer.bounds;
                    any = true;
                }
                else bounds.Encapsulate(renderer.bounds);
            }

            if (!any) return Vector3.Distance(point, transform.position);
            return Mathf.Sqrt(bounds.SqrDistance(point));
        }

        private void Awake()
        {
            // Un solo tesoro en la versión inicial: el gancho lo resuelve por aquí.
            ServiceLocator.Register(this);
        }

        /// <summary>
        /// Recoge el tesoro una sola vez. Devuelve false si ya estaba a bordo para
        /// que el gancho no repita la captura.
        /// </summary>
        public bool TryRecover()
        {
            if (IsRecovered) return false;

            IsRecovered = true;
            Recovered?.Invoke(this);
            GameEvents.RaiseTreasureRecovered(this);
            return true;
        }

        /// <summary>Cuelga el tesoro del gancho para que suba con él (ya no es mapa).</summary>
        public void AttachTo(Transform carrier)
        {
            if (carrier == null) return;
            transform.SetParent(carrier, true);
        }
    }
}
