using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

public class TimeSyncdMovingPlatform : UdonSharpBehaviour
{
    [Header("Physics")]
    [Tooltip("Optional. If null, will try GetComponent<Rigidbody>(). For best physics on vehicles, add a Rigidbody and keep it kinematic.")]
    public Rigidbody m_Rigidbody;

    [Header("Crushing")]
    [Tooltip("Destroy locally owned ground vehicles pinched between this moving wall and an opposing solid surface. Disable for ordinary moving platforms.")]
    public bool m_CrushVehicles;

    [Min(0.02f)]
    public float m_CrushCheckInterval = 0.1f;

    [Tooltip("Contact allowance in metres, including the small gap maintained by the physics solver.")]
    [Range(0.005f, 0.1f)]
    public float m_CrushContactTolerance = 0.04f;

    private Collider[] _wallColliders;
    private Collider[] _nearWall = new Collider[128];
    private Collider[] _nearVehicle = new Collider[128];
    private PyramidBuggy[] _checkedVehicles = new PyramidBuggy[16];
    private int _checkedVehicleCount;
    private bool _hasPhysicsSample;
    private Vector3 _lastPhysicsPosition;
    private float _nextCrushCheck;

    [System.NonSerialized]
    public Vector3 m_StartPosition;

    [Header("Path")]
    [Tooltip("Optional. If set, the platform will treat this transform's position as the end target (preferred over m_EndPosition).")]
    public Transform m_EndTarget;

    [Tooltip("Fallback end position in the platform's parent-local space, used when m_EndTarget is null.")]
    public Vector3 m_EndPosition;

    [System.NonSerialized]
    private bool _startPositionInitialized;
    private bool _endPositionInitialized;

    private void _EnsureStartPositionCached()
    {
        if (_startPositionInitialized) { return; }
        // Treat the initial localPosition as the start point.
        this.m_StartPosition = this.transform.localPosition;
        _startPositionInitialized = true;
    }

    private void _EnsureEndPositionCached()
    {
        if (_endPositionInitialized) { return; }
        if (this.m_EndTarget == null) { _endPositionInitialized = true; return; }

        // Convert EndTarget world position into this platform's parent-local space.
        Transform parent = this.transform.parent;
        this.m_EndPosition = (parent != null)
            ? parent.InverseTransformPoint(this.m_EndTarget.position)
            : this.m_EndTarget.position;

        _endPositionInitialized = true;
    }

    private void Awake()
    {
        _EnsureStartPositionCached();
        _EnsureEndPositionCached();

        _lastIsWaitingValid = false;

        _ConfigurePhysics();
    }

    private void OnEnable()
    {
        _EnsureStartPositionCached();
        _EnsureEndPositionCached();

        _lastIsWaitingValid = false;

        _ConfigurePhysics();
        _hasPhysicsSample = false;
        _nextCrushCheck = 0f;
    }

    private void _ConfigurePhysics()
    {
        if (m_Rigidbody == null) m_Rigidbody = GetComponent<Rigidbody>();
        if (m_Rigidbody == null) return;

        m_Rigidbody.isKinematic = true;
        m_Rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        if (!m_CrushVehicles) return;
        // Sweep-based Continuous CCD does not support kinematic moving walls.
        m_Rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        if (_wallColliders == null) _wallColliders = m_Rigidbody.GetComponentsInChildren<Collider>(true);
    }

    [Min(0.01f)]
    public float m_TravelTimeSeconds = 15f;

    [Min(0f)]
    public float m_WaitTimeSeconds = 2f;

    [Tooltip("Optional global offset for the cycle. Use this to align multiple platforms.")]
    public float m_TimeOffsetSeconds = 0f;

    [Tooltip("If true, uses SmoothStep easing during travel segments.")]
    public bool m_SmoothTravel = true;

    [Header("Audio")]
    [Tooltip("Optional. Played once when the platform starts moving (transition from wait phase into travel phase).")]
    public AudioSource m_MoveAudio;

    [System.NonSerialized] private bool _lastIsWaitingValid;
    [System.NonSerialized] private bool _lastIsWaiting;

    private static bool IsFinite(float v)
    {
        return !(float.IsNaN(v) || float.IsInfinity(v));
    }

    private static bool IsFinite(double v)
    {
        return !(double.IsNaN(v) || double.IsInfinity(v));
    }
    
    void Start()
    {
        _EnsureStartPositionCached();
        _EnsureEndPositionCached();
        _ConfigurePhysics();
    }

    private void _TryPlayMoveAudio()
    {
        if (this.m_MoveAudio == null) return;
        if (this.m_MoveAudio.isPlaying) return;
        this.m_MoveAudio.Play();
    }

    private bool _timingCached;
    private float _travelInput;
    private float _waitInput;
    private float _offsetInput;
    private float _travel;
    private float _wait;
    private double _offset;
    private double _segmentDuration;

