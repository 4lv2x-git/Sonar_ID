using UnityEngine;
using SonarCrew.Core;
using SonarCrew.Environment;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Marco de referencia del submarino (AGENTS.md §3.1): el mapa es estático y lo
    /// único que se mueve es el casco. `MapPosition` es la coordenada de diseño del
    /// mapa (relativa a su raíz), que es la que usan confines, sónar, gancho y HUD y
    /// la que no depende de dónde esté colocada la escena del mapa. El `transform`
    /// del proxy es la pose física real, así que vista, colisión y sondas coinciden.
    /// Es la única fuente de ISubmarinePose.
    /// </summary>
    public class SubmarineFrame : MonoBehaviour, ISubmarinePose
    {
        [Header("Referencias")]
        [SerializeField] private SubmarineProxy proxy;

        [Header("Depuración (solo lectura)")]
        [SerializeField] private Vector3 debugMapPosition;

        private Rigidbody _body;
        private Vector3 _startOrigin;

        /// <summary>Coordenada de mapa del casco en ejes de diseño del mapa.</summary>
        public Vector3 MapPosition => proxy != null ? proxy.transform.position - MapOrigin : Vector3.zero;

        /// <summary>Rumbo en grados sobre el plano del mapa (0 = +Z).</summary>
        public float Yaw => proxy != null ? proxy.transform.eulerAngles.y : 0f;

        /// <summary>Velocidad lineal del casco en ejes del mapa (m/s).</summary>
        public Vector3 Velocity => _body != null ? _body.linearVelocity : Vector3.zero;

        public Vector3 WorldToSubmarine(Vector3 worldPoint)
        {
            return proxy != null ? proxy.transform.InverseTransformPoint(worldPoint) : worldPoint;
        }

        public Vector3 SubmarineToWorld(Vector3 submarinePoint)
        {
            return proxy != null ? proxy.transform.TransformPoint(submarinePoint) : submarinePoint;
        }

        /// <summary>
        /// Origen de coordenadas de diseño: la raíz del mapa cuando ya está cargada
        /// y, hasta entonces, el punto de arranque del casco (así los confines no
        /// expulsan al submarino en los primeros fotogramas).
        /// </summary>
        private Vector3 MapOrigin
        {
            get
            {
                if (ServiceLocator.TryGet(out MapRootAttachment map) && map != null)
                    return map.transform.position;
                return _startOrigin;
            }
        }

        /// <summary>
        /// Punto del mundo físico → coordenada de mapa. Helper del marco para los
        /// sistemas del submarino (sónar, gancho); no forma parte de ISubmarinePose.
        /// </summary>
        public Vector3 WorldToMap(Vector3 worldPoint)
        {
            return proxy != null ? MapPosition + (worldPoint - proxy.transform.position) : worldPoint;
        }

        /// <summary>Coordenada de mapa → punto del mundo físico. Inversa de WorldToMap.</summary>
        public Vector3 MapToWorld(Vector3 mapPoint)
        {
            return proxy != null ? proxy.transform.position + (mapPoint - MapPosition) : mapPoint;
        }

        private void Awake()
        {
            if (proxy == null) proxy = GetComponent<SubmarineProxy>();
            if (proxy != null)
            {
                _body = proxy.GetComponent<Rigidbody>();
                _startOrigin = proxy.transform.position;
            }

            ServiceLocator.Register<ISubmarinePose>(this);
        }

        private void FixedUpdate()
        {
            if (proxy == null) return;
            debugMapPosition = MapPosition;
        }
    }
}
