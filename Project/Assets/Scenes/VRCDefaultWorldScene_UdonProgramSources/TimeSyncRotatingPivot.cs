
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

public class TimeSyncRotatingPivot : UdonSharpBehaviour
{
    [Header("Refs")]
    [Tooltip("Transform to rotate. If null, uses this transform.")]
    public Transform m_Target;

    [Tooltip("Optional. If set (or found on the target), rotation will be applied via Rigidbody.MoveRotation in FixedUpdate for physics safety.")]
    public Rigidbody m_Rigidbody;

    [Header("FastRoom blades")]
    [Tooltip("Convex pieces of the blade head on this pivot. Leave empty for an ordinary rotating prop.")]
    public MeshCollider[] m_CuttingEdges;

    [Tooltip("Vertical distance from the pivot to the driving surface in metres.")]
    public float m_RoadBelowPivot = 85.47f;

    private Collider[] _roadContacts;
    private PyramidBuggy[] _recentVictims;
    private float[] _lastHitTimes;
    private int _nextVictim;
    private bool _bladePoseReady;
    private bool _drivable, _surfaceAligned;
    private Vector3 _surfaceAngles;

    private bool HasBlades()
    {
        return m_CuttingEdges != null && m_CuttingEdges.Length > 0;
    }

    [Header("Tick")]
    [Tooltip("Ticks per second (e.g. 30 for time-locked 30fps motion).")]
    [Min(1f)]
    public float m_TicksPerSecond = 30f;

    [Tooltip("Optional global offset. Use this to align multiple pivots.")]
    public float m_TimeOffsetSeconds = 0f;

    [Header("Rotation")]
    [Tooltip("Local Euler degrees to apply per tick. Example: (1,0,0) rotates 1 degree around X per tick.")]
    public Vector3 m_RotationPerTickEuler = new Vector3(0f, 1f, 0f);

    [System.NonSerialized]
    private bool _startRotationInitialized;

    [System.NonSerialized]
    private Quaternion _startLocalRotation;

    [System.NonSerialized]
    private Quaternion _cachedDesiredLocalRotation;

    [System.NonSerialized]
    private bool _hasCachedDesiredRotation;

    [System.NonSerialized]
    private float _nextComputeTime;

    private void _EnsureStartRotationCached()
    {
        if (_startRotationInitialized) return;
        Transform t = (this.m_Target != null) ? this.m_Target : this.transform;
        this._startLocalRotation = t.localRotation;
        _startRotationInitialized = true;
    }

    private void ResolveRigidbody()
    {
        if (m_Rigidbody == null)
        {
            Transform t = m_Target != null ? m_Target : transform;
            m_Rigidbody = t.GetComponent<Rigidbody>();
        }
        _drivable = m_Rigidbody != null && !HasBlades();
    }

    private static bool IsFinite(float v)
    {
        return !(float.IsNaN(v) || float.IsInfinity(v));
    }

    private static bool IsFinite(double v)
    {
        return !(double.IsNaN(v) || double.IsInfinity(v));
    }

    private static float WrapDegrees(double degrees)
    {
        // Keep angles bounded to avoid float precision loss note: fmod via floor.
        if (degrees >= -180.0 && degrees < 180.0) return (float)degrees;
        if (!IsFinite(degrees)) return 0f;
        double turns = System.Math.Floor(degrees / 360.0);
        double wrapped = degrees - (turns * 360.0);
        // Map into [-180, 180) for nicer interpolation/inspector sanity (not required).
        if (wrapped >= 180.0) wrapped -= 360.0;
        return (float)wrapped;
    }

    private void OnEnable()
    {
        // Do NOT re-cache baseline here. This object may be enabled at different times per client
        // (e.g., distance-based culling), and re-caching would bake in a client-specific offset.
        _EnsureStartRotationCached();
        ResolveRigidbody();

        _surfaceAligned = false;
        _bladePoseReady = false;
        _hasCachedDesiredRotation = false;
        _nextComputeTime = 0f;
    }

    private void Start()
    {
        if (_startRotationInitialized) return;
        _EnsureStartRotationCached();
        ResolveRigidbody();
    }

    private float TickRate()
    {
        return IsFinite(m_TicksPerSecond) ? Mathf.Max(1f, m_TicksPerSecond) : 30f;
    }