    private void CacheTiming()
    {
        _travelInput = m_TravelTimeSeconds;
        _waitInput = m_WaitTimeSeconds;
        _offsetInput = m_TimeOffsetSeconds;
        _travel = IsFinite(_travelInput) ? Mathf.Max(0.01f, _travelInput) : 0.01f;
        _wait = IsFinite(_waitInput) ? Mathf.Max(0f, _waitInput) : 0f;
        _offset = IsFinite(_offsetInput) ? _offsetInput : 0f;
        _segmentDuration = (double)_travel + _wait;
        _timingCached = true;
    }

    private void FixedUpdate()
    {
        if (!_timingCached || _travelInput != m_TravelTimeSeconds || _waitInput != m_WaitTimeSeconds ||
            _offsetInput != m_TimeOffsetSeconds) CacheTiming();

        // Keep server time in double. Floor division also handles negative server times.
        double t = Networking.GetServerTimeInSeconds() + _offset;
        double div = t / _segmentDuration;
        if (!IsFinite(div)) return;
        // Avoid casting NaN/Infinity to long (would throw and potentially stop the behaviour).
        long segmentIndex = (long)System.Math.Floor(div);
        float tInSegment = (float)(t - ((double)segmentIndex * _segmentDuration));

        bool toEnd = ((segmentIndex & 1L) == 1L);

        bool isWaiting = tInSegment < _wait;
        if (_lastIsWaitingValid)
        {
            if (_lastIsWaiting && !isWaiting)
            {
                _TryPlayMoveAudio();
            }
        }
        _lastIsWaitingValid = true;
        _lastIsWaiting = isWaiting;

        // Each segment: first wait, then travel.
        if (isWaiting)
        {
            Vector3 targetLocal = toEnd ? m_StartPosition : m_EndPosition;
            _ApplyTargetLocalPosition(targetLocal);
            return;
        }

        float u = (tInSegment - _wait) / _travel;
        float eased = m_SmoothTravel ? Mathf.SmoothStep(0f, 1f, u) : u;

        Vector3 target = toEnd
            ? Vector3.Lerp(m_StartPosition, m_EndPosition, eased)
            : Vector3.Lerp(m_EndPosition, m_StartPosition, eased);

        _ApplyTargetLocalPosition(target);
    }

    private void _ApplyTargetLocalPosition(Vector3 targetLocalPosition)
    {
        // If a Rigidbody is present, move through physics for stable contacts.
        if (this.m_Rigidbody != null)
        {
            Transform parent = this.transform.parent;
            Vector3 targetWorld = (parent != null)
                ? parent.TransformPoint(targetLocalPosition)
                : targetLocalPosition;

            if (!m_CrushVehicles)
            {
                if (!_lastIsWaiting || !m_Rigidbody.position.Equals(targetWorld)) m_Rigidbody.MovePosition(targetWorld);
                return;
            }

            if (!_hasPhysicsSample)
            {
                // Occlusion can leave this wall a long way behind its server-time position.
                // Align once without sweeping through vehicles or treating the jump as a crush.
                m_Rigidbody.position = targetWorld;
                _lastPhysicsPosition = targetWorld;
                _hasPhysicsSample = true;
                return;
            }

            Vector3 physicsPosition = m_Rigidbody.position;
            Vector3 completedVelocity = (physicsPosition - _lastPhysicsPosition) / Time.fixedDeltaTime;
            _lastPhysicsPosition = physicsPosition;
            // Inspect the completed physics step, not the upcoming target or interpolated render pose.
            // Also inspect the final moving step, even if it falls between the regular checks.
            bool atTarget = (targetWorld - physicsPosition).sqrMagnitude < 0.00000001f;
            if (m_CrushVehicles && completedVelocity.sqrMagnitude > 0.000001f
                && (Time.time >= _nextCrushCheck || atTarget))
            {
                float interval = IsFinite(m_CrushCheckInterval) ? Mathf.Max(0.02f, m_CrushCheckInterval) : 0.1f;
                _nextCrushCheck = Time.time + interval;
                _CheckForCrushedVehicles(completedVelocity);
            }

            // The final completed movement still receives its crush check above.
            if (!_lastIsWaiting || !physicsPosition.Equals(targetWorld)) m_Rigidbody.MovePosition(targetWorld);
            return;
        }

        // Fallback (no Rigidbody): original behaviour.
        if (!_lastIsWaiting || !transform.localPosition.Equals(targetLocalPosition))
            transform.localPosition = targetLocalPosition;
    }

