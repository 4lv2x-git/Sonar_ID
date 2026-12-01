using UnityEngine;

namespace SonarCrew.Multiplayer
{
    /// <summary>
    /// Cuerpo visible del tripulante: modelo humanoide con locomoción animada.
    /// Cuelga del walker del <see cref="PlayerSlot"/> (junto al CharacterController)
    /// y lee su velocidad para alimentar el Animator con SpeedX/SpeedY en el espacio
    /// local del cuerpo. Así la malla camina, corre y salta sin que
    /// <see cref="CrewController"/> sepa nada del cuerpo: ni referencias ni eventos.
    ///
    /// Se lee en LateUpdate para ver siempre el <c>CharacterController.Move</c> del
    /// frame: en Update el orden contra CrewController es indefinido y podría
    /// leerse la velocidad del frame anterior.
    ///
    /// Cada slot lleva su cuerpo en una capa CrewN propia y su cámara excluye esa
    /// capa: el jugador no ve su propio cuerpo (primera persona), el resto de la
    /// tripulación sí.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class CrewBodyDriver : MonoBehaviour
    {
        private const string SpeedXId = "SpeedX";
        private const string SpeedYId = "SpeedY";
        private const string GroundedId = "Grounded";
        private const string JumpId = "Jump";

        [Tooltip("Suavizado de los parámetros de velocidad (segundos).")]
        [SerializeField, Range(0f, 0.5f)] private float speedDamping = 0.12f;

        [Tooltip("Velocidad vertical mínima al despegar para disparar la animación de salto.")]
        [SerializeField] private float jumpDetectSpeed = 0.25f;

        private Animator _animator;
        private CharacterController _walker;
        private bool _wasGrounded = true;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
        }

        private void OnEnable()
        {
            // El walker es el PlayerSlot (padre); en el prefab suelto no existe aún.
            _walker = GetComponentInParent<CharacterController>();
            _wasGrounded = true;
        }

        private void LateUpdate()
        {
            if (_walker == null)
            {
                _walker = GetComponentInParent<CharacterController>();
                if (_walker == null) return; // sin walker no hay locomoción: reposo
            }

            Vector3 velocity = _walker.velocity;
            bool grounded = _walker.isGrounded;

            // Despegue: solo al saltar, no al caer de un borde (velocidad negativa).
            if (!grounded && _wasGrounded && velocity.y > jumpDetectSpeed)
                _animator.SetTrigger(JumpId);

            velocity.y = 0f;
            Vector3 local = transform.InverseTransformDirection(velocity);
            _animator.SetFloat(SpeedXId, local.x, speedDamping, Time.deltaTime);
            _animator.SetFloat(SpeedYId, local.z, speedDamping, Time.deltaTime);
            _animator.SetBool(GroundedId, grounded);

            _wasGrounded = grounded;
        }
    }
}
