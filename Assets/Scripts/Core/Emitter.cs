using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class Emitter : PhysicalObject
{
    [SerializeField, Min(0f)] private float initialSpeed = 4f;
    [Tooltip("В динамическом режиме стержня задаёт максимальную частоту выпуска.")]
    [SerializeField, Min(0f)] private float particlesPerSecond = 5f;
    [SerializeField, Min(0.01f)] private float minLifetime = 2f;
    [SerializeField, Min(0.01f)] private float maxLifetime = 3f;
    [Tooltip("Максимальное отклонение от синей оси источника в градусах")]
    [SerializeField, Range(0f, 90f)] private float coneHalfAngle = 20f;
    [SerializeField] private EmissionMode emissionMode = EmissionMode.Beam;
    [SerializeField] private LayerMask mirrorLayers;
    private readonly List<(Dosimeter sensor, Vector3 center, float radiusSquared)> dosimeters = new();
    private readonly List<MagneticField> magneticFields = new List<MagneticField>();
    private readonly List<(BoxZone zone, BoxZone.Geometry geometry)> zones = new();
    private readonly List<GraphiteRod> rods = new List<GraphiteRod>();

    private GraphiteRod owner;
    private bool started;

    public int ActiveParticleCount => particles.Count;
    public float InitialSpeed => initialSpeed;
    public float ParticlesPerSecond => particlesPerSecond;
    public float ConeHalfAngle => coneHalfAngle;
    public float MinLifetime => minLifetime;
    public float MaxLifetime => maxLifetime;
    public EmissionMode Mode => owner ? EmissionMode.Sphere : emissionMode;

    public Vector3 GetParticlePosition(int index) => particles[index].position;
    public Vector3 GetParticleVelocity(int index) => particles[index].velocity;

    public void SetInitialSpeed(float value) => initialSpeed = Mathf.Max(0f, value);
    public void SetParticlesPerSecond(float value) => particlesPerSecond = Mathf.Max(0f, value);
    public void SetConeHalfAngle(float value) => coneHalfAngle = Mathf.Clamp(value, 0f, 90f);

    public void SetLifetime(float min, float max)
    {
        minLifetime = Mathf.Max(0.01f, min);
        maxLifetime = Mathf.Max(minLifetime, max);
    }

    private void Reset()
    {
        mirrorLayers = LayerMask.GetMask("Mirror");
    }

    private void CollectObjects()
    {
        dosimeters.Clear();
        magneticFields.Clear();
        zones.Clear();
        rods.Clear();

        var scene = gameObject.scene;
        foreach (PhysicalObject item in PhysicalObject.Active)
        {
            if (!item || item.gameObject.scene != scene)
                continue;

            if (item is Dosimeter sensor)
                dosimeters.Add((sensor, sensor.transform.position, sensor.Radius * sensor.Radius));
            else if (item is MagneticField magnet)
                magneticFields.Add(magnet);
            else if (item is GraphiteRod rod)
            {
                if (rod == owner)
                    continue;

                if (rod.Blocks)
                    AddZone(rod);
                else
                    rods.Add(rod);
            }
            else if (item is BoxZone zone)
                AddZone(zone);
        }
    }

    private void AddZone(BoxZone zone)
    {
        if (zone.TryGetGeometry(out var geometry))
            zones.Add((zone, geometry));
    }

    private struct ZoneBoundary : System.IComparable<ZoneBoundary>
    {
        public float distance;
        public float absorption;
        public float drag;

        public int CompareTo(ZoneBoundary other)
        {
            return distance.CompareTo(other.distance);
        }
    }

    private readonly List<ZoneBoundary> boundaries = new List<ZoneBoundary>();

    public enum EmissionMode
    {
        Beam,
        Cone,
        Sphere
    }

    public void SetEmissionMode(EmissionMode mode)
    {
        emissionMode = mode;
    }

    private Vector3 GetEmissionDirection()
    {
        switch (Mode)
        {
            case EmissionMode.Sphere:
                return Random.onUnitSphere;

            case EmissionMode.Cone:
                return GetConeDirection();

            default: // Beam
                return transform.forward;
        }
    }

    private Vector3 GetConeDirection()
    {

        float minZ = Mathf.Cos(coneHalfAngle * Mathf.Deg2Rad);
        float z = Random.Range(minZ, 1f);
        float azimuth = Random.Range(0f, 2f * Mathf.PI);
        float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));

        Vector3 localDirection = new Vector3(
            radius * Mathf.Cos(azimuth),
            radius * Mathf.Sin(azimuth),
            z
        );

        return transform.TransformDirection(localDirection);
    }

    private readonly List<Particle> particles = new List<Particle>();
    private float emissionProgress;
    private double dynamicProgress;

    internal void BindRod(GraphiteRod rod)
    {
        owner = rod;
        ResetState();
    }

    private void Start()
    {
        if (!owner && !started)
            BeginEmission();
    }

    private void BeginEmission()
    {
        started = true;
        EmitOne();
    }

    public override void ResetState()
    {
        particles.Clear();
        ResetEmissionClock();
    }

    internal void ResetEmissionClock()
    {
        dynamicProgress = 0.0;
        emissionProgress = 0f;
        started = false;
    }

    private void EmitOne()
    {
        Particle particle = new Particle
        {
            position = transform.position,
            velocity = GetEmissionDirection() * initialSpeed,
            remainingLife = Random.Range(minLifetime, Mathf.Max(minLifetime, maxLifetime))
        };

        particles.Add(particle);
    }

    private bool MoveThroughZone(
        Particle particle,
        Vector3 direction,
        float length,
        float absorption,
        float drag,
        ref float timeLeft,
        out bool reachedEnd)
    {
        float speed = particle.velocity.magnitude;

        reachedEnd = false;

        if (speed <= 0f)
            return true;

        float distance = speed * timeLeft;

        if (drag > 0.00001f)
        {
            distance = (float)(
                speed * (1.0 - System.Math.Exp(-drag * timeLeft))
                / drag
            );
        }

        reachedEnd = distance >= length;

        distance = Mathf.Min(distance, length);

        bool absorbed = false;

        if (absorption > 0f)
        {
            if (particle.absorptionLimit < 0f)
            {
                float random = Mathf.Max(Random.value, 0.0000001f);

                particle.absorptionLimit = -Mathf.Log(random);
            }

            float absorbedAmount = absorption * distance;

            if (absorbedAmount >= particle.absorptionLimit)
            {
                distance = particle.absorptionLimit / absorption;

                absorbed = true;
            }
            else
            {
                particle.absorptionLimit -= absorbedAmount;
            }
        }
        else
        {
            particle.absorptionLimit = -1f;
        }

        Vector3 start = particle.position;

        particle.position += direction * distance;

        CheckPassages(start, particle.position);

        if (absorbed)
            return false;

        float travelTime = timeLeft;

        if (reachedEnd)
        {
            if (drag > 0.00001f)
            {
                double speedRatio = 1.0 - (double)drag * distance / speed;

                speedRatio = System.Math.Max(speedRatio, 1e-12);

                travelTime = (float)(-System.Math.Log(speedRatio) / drag);
            }
            else
            {
                travelTime = distance / speed;
            }

            travelTime = Mathf.Min(travelTime, timeLeft);
        }

        if (drag > 0.00001f)
        {
            particle.velocity *= Mathf.Exp(-drag * travelTime);
        }

        timeLeft = Mathf.Max(0f, timeLeft - travelTime);

        return true;
    }

    private void FixedUpdate()
    {
        if (owner)
            owner.SyncMode();

        bool canEmit = !owner || (owner.isActiveAndEnabled && owner.IsActivated);
        bool dynamicRod = owner && owner.DynamicEmission;

        if (canEmit && !dynamicRod && !started)
            BeginEmission();

        float dt = Time.fixedDeltaTime;
        if (particles.Count > 0)
        {
            CollectObjects();
            MoveExistingParticles(dt);
        }

        if (!canEmit)
            return;

        if (dynamicRod)
        {
            EmitFromEnergy(dt);
            return;
        }

        emissionProgress += particlesPerSecond * dt;
        while (emissionProgress >= 1f)
        {
            EmitOne();
            emissionProgress -= 1f;
        }
    }

    private void EmitFromEnergy(double timeLeft)
    {

        while (timeLeft > 0 && owner.DynamicEmission && owner.StoredEnergy > 0)
        {
            double rate = owner.CurrentEmissionRate;
            if (rate <= 0)
                return;

            double timeToNext = (1.0 - dynamicProgress) / rate;
            if (timeToNext > timeLeft)
            {
                dynamicProgress += timeLeft * rate;
                return;
            }

            timeLeft -= timeToNext;
            dynamicProgress = 0.0;
            EmitOne();
            owner.OnSecondaryEmitted();
        }
    }

    private void MoveExistingParticles(float dt)
    {
        for (int i = particles.Count - 1; i >= 0; i--)
        {
            Particle particle = particles[i];
            particle.remainingLife -= dt;

            if (particle.remainingLife <= 0f)
            {
                particles.RemoveAt(i);
                continue;
            }

            ApplyMagneticField(particle, dt);

            if (!MoveParticle(particle, dt))
            {
                particles.RemoveAt(i);
            }
        }
    }

    private float FindBoundaries(
        Vector3 position,
        Vector3 direction,
        float distance,
        out BoxZone blocker)
    {
        boundaries.Clear();

        blocker = null;

        foreach (var (zone, geometry) in zones)
        {
            if (!geometry.Intersect(position, direction, distance, out float entry, out float exit) ||
                !zone || !zone.isActiveAndEnabled)
            {
                continue;
            }

            if (zone.Blocks)
            {
                distance = entry;
                blocker = zone;
                continue;
            }

            ZoneBoundary entrance = new ZoneBoundary
            {
                distance = entry,
                absorption = zone.Absorption,
                drag = zone.Drag
            };

            ZoneBoundary departure = new ZoneBoundary
            {
                distance = exit,
                absorption = -zone.Absorption,
                drag = -zone.Drag
            };

            boundaries.Add(entrance);
            boundaries.Add(departure);
        }

        boundaries.Add(new ZoneBoundary
        {
            distance = distance
        });

        boundaries.Sort();

        return distance;
    }

    private bool MoveParticle(Particle particle, float dt)
    {
        float timeLeft = dt;

        for (int bounce = 0; bounce < 8 && timeLeft > 0f; bounce++)
        {
            float speed = particle.velocity.magnitude;

            if (speed <= 0f)
                return true;

            Vector3 start = particle.position;
            Vector3 direction = particle.velocity / speed;

            float distance = speed * timeLeft;

            bool hitMirror = Physics.Raycast(
                start,
                direction,
                out RaycastHit hit,
                distance,
                mirrorLayers,
                QueryTriggerInteraction.Ignore
            );

            if (hitMirror)
            {
                distance = hit.distance;
            }

            distance = FindBoundaries(
                start,
                direction,
                distance,
                out BoxZone blocker
            );

            float previousDistance = 0f;

            float absorption = 0f;
            float drag = 0f;

            foreach (ZoneBoundary boundary in boundaries)
            {
                float length = boundary.distance - previousDistance;

                if (length > 0f)
                {
                    bool alive = MoveThroughZone(
                        particle,
                        direction,
                        length,
                        absorption,
                        drag,
                        ref timeLeft,
                        out bool reachedEnd
                    );

                    if (!alive)
                        return false;

                    if (!reachedEnd)
                        return true;
                }

                previousDistance = boundary.distance;

                if (previousDistance >= distance)
                    break;

                absorption += boundary.absorption;
                drag += boundary.drag;
            }


            if (blocker != null)
            {
                if (blocker is GraphiteRod rod)
                    rod.RegisterHit();

                return false;
            }

            if (!hitMirror)
                return true;

            particle.velocity = Mirror.ReflectHit(particle.velocity, hit);

            particle.position = hit.point + hit.normal * 0.00001f;
        }

        return true;
    }

    private void CheckPassages(Vector3 start, Vector3 end)
    {
        foreach (var (sensor, center, radiusSquared) in dosimeters)
        {
            if (SphereZone.Enters(start, end, center, radiusSquared) && sensor)
                sensor.RegisterDose();
        }

        foreach (GraphiteRod rod in rods)
        {
            if (rod && rod.isActiveAndEnabled)
                rod.CheckPassage(start, end);
        }
    }

    private void ApplyMagneticField(Particle particle, float dt)
    {
        Vector3 totalField = Vector3.zero;

        foreach (MagneticField field in magneticFields)
        {
            if (field != null && field.isActiveAndEnabled)
                totalField += field.GetFieldAt(particle.position);
        }

        float fieldMagnitude = totalField.magnitude;
        if (fieldMagnitude == 0f)
            return;

        float angleDegrees = -fieldMagnitude * dt * Mathf.Rad2Deg;
        Vector3 fieldAxis = totalField / fieldMagnitude;

        particle.velocity =
            Quaternion.AngleAxis(angleDegrees, fieldAxis) * particle.velocity;
    }

    private void OnDrawGizmos()
    {

        Gizmos.color = Color.blue;
        Gizmos.DrawLine(transform.position, transform.position + transform.forward);

        Gizmos.color = Color.yellow;
        foreach (Particle particle in particles)
        {
            Gizmos.DrawSphere(particle.position, 0.08f);
        }
    }
}
