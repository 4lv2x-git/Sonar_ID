using UnityEngine;
using SonarCrew.Core;
using SonarCrew.Multiplayer;
using SonarCrew.Submarine;

namespace SonarCrew.Stations
{
    /// <summary>
    /// Timón de la sala de mandos: giro (yaw) con el stick derecho.
    /// El izquierdo queda para caminar, así el tripulante puede alejarse y soltar.
    /// Con daño grave la sala se queda sin timón: no responde y el submarino
    /// queda quieto (lo aplica el estado de mandos, que anula avance y giro).
    /// </summary>
    public class WheelStation : StationBase
    {
        [Header("Timón")]
        [SerializeField] private Transform wheelVisual;
        [Tooltip("Aguja del indicador de caña de la consola (opcional).")]
        [SerializeField] private Transform needleVisual;
        [SerializeField] private float wheelDegrees = 220f;
        [Tooltip("Barrido de la aguja de caña con el timón a tope.")]
        [SerializeField] private float needleDegrees = 60f;

        private ISubmarineControls _controls;
        private BowViewRig _bowView;
        private float _steer;
        private bool _locked;

        protected override string DefaultStationName => "Timón";

        private ISubmarineControls Controls
        {
            get
            {
                if (_controls == null && ServiceLocator.TryGet(out ISubmarineControls found))
                    _controls = found;
                return _controls;
            }
        }

        /// <summary>Vista de proa del casco: se cede a quien lleva el timón.</summary>
        private BowViewRig BowView
        {
            get
            {
                if (_bowView == null && ServiceLocator.TryGet(out BowViewRig found))
                    _bowView = found;
                return _bowView;
            }
        }

        public bool IsLocked => _locked;
        public float Steer => _steer;

        public override string StatusText => _locked
            ? "Timón bloqueado (daño grave)"
            : "Timón " + _steer.ToString("+0.00;-0.00;0.00");

        public override string OperateHint => _locked
            ? "Timón sin respuesta (daño grave)"
            : "Stick derecho ◄ ► gira · [Y] soltar o aléjate";

        protected override void OnOccupied(CrewController crew)
        {
            ApplySteer(0f);

            BowViewRig view = BowView;
            if (view != null)
                view.CedeTo(crew);
        }

        protected override void OnReleased(CrewController crew)
        {
            ApplySteer(0f);

            BowViewRig view = BowView;
            if (view != null)
                view.Release();
        }

        protected override void OnOperate(InputRouter router, int slotIndex)
        {
            ApplySteer(_locked ? 0f : router.GetLook(slotIndex).x);
        }

        protected override void OnRoomDamage(DamageLevel level)
        {
            bool locked = level >= DamageLevel.Grave;
            if (locked == _locked) return;

            _locked = locked;
            ISubmarineControls controls = Controls;
            if (controls != null)
                controls.SetWheelLocked(locked);
            if (locked)
                ApplySteer(0f);
        }

        private void ApplySteer(float steer)
        {
            _steer = steer;
            ISubmarineControls controls = Controls;
            if (controls != null)
                controls.SetSteer(steer);
            if (wheelVisual != null)
                wheelVisual.localRotation = Quaternion.Euler(0f, 0f, -steer * wheelDegrees);
            if (needleVisual != null)
                needleVisual.localRotation = Quaternion.Euler(0f, 0f, -steer * needleDegrees);
        }
    }
}