    private Vector3 DegreesPerTick()
    {
        Vector3 step = m_RotationPerTickEuler;
        if (!IsFinite(step.x)) step.x = 0f;
        if (!IsFinite(step.y)) step.y = 0f;
        if (!IsFinite(step.z)) step.z = 0f;
        return step;
    }

    private Vector3 ServerAngles(double seconds, float rate, Vector3 step)
    {
        double ticks = (seconds + (IsFinite(m_TimeOffsetSeconds) ? m_TimeOffsetSeconds : 0f)) * rate;
        return new Vector3(WrapDegrees(ticks * step.x), WrapDegrees(ticks * step.y),
                           WrapDegrees(ticks * step.z));
    }

    private void Update()
    {
        if (_drivable || Time.time < _nextComputeTime) return;
        float rate = TickRate();
        _nextComputeTime = Time.time + 1f / rate;
        double seconds = Networking.GetServerTimeInSeconds();
        if (!IsFinite(seconds)) return;

        Transform t = m_Target != null ? m_Target : transform;
        _cachedDesiredLocalRotation = _startLocalRotation * Quaternion.Euler(ServerAngles(seconds, rate, DegreesPerTick()));
        _hasCachedDesiredRotation = true;

        // If no rigidbody, apply directly here (no need to do anything in FixedUpdate).
        if (m_Rigidbody == null)
        {
            t.localRotation = this._cachedDesiredLocalRotation;
        }
    }

    // A server timestamp can repeat across catch-up physics ticks, or jump after a frame hitch.
    // March by the authored degrees per physics step. Correct the shortest phase error over
    // about one second, limited to 15% of the nominal angular speed.
    private float StepSurfaceAngle(float angle, float target, float step, float dt)
    {
        if (step == 0f) return target;
        float predicted = angle + step;
        float limit = .15f * Mathf.Abs(step);
        float correction = Mathf.Clamp(Mathf.DeltaAngle(predicted, target) * dt, -limit, limit);
        return Mathf.DeltaAngle(0f, predicted + correction);
    }

    private void MoveDrivingSurface()
    {
        double seconds = Networking.GetServerTimeInSeconds();
        if (!IsFinite(seconds)) return;
        float rate = TickRate();
        Vector3 perTick = DegreesPerTick();
        Vector3 target = ServerAngles(seconds, rate, perTick);
        if (_surfaceAligned)
        {
            float dt = Time.fixedDeltaTime;
            Vector3 step = perTick * (rate * dt);
            _surfaceAngles.x = StepSurfaceAngle(_surfaceAngles.x, target.x, step.x, dt);
            _surfaceAngles.y = StepSurfaceAngle(_surfaceAngles.y, target.y, step.y, dt);
            _surfaceAngles.z = StepSurfaceAngle(_surfaceAngles.z, target.z, step.z, dt);
        }
        else _surfaceAngles = target;

        Transform targetTransform = m_Target != null ? m_Target : transform;
        Transform parent = targetTransform.parent;
        Quaternion pose = _startLocalRotation * Quaternion.Euler(_surfaceAngles);
        if (parent != null) pose = parent.rotation * pose;
        // A hidden drum may wake halfway round its revolution. Place it once without sweeping
        // through that arc. Subsequent MoveRotation targets give PhysX a real surface velocity.
        if (_surfaceAligned) m_Rigidbody.MoveRotation(pose);
        else { m_Rigidbody.rotation = pose; _surfaceAligned = true; }
    }

