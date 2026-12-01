using UnityEngine;
using SonarCrew.Core;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Inundación del casco (hito 5) en el interior estático: abre una fuga por
    /// cada sala con daño grave, sube o baja el agua según <see cref="WaterConfig"/>
    /// y cierra la fuga al reparar con una chapa. Cuando el nivel llega al máximo
    /// la partida se pierde por inundación.
    /// El modo de agua queda bloqueado al arrancar la partida: cambiarlo en
    /// caliente no tiene efecto (§5 de AGENTS.md).
    /// </summary>
    public class FloodingSystem : MonoBehaviour
    {
        [Header("Configuración (ScriptableObject)")]
        [SerializeField] private WaterConfig waterConfig;
        [SerializeField] private DamageConfig damageConfig;
        [SerializeField] private IntegrityState integrity;

        private FloodingModel _model;
        private bool _bound;
        private bool _defeatRaised;

        public WaterConfig Config => waterConfig;

        /// <summary>El nivel nunca baja (modo "agua nunca baja").</summary>
        public bool WaterNeverFalls => _model != null && _model.NeverFalls;

        /// <summary>El modo ya está bloqueado por haber empezado la partida.</summary>
        public bool ModeLocked => _model != null && _model.ModeLocked;

        public float WaterLevel => _model != null ? _model.Level : 0f;

        public int OpenLeaks => _model != null ? _model.OpenLeaks : 0;

        public bool IsFlooded => _model != null && _model.IsFlooded;

        /// <summary>Chapas metálicas que quedan para cerrar fugas.</summary>
        public int Plates { get; private set; }

        public int PlateCapacity => damageConfig != null ? damageConfig.plateCapacity : 0;

        private void Awake()
        {
            ServiceLocator.Register(this);
            EnsureModel();
        }

        private void Start()
        {
            EnsureModel();
            // A partir de aquí el modo queda bloqueado durante toda la partida.
            _model.Lock();
            BindIntegrity();
        }

        private void OnEnable()
        {
            BindIntegrity();
        }

        private void OnDisable()
        {
            UnbindIntegrity();
        }

        private void Update()
        {
            EnsureModel();
            BindIntegrity();

            _model.Step(Time.deltaTime, waterConfig);

            if (_defeatRaised || !_model.IsFlooded) return;

            _defeatRaised = true;
            IntegrityState target = Integrity;
            if (target != null)
                target.RequestDefeat(DefeatReason.Flooding);
            else
                GameEvents.RaiseDefeat(DefeatReason.Flooding);
        }

        /// <summary>
        /// Ajusta el modo antes de empezar la partida (menú previo o pruebas).
        /// Devuelve false si la partida ya ha empezado, que es el caso normal
        /// durante el juego.
        /// </summary>
        public bool SetModeBeforeStart(bool neverFalls)
        {
            EnsureModel();
            return _model.SetMode(neverFalls);
        }

        public bool HasLeak(HullZone zone) => _model != null && _model.HasLeak(zone);

        /// <summary>
        /// Cierra la fuga de la sala consumiendo una chapa. Restaura la función de
        /// la sala (la repara <see cref="IntegrityState"/>) pero no reduce el agua
        /// ya acumulada: eso solo lo decide el modo configurado.
        /// </summary>
        public bool TryRepair(HullZone zone)
        {
            EnsureModel();
            if (!_model.HasLeak(zone)) return false;
            if (Plates <= 0) return false;

            Plates--;

            IntegrityState target = Integrity;
            bool repaired = target != null && target.Repair(zone);
            if (!repaired && _model.CloseLeak(zone))
                GameEvents.RaiseLeakClosed(zone);

            return true;
        }

        /// <summary>Inyecta la configuración (herramienta de Editor y pruebas).</summary>
        public void Configure(WaterConfig water, DamageConfig damage, IntegrityState state)
        {
            waterConfig = water;
            damageConfig = damage;
            integrity = state;
            _model = null;
            EnsureModel();
            BindIntegrity();
        }

        private void EnsureModel()
        {
            if (_model != null) return;

            bool neverFalls = waterConfig != null && waterConfig.aguaNuncaBaja;
            _model = new FloodingModel(neverFalls);
            Plates = PlateCapacity;
        }

        private IntegrityState Integrity
        {
            get
            {
                if (integrity != null) return integrity;
                if (ServiceLocator.TryGet(out IntegrityState found)) integrity = found;
                return integrity;
            }
        }

        private void BindIntegrity()
        {
            if (_bound) return;

            IntegrityState target = Integrity;
            if (target == null) return;

            target.RoomDamageChanged += OnRoomDamageChanged;
            _bound = true;
        }

        private void UnbindIntegrity()
        {
            if (!_bound) return;

            if (integrity != null)
                integrity.RoomDamageChanged -= OnRoomDamageChanged;
            _bound = false;
        }

        /// <summary>Daño grave abre fuga; reparar la sala la cierra.</summary>
        private void OnRoomDamageChanged(HullZone zone, DamageLevel level)
        {
            if (_model == null) return;

            if (level >= DamageLevel.Grave)
            {
                if (!_model.OpenLeak(zone)) return;
                GameEvents.RaiseLeakOpened(zone);
            }
            else
            {
                if (!_model.CloseLeak(zone)) return;
                GameEvents.RaiseLeakClosed(zone);
            }
        }
    }
}
