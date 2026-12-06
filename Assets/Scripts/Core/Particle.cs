using UnityEngine;

internal sealed class Particle
{
    public Vector3 position;
    public Vector3 velocity;
    public float remainingLife;
    public float absorptionLimit = -1f;
}
