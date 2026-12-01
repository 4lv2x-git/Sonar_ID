using System.Collections.Generic;
using UnityEngine;
using SonarCrew.Core;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Daño del casco por colisión (hito 5). Escucha las colisiones del
    /// <see cref="SubmarineProxy"/>, mide el impulso, resuelve el punto de contacto
    /// a su sala con los volúmenes <see cref="HullZoneMarker"/> del proxy y
    /// clasifica la severidad con <see cref="DamageConfig"/>.
    /// Emite <see cref="GameEvents.HullImpacted"/> y aplica el daño a la sala a
    /// través de <see cref="IntegrityState"/>, que es quien manda en el interior
    /// estático (estaciones, fugas y derrota).
    /// Las minas se suman con su impulso de explosión (<see cref="IExplosive"/>):
    /// el contacto solo mide el roce, la patada llega en el mismo paso de física.
    /// </summary>
    [RequireComponent(typeof(SubmarineProxy))]
    public class DamageSystem : MonoBehaviour
    {
        [Header("Configuración (ScriptableObject)")]
        [SerializeField] private DamageConfig config;

        [Tooltip("Capas que no cuentan como impacto. El interior estático del casco va siempre aquí.")]
        [SerializeField] private LayerMask ignoredLayers;

        [Header("Depuración")]
        [SerializeField] private bool logImpacts;

        private readonly Dictionary<HullZone, float> _nextImpactTime = new Dictionary<HullZone, float>();

        private SubmarineProxy _proxy;
        private HullZoneMarker[] _markers;
        private IntegrityState _integrity;
        private bool _warnedMissingIntegrity;

        public DamageConfig Config => config;

        private void Awake()
        {
            _proxy = GetComponent<SubmarineProxy>();
            _markers = GetComponentsInChildren<HullZoneMarker>(true);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (config == null || collision.collider == null) return;
            if (((1 << collision.collider.gameObject.layer) & ignoredLayers.value) != 0) return;

            Vector3 point = collision.contactCount > 0
                ? collision.GetContact(0).point
                : collision.collider.bounds.ClosestPoint(transform.position);

            float impulse = collision.impulse.magnitude + ExplosionImpulse(collision.collider);
            ResolveImpact(point, impulse);
        }

        /// <summary>
        /// Clasifica y aplica un impacto ya medido. Es también la entrada para
        /// explosiones y para las pruebas: no depende de la colisión física.
        /// Devuelve la severidad aplicada (<see cref="DamageLevel.None"/> si el
        /// golpe fue leve de menos o cae dentro del tiempo de guarda).
        /// </summary>
        public DamageLevel ResolveImpact(Vector3 point, float impulse)
        {
            if (config == null) return DamageLevel.None;

            DamageLevel level = config.Classify(impulse);
            if (level == DamageLevel.None) return DamageLevel.None;

            HullZone zone = ResolveZone(point);

            if (_nextImpactTime.TryGetValue(zone, out float allowedFrom) && Time.time < allowedFrom)
                return DamageLevel.None;
            _nextImpactTime[zone] = Time.time + config.impactCooldown;

            GameEvents.RaiseHullImpacted(impulse, point, zone, level);
            GameEvents.RaiseAlarm();

            IntegrityState integrity = Integrity;
            if (integrity != null)
            {
                integrity.ApplyDamage(zone, level);
            }
            else if (!_warnedMissingIntegrity)
            {
                _warnedMissingIntegrity = true;
                Debug.LogWarning("DamageSystem: no hay IntegrityState; el impacto " +
                                 level + " de " + zone + " no se aplica.");
            }

            if (logImpacts)
                Debug.Log("[Daño] " + zone + " · " + level + " · impulso " + impulse.ToString("0.0") +
                          " kg·m/s en " + point);

            return level;
        }

        /// <summary>Sala cuyo volumen contiene el punto; si cae fuera, la del marcador más cercano.</summary>
        public HullZone ResolveZone(Vector3 worldPoint)
        {
            if (_proxy != null && _proxy.TryResolveZone(worldPoint, out HullZone zone))
                return zone;

            if (_markers == null || _markers.Length == 0)
                _markers = GetComponentsInChildren<HullZoneMarker>(true);

            HullZone nearest = HullZone.Mandos;
            float best = float.MaxValue;
            foreach (HullZoneMarker marker in _markers)
            {
                if (marker == null) continue;
                float distance = (marker.transform.position - worldPoint).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = marker.Zone;
            }
            return nearest;
        }

        private static float ExplosionImpulse(Collider collider)
        {
            IExplosive explosive = collider.GetComponentInParent<IExplosive>();
            return explosive != null ? explosive.BlastImpulse : 0f;
        }

        private IntegrityState Integrity
        {
            get
            {
                if (_integrity != null) return _integrity;
                if (ServiceLocator.TryGet(out IntegrityState found)) _integrity = found;
                return _integrity;
            }
        }

        /// <summary>Inyecta la configuración (herramienta de Editor y pruebas).</summary>
        public void Configure(DamageConfig damageConfig, LayerMask ignored)
        {
            config = damageConfig;
            ignoredLayers = ignored;
        }
    }
}
