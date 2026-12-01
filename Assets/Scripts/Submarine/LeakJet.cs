using UnityEngine;

namespace SonarCrew.Submarine
{
    /// <summary>
    /// Chorro de agua de una fuga (hito 5). Sale por el boquete del casco, entra
    /// en la sala y cae al suelo: es la marca que busca la tripulación para poner
    /// la chapa, en lugar del bloque naranja del andamiaje. El sistema de
    /// partículas se monta en código para que la escena no dependa de un asset
    /// sintonizado a mano; el material del agua lo pone la herramienta de Editor.
    /// Solo emite mientras la sala tiene daño grave: al reparar se corta y se
    /// limpian las gotas que ya estaban en el aire.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public class LeakJet : MonoBehaviour
    {
        [Tooltip("Sistema de partículas del chorro. Si se deja vacío se usa el del propio objeto.")]
        [SerializeField] private ParticleSystem jet;

        [Tooltip("Velocidad de salida del agua, en m/s.")]
        [SerializeField] private float spraySpeed = 2.8f;

        [Tooltip("Diámetro del chorro en la boca del boquete, en metros.")]
        [SerializeField] private float nozzleSize = 0.07f;

        [Tooltip("Alcance aproximado del chorro, en metros.")]
        [SerializeField] private float reach = 2.2f;

        [Tooltip("Gotas por segundo con la fuga abierta.")]
        [SerializeField] private int dropsPerSecond = 55;

        private Renderer _renderer;
        private bool _leaking;

        public bool IsLeaking => _leaking;

        private void Awake()
        {
            if (jet == null) jet = GetComponent<ParticleSystem>();
            if (jet == null) return;

            _renderer = jet.GetComponent<Renderer>();
            Configure();
            SetLeaking(_leaking);
        }

        /// <summary>Enciende o corta el chorro. Sin emisión el objeto queda invisible.</summary>
        public void SetLeaking(bool leaking)
        {
            _leaking = leaking;
            if (jet == null) return;

            if (leaking)
            {
                jet.Clear();
                jet.Play();
            }
            else
            {
                jet.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            if (_renderer != null)
                _renderer.enabled = leaking;
        }

        /// <summary>Inyecta la boca, el material y el tamaño del chorro desde la herramienta de Editor.</summary>
        public void Configure(Material waterMaterial, float size, float range)
        {
            if (jet == null) jet = GetComponent<ParticleSystem>();
            nozzleSize = Mathf.Max(0.02f, size);
            reach = Mathf.Max(0.4f, range);

            if (jet != null && waterMaterial != null)
            {
                Renderer target = jet.GetComponent<Renderer>();
                if (target != null)
                    target.sharedMaterial = waterMaterial;
            }

            Configure();
        }

        /// <summary>
        /// Ajusta los módulos del sistema de partículas al alcance y la velocidad
        /// pedidos: el chorro cae justo dentro de la sala, sin atravesar el suelo
        /// ni salir por la pared.
        /// </summary>
        private void Configure()
        {
            if (jet == null) return;

            float lifetime = Mathf.Max(0.15f, reach / Mathf.Max(0.1f, spraySpeed));

            ParticleSystem.MainModule main = jet.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = lifetime;
            main.startSpeed = spraySpeed;
            main.startSize = nozzleSize;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.72f, 0.88f, 1f, 0.85f);
            main.gravityModifier = 0.8f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Clamp(dropsPerSecond * Mathf.CeilToInt(lifetime) + 16, 32, 600);

            ParticleSystem.EmissionModule emission = jet.emission;
            emission.rateOverTime = dropsPerSecond;

            ParticleSystem.ShapeModule shape = jet.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 5f;
            shape.radius = nozzleSize * 0.5f;

            ParticleSystem.SizeOverLifetimeModule size = jet.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.6f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0.8f)));

            ParticleSystem.ColorOverLifetimeModule fade = jet.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystemRenderer jetRenderer = jet.GetComponent<ParticleSystemRenderer>();
            if (jetRenderer != null)
            {
                jetRenderer.renderMode = ParticleSystemRenderMode.Billboard;
                jetRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                jetRenderer.receiveShadows = false;
            }
        }
    }
}
