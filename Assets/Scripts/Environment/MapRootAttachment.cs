using UnityEngine;
using SonarCrew.Core;

namespace SonarCrew.Environment
{
    /// <summary>
    /// Raíz del mapa (AGENTS.md §3.1 y §4): todo el mapa cuelga de ella y sus hijos
    /// usan las coordenadas de diseño, que son las de `ISubmarinePose.MapPosition`.
    /// El mapa es estático: solo se mueve el casco, así que su pose local es su
    /// colocación en la escena y nadie la cambia en partida. Se registra para que
    /// `SubmarineFrame` sepa dónde está el origen de las coordenadas de diseño.
    /// Se parenta bajo el WorldRoot con worldPositionStays=false para conservar esa
    /// pose local. Find solo en Start (una vez), nunca en Update (§7).
    /// </summary>
    [DisallowMultipleComponent]
    public class MapRootAttachment : MonoBehaviour
    {
        [Tooltip("WorldRoot de Bootstrap. Si se deja vacío, se busca por nombre una vez en Start.")]
        [SerializeField] private Transform worldRoot;

        private void Awake()
        {
            ServiceLocator.Register(this);
        }

        private void Start()
        {
            if (worldRoot == null)
            {
                GameObject found = GameObject.Find("WorldRoot");
                if (found != null) worldRoot = found.transform;
            }

            if (worldRoot == null)
            {
                // Escena abierta en solitario (previsualización o edición del
                // mapa): sin marco de referencia no hay nada que parentar.
                Debug.LogWarning("MapRootAttachment: no hay WorldRoot en la escena; " +
                                 "abre Bootstrap + SubmarineTest juntas para jugar.", this);
                return;
            }

            if (transform.parent == worldRoot) return;
            transform.SetParent(worldRoot, false);
        }
    }
}
