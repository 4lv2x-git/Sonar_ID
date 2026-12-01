namespace SonarCrew.Core
{
    /// <summary>
    /// Objeto del mapa que detona al contacto con el casco y aplica su propio
    /// impulso (minas del hito 6a). El <c>DamageSystem</c> suma este impulso al de
    /// la colisión para clasificar el daño: la explosión empuja al proxy en el
    /// mismo paso de física en que se detecta el contacto, así que el impulso
    /// medido en ese contacto no incluye todavía la patada de la detonación.
    /// </summary>
    public interface IExplosive
    {
        /// <summary>Impulso (kg·m/s) que aplica la explosión al casco.</summary>
        float BlastImpulse { get; }
    }
}