    private void FixedUpdate()
    {
        if (_drivable) { MoveDrivingSurface(); return; }
        // Physics-safe application when using a Rigidbody.
        if (!_hasCachedDesiredRotation) return;

        Rigidbody rb = m_Rigidbody;
        if (rb == null) return;

        Transform t = (this.m_Target != null) ? this.m_Target : this.transform;
        if (t == null) return;

        Transform parent = t.parent;
        Quaternion desiredWorldRotation = (parent != null)
            ? parent.rotation * this._cachedDesiredLocalRotation
            : this._cachedDesiredLocalRotation;

        if (HasBlades())
        {
            if (_roadContacts == null)
            {
                _roadContacts = new Collider[64];
                _recentVictims = new PyramidBuggy[8];
                _lastHitTimes = new float[8];
            }
            // On scene activation the server clock can be anywhere in the cycle.
            // Placing the first pose directly avoids sweeping a dormant blade through a car.
            if (!_bladePoseReady)
            {
                rb.rotation = desiredWorldRotation;
                _bladePoseReady = true;
                return;
            }
            CheckRoadSweep(rb, desiredWorldRotation);
        }
        rb.MoveRotation(desiredWorldRotation);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!_bladePoseReady || !HasBlades() || collision.rigidbody == null) return;
        // Speculative CCD can create separated contacts. Only touching surfaces count.
        ContactPoint[] contacts = collision.contacts;
        for (int i = 0; i < contacts.Length; i++)
        {
            if (contacts[i].separation > 0.025f) continue;
            StrikeVehicle(collision.rigidbody);
            return;
        }
    }

    private void CheckRoadSweep(Rigidbody pivot, Quaternion next)
    {
        Quaternion start = pivot.rotation;
        // The head is on local +Y. Away from the bottom of the arc it cannot intersect the road.
        Vector3 down = Vector3.down;
        if (Vector3.Dot(start * Vector3.up, down) < 0.88f &&
            Vector3.Dot(next * Vector3.up, down) < 0.88f) return;

        Vector3 origin = pivot.position;
        Vector3 road = origin + down * (m_RoadBelowPivot - 2.4f);
        int count = Physics.OverlapBoxNonAlloc(road, new Vector3(9.5f, 5.0f, 7.5f),
            _roadContacts, transform.parent.rotation, ~0, QueryTriggerInteraction.Ignore);
        if (count == 0) return;
        float arc = Quaternion.Angle(start, next) * Mathf.Deg2Rad * m_RoadBelowPivot;
        for (int i = 0; i < count; i++)
        {
            Collider part = _roadContacts[i];
            // A car can disable its colliders during NetworkExplode while this buffer is in use.
            // ClientSim and VRChat can also withhold individual physics results from Udon.
            if (!Utilities.IsValid(part)) continue;
            Rigidbody body = part.attachedRigidbody;
            if (body == null || body == pivot) continue;
            PyramidBuggy entity = body.GetComponentInParent<PyramidBuggy>();
            if (!CanStrike(entity)) continue;
            Vector3 travel = body.GetPointVelocity(part.transform.position) * Time.fixedDeltaTime;
            int slices = Mathf.Clamp(Mathf.CeilToInt((arc + travel.magnitude) / 0.55f), 1, 32);
            bool touching = false;
            for (int edgeIndex = 0; edgeIndex < m_CuttingEdges.Length && !touching; edgeIndex++)
            {
                MeshCollider edge = m_CuttingEdges[edgeIndex];
                if (!edge || !edge.enabled || Physics.GetIgnoreCollision(edge, part) ||
                    Physics.GetIgnoreLayerCollision(edge.gameObject.layer, part.gameObject.layer)) continue;
                for (int j = 0; j <= slices; j++)
                {
                    float t = (float)j / slices;
                    // Each convex mesh is authored about the pivot, with identity local rotation.
                    if (Physics.ComputePenetration(edge, origin, Quaternion.Slerp(start, next, t),
                        part, part.transform.position + travel * t, part.transform.rotation, out Vector3 separation, out float depth))
                    {
                        touching = true;
                        break;
                    }
                }
            }
            if (touching) StrikeVehicle(body);
        }
    }

    private bool CanStrike(PyramidBuggy entity)
    {
        if (!entity || !entity.IsOwner || entity.Unavailable) return false;
        for (int i = 0; i < _recentVictims.Length; i++)
        {
            if (_recentVictims[i] == entity && Time.time - _lastHitTimes[i] < 1f) return false;
        }
        return true;
    }

    private void StrikeVehicle(Rigidbody body)
    {
        if (!Utilities.IsValid(body)) return;
        PyramidBuggy entity = body.GetComponentInParent<PyramidBuggy>();
        if (!CanStrike(entity)) return;
        _recentVictims[_nextVictim] = entity;
        _lastHitTimes[_nextVictim] = Time.time;
        _nextVictim = (_nextVictim + 1) % _recentVictims.Length;
        entity.Wreck(FINISHED.AxeWreck);
    }
}