    private void _CheckForCrushedVehicles(Vector3 wallVelocity)
    {
        if (_wallColliders == null) return;
        float tolerance = IsFinite(m_CrushContactTolerance) ? Mathf.Clamp(m_CrushContactTolerance, 0.005f, 0.1f) : 0.04f;
        Vector3 padding = Vector3.one * tolerance;
        Vector3 pushDirection = wallVelocity.normalized;
        _checkedVehicleCount = 0;

        for (int w = 0; w < _wallColliders.Length; w++)
        {
            Collider wall = _wallColliders[w];
            if (!_IsSolid(wall) || wall.attachedRigidbody != m_Rigidbody) continue;
            Bounds bounds = wall.bounds;
            int count = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents + padding,
                _nearWall, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider contact = _nearWall[i];
                if (!_IsSolid(contact)) continue;
                Rigidbody vehicleBody = contact.attachedRigidbody;
                if (vehicleBody == null || vehicleBody == m_Rigidbody || !_CanCollide(contact, wall)) continue;

                PyramidBuggy entity = vehicleBody.GetComponentInParent<PyramidBuggy>();
                if (entity == null || !entity.IsOwner || entity.Unavailable) continue;
                bool checkedAlready = false;
                for (int c = 0; c < _checkedVehicleCount; c++)
                {
                    if (_checkedVehicles[c] == entity) { checkedAlready = true; break; }
                }
                if (checkedAlready) continue;

                // Only the face pushing into the vehicle counts; side brushes and retreating faces do not.
                if (!_HasContactInDirection(contact, wall, pushDirection, tolerance)) continue;
                if (_checkedVehicleCount < _checkedVehicles.Length) _checkedVehicles[_checkedVehicleCount++] = entity;

                if (!_HasOpposingSurface(entity, vehicleBody, pushDirection, wallVelocity, tolerance)) continue;
                // Uses the existing all-client explosion/respawn path. No extra position sync or ownership transfers.
                entity.Wreck(FINISHED.PressWreck);
            }
        }
    }

    private bool _HasOpposingSurface(PyramidBuggy entity, Rigidbody vehicleBody, Vector3 pushDirection,
        Vector3 wallVelocity, float tolerance)
    {
        // A truck is a compound body: the opposite contact may be on a different chassis collider.
        Collider[] vehicleColliders = entity.EntityColliders;
        if (vehicleColliders == null) return false;
        Bounds vehicleBounds = new Bounds(vehicleBody.position, Vector3.zero);
        bool haveBounds = false;
        for (int c = 0; c < vehicleColliders.Length; c++)
        {
            Collider part = vehicleColliders[c];
            if (!_IsSolid(part) || part.attachedRigidbody != vehicleBody) continue;
            if (!haveBounds) { vehicleBounds = part.bounds; haveBounds = true; }
            else vehicleBounds.Encapsulate(part.bounds);
        }
        if (!haveBounds) return false;

        int count = Physics.OverlapBoxNonAlloc(vehicleBounds.center, vehicleBounds.extents + Vector3.one * tolerance,
            _nearVehicle, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider obstacle = _nearVehicle[i];
            if (!_IsSolid(obstacle)) continue;
            Rigidbody obstacleBody = obstacle.attachedRigidbody;
            if (obstacleBody == vehicleBody || obstacleBody == m_Rigidbody) continue;
            // Loose props can be pushed away. Only fixed geometry and kinematic machinery can pin the truck.
            if (obstacleBody != null && (!obstacleBody.isKinematic || obstacleBody.GetComponentInParent<PyramidBuggy>() != null)) continue;

            Vector3 obstacleVelocity = obstacleBody != null ? obstacleBody.velocity : Vector3.zero;
            if (Vector3.Dot(wallVelocity - obstacleVelocity, pushDirection) <= 0.001f) continue;

            for (int c = 0; c < vehicleColliders.Length; c++)
            {
                Collider part = vehicleColliders[c];
                if (!_IsSolid(part) || part.attachedRigidbody != vehicleBody || !_CanCollide(part, obstacle)) continue;
                if (_HasContactInDirection(part, obstacle, -pushDirection, tolerance)) return true;
            }
        }
        return false;
    }

    private bool _IsSolid(Collider collider)
    {
        return collider != null && collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy;
    }

    private bool _CanCollide(Collider a, Collider b)
    {
        return !Physics.GetIgnoreLayerCollision(a.gameObject.layer, b.gameObject.layer) && !Physics.GetIgnoreCollision(a, b);
    }

    private bool _HasContactInDirection(Collider vehiclePart, Collider surface, Vector3 separationDirection, float tolerance)
    {
        Vector3 partPosition;
        Quaternion partRotation;
        Vector3 surfacePosition;
        Quaternion surfaceRotation;
        _GetPhysicsPose(vehiclePart, out partPosition, out partRotation);
        _GetPhysicsPose(surface, out surfacePosition, out surfaceRotation);
        Vector3 separation;
        float distance;
        // Probe across the contact gap without moving either collider. Bounds alone would count empty space.
        return Physics.ComputePenetration(vehiclePart, partPosition - separationDirection * tolerance, partRotation,
            surface, surfacePosition, surfaceRotation, out separation, out distance)
            && Vector3.Dot(separation, separationDirection) > 0.75f;
    }

    private void _GetPhysicsPose(Collider collider, out Vector3 position, out Quaternion rotation)
    {
        Transform colliderTransform = collider.transform;
        position = colliderTransform.position;
        rotation = colliderTransform.rotation;
        Rigidbody body = collider.attachedRigidbody;
        if (body == null) return;
        Transform bodyTransform = body.transform;
        Quaternion correction = body.rotation * Quaternion.Inverse(bodyTransform.rotation);
        position = body.position + correction * (position - bodyTransform.position);
        rotation = correction * rotation;
    }
}
