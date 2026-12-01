using UnityEngine;
using SonarCrew.Core;
using SonarCrew.Multiplayer;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Fuga de una sala (hito 5). Es el punto que el tripulante busca dentro del
    /// interior estático para cerrar el daño con una chapa: la marca solo se ve
    /// con la sala dañada y el aviso depende de las chapas que queden.
    /// La reparación no es instantánea: hay que mantener el botón de interactuar
    /// <see cref="RepairSeconds"/> segundos, y si se suelta se pierde el avance.
    /// El daño llega desde el casco (<see cref="DamageSystem"/>), pero se repara
    /// aquí, en la sala, que es lo que ve la tripulación.
    /// </summary>
    public class RepairPoint : MonoBehaviour
    {
        [SerializeField] private HullRoom room;

        [Tooltip("Chorro de agua de la fuga. Se enciende solo mientras la sala está dañada.")]
        [SerializeField] private LeakJet leak;

        [Tooltip("Segundos que hay que mantener el botón de reparar para cerrar la fuga.")]
        [SerializeField] private float repairSeconds = 5f;

        private FloodingSystem _flooding;
        private float _progress;

        public HullZone Zone => room != null ? room.Zone : HullZone.Mandos;

        /// <summary>La sala tiene daño grave o extremo sin reparar.</summary>
        public bool NeedsRepair => room != null && room.HasSevereDamage;

        public float RepairSeconds => Mathf.Max(0.01f, repairSeconds);

        /// <summary>Avance de la reparación en curso, de 0 a 1.</summary>
        public float Progress01 => Mathf.Clamp01(_progress / RepairSeconds);

        public bool Repairing => _progress > 0f;

        /// <summary>Texto de aviso que el HUD muestra al tripulante cercano.</summary>
        public string Prompt
        {
            get
            {
                if (room == null) return "Fuga";
                if (!NeedsRepair) return room.DisplayName + " · sin fugas";

                FloodingSystem flooding = Flooding;
                if (flooding == null) return room.DisplayName + " · fuga sin reparar";
                if (flooding.Plates <= 0) return room.DisplayName + " · SIN CHAPAS";

                return room.DisplayName + " · mantén [Y] " + RepairSeconds.ToString("0") +
                       " s para cerrar la fuga (" + flooding.Plates + " chapas)";
            }
        }

        private FloodingSystem Flooding
        {
            get
            {
                if (_flooding == null && ServiceLocator.TryGet(out FloodingSystem found))
                    _flooding = found;
                return _flooding;
            }
        }

        private void Update()
        {
            if (leak != null && leak.IsLeaking != NeedsRepair)
                leak.SetLeaking(NeedsRepair);

            // Si la sala deja de necesitar reparación (reparada entre dos jugadores o
            // daño extremo), el avance se descarta.
            if (!NeedsRepair) _progress = 0f;
        }

        /// <summary>
        /// Avanza la reparación mientras el tripulante mantiene el botón. Devuelve
        /// true solo en el instante en que se completa y se cierra la fuga.
        /// </summary>
        public bool Hold(CrewController crew, float deltaSeconds)
        {
            if (crew == null || !NeedsRepair || deltaSeconds <= 0f)
            {
                Cancel();
                return false;
            }

            FloodingSystem flooding = Flooding;
            if (flooding == null || flooding.Plates <= 0)
            {
                Cancel();
                return false;
            }

            _progress += deltaSeconds;
            if (_progress < RepairSeconds) return false;

            _progress = 0f;
            return TryRepair(crew);
        }

        /// <summary>Suelta la reparación en curso: el avance se pierde.</summary>
        public void Cancel() => _progress = 0f;

        /// <summary>Cierra la fuga al instante consumiendo una chapa (usado por la prueba del hito).</summary>
        public bool TryRepair(CrewController crew)
        {
            if (crew == null || !NeedsRepair) return false;

            FloodingSystem flooding = Flooding;
            if (flooding == null) return false;

            _progress = 0f;
            bool repaired = flooding.TryRepair(Zone);

            // El chorro se corta en el mismo instante en que se cierra la fuga: no
            // se espera al siguiente Update, que dejaría un frame de agua de más.
            if (repaired && leak != null)
                leak.SetLeaking(false);

            return repaired;
        }

        /// <summary>Inyecta la sala, el chorro y el tiempo de reparación desde la herramienta de Editor.</summary>
        public void Configure(HullRoom hullRoom, LeakJet leakJet, float seconds)
        {
            room = hullRoom;
            leak = leakJet;
            repairSeconds = Mathf.Max(0.01f, seconds);
        }
    }
}
