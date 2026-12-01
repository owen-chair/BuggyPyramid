using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Rendering;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common;
using VRC.Udon.Common.Interfaces;
using Station = VRC.SDK3.Components.VRCStation;

// One chassis, four wheel queries and one owner. All distances are metres and all forces are newtons.
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class PyramidBuggy : UdonSharpBehaviour
{
    [Header("Handling")]
    [Tooltip("Centre of mass in local metres from the chassis pivot. Positive Z is towards the nose.")]
    public Vector3 massCentre = new Vector3(0f, .665f, -.15f);
    [Tooltip("Ride spring frequency in Hz. The progressive bump stop supports deep compression.")]
    [Range(1f, 4f)] public float suspensionHz = 1.44f;
    [Tooltip("Compression damping ratio at the ride spring rate.")]
    [Range(.2f, 1.3f)] public float dampingRatio = .51f;
    [Tooltip("Extension damping ratio at the current spring rate, including the bump stop.")]
    [Range(.3f, 1.5f)] public float reboundDampingRatio = .90f;
    [Tooltip("Fully extended mount-to-hub distance in metres.")]
    [Range(.12f, .6f)] public float extension = .39f;
    [Range(.5f, 2.5f)] public float tyreGrip = 1.86f;
    [Range(5f, 70f)] public float steeringDegrees = 51f;
    [Tooltip("Seconds from centre to full lock on a keyboard. Analogue controls follow the player's input directly.")]
    [Range(.06f, .5f)] public float keyboardLockTime = .15f;
    [Tooltip("Maximum sustained torque at the rear axle in N m. Limits the low gears.")]
    [Range(1200f, 4200f)] public float firstGearTorque = 2250f;
    [Range(35f, 180f)] public float enginePowerKW = 128f;
    [Tooltip("Effective engine and flywheel inertia in kg m^2 during a revved clutch engagement.")]
    [Range(0f, .3f)] public float flywheelInertia = .18f;
    [Tooltip("Requested full service-brake deceleration in g before tyre grip limits.")]
    [Range(.3f, 2f)] public float brakeDecelerationG = 1.3f;
    [Tooltip("Front axle share of the hydraulic service brake force. The handbrake operates the rear axle.")]
    [Range(.5f, .85f)] public float frontBrakeBias = .74f;
    [Tooltip("Viscous differential capacity as a fraction of peak torque per rear wheel. Zero gives an open differential.")]
    [Range(0f, .75f)] public float differentialBias = 0.38f;
    [Tooltip("Maximum caliper torque at each rear wheel, in N m.")]
    [Min(0f)] public float handbrakeTorque = 1350f;
    [Tooltip("Optional rear lateral grip reduction while the handbrake actually locks a moving wheel. Zero gives unassisted sliding.")]
    [Range(0f, 1f)] public float handbrakeSlide = 0f;
    [Tooltip("World-space air velocity in m/s.")] public Vector3 windVelocity;
    [Min(0f), Tooltip("Air density in kg/m^3.")] public float airDensity = 1.225f;
    [Min(0f), Tooltip("Drag coefficient times reference area in m^2.")] public float dragArea = 1.12f;
    [Min(0f), Tooltip("Downforce coefficient times reference area in m^2.")] public float downforceArea = .20f;
    [Header("Chassis and tyres (FL, FR, RL, RR)")]
    public Rigidbody body;
    public Transform[] wheelHubs;
    public float[] radii = { .385672f, .385672f, .48209f, .48209f };
    public Vector3[] mounts;
    public Collider[] EntityColliders;
    public LayerMask roadLayers = 133121;
    [Header("Stations and driving controls")]
    public Station[] seats;
    public BoxCollider[] seatAreas;
    public GameObject cockpit, pilotDisplay;
    public Transform controlsRoot;
    public float handWheelDegrees = 450f, gripThreshold = .75f;
    public bool stickSteering;
    [Header("Original Baron instruments and sound")]
    public Animator instruments;
    [Header("Khepri instrument cluster")]
    public MeshRenderer instrumentFace;
    public MeshRenderer distantInstrumentFace;
    [Tooltip("Slot-major table of the prebuilt 0–9, R, N and dash renderers. Unused candidates are empty.")]
    public MeshRenderer[] instrumentGlyphs;
    public Transform speedDigits, accelerationDot;
    [Header("Vehicle audio and effects")]
    public AudioSource engine, horn, resupplySound, explosion, smallCrash, mediumCrash, bigCrash, switchSound, waterSound;
    public AudioSource waterOutside, underwater;
    public ParticleSystem waterSpray;
    public AudioSource[] skidRoad;
    // Retain legacy prefab bindings. Skid feedback on this course is audio only.
    [HideInInspector] public ParticleSystem[] smokeRoad;
    [HideInInspector] public AudioSource[] skidDirt;
    [HideInInspector] public ParticleSystem[] smokeDirt;
    [Header("Course")]
    public FINISHED runStatistics;
    [System.NonSerialized] public BuggyDriveSettings driveSettings;
    public Transform RespawnPoint;
    [Tooltip("Scene respawn anchors in the same order on every buggy. A checkpoint changes infrequently and fits in one short.")]
    public Transform[] courseMarks;
    [Header("Replication")]
    [Range(.065f, .18f)] public float snapshotInterval = .08f;
    [Range(.07f, .25f)] public float interpolationDelay = .114f;
    public bool collectNetworkCounters;
    [System.NonSerialized] public int serializationsRequested, serializationsSent, serializedBytes, contactCount;
    [System.NonSerialized] public bool Piloting, Passenger, Occupied, IsOwner;
    public bool InVehicle { get { return Piloting || Passenger; } }
    public int MySeat { get { return _seat; } }
    public bool Unavailable { get { return _wreck || Time.time < _protectedUntil; } }

    // Snapshots are captured at actual serialization, not at the request. Positions remain full precision in the pyramid.
    [UdonSynced] private Vector3 netPosition, netVelocity, netSpin;
    [UdonSynced] private Quaternion netRotation = Quaternion.identity;
    [UdonSynced] private int netTime, netWriter, netEpoch, netDriver = -1, netWreckTime;
    [UdonSynced] private byte netGear = 1, netFlags, netPower, netFuel = 255, netHealth = 255;
    [UdonSynced] private short netMark = -1;
    [UdonSynced] private int netWheelTravel, netTread;
    [UdonSynced] private ushort netSteer, netTyreSlip;
    // A running clock is (0 elapsed, original server start). A frozen clock is
    // (exact scored elapsed, same start/run ID). Occupancy, sender, epoch and ordering
    // are already in the movement snapshot. Neither integer ticks on the network.
    [UdonSynced] private int netRunStart, netRunElapsed = NoRun;
    private const int NoRun = -2, Running = -1;
    private int _runStart, _runElapsed = NoRun;
    private int _stationPilot = -1, _stationChangeTime;
    private bool _sawStationChange, _acceptedPacket;
    private int _lastPacketWriter, _lastPacketEpoch, _lastPacketTime;
    private short _mark = -1;
    private Vector3[] _positions = new Vector3[4], _velocities = new Vector3[4], _spins = new Vector3[4];
    private Quaternion[] _rotations = new Quaternion[4];
    private Vector4[] _wheelFrames = new Vector4[4];
    private Vector4 _remoteWheelTravel, _remoteTread;
    private Vector4[] _treadFrames = new Vector4[4], _skidFrames = new Vector4[4];
    private int[] _contactMasks = new int[4];
    private float[] _rackFrames = new float[4];
    private Vector4 _remoteSkid;
    private int _remoteContactMask;
    private int[] _stamps = new int[4];
    private int _history, _head, _epoch, _driver = -1, _writer = -1, _wreckAt;
    private bool _sentPending, _parked, _wreck, _ready, _snapDirty;
    private float _nextSend, _nextCosmetic, _nextHUD, _settle, _nextSupport, _protectedUntil, _lastImpact;
    private Vector3 _home, _handedVelocity, _handedSpin, _parkPosition, _lastVelocity, _accel;
    private Quaternion _homeRotation;
    private VRCPlayerApi _me;
    private int _seat = -1, _pendingSeat = -1, _gear = 1, _respawnRevision;
    private float _confirmUntil, _seatMismatch, _throttle, _brake, _handbrake, _steer, _rpm, _fuel = 1800f, _health = 600f;
    private bool _stickUp, _stickDown, _vr;
    private readonly float[] _gearSpeeds = { 11f, 0f, 16f, 26f, 37f, 49f, 60f, 72f };
    private float[] _loadShare = new float[4], _load = new float[4], _hubTravel = new float[4], _roll = new float[4], _rollingSpeed = new float[4], _skid = new float[4];
    // Tread speed is radius * angular speed in m/s. I/r² is the equivalent rotating mass.
    // The larger rear wheel has more rotating mass than the narrow front wheel.
    private const float FrontRotatingMass = 7f, RearRotatingMass = 15f;
    private float[] _treadSpeed = new float[4];
    private float[] _sliding = new float[4], _driveAtTread = new float[4];
    private bool[] _spinReady = new bool[4];
    private Vector3[] _lastContactNormal = new Vector3[4];
    private float[] _lastContactLength = new float[4];
    private float _rearInverseInertia, _wheelbase, _trackRatio, _centreLock;
    private const float AckermannShare = .74f;
    private float[] _roadAngle = new float[2];
    private Vector3[] _steeredWheel = new Vector3[2];
    private Transform[] _supports = new Transform[4];
    private Collider[] _surfaces = new Collider[4];
    private Vector3[] _previousSurfacePoint = new Vector3[4], _previousSurfaceLocal = new Vector3[4];
    private RaycastHit[] _hits = new RaycastHit[8];
    private float _freeCrankSpeed;
    private int _supplyZones, _waterZones;
    // Local occupancy at the owner's incident time survives ejection and network reordering.
    private int[] _enteredAt = new int[4], _leftAt = new int[4];
    private int _latestSeatInterval = -1, _seatIntervals, _lastFallRoom = -1;
    private float _lastFallReport = -1f;
    private int _wreckPresentedAt, _wreckSoundAt;
    private bool _hasWreckPresentation, _hasWreckSound;
    private float _nextSupply;
    private bool _inWater;
    // Initialization and authority
    private void Start()
    {
        if (!body || !instruments || mounts == null || mounts.Length != 4 || radii == null || radii.Length != 4 ||
            wheelHubs == null || wheelHubs.Length != 4 || seats == null || seats.Length != 4) return;
        _me = Networking.LocalPlayer;
        _hasPeers = VRCPlayerApi.GetPlayerCount() > 1;
        _home = body.position;
        _homeRotation = body.rotation;
        extension = Mathf.Max(.01f, extension);
        body.centerOfMass = massCentre;
        // Principal moments (kg m^2) for the wide axles and short, sprung chassis. The collider
        // hull omits the wheels and supplies a poor approximation to their roll inertia.
        body.inertiaTensorRotation = Quaternion.identity;
        body.inertiaTensor = body.mass * new Vector3(1.03f, 1.42f, .72f);
        float rear = .5f * (mounts[2].z + mounts[3].z), front = .5f * (mounts[0].z + mounts[1].z);
        _wheelbase = Mathf.Max(.1f, front - rear);
        _trackRatio = .5f * Mathf.Abs(mounts[1].x - mounts[0].x) / _wheelbase;
        float fullLock = Mathf.Tan(steeringDegrees * Mathf.Deg2Rad);
        _centreLock = Mathf.Atan2(fullLock, 1f + AckermannShare * _trackRatio * fullLock) * Mathf.Rad2Deg;
        float frontShare = Mathf.Clamp((massCentre.z - rear) / Mathf.Max(.1f, front - rear), .18f, .82f);
        for (int i = 0; i < 4; i++)
        {
            radii[i] = Mathf.Max(.025f, radii[i]);
            _loadShare[i] = .5f * (i < 2 ? frontShare : 1f - frontShare);
            _hubTravel[i] = extension;
        }
        _rearInverseInertia = (1f / (radii[2] * radii[2]) + 1f / (radii[3] * radii[3])) / RearRotatingMass;
        if (engine) _enginePeakVolume = engine.volume;
        InitialiseCluster();
        _ready = true;
        CacheSuspensionArtwork();
        ClearInputs();
        RestoreAuthority();
        PresentHullDamage(_wreck ? 600f : _health);
        SetCabin();
    }

    private void RestoreAuthority()
    {
        ConfigureAuthority(Networking.IsOwner(gameObject));
        // Initial manual sync can arrive before Start, or while a course gate has disabled this car.
        if (!IsOwner && netWriter > 0) OnDeserialization();
    }

    private void ConfigureAuthority(bool owner)
    {
        bool inheritWheels = owner && !_wreck && _history > 0;
        IsOwner = owner;
        body.isKinematic = !owner || _wreck;
        if (owner && !_wreck)
        {
            if (_history > 0) { body.velocity = _handedVelocity; body.angularVelocity = _handedSpin; }
            body.WakeUp();
        }
        _history = 0;
        _writer = -1;
        _restDrawn = _remoteSettled = false;
        StopSkids();
        _sentPending = false;
        _parked = false;
        _settle = 0f;
        InvalidateContacts();
        if (inheritWheels)
        {
            for (int i = 0; i < 4; i++) { _treadSpeed[i] = _remoteTread[i]; _spinReady[i] = true; }
        }
        _snapDirty = owner;
        instruments.SetBool("owner", owner);
    }

    public override bool OnOwnershipRequest(VRCPlayerApi requestingPlayer, VRCPlayerApi requestedOwner)
    {
        return !Piloting || (Utilities.IsValid(requestedOwner) && requestedOwner.isLocal);
    }
    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        if (!_ready) return;
        ClearInputs();
        bool owner = Utilities.IsValid(player) && player.isLocal;
        if (!owner && Piloting) ExitStation();
        ConfigureAuthority(owner);
        if (owner)
        {
            _epoch = netEpoch + 1;
            if (Piloting) SetDriver(_me.playerId);
            if (!Piloting && !Utilities.IsValid(VRCPlayerApi.GetPlayerById(_driver))) SetDriver(-1);
            RefreshDriverClock();
            ApplyDrivingPreference();
        }
    }

    public override void OnPlayerLeft(VRCPlayerApi player)
    {
        _hasPeers = VRCPlayerApi.GetPlayerCount() > 1;
        if (!Utilities.IsValid(player) || player.playerId != _driver) return;
        RecordStationDriver(-1);
        ClearInputs();
        Wake();
    }

    // VRChat highlights the interactable under this pointer. Each station requests
    // its own fixed seat so the desktop gaze and either VR hand board what they saw.
    public override void Interact() { BoardSeat(0); }
    public void _BoardFrontPassenger() { BoardSeat(1); }
    public void _BoardRearLeft() { BoardSeat(2); }
    public void _BoardRearRight() { BoardSeat(3); }

    private void BoardSeat(int seat)
    {
        if (!_ready || InVehicle || _pendingSeat >= 0 || _wreck || !Utilities.IsValid(_me)) return;
        if ((seat == 0 && Occupied) || !seatAreas[seat].enabled) return;
        _pendingSeat = seat;
        _confirmUntil = Time.time + .8f;
        _vr = _me.IsUserInVR();
        seats[seat].UseStation(_me);
    }
    public override void OnStationEntered(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player)) return;
        RecordStationDriver(player.playerId);
        if (!player.isLocal) return;
        _me = player;
        EnterLocal(0);
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(player, gameObject);
        RefreshDriverClock();
        _snapDirty = true;
    }
    public override void OnStationExited(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player)) return;
        if (player.playerId == _driver || player.playerId == _stationPilot) RecordStationDriver(-1);
        if (player.isLocal && _seat == 0) LeaveLocal();
        Wake();
    }
    private void RecordStationDriver(int id)
    {
        _stationPilot = id;
        _stationChangeTime = Networking.GetServerTimeInMilliseconds();
        _sawStationChange = true;
        SetDriver(id);
    }
    private void SetDriver(int id)
    {
        if (_driver == id) return;
        _runStart = 0; _runElapsed = NoRun;
        _nextHUD = 0f;
        _driver = id; Occupied = id > 0;
        instruments.SetBool("occupied", Occupied);
        _snapDirty = true;
    }
    private void EnterLocal(int index)
    {
        _nextHUD = 0f;
        if (!InVehicle)
        {
            _latestSeatInterval = (_latestSeatInterval + 1) & 3;
            _seatIntervals = Mathf.Min(4, _seatIntervals + 1);
            _enteredAt[_latestSeatInterval] = Networking.GetServerTimeInMilliseconds();
        }
        _seat = index; _pendingSeat = -1; _seatMismatch = 0f;
        Piloting = index == 0; Passenger = index > 0;
        _vr = _me.IsUserInVR();
        ClearInputs();
        ApplyDrivingPreference();
        SetCabin(); Wake();
    }
    private void SetCabin()
    {
        // The six native hull colliders stay on Walkthrough (17). In this world's collision
        // matrix it hits the course and other cars while excluding seated and exiting avatars.
        // The separate seat interaction triggers remain on their original interaction layer.
        cockpit.SetActive(InVehicle); pilotDisplay.SetActive(Piloting);
        instruments.SetBool("insidevehicle", InVehicle); instruments.SetBool("insidesounds", InVehicle);
        instruments.SetBool("piloting", Piloting); instruments.SetBool("passenger", Passenger);
    }
    private void LeaveLocal()
    {
        _nextHUD = 0f;
        if (InVehicle && _latestSeatInterval >= 0)
            _leftAt[_latestSeatInterval] = Networking.GetServerTimeInMilliseconds();
        _seat = _pendingSeat = -1;
        Piloting = Passenger = false;
        ClearInputs(); SetCabin();
    }
    private bool SeatedAt(int stamp)
    {
        for (int i = 0; i < _seatIntervals; i++)
        {
            // Differences in signed milliseconds are continuous through server-clock wrap.
            if (stamp - _enteredAt[i] < 0) continue;
            if (i == _latestSeatInterval && InVehicle) return true;
            if (_leftAt[i] - stamp >= 0) return true;
        }
        return false;
    }
    public bool ExitStation()
    {
        int seat = _seat;
        if (seat < 0 || !Utilities.IsValid(_me)) return false;
        seats[seat].ExitStation(_me);
        if (_seat == seat) LeaveLocal();
        return true;
    }
    public override void OnPlayerRespawn(VRCPlayerApi player) { if (Utilities.IsValid(player) && player.isLocal && InVehicle) ExitStation(); }
    public override void InputJump(bool value, UdonInputEventArgs args)
    {
        if (value && InVehicle && _vr && !Input.GetKey(KeyCode.Space)) ExitStation();
    }
    public override void PostLateUpdate()
    {
        if (!_ready || (_pendingSeat < 0 && !Passenger) || !Utilities.IsValid(_me)) return;
        // VRChat exposes no passenger occupancy getter. Confirm only our own requested seat using the
        // station-pinned player root. A timeout handles a seat already taken; hysteresis tolerates frame order.
        if (_pendingSeat >= 0)
        {
            if (_pendingSeat > 0 && (_me.GetPosition() - seats[_pendingSeat].stationEnterPlayerLocation.position).sqrMagnitude < .09f) EnterLocal(_pendingSeat);
            else if (Time.time > _confirmUntil) _pendingSeat = -1;
        }
        if (!Passenger || _seat < 0) return;
        Vector3 separation = _me.GetPosition() - seats[_seat].stationEnterPlayerLocation.position;
        Vector3 previous = separation + _handedVelocity * Mathf.Min(Time.deltaTime, .1f);
        if (Mathf.Min(separation.sqrMagnitude, previous.sqrMagnitude) > .38f) _seatMismatch += Time.deltaTime;
        else _seatMismatch = 0f;
        if (_seatMismatch > .35f) LeaveLocal();
    }


    // Input, gear selection and the hand wheel. Sample hardware on render ticks.
    private bool[] _down = new bool[2], _latched = new bool[2], _grip = new bool[2];
    private int[] _releases = new int[2];
    private float[] _lastGrip = new float[2];
    private int _wheelHands;
    private float _keySteer, _wheelAngle, _wheelSampleTime, _wheelLastHandDistance;
    private Vector3 _wheelLastHandLine;
    private Quaternion _wheelLastRotationL, _wheelLastRotationR, _wheelGripInverseL, _wheelGripInverseR;
    private Transform _resetMount, _resetCap, _modeMount, _modeCap;
    private bool _leverHeld, _leftGripNeedsRelease, _buttonNeedsRelease, _buttonHalfway, _manualGears, _matchForwardGear;
    private int _buttonSource, _pressedButton;
    private float _buttonStart, _lastCabinSample = -1f, _acceleratorPedal, _brakePedal, _shiftWait;
    private const int RightingButton = 1, TransmissionButton = 2;
    private const float CabinHoldSeconds = 2f;

    private void ClearInputs()
    {
        _throttle = _brake = _handbrake = _keySteer = _steer = _wheelAngle = _freeCrankSpeed = 0f;
        _acceleratorPedal = _brakePedal = _shiftWait = 0f;
        _matchForwardGear = true;
        _stickUp = _stickDown = false;
        _wheelHands = 0;
        CancelCabinControls();
        _lastCabinSample = -1f;
        for (int i = 0; i < 2; i++) { _down[i] = _latched[i] = _grip[i] = false; _lastGrip[i] = -1f; _releases[i] = 0; }
    }

    private void CancelCabinControls()
    {
        _leverHeld = false;
        _leftGripNeedsRelease = true;
        _buttonSource = 0;
        _buttonNeedsRelease = true;
        ShowPressedButton(0);
    }

    // The left squeeze belongs to the control where it began. A grip used on
    // the lever cannot also latch the steering wheel when the moving hand leaves it.
    private void ReadLeftGrip(Vector3 handPosition, float grip)
    {
        if (_leftGripNeedsRelease && grip < gripThreshold * .7f)
        {
            _leftGripNeedsRelease = false;
            _leverHeld = false;
        }
        if (_handbrakeLever && (_leverHeld || (!_leftGripNeedsRelease && !_down[0] && grip > gripThreshold)))
        {
            Vector3 start = new Vector3(0f, .041f, .170f);
            Vector3 span = new Vector3(0f, .037f, .099f);
            Vector3 delta = _handbrakeLever.InverseTransformPoint(handPosition) - start;
            float t = Mathf.Clamp01(Vector3.Dot(delta, span) / span.sqrMagnitude);
            float distance2 = (delta - span * t).sqrMagnitude;
            if (_leverHeld) _leverHeld = distance2 <= .28f * .28f;
            else if (distance2 <= .095f * .095f)
            {
                _leverHeld = _leftGripNeedsRelease = true;
                _latched[0] = _grip[0] = _down[0] = false;
                _lastGrip[0] = -1f;
                _releases[0] = 0;
                _me.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, .055f, .38f, 55f);
            }
        }
        if (!_leftGripNeedsRelease) ReadGrip(0, grip);
        if (_leverHeld) _handbrake = 1f;
    }

    // Local +Z points out of the dashboard. Include a short reach from the tracked
    // grip towards the fingertip. The rear of the switch bank cannot be pressed.
    private bool TouchingButton(Transform mount, VRCPlayerApi.TrackingData hand, bool alreadyTouching)
    {
        if (!mount) return false;
        Vector3 p = mount.InverseTransformPoint(hand.position);
        float depth = alreadyTouching ? .042f : .028f;
        if (p.z < -depth || p.z > .095f) return false;
        Vector3 direction = mount.InverseTransformDirection(hand.rotation * Vector3.forward);
        if (direction.z < -.05f) p += direction * Mathf.Clamp(-p.z / direction.z, 0f, .065f);
        float radius = alreadyTouching ? .048f : .036f;
        return p.z >= -depth && p.z <= (alreadyTouching ? .024f : .012f) && p.x * p.x + p.y * p.y <= radius * radius;
    }

    private bool LookingAtButton(Transform mount, VRCPlayerApi.TrackingData head)
    {
        if (!mount) return false;
        Vector3 p = mount.InverseTransformPoint(head.position);
        Vector3 direction = mount.InverseTransformDirection(head.rotation * Vector3.forward);
        if (direction.z >= -.05f || p.z <= 0f) return false;
        p -= direction * (p.z / direction.z);
        return p.x * p.x + p.y * p.y <= .035f * .035f;
    }

    private int TouchedButton(VRCPlayerApi.TrackingData hand, int source)
    {
        if (TouchingButton(_resetMount, hand, _buttonSource == source && _pressedButton == RightingButton)) return RightingButton;
        if (TouchingButton(_modeMount, hand, _buttonSource == source && _pressedButton == TransmissionButton)) return TransmissionButton;
        return 0;
    }

    private void ShowPressedButton(int button)
    {
        if (_pressedButton == button) return;
        _pressedButton = button;
        if (_resetCap) _resetCap.localPosition = button == RightingButton ? Vector3.back * .007f : Vector3.zero;
        if (_modeCap) _modeCap.localPosition = button == TransmissionButton ? Vector3.back * .007f : Vector3.zero;
        if (IsOwner) _snapDirty = true;
    }

    private void ResetHaptic(int source, float strength)
    {
        if (source == 1 || source == 2)
            _me.PlayHapticEventInHand(source == 1 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right, .065f, strength, 65f);
    }

    private void HoldCabinButton(int button, int source, float now)
    {
        bool changed = button != _pressedButton || source != _buttonSource;
        ShowPressedButton(button);
        if (button == 0) { _buttonSource = 0; _buttonNeedsRelease = false; return; }
        if (_buttonNeedsRelease) return;
        if (changed)
        {
            _buttonSource = source;
            _buttonStart = now;
            _buttonHalfway = false;
            ResetHaptic(source, .2f);
        }
        float age = now - _buttonStart;
        if (age >= CabinHoldSeconds)
        {
            _buttonNeedsRelease = true;
            ResetHaptic(source, .7f);
            if (switchSound) switchSound.Play();
            if (button == RightingButton) RightBuggy();
            else if (driveSettings) driveSettings.SetManualMode(!_manualGears);
            else SetTransmissionMode(!_manualGears);
        }
        else if (age >= CabinHoldSeconds * .5f && !_buttonHalfway)
        {
            _buttonHalfway = true;
            ResetHaptic(source, .38f);
        }
    }
    private void ReadGrip(int hand, float value)
    {
        bool pressed = value > gripThreshold;
        if (pressed != _down[hand])
        {
            if (pressed)
            {
                if (Time.time - _lastGrip[hand] < .25f) { _latched[hand] = true; _releases[hand] = 0; }
                _lastGrip[hand] = Time.time;
            }
            else if (++_releases[hand] > 1) _latched[hand] = false;
            _down[hand] = pressed;
        }
        bool holding = pressed || _latched[hand];
        if (holding != _grip[hand]) _me.PlayHapticEventInHand(hand == 0 ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right, .05f, .222f, 35f);
        _grip[hand] = holding;
    }
    // Called locally on a seat/mode change, never from the per-wheel simulation.
    public void ApplyDrivingPreference()
    {
        if (Piloting && IsOwner && driveSettings) SetTransmissionMode(driveSettings.manualMode);
    }

    private void SetTransmissionMode(bool manual)
    {
        if (_manualGears == manual) return;
        _manualGears = manual;
        if (_modeCap) _modeCap.localRotation = Quaternion.Euler(0f, 0f, manual ? 180f : 0f);
        if (!IsOwner) return;
        _snapDirty = true;
        _freeCrankSpeed = _shiftWait = 0f;
        _matchForwardGear = true;
        if (manual && body.velocity.sqrMagnitude < .12f * .12f) EngageGear(1, false);
    }

    private void EngageGear(int next, bool manualShift)
    {
        if (next == _gear) return;
        // Capture actual free revs once. The clutch sheds this angular momentum as it couples.
        _freeCrankSpeed = manualShift && _gear == 1 ? _rpm * RedlineRadPerSecond : 0f;
        _gear = next;
        _snapDirty = true;
    }
    private void SampleInput()
    {
        float x = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
        _acceleratorPedal = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f;
        _brakePedal = Input.GetKey(KeyCode.S) ? 1f : 0f;
        _handbrake = Input.GetKey(KeyCode.Space) ? 1f : 0f;
        // Ease binary keys over a short throw. The physical wheel and stick already supply
        // intermediate positions, so neither needs an additional input ramp.
        float keyRate = (x == 0f || x * _keySteer < 0f ? 1.5f : 1f) / Mathf.Max(.06f, keyboardLockTime);
        _keySteer = Mathf.MoveTowards(_keySteer, x, keyRate * Time.deltaTime);
        float stickY = Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryThumbstickVertical");
        bool up = stickY > .7f, down = stickY < -.7f;
        if (_manualGears)
        {
            if (Input.GetKeyDown(KeyCode.E) || (up && !_stickUp)) EngageGear(Mathf.Min(_gear + 1, _gearSpeeds.Length - 1), true);
            if (Input.GetKeyDown(KeyCode.Q) || (down && !_stickDown)) EngageGear(Mathf.Max(_gear - 1, 0), true);
        }
        _stickUp = up; _stickDown = down;
        if (Input.GetKeyDown(KeyCode.H)) SoundHorn();
        float rightTrigger = Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryIndexTrigger");
        _acceleratorPedal = Mathf.Max(_acceleratorPedal, rightTrigger);
        _brakePedal = Mathf.Max(_brakePedal, Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryIndexTrigger"));
        float cabinTime = Time.unscaledTime;
        if (_lastCabinSample >= 0f && cabinTime - _lastCabinSample > .5f) CancelCabinControls();
        _lastCabinSample = cabinTime;
        int source = Input.GetKey(KeyCode.T) ? 3 : 0;
        int button = source == 3 ? RightingButton : 0;
        if (_vr)
        {
            if (!Utilities.IsValid(_me) || _me.isSuspended)
            {
                ClearInputs();
                return;
            }
            VRCPlayerApi.TrackingData left = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand);
            VRCPlayerApi.TrackingData right = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand);
            ReadLeftGrip(left.position, Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryHandTrigger"));
            ReadGrip(1, Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryHandTrigger"));
            int leftButton = _leverHeld ? 0 : TouchedButton(left, 1);
            int rightButton = TouchedButton(right, 2);
            if (rightButton != 0 && (_buttonSource == 2 || leftButton == 0)) { button = rightButton; source = 2; }
            else if (leftButton != 0) { button = leftButton; source = 1; }
            HoldCabinButton(button, source, cabinTime);
            if (!stickSteering)
            {
                if (_grip[0] || _grip[1]) _steer = Mathf.Clamp(_keySteer - ReadVRSteering(left, right), -1f, 1f);
                else
                {
                    _wheelHands = 0;
                    _steer = Mathf.MoveTowards(_steer, _keySteer, 3.5f * Time.deltaTime);
                }
                return;
            }
        }
        else
        {
            if (button == 0 && Input.GetMouseButton(0))
            {
                VRCPlayerApi.TrackingData head = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                if (LookingAtButton(_resetMount, head)) button = RightingButton;
                else if (LookingAtButton(_modeMount, head)) button = TransmissionButton;
                if (button != 0) source = 4;
            }
            HoldCabinButton(button, source, cabinTime);
        }
        float stick = Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryThumbstickHorizontal");
        _steer = Mathf.Clamp(_keySteer + stick, -1f, 1f);
    }

    private float ReadVRSteering(VRCPlayerApi.TrackingData left, VRCPlayerApi.TrackingData right)
    {
        if (!Utilities.IsValid(_me) || _me.isSuspended || !(_grip[0] || _grip[1]))
        {
            _wheelHands = 0;
            _wheelLastHandDistance = 0f;
            return 0f;
        }

        int hands = (_grip[0] ? 1 : 0) | (_grip[1] ? 2 : 0);
        float limit = Mathf.Max(1f, Mathf.Abs(handWheelDegrees));
        Vector3 axis = Vector3.forward;
        Quaternion controlsInverse = Quaternion.Inverse(controlsRoot.rotation);
        Quaternion leftRotation = Quaternion.identity;
        Quaternion rightRotation = Quaternion.identity;
        Vector3 leftPosition = Vector3.zero;
        Vector3 rightPosition = Vector3.zero;
        if (_grip[0])
        {
            leftRotation = controlsInverse * left.rotation;
            leftPosition = left.position;
        }
        if (_grip[1])
        {
            rightRotation = controlsInverse * right.rotation;
            rightPosition = right.position;
        }

        // Work in the car's frame: car motion and common hand translation must
        // not steer. The directed left-to-right line keeps its sign
        // even when the hands pass 180 degrees or cross over the top of the wheel.
        Vector3 handLine = Vector3.zero;
        float handDistance = 0f;
        if (hands == 3)
        {
            handLine = Vector3.ProjectOnPlane(controlsInverse * (rightPosition - leftPosition), axis);
            handDistance = handLine.magnitude;
        }

        bool sameGrip = hands == _wheelHands && Time.time - _wheelSampleTime <= 0.25f;
        if (!sameGrip)
        {
            _wheelGripInverseL = Quaternion.Inverse(leftRotation);
            _wheelGripInverseR = Quaternion.Inverse(rightRotation);
        }
        // Measure wrist orientation against a fixed grip pose. Summing the axle
        // component of successive 3D rotations would drift after pitch/yaw loops.
        leftRotation = leftRotation * _wheelGripInverseL;
        rightRotation = rightRotation * _wheelGripInverseR;

        if (_wheelHands == 0)
        {
            _wheelAngle = -_steer * limit;
        }
        else if (sameGrip)
        {
            // Blend deltas, not absolute angles, so changing grip spacing cannot
            // recenter the wheel. Ignore the line when nearly coincident/edge-on.
            const float fullDistance = .2f;
            float positionWeight = Mathf.Clamp01((Mathf.Min(handDistance, _wheelLastHandDistance)
                - fullDistance * 0.5f) / (fullDistance * 0.5f));
            float positionDelta = 0f;
            if (positionWeight > 0f)
            {
                positionDelta = Vector3.SignedAngle(_wheelLastHandLine, handLine, axis);
                // A line can flip if the hands pass through each other between
                // samples. Rebase it instead of treating that as half a turn.
                if (Mathf.Abs(positionDelta) > 90f) { positionWeight = 0f; }
            }
            float twistDelta = 0f;
            if (positionWeight < 1f)
            {
                if (_grip[0]) { twistDelta += WheelTwistDelta(_wheelLastRotationL, leftRotation, axis); }
                if (_grip[1]) { twistDelta += WheelTwistDelta(_wheelLastRotationR, rightRotation, axis); }
                twistDelta /= ((_grip[0] ? 1 : 0) + (_grip[1] ? 1 : 0));
            }
            _wheelAngle += Mathf.Lerp(twistDelta, positionDelta, positionWeight);
        }
        // Grip changes and tracking gaps only rebase the samples. Both hands own
        // the same angle, so releasing either hand cannot halve or jump the input.
        // Clamp the accumulator too: reversing at full lock responds immediately.
        _wheelAngle = Mathf.Clamp(_wheelAngle, -limit, limit);
        _wheelHands = hands;
        _wheelLastRotationL = leftRotation;
        _wheelLastRotationR = rightRotation;
        _wheelLastHandLine = handLine;
        _wheelLastHandDistance = handDistance;
        _wheelSampleTime = Time.time;
        return _wheelAngle / limit;
    }

    private float WheelTwistDelta(Quaternion previous, Quaternion current, Vector3 axis)
    {
        // Unwrap the change in twist relative to the grip pose. Quaternion signs
        // and +/-180 wrap are equivalent. A half-turn exactly perpendicular to
        // the axle has no defined twist; ignore that sample instead of flipping.
        float previousAxis = previous.x * axis.x + previous.y * axis.y + previous.z * axis.z;
        float currentAxis = current.x * axis.x + current.y * axis.y + current.z * axis.z;
        if (previousAxis * previousAxis + previous.w * previous.w < 0.000001f ||
            currentAxis * currentAxis + current.w * current.w < 0.000001f) { return 0f; }
        float previousAngle = 2f * Mathf.Atan2(previousAxis, previous.w) * Mathf.Rad2Deg;
        float currentAngle = 2f * Mathf.Atan2(currentAxis, current.w) * Mathf.Rad2Deg;
        float angle = Mathf.DeltaAngle(previousAngle, currentAngle);
        return Mathf.Abs(angle) <= 90f ? angle : 0f;
    }


    // Authoritative physics at the world timestep. A wheel has one massless contact patch.
    // Each wheel has independent rotational inertia. Its unsprung vertical mass is omitted.
    private const float RedlineRadPerSecond = 680f; // about 6,500 rpm
    private const float IdleFraction = .08f;
    private const float SlippingClutchTorque = 200f; // N m at the crank
    private float _driveTorque, _turnAngle, _omega, _gravity;
    private Quaternion _chassisRotation;
    private Vector3 _gravityVector;
    private Vector3 _chassisPosition, _up, _front;
    private void FixedUpdate()
    {
        if (!_ready) return;
        if (!IsOwner) { FollowSnapshots(); return; }
        if (_wreck)
        {
            if (TimeSince(_wreckAt) >= 10f) RespawnAt(RespawnPoint);
            return;
        }
        if (_parked)
        {
            if (body.IsSleeping() && (body.position - _parkPosition).sqrMagnitude < .0004f)
            {
                if (Time.time < _nextSupport) return;
                _nextSupport = Time.time + .22f;
                bool moved = false;
                for (int i = 0; i < 4; i++)
                {
                    if (_load[i] <= 0f) continue;
                    Transform support = _supports[i];
                    if (!support || !_surfaces[i] || !_surfaces[i].enabled || !support.gameObject.activeInHierarchy ||
                        (support.TransformPoint(_previousSurfaceLocal[i]) - _previousSurfacePoint[i]).sqrMagnitude > .0004f) moved = true;
                }
                if (!moved) return;
            }
            Wake();
        }
        // Some course voids count the fall, then rely on the vehicle's out-of-world recovery.
        if (body.position.y < -1000f) { RespawnAt(RespawnPoint); return; }
        float dt = Time.fixedDeltaTime;
        Vector3 velocity = body.velocity;
        if (!Sane(velocity, 500f) || !Sane(body.position, 100000f) || !Sane(body.angularVelocity, 150f))
        { RespawnAt(RespawnPoint); return; }
        float speed = velocity.magnitude;
        // The interpolated render Transform can still describe the previous frame during a
        // teleport or a second physics tick. Use the native body pose for every force lever arm.
        _chassisPosition = body.position; _chassisRotation = body.rotation;
        _up = _chassisRotation * Vector3.up; _front = _chassisRotation * Vector3.forward;
        _gravityVector = Physics.gravity; _gravity = _gravityVector.magnitude;
        float forwardSpeed = Vector3.Dot(velocity, _front);
        _turnAngle = SteeringAngle(forwardSpeed, Vector3.Dot(velocity, _chassisRotation * Vector3.right));
        SetRoadAngles(_turnAngle);
        _steeredWheel[0] = Quaternion.AngleAxis(_roadAngle[0], _up) * _front;
        _steeredWheel[1] = Quaternion.AngleAxis(_roadAngle[1], _up) * _front;
        _omega = 2f * Mathf.PI * suspensionHz;
        DriveTorque(dt, forwardSpeed);
        DistributeAxleTorque(dt);
        contactCount = 0;
        float serviceBrakePerSide = .5f * _brake * brakeDecelerationG * body.mass * _gravity;
        for (int i = 0; i < 4; i++)
        {
            float brakeForce = serviceBrakePerSide * (i < 2 ? frontBrakeBias : 1f - frontBrakeBias);
            if (i >= 2 && _handbrake > 0f) brakeForce = Mathf.Max(brakeForce, _handbrake * handbrakeTorque / radii[i]);
            if (!Occupied) brakeForce = Mathf.Max(brakeForce, brakeDecelerationG * _loadShare[i] * body.mass * _gravity);
            SimulateWheel(i, dt, brakeForce);
        }
        // A resting inverted chassis is supported by native body colliders, with all tyre sweeps away
        // from the ground. Let PhysX sleep instead of waking it with imperceptible drag forces.
        if (!body.IsSleeping()) ApplyAir(velocity);
        _accel = Vector3.Lerp(_accel, (velocity - _lastVelocity) / dt, .22f);
        _lastVelocity = velocity;
        _handedVelocity = velocity; _handedSpin = body.angularVelocity;
        // A stationary roof can also sleep through native body contact. Airborne vehicles cannot qualify at an apex.
        bool resting = !Occupied && !InVehicle && speed < .09f && body.angularVelocity.sqrMagnitude < .012f &&
                       (contactCount >= 2 || body.IsSleeping());
        _settle = resting ? _settle + dt : 0f;
        if (_settle > 1.25f)
        {
            _parked = true; _parkPosition = body.position; body.Sleep(); _snapDirty = true;
            StopSkids();
        }
    }
    private float SteeringAngle(float forwardSpeed, float side)
    {
        // tan(delta) = wheelbase / radius, and v² / radius is the lateral acceleration.
        // Leave steering for the working front slip angle as well as the geometric turn.
        float lateralBudget = .84f * tyreGrip * _gravity;
        float lockAngle = Mathf.Atan2(_wheelbase * lateralBudget, forwardSpeed * forwardSpeed) * Mathf.Rad2Deg
                          + 6.5f;
        // Countersteer towards the actual direction of travel when the tail steps out.
        // A rear brake turn can also use more lock. Neither changes the chassis directly.
        if (forwardSpeed < 0f) side = -side;
        float drift = Mathf.Max(0f, Mathf.Sign(_steer) * side - .12f * Mathf.Abs(forwardSpeed));
        lockAngle += Mathf.Min(22f, drift * 2.6f) + 6f * _handbrake;
        float rack = _steer * (1f + .25f * (1f - Mathf.Abs(_steer)));
        return rack * Mathf.Min(_centreLock, lockAngle);
    }
    private void SetRoadAngles(float centre)
    {
        // Both wheels turn around a common rear-axle centre at full Ackermann. Partial
        // correction retains the loaded outside front's authority in a fast corner.
        float tangent = Mathf.Tan(centre * Mathf.Deg2Rad);
        float split = AckermannShare * _trackRatio * tangent;
        _roadAngle[0] = Mathf.Atan2(tangent, 1f + split) * Mathf.Rad2Deg;
        _roadAngle[1] = Mathf.Atan2(tangent, 1f - split) * Mathf.Rad2Deg;
    }
    private void AutomaticPedalsAndGears(float dt, float roadSpeed, float axleSpeed)
    {
        // Speeds are signed metres/second along the road. A small band absorbs
        // suspension/solver motion at rest without requiring a second pedal press.
        const float stopped = .10f, pedalDeadzone = .025f;
        bool forward = _acceleratorPedal > pedalDeadzone, reverse = _brakePedal > pedalDeadzone;
        _throttle = _brake = 0f;
        _shiftWait = Mathf.Max(0f, _shiftWait - dt);
        if (reverse)
        {
            if (forward || roadSpeed > stopped || (contactCount == 0 && _gear != 0)) _brake = _brakePedal;
            else
            {
                EngageGear(0, false);
                _throttle = _brakePedal;
                return;
            }
        }
        else if (forward)
        {
            if (roadSpeed < -stopped || (contactCount == 0 && _gear == 0)) _brake = _acceleratorPedal;
            else
            {
                if (_gear == 0) { EngageGear(2, false); _matchForwardGear = true; }
                _throttle = _acceleratorPedal;
            }
        }
        if (_gear == 0) return;

        // Each ratio's road-speed ceiling corresponds to the same crank redline.
        // Part throttle shifts earlier. At full pedal the upshift precedes the .93 limiter.
        float upFraction = Mathf.Lerp(.66f, .92f, _throttle);
        float speed = Mathf.Max(0f, roadSpeed);
        if (_matchForwardGear || _gear == 1)
        {
            int suitable = 2;
            while (suitable < _gearSpeeds.Length - 1 && speed >= upFraction * _gearSpeeds[suitable]) suitable++;
            EngageGear(suitable, false);
            _matchForwardGear = false;
            _shiftWait = .25f;
        }
        if (contactCount == 0 || _shiftWait > 0f) return;
        // A little driven-wheel slip can advance a shift. A spinning or locked
        // tyre cannot walk the gearbox through its ratios independently of travel.
        float shiftSpeed = Mathf.Clamp(axleSpeed, speed, speed * 1.05f + .20f);
        int next = _gear;
        if (_throttle > pedalDeadzone && _gear < _gearSpeeds.Length - 1 && shiftSpeed >= upFraction * _gearSpeeds[_gear]) next++;
        else if (_gear > 2 && speed < Mathf.Lerp(.44f, .76f, _throttle) * _gearSpeeds[_gear - 1]) next--;
        if (next != _gear)
        {
            EngageGear(next, false);
            _shiftWait = .32f;
        }
    }

    private void DriveTorque(float dt, float forwardSpeed)
    {
        float radius = .5f * (radii[2] + radii[3]);
        int wheels = 0;
        float axleSpeed = 0f, patchSpeed = 0f;
        for (int i = 2; i < 4; i++)
        {
            if (!_spinReady[i]) continue;
            axleSpeed += _treadSpeed[i];
            patchSpeed += _load[i] > 0f ? _rollingSpeed[i] : forwardSpeed;
            wheels++;
        }
        axleSpeed = wheels > 0 ? axleSpeed / wheels : forwardSpeed;
        float roadSpeed = wheels > 0 ? patchSpeed / wheels : forwardSpeed;
        if (Piloting)
        {
            if (_manualGears) { _throttle = _acceleratorPedal; _brake = _brakePedal; }
            else AutomaticPedalsAndGears(dt, roadSpeed, axleSpeed);
        }
        float rearSpeed = Mathf.Max(0f, _gear == 0 ? -axleSpeed : axleSpeed);
        float top = _gearSpeeds[_gear];
        // In gear the axle sets RPM while the clutch is engaged. During a slipping
        // launch the crank can run faster. Neutral lets the driver rev freely.
        float target = _gear == 1 ? _throttle : Mathf.Clamp01(Mathf.Max(rearSpeed / top, _freeCrankSpeed / RedlineRadPerSecond));
        _rpm = Mathf.MoveTowards(_rpm, Occupied ? Mathf.Max(IdleFraction, target) : 0f, dt * (target > _rpm ? 3.4f : 1.5f));
        _driveTorque = 0f;
        if (!Piloting || _gear == 1 || _fuel <= 0f) return;

        // The ratios put each gear's road-speed limit at the same crank redline.
        // Torque builds from idle, plateaus in the midrange, then falls as P / omega.
        float ratio = RedlineRadPerSecond * radius / top;
        float coupledSpeed = (rearSpeed / top) * RedlineRadPerSecond;
        float crankSpeed = Mathf.Max(coupledSpeed, _freeCrankSpeed);
        float revFraction = crankSpeed / RedlineRadPerSecond;
        float filling = Mathf.SmoothStep(.56f, 1f, Mathf.InverseLerp(IdleFraction, .50f, revFraction));
        float engineTorque = filling * enginePowerKW * 1000f / Mathf.Max(.84f * RedlineRadPerSecond, crankSpeed);
        float axleTorque = _throttle * Mathf.Min(firstGearTorque, engineTorque * ratio);
        float limiter = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.93f * top, top, rearSpeed));
        axleTorque *= limiter;

        // During a neutral drop the slipping clutch transmits the flywheel's finite
        // angular momentum I * deltaOmega (N m s). Its holding torque limits the rate.
        // Once shaft speeds match there is no further stored torque.
        float lockSpeed = Mathf.Max(coupledSpeed, IdleFraction * RedlineRadPerSecond); // clutch unloads at idle
        if (_freeCrankSpeed > 0f && flywheelInertia > 0f)
        {
            float motor = axleTorque / ratio;
            float excessSpeed = Mathf.Max(0f, _freeCrankSpeed - lockSpeed);
            float transmitted = Mathf.Min(SlippingClutchTorque, motor + flywheelInertia * excessSpeed / dt);
            _freeCrankSpeed = Mathf.Min(RedlineRadPerSecond, _freeCrankSpeed + (motor - transmitted) * dt / flywheelInertia);
            axleTorque = transmitted * ratio;
            // A spinning wheel can briefly outrun the slipping clutch. Preserve the
            // remaining flywheel momentum until the rolling vehicle catches the crank.
            if (_gear == 0) roadSpeed = -roadSpeed;
            if (_freeCrankSpeed <= Mathf.Max(IdleFraction * RedlineRadPerSecond, roadSpeed * ratio / radius) + .01f)
                _freeCrankSpeed = 0f;
        }
        // The power map gives net driving torque. On a closed throttle or fuel cut, engine
        // friction takes torque out of the coupled axle. The clutch unloads at idle.
        float overrun = Mathf.InverseLerp(IdleFraction, 1f, coupledSpeed / RedlineRadPerSecond);
        float fuelCut = 1f - Mathf.Min(1f, 8f * _throttle) * limiter;
        float dragTorque = .12f * enginePowerKW * 1000f / RedlineRadPerSecond;
        axleTorque -= fuelCut * overrun * dragTorque * ratio;
        _driveTorque = _gear == 0 ? -axleTorque : axleTorque;
        _fuel = Mathf.Max(0f, _fuel - dt * (0.16f + 1.84f * _throttle));
    }
    private void DistributeAxleTorque(float dt)
    {
        float halfTorque = .5f * _driveTorque;
        float transfer = 0f;
        if (differentialBias > 0f && _spinReady[2] && _spinReady[3])
        {
            // Viscous coupling resists the difference in rear angular speeds. The implicit
            // step cannot reverse that difference. Equal and opposite torques conserve axle torque.
            const float coupling = 12f; // N m per rad/s of differential speed
            float left = radii[2], right = radii[3];
            float deltaOmega = _treadSpeed[3] / right - _treadSpeed[2] / left;
            // The coupling still resists axle-speed difference while the engine coasts
            // or cuts fuel at redline. Its rating is fixed at the wheels (N m).
            float maximum = .5f * firstGearTorque * differentialBias;
            transfer = Mathf.Clamp(coupling * deltaOmega / (1f + coupling * dt * _rearInverseInertia), -maximum, maximum);
        }
        _driveAtTread[2] = (halfTorque + transfer) / radii[2];
        _driveAtTread[3] = (halfTorque - transfer) / radii[3];
    }
    private void LoseWheel(int i)
    {
        _load[i] = _skid[i] = _sliding[i] = 0f; _lastContactLength[i] = extension; _hubTravel[i] = extension; _surfaces[i] = null; _supports[i] = null;
    }
    private void InvalidateContacts()
    {
        contactCount = 0;
        for (int i = 0; i < 4; i++) { LoseWheel(i); _spinReady[i] = false; _treadSpeed[i] = _rollingSpeed[i] = 0f; }
        _lastVelocity = body.velocity; _accel = Vector3.zero;
    }
    private void FreeWheel(int i, float dt, float wheelBrake)
    {
        _skid[i] = _sliding[i] = 0f;
        if (!_spinReady[i])
        {
            _treadSpeed[i] = Vector3.Dot(_lastVelocity, _front);
            _spinReady[i] = true;
        }
        float step = dt / (i < 2 ? FrontRotatingMass : RearRotatingMass);
        _treadSpeed[i] = Mathf.MoveTowards(_treadSpeed[i] + _driveAtTread[i] * step, 0f, wheelBrake * step);
    }
    private bool FindWheelContact(int i, Vector3 axle, out RaycastHit hit, out float length)
    {
        Vector3 mount = _chassisPosition + _chassisRotation * mounts[i];
        float radius = radii[i];
        // The steering pivots in this model are outboard of the centres of the tyre meshes.
        float inset = i < 2 ? .095f : .123f;
        mount += axle * ((i & 1) == 0 ? inset : -inset);
        // The rolling radius meets steps early. Reject the sides of the spherical sweep
        // outside the real tread. At a shelf or steep cross-slope query the narrower sole.
        float halfWidth = i < 2 ? .147f : .184f;
        length = extension;
        hit = new RaycastHit();
        float sole = radius;
        for (int pass = 0; pass < 2; pass++)
        {
            // Initial overlaps have no usable contact point. Start the narrow retry higher
            // to recover from bottoming. Native hull colliders resolve deeper penetration.
            float headroom = pass == 0 ? .12f : .12f + radius;
            Vector3 origin = mount + _up * (headroom + sole);
            int n = Physics.SphereCastNonAlloc(origin, sole, -_up, _hits, headroom + radius + extension,
                                               roadLayers, QueryTriggerInteraction.Ignore);
            float rejected = extension;
            for (int j = 0; j < n; j++)
            {
                RaycastHit candidate = _hits[j];
                if (candidate.rigidbody == body) continue;
                if (candidate.distance <= .00001f) { rejected = -float.MaxValue; continue; }
                if (Vector3.Dot(candidate.normal, _up) < .42f) continue;
                float at = candidate.distance - headroom - radius;
                if (at >= length) continue;
                if (pass == 0 && Mathf.Abs(Vector3.Dot(candidate.point - mount, axle)) > halfWidth)
                {
                    rejected = Mathf.Min(rejected, at);
                    continue;
                }
                length = at; hit = candidate;
            }
            if (rejected >= length) break;
            sole = halfWidth;
        }
        return length < extension;
    }
    private void SimulateWheel(int i, float dt, float wheelBrake)
    {
        Vector3 heading = i < 2 ? _steeredWheel[i] : _front;
        Vector3 axle = Vector3.Cross(_up, heading);
        RaycastHit hit;
        float length;
        if (!FindWheelContact(i, axle, out hit, out length))
        {
            LoseWheel(i);
            FreeWheel(i, dt, wheelBrake);
            return;
        }
        Vector3 point = hit.point, normal = hit.normal;
        float cosine = Vector3.Dot(normal, _up);
        Collider surface = hit.collider;
        Transform support = surface.transform;
        Vector3 surfaceVelocity = Vector3.zero;
        Rigidbody other = hit.rigidbody;
        bool same = _surfaces[i] == surface;
        // PhysX reports the velocity at this exact patch, including the angular
        // motion of kinematic roads driven by MoveRotation.
        if (other) surfaceVelocity = other.GetPointVelocity(point);
        else if (same)
        {
            // Older animated scenery without a body only supplies successive poses.
            Vector3 displacement = support.TransformPoint(_previousSurfaceLocal[i]) - _previousSurfacePoint[i];
            if (displacement.sqrMagnitude < 2.25f) surfaceVelocity = displacement / dt;
        }
        bool wasSupported = _load[i] > 0f;
        _supports[i] = support; _surfaces[i] = surface;
        _previousSurfaceLocal[i] = support.InverseTransformPoint(point); _previousSurfacePoint[i] = point;
        Vector3 relative = body.GetPointVelocity(point) - surfaceVelocity;
        float sprungMass = _loadShare[i] * body.mass;
        float compression = extension - length;
        // k = m*w^2 [N/m]. The long ride spring lets the outside wheels take a set in
        // corners. A quadratic bump rubber progressively supports the last part of the stroke.
        float designWeight = sprungMass * _gravity;
        const float bumpStiffness = 8.5f;
        float stroke = Mathf.Min(compression, extension + .06f);
        float bump = Mathf.Max(0f, stroke / extension - .42f);
        float spring = sprungMass * _omega * _omega * (stroke + extension * bumpStiffness * bump * bump);
        // Compression valving lets the chassis take a set. On extension the critical
        // damping follows the slope of the progressive spring force above. This
        // dissipates the extra energy stored in the bump rubber after a hard landing.
        float shaftSpeed = -Vector3.Dot(relative, normal) / cosine;
        // The sweep normal rotates as the tread rolls around an edge. Its current
        // slope only applies to part of this tick. On a continuous plane, including
        // a pitched landing, the full relative point velocity is the shaft velocity.
        if (wasSupported && shaftSpeed > 0f && cosine < .999f &&
            Vector3.Dot(_lastContactNormal[i], normal) < .99995f)
        {
            float measured = Mathf.Max(0f, (_lastContactLength[i] - length) / dt);
            float vertical = Mathf.Max(0f, -Vector3.Dot(relative, _up));
            float arcRise = radii[i] * (1f - cosine);
            shaftSpeed = Mathf.Min(shaftSpeed, Mathf.Min(measured, vertical + arcRise / dt));
        }
        _lastContactLength[i] = length;
        _lastContactNormal[i] = normal;
        float damperRatio = shaftSpeed >= 0f
            ? dampingRatio * (.85f + .63f * Mathf.Clamp01((shaftSpeed - 1f) * .27f))
            : reboundDampingRatio * Mathf.Sqrt(1f + 2f * bumpStiffness * bump);
        float damping = 2f * damperRatio * sprungMass * _omega * shaftSpeed;
        float load = Mathf.Clamp((spring + damping) / cosine, 0f, 10f * designWeight);
        _load[i] = load; _hubTravel[i] = Mathf.Clamp(length, 0f, extension);
        if (load <= 0f) { FreeWheel(i, dt, wheelBrake); return; }
        contactCount++;

        // The tyre rolls in its wheel plane. Its intersection with the surface is
        // the contact tangent even when an oblique bank pitches one wheel first.
        // The strut-facing contact test keeps axle and normal safely nonparallel.
        Vector3 along = Vector3.Cross(axle, normal).normalized;
        Vector3 across = Vector3.Cross(normal, along);
        float u = Vector3.Dot(relative, along), v = Vector3.Dot(relative, across);
        _rollingSpeed[i] = u;
        if (!_spinReady[i]) { _treadSpeed[i] = u; _spinReady[i] = true; }
        float limit = tyreGrip * load;
        float brake = i < 2 ? _brake : Mathf.Max(_brake, _handbrake);
        float hold = Mathf.Max(brake, Occupied ? 0f : 1f);
        float stopTime = Mathf.Max(dt, .045f);
        // Force demand opposes patch slip. At tiny velocities the mass/time cap prevents a brake
        // impulse from reversing a wheel. Static friction counters projected gravity at a held stop.
        float gravAlong = Vector3.Dot(_gravityVector, along);
        float gravAcross = Vector3.Dot(_gravityVector, across);
        float quiet = Mathf.Clamp01(1f - Mathf.Abs(u) / .45f);
        float rolling = .018f * load;
        float brakeLimit = rolling + wheelBrake;
        float drive = _driveAtTread[i];
        float wheelMass = i < 2 ? FrontRotatingMass : RearRotatingMass;
        float brakeDemand = sprungMass * (u / stopTime + gravAlong * quiet * hold) + wheelMass * _treadSpeed[i] / stopTime + drive;
        float signedBrake = Mathf.Clamp(brakeDemand, -brakeLimit, brakeLimit);
        float absU = Mathf.Abs(u);
        float treadSlip = _treadSpeed[i] - u; // m/s, signed in the steered contact frame
        // Fx = longitudinal stiffness * slip ratio. Solve for the end-of-step slip
        // including tyre reaction and chassis acceleration. Near rest use the rolling
        // constraint directly, so a change of direction does not divide by road speed.
        const float longitudinalStiffness = 29f; // d(Fx/Fz) per unit slip
        float slipSpeed = Mathf.Max(0f, absU - 1f);
        float compliance = wheelMass * slipSpeed / (dt * longitudinalStiffness * load);
        float fx = (drive - signedBrake + wheelMass * treadSlip / dt) / (1f + wheelMass / sprungMass + compliance);
        float stiffness = i < 2 ? 14.5f : 15.5f; // cornering stiffness / normal load, per radian
        float lateralGain = Mathf.Min(stiffness * load / Mathf.Max(1f, absU), sprungMass / Mathf.Max(2f * dt, .035f));
        float fy = -v * lateralGain - sprungMass * gravAcross * quiet * Mathf.Clamp01(1f - Mathf.Abs(v));
        // A single friction ellipse allocates the available load to BOTH tyre directions.
        // Lateral capacity rises sublinearly with load. This lets the outside tyre
        // scrub before a sharp turn trips the chassis over its contact patch.
        float excessLoad = Mathf.Max(0f, load / Mathf.Max(.001f, designWeight) - 1f);
        float latRatio = Mathf.Max(.68f, 1f / (1f + (i < 2 ? .36f : 0.24f) * excessLoad));
        if (i >= 2 && _handbrake > 0f && handbrakeSlide > 0f)
        {
            float lockFraction = Mathf.Clamp01((absU - Mathf.Sign(u) * _treadSpeed[i]) / Mathf.Max(2f, absU));
            latRatio *= 1f - handbrakeSlide * _handbrake * lockFraction;
        }
        // Combined tread sliding reduces peak grip gently. Relax this loss over a
        // short rolling distance. The steering force itself still responds on the first tick.
        float reference = Mathf.Max(3f, Mathf.Max(absU, Mathf.Abs(_treadSpeed[i])));
        float slipSquared = v * v + treadSlip * treadSlip;
        float referenceSquared = reference * reference;
        if (slipSquared > .0324f * referenceSquared || _sliding[i] > .0001f)
        {
            // Loss begins at 18% slip and reaches 12% at 58% slip.
            float fraction = Mathf.InverseLerp(.0324f, .3364f, slipSquared / referenceSquared);
            float target = Mathf.SmoothStep(0f, 1f, fraction);
            float distance = reference * dt;
            _sliding[i] += (target - _sliding[i]) * (distance / (.42f + distance));
            limit *= 1f - .12f * _sliding[i];
        }
        float wanted = Mathf.Sqrt(fx * fx + fy * fy / Mathf.Max(.0025f, latRatio * latRatio));
        // Linear adhesion through ordinary driving, then a smooth shoulder into the
        // friction ellipse. The slope is one at the join and reaches zero at full grip.
        float demand = wanted / Mathf.Max(.001f, limit);
        float scale = 1f;
        if (demand > .78f)
        {
            float shoulder = Mathf.Max(0f, 1.22f - demand);
            float delivered = 1f - shoulder * shoulder / .88f;
            scale = delivered / demand;
        }
        Vector3 force = normal * load + (along * fx + across * fy) * scale;
        body.AddForceAtPosition(force, point, ForceMode.Force);
        if (other && !other.isKinematic) other.AddForceAtPosition(-force, point, ForceMode.Force);
        // Reaction torque = -Fx*r. Solve the brake against the residual rotation
        // so a held pad can lock a wheel but cannot spin it backwards.
        float freeTread = _treadSpeed[i] + (drive - fx * scale) * dt / wheelMass;
        _treadSpeed[i] = Mathf.MoveTowards(freeTread, 0f, brakeLimit * dt / wheelMass);
        float sideScrub = Mathf.Abs(v) - .145f * absU;
        float spinScrub = Mathf.Abs(_treadSpeed[i] - u) - .085f * absU;
        float rubbing = Mathf.Max(sideScrub, spinScrub);
        float severity = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.65f, 4.2f, rubbing));
        float loadWeight = Mathf.Clamp01(load / (.60f * designWeight));
        severity *= loadWeight * Mathf.Clamp01(demand * scale / .76f);
        _skid[i] += (severity - _skid[i]) * (dt / (dt + (severity > _skid[i] ? .12f : .17f)));
    }
    private void ApplyAir(Vector3 velocity)
    {
        // Air-relative speed in m/s. Cd*A is m^2. Drag always removes energy relative to the air.
        Vector3 air = velocity - windVelocity;
        float squared = air.sqrMagnitude;
        if (squared < .0001f) return;
        float speed = Mathf.Sqrt(squared);
        Vector3 force = -.5f * airDensity * dragArea * speed * air;
        // Symmetric underslung foil, effective area Cl*A. Dynamic pressure uses only fore/aft
        // velocity. Lift is perpendicular to flow, zero for crossflow, and applied at the mass centre.
        float axial = Vector3.Dot(air, _front);
        Vector3 liftDirection = -_up + air * (Vector3.Dot(_up, air) / squared);
        force += .5f * airDensity * downforceArea * axial * axial * liftDirection;
        body.AddForce(force, ForceMode.Force);
    }
    private void Wake()
    {
        _settle = 0f;
        if (!IsOwner || !body || _wreck) return;
        if (_parked) { _parked = false; _restDrawn = false; _snapDirty = true; InvalidateContacts(); }
        body.WakeUp();
    }


    // Networking. Manual snapshots are the only movement stream. Millisecond differences below
    // wrap naturally across the signed server clock boundary (all sample intervals are short).
    private float TimeSince(int stamp) { return (Networking.GetServerTimeInMilliseconds() - stamp) * .001f; }
    private bool _hasPeers;
    private float _requestAt;
    private void Publish()
    {
        if (!_hasPeers || Time.time < _nextSend || ((_parked || _wreck) && !_snapDirty)) return;
        if ((_sentPending && Time.time - _requestAt < 1.4f) || Networking.IsClogged) return;
        _sentPending = true; _requestAt = Time.time; _nextSend = Time.time + snapshotInterval;
        if (collectNetworkCounters) serializationsRequested++;
        RequestSerialization();
    }
    public override void OnPreSerialization()
    {
        if (!_ready || !IsOwner || !Utilities.IsValid(_me)) return;
        netTime = Networking.GetServerTimeInMilliseconds(); netWriter = _me.playerId; netEpoch = _epoch;
        netPosition = body.position; netRotation = body.rotation;
        netVelocity = _parked || _wreck ? Vector3.zero : body.velocity;
        netSpin = _parked || _wreck ? Vector3.zero : body.angularVelocity;
        netRunStart = _runStart; netRunElapsed = _runElapsed;
        // Eight gear values leave five bits for a persistent respawn revision.
        // Passengers can distinguish a pad teleport from a handoff or a righting manoeuvre.
        netDriver = _driver; netGear = (byte)((_respawnRevision << 3) | _gear); netMark = _mark;
        netPower = (byte)Mathf.RoundToInt(255f * _rpm);
        // Cockpit wheel and physical centre rack need different angles during a slide.
        int handWheel = Mathf.RoundToInt(127f * _steer) + 128;
        int rack = Mathf.RoundToInt(127f * _turnAngle / steeringDegrees) + 128;
        netSteer = (ushort)(handWheel | (rack << 8));
        netFlags = (byte)((_parked ? 1 : 0) | (_wreck ? 2 : 0) | (contactCount > 0 ? 4 : 0) | (_brake > .05f ? 8 : 0) | (_handbrake > .05f ? 16 : 0)
            | (_pressedButton == RightingButton ? 32 : 0) | (_manualGears ? 64 : 0) | (_pressedButton == TransmissionButton ? 128 : 0));
        // One byte per wheel records the hub position through its full stroke.
        int travel = 0, tyres = 0, treads = 0;
        for (int i = 0; i < 4; i++)
        {
            int shift = 8 * i;
            travel |= Mathf.RoundToInt(255f * Mathf.Clamp01(_hubTravel[i] / extension)) << shift;
            // Each nibble is 0 in air or 1..15 for loaded tread from silent to full skid.
            int slip = !_wreck && _load[i] > 0f ? 1 + (_parked ? 0 : Mathf.RoundToInt(14f * _skid[i])) : 0;
            tyres |= slip << (4 * i);
            int speed = _parked || _wreck ? 0 : Mathf.Clamp(Mathf.RoundToInt(_treadSpeed[i] * 1.6f), -127, 127);
            treads |= (speed + 128) << shift;
        }
        netWheelTravel = travel; netTyreSlip = (ushort)tyres; netTread = treads;
        netWreckTime = _wreckAt;
        netHealth = (byte)Mathf.Clamp(Mathf.RoundToInt(_health * .425f), 0, 255);
        netFuel = (byte)Mathf.Clamp(Mathf.RoundToInt(_fuel * (255f / 1800f)), 0, 255);
        _snapDirty = false;
    }
    public override void OnPostSerialization(SerializationResult result)
    {
        _sentPending = false;
        if (!result.success) { _snapDirty = true; _nextSend = Time.time + .16f; }
        else if (collectNetworkCounters) { serializationsSent++; serializedBytes += result.byteCount; }
    }
    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        _hasPeers = VRCPlayerApi.GetPlayerCount() > 1;
        if (IsOwner) { _sentPending = false; _snapDirty = true; }
    }
    private bool Sane(Vector3 v, float maximum) { return v.sqrMagnitude <= maximum * maximum; }
    public override void OnDeserialization()
    {
        if (!_ready || IsOwner) return;
        VRCPlayerApi owner = Networking.GetOwner(gameObject);
        if (!Utilities.IsValid(owner) || netWriter != owner.playerId || !Sane(netPosition, 100000f) ||
            !Sane(netVelocity, 500f) || !Sane(netSpin, 150f)) return;
        float q = Quaternion.Dot(netRotation, netRotation);
        if (!(q > .95f && q < 1.05f)) return;
        // Pose history is discarded on hide/handoff. Keep an independent ordering
        // fence so replaying an obsolete generation cannot replace the driver's clock.
        int stampAdvance = netTime - _lastPacketTime;
        if (_acceptedPacket && netWriter == _lastPacketWriter &&
            (netEpoch - _lastPacketEpoch < 0 || (netEpoch == _lastPacketEpoch && (stampAdvance < 0 || (stampAdvance == 0 && _history > 0))))) return;
        int respawnRevision = netGear >> 3;
        // A late joiner's first packet establishes a baseline. A delayed packet from
        // before boarding must also preserve the passenger's own approach on foot.
        if (_acceptedPacket && respawnRevision != _respawnRevision && InVehicle &&
            _latestSeatInterval >= 0 && netTime - _enteredAt[_latestSeatInterval] >= 0 && runStatistics)
            runStatistics.RestartRoomApproach();
        _respawnRevision = respawnRevision;
        _acceptedPacket = true;
        _lastPacketTime = netTime; _lastPacketEpoch = netEpoch; _lastPacketWriter = netWriter;
        bool discontinuity = _history == 0 || netWriter != _writer || netEpoch != _epoch;
        bool newWreck = (netFlags & 2) != 0;
        if (newWreck && !_wreck) ShowWreck(netWreckTime);
        if (!newWreck && _wreck) instruments.SetBool("dead", false);
        _wreck = newWreck; _wreckAt = netWreckTime;
        _parked = (netFlags & 1) != 0;
        // A station notification can overtake the previous driver's last movement packet.
        if (netDriver == _driver || ((_stationPilot < 0 || netDriver == _stationPilot) &&
            (!_sawStationChange || netTime - _stationChangeTime >= 0)))
        {
            SetDriver(netDriver);
            if (_driver > 0 && netRunElapsed >= NoRun &&
                !(_runStart == netRunStart && _runElapsed >= 0 && netRunElapsed == Running))
            {
                _runStart = netRunStart; _runElapsed = netRunElapsed;
            }
        }
        _gear = Mathf.Min(netGear & 7, _gearSpeeds.Length - 1);
        _steer = ((netSteer & 255) - 128) / 127f; _rpm = netPower / 255f;
        _throttle = _rpm; _brake = (netFlags & 8) != 0 ? 1f : 0f; _handbrake = (netFlags & 16) != 0 ? 1f : 0f;
        SetTransmissionMode((netFlags & 64) != 0);
        ShowPressedButton((netFlags & 32) != 0 ? RightingButton : (netFlags & 128) != 0 ? TransmissionButton : 0);
        _fuel = netFuel * (1800f / 255f); _health = netHealth / .425f;
        if (!_hasWreckPresentation || netTime - _wreckPresentedAt >= 0)
            PresentHullDamage(_wreck ? 600f : _health);
        // Display the same horizontal G measurement from velocity history on observers.
        // Never differentiate across a teleport, handoff or long packet gap.
        int sampleMs = netTime - _stamps[_head];
        if (discontinuity || _parked || sampleMs <= 0 || sampleMs > 300) _accel = Vector3.zero;
        else _accel = Vector3.Lerp(_accel, (netVelocity - _velocities[_head]) * (1000f / sampleMs),
            Mathf.Clamp01(sampleMs * .009f));
        _epoch = netEpoch; _writer = netWriter;
        _mark = netMark;
        RespawnPoint = courseMarks != null && _mark >= 0 && _mark < courseMarks.Length ? courseMarks[_mark] : null;
        if (discontinuity)
        {
            _history = 0; body.position = netPosition; body.rotation = netRotation;
            _remoteOffset = Vector3.zero; _remoteTurn = Quaternion.identity;
        }
        else if (!_parked && netTime - _stamps[_head] > 240)
        {
            // Reconnect to a delayed stream without jumping from the end of capped extrapolation.
            // For an actual respawn the epoch branch above snaps immediately.
            Vector3 projected = netPosition - netVelocity * Mathf.Clamp(interpolationDelay - TimeSince(netTime), 0f, interpolationDelay);
            _remoteOffset = Vector3.ClampMagnitude(body.position - projected, 8f);
            _remoteTurn = body.rotation * Quaternion.Inverse(netRotation);
        }
        _head = (_head + 1) % 4;
        _positions[_head] = netPosition; _rotations[_head] = netRotation; _velocities[_head] = netVelocity;
        _wheelFrames[_head] = new Vector4(netWheelTravel & 255, (netWheelTravel >> 8) & 255,
            (netWheelTravel >> 16) & 255, (netWheelTravel >> 24) & 255) * (extension / 255f);
        Vector4 skid = Vector4.zero, tread = Vector4.zero;
        int contactMask = 0;
        for (int i = 0; i < 4; i++)
        {
            int sample = (netTyreSlip >> (4 * i)) & 15;
            if (sample != 0) contactMask |= 1 << i;
            skid[i] = Mathf.Max(0, sample - 1) / 14f;
            tread[i] = (((netTread >> (8 * i)) & 255) - 128) * .625f;
        }
        _skidFrames[_head] = skid; _treadFrames[_head] = tread; _contactMasks[_head] = contactMask;
        _rackFrames[_head] = (((netSteer >> 8) & 255) - 128) * (steeringDegrees / 127f);
        if (discontinuity)
        {
            _remoteWheelTravel = _wheelFrames[_head]; _remoteTread = tread;
            _remoteSkid = skid; SetRemoteContacts(contactMask); SetRoadAngles(_rackFrames[_head]);
        }
        if (_parked) _restDrawn = false;
        _spins[_head] = netSpin; _stamps[_head] = netTime; _history = Mathf.Min(4, _history + 1);
        _handedVelocity = netVelocity; _handedSpin = netSpin; _remoteSettled = false;
    }
    private void SetRemoteContacts(int mask)
    {
        _remoteContactMask = mask;
        contactCount = (mask & 1) + ((mask >> 1) & 1) + ((mask >> 2) & 1) + ((mask >> 3) & 1);
    }
    private Vector3 _remoteOffset;
    private Quaternion _remoteTurn = Quaternion.identity;
    private bool _remoteSettled;
    private void FollowSnapshots()
    {
        if (_history == 0 || _remoteSettled) return;
        int target = Networking.GetServerTimeInMilliseconds() - Mathf.RoundToInt(interpolationDelay * 1000f);
        int newer = _head;
        Vector3 position = _positions[newer]; Quaternion rotation = _rotations[newer];
        Vector4 wheelTravel = _wheelFrames[newer], tread = _treadFrames[newer], skid = _skidFrames[newer];
        float rack = _rackFrames[newer];
        int contactMask = _contactMasks[newer];
        float extra = Mathf.Clamp((target - _stamps[newer]) * .001f, 0f, .16f);
        if (target - _stamps[newer] >= 0)
        {
            position += _velocities[newer] * extra;
            skid *= 1f - Mathf.InverseLerp(160f, 420f, target - _stamps[newer]);
            Vector3 spin = _spins[newer];
            if (spin.sqrMagnitude > .0001f) rotation = Quaternion.AngleAxis(spin.magnitude * extra * Mathf.Rad2Deg, spin.normalized) * rotation;
            if (_parked || _wreck) { _remoteSettled = true; _remoteOffset = Vector3.zero; _remoteTurn = Quaternion.identity; }
        }
        else
        {
            for (int i = 1; i < _history; i++)
            {
                int older = (newer + 3) % 4;
                float f = Mathf.Clamp01((float)(target - _stamps[older]) / Mathf.Max(1, _stamps[newer] - _stamps[older]));
                position = Vector3.Lerp(_positions[older], _positions[newer], f);
                rotation = Quaternion.Slerp(_rotations[older], _rotations[newer], f);
                wheelTravel = Vector4.Lerp(_wheelFrames[older], _wheelFrames[newer], f);
                tread = Vector4.Lerp(_treadFrames[older], _treadFrames[newer], f);
                skid = Vector4.Lerp(_skidFrames[older], _skidFrames[newer], f);
                rack = Mathf.Lerp(_rackFrames[older], _rackFrames[newer], f);
                contactMask = _contactMasks[f < .5f ? older : newer];
                if (target - _stamps[older] >= 0) break;
                newer = older;
            }
        }
        _remoteWheelTravel = wheelTravel; _remoteTread = tread;
        SetRemoteContacts(contactMask); _remoteSkid = skid; SetRoadAngles(rack);
        float decay = Mathf.Exp(-14f * Time.fixedDeltaTime);
        _remoteOffset *= decay; _remoteTurn = Quaternion.Slerp(Quaternion.identity, _remoteTurn, decay);
        body.MovePosition(position + _remoteOffset); body.MoveRotation(_remoteTurn * rotation);
    }

    // World interactions, collisions and discontinuous movement
    private void OnCollisionEnter(Collision hit)
    {
        if (!_ready || !IsOwner || _wreck) return;
        Wake();
        if (Time.time < _lastImpact || hit.impulse.sqrMagnitude < .0001f) return;
        Rigidbody other = hit.rigidbody;
        float speed = 0f;
        for (int i = 0; i < hit.contactCount; i++)
        {
            ContactPoint contact = hit.GetContact(i);
            if (contact.separation > .025f) continue;
            // On this chassis callback the normal points into the chassis, and the
            // reported relative linear velocity is positive along it during approach.
            Vector3 closing = hit.relativeVelocity;
            if (other && other.isKinematic)
            {
                // The centre of a rotating road can be stationary while its rim is moving.
                // Use our incoming velocity from FixedUpdate, before the collision impulse.
                closing = other.GetPointVelocity(contact.point) - _handedVelocity
                    - Vector3.Cross(_handedSpin, contact.point - body.worldCenterOfMass);
            }
            speed = Mathf.Max(speed, Vector3.Dot(closing, contact.normal));
        }
        if (speed > 1f)
        {
            _lastImpact = Time.time + .25f;
            if (speed >= 2f)
            {
                // Quarter-metres/second gives all listeners the same impact and gain in one byte.
                byte impactSpeed = (byte)Mathf.FloorToInt(Mathf.Min(255f, speed * 4f));
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(ImpactSound), impactSpeed);
            }
            if (speed > 10f && !Unavailable)
            {
                float damage = 600f * Mathf.InverseLerp(10f, 100f, speed);
                int cause = damage >= _health ? ImpactCause(hit.collider) : FINISHED.OtherWreck;
                ApplyDamage(damage, cause);
            }
        }
    }
    // A lethal hull impact can precede the trap's trigger. Identify its room once while the collider is available.
    private int ImpactCause(Collider surface)
    {
        if (surface.GetComponentInParent<Boulder>() || surface.GetComponentInParent<LocalBoulderRunOnce>()) return FINISHED.BoulderWreck;
        TimeSyncdMovingPlatform press = surface.GetComponentInParent<TimeSyncdMovingPlatform>();
        if (press && press.m_CrushVehicles) return FINISHED.PressWreck;
        TimeSyncRotatingPivot axe = surface.GetComponentInParent<TimeSyncRotatingPivot>();
        return axe && axe.m_CuttingEdges != null && axe.m_CuttingEdges.Length > 0 ? FINISHED.AxeWreck : FINISHED.OtherWreck;
    }
    [NetworkCallable] public void ImpactSound(byte impactSpeed)
    {
        if (impactSpeed < 8) return;
        float closingSpeed = impactSpeed * .25f;
        AudioSource sound = closingSpeed >= 25f ? bigCrash : closingSpeed >= 8f ? mediumCrash : smallCrash;
        if (!sound || !sound.clip) return;
        float strength = Mathf.Sqrt(Mathf.InverseLerp(2f, 36f, closingSpeed));
        sound.PlayOneShot(sound.clip, Mathf.Lerp(.22f, 1f, strength));
    }
    private void SoundHorn() { SendCustomNetworkEvent(NetworkEventTarget.All, nameof(PlayHorn)); }
    [NetworkCallable] public void PlayHorn() { if (horn) horn.Play(); }
    public void ReportOccupiedFall(int kind)
    {
        if (!IsOwner || kind < FINISHED.PlateFall || kind > FINISHED.OtherFall) return;
        if (_lastFallRoom == kind && Time.time - _lastFallReport < .65f) return;
        _lastFallRoom = kind; _lastFallReport = Time.time;
        int stamp = Networking.GetServerTimeInMilliseconds();
        if (InVehicle && runStatistics) runStatistics.CountFall(kind);
        if (_hasPeers) SendCustomNetworkEvent(NetworkEventTarget.Others, nameof(CreditFall), kind, stamp);
    }
    [NetworkCallable] public void CreditFall(int kind, int stamp)
    {
        VRCPlayerApi sender = NetworkCalling.CallingPlayer;
        if (Utilities.IsValid(sender) && Networking.IsOwner(sender, gameObject) && runStatistics && SeatedAt(stamp))
            runStatistics.CountFall(kind);
    }
    public void Wreck(int kind) { if (IsOwner && !Unavailable) ApplyDamage(600f, kind); }
    [NetworkCallable] public void ReceiveBoulderHit(float damage, byte weapon)
    {
        if (IsOwner && !Unavailable) ApplyDamage(Mathf.Clamp(damage, 0f, 100000f), FINISHED.BoulderWreck);
    }
    private void ApplyDamage(float damage, int kind)
    {
        _health = Mathf.Max(0, _health - damage);
        _snapDirty = true;
        if (_health > 0f)
        {
            PresentHullDamage(_health);
            return;
        }
        if (_wreck) return;
        _wreck = true; _wreckAt = Networking.GetServerTimeInMilliseconds();
        PresentHullDamage(600f);
        _epoch++; body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.isKinematic = true;
        SendCustomNetworkEvent(NetworkEventTarget.All, nameof(CourseExplosion), kind, _wreckAt);
    }
    [NetworkCallable] public void CourseExplosion(int kind, int stamp)
    {
        VRCPlayerApi sender = NetworkCalling.CallingPlayer;
        if (!Utilities.IsValid(sender) || !Networking.IsOwner(sender, gameObject)) return;
        if (kind < FINISHED.BoulderWreck || kind > FINISHED.OtherWreck) return;
        if (_hasWreckSound && stamp - _wreckSoundAt <= 0) return;
        _wreckSoundAt = stamp; _hasWreckSound = true;
        if (runStatistics && SeatedAt(stamp)) runStatistics.CountIncident(kind);
        if (!IsOwner && _history > 0 && !_wreck && _stamps[_head] - stamp > 0) return;
        if (explosion) explosion.Play();
        ShowWreck(stamp);
    }
    private void ShowWreck(int stamp)
    {
        if (_hasWreckPresentation && stamp - _wreckPresentedAt <= 0) return;
        _wreckPresentedAt = stamp; _hasWreckPresentation = true;
        instruments.SetTrigger("explode"); instruments.SetBool("dead", true);
        PresentHullDamage(600f);
        if (engine) engine.gameObject.SetActive(false);
        if (underwater) underwater.Stop();
        if (InVehicle) ExitStation();
        StopSkids();
    }
    private void RightBuggy()
    {
        if (!IsOwner || _wreck) return;
        body.rotation = Quaternion.Euler(0f, body.rotation.eulerAngles.y, 0f);
        _epoch++; _snapDirty = true; _steer = _keySteer = _wheelAngle = 0f; _wheelHands = 0;
        InvalidateContacts(); Wake();
    }
    public void RespawnAt(Transform mark)
    {
        if (!Networking.IsOwner(gameObject)) return;
        if (!IsOwner) ConfigureAuthority(true);
        RespawnPoint = mark;
        _mark = -1;
        if (mark && courseMarks != null)
            for (int i = 0; i < courseMarks.Length; i++) if (courseMarks[i] == mark) { _mark = (short)i; break; }
        body.isKinematic = false;
        body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero;
        Vector3 position = mark ? mark.position : _home;
        Quaternion rotation = mark ? mark.rotation : _homeRotation;
        _respawnRevision = (_respawnRevision + 1) & 31;
        if (InVehicle && runStatistics) runStatistics.RestartRoomApproach();
        transform.SetPositionAndRotation(position, rotation);
        body.position = position; body.rotation = rotation;
        _epoch++; _snapDirty = true; _wreck = false; _protectedUntil = Time.time + 2.5f;
        _fuel = 1800f; _health = 600f; _gear = 1; _rpm = 0f; _waterZones = _supplyZones = 0;
        PresentHullDamage(_health);
        _inWater = false; if (underwater) underwater.Stop(); instruments.SetBool("dead", false); instruments.SetBool("underwater", false);
        _pendingSeat = -1; ClearInputs(); InvalidateContacts(); StopSkids(); Wake();
    }
    public void RequestRespawn(Transform mark)
    {
        if (Occupied || !Utilities.IsValid(_me)) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(_me, gameObject);
        if (Networking.IsOwner(gameObject)) RespawnAt(mark);
    }
    private void OnTriggerEnter(Collider c)
    {
        if (!_ready) return;
        if (c.gameObject.layer == 27) _supplyZones++;
        if (c.gameObject.layer == 4 && ++_waterZones == 1)
        {
            _inWater = true; instruments.SetBool("underwater", true);
            if (body.velocity.sqrMagnitude > 49f) { AudioSource splash = InVehicle ? waterSound : waterOutside; if (splash) splash.Play(); if (waterSpray) waterSpray.Play(); }
        }
    }
    private void OnTriggerExit(Collider c)
    {
        if (c.gameObject.layer == 27) _supplyZones = Mathf.Max(0, _supplyZones - 1);
        if (c.gameObject.layer == 4) { _waterZones = Mathf.Max(0, _waterZones - 1); _inWater = _waterZones > 0; instruments.SetBool("underwater", _inWater); }
    }
    private void Update()
    {
        if (!_ready) return;
        if (InVehicle && Input.GetKeyDown(KeyCode.Return)) ExitStation();
        if (Piloting && IsOwner && !_wreck) SampleInput();
        if (IsOwner)
        {
            if (_supplyZones > 0 && Time.time >= _nextSupply && (_fuel < 1800f || _health < 600f))
            {
                _nextSupply = Time.time + 1f;
                _fuel = Mathf.Min(1800f, _fuel + 72f); _health = Mathf.Min(600f, _health + 20f);
                PresentHullDamage(_wreck ? 600f : _health);
                if (resupplySound) resupplySound.Play();
                _snapDirty = true;
            }
            Publish();
        }
    }
    private void OnDisable()
    {
        if (!_ready) return;
        if (InVehicle) ExitStation();
        _pendingSeat = -1; ClearInputs(); StopSkids();
        _sentPending = false; _history = 0; _stationPilot = -1;
    }
    private void OnEnable()
    {
        if (_ready)
        {
            _hullAnimationValue = -1f;
            RestoreAuthority();
            PresentHullDamage(_wreck ? 600f : _health);
            RefreshDriverClock(); _nextHUD = 0f;
        }
    }


    // Driver's run. Only seat events and the local course clock call this cross-behaviour hook.
    public void RefreshDriverClock()
    {
        if (!_ready || !Piloting || !IsOwner || !Utilities.IsValid(_me) || _driver != _me.playerId || !runStatistics) return;
        timestarttrigger start = runStatistics.m_TimeStartTrigger;
        int reference = 0, elapsed = NoRun;
        if (start && start.m_HasStarted)
        {
            reference = start.startMilliseconds;
            elapsed = runStatistics.elapsedMilliseconds > 0 ? runStatistics.elapsedMilliseconds : Running;
        }
        if (reference == _runStart && elapsed == _runElapsed) return;
        _runStart = reference; _runElapsed = elapsed;
        _snapDirty = true; _nextHUD = 0f;
    }

    // Chassis-mounted instruments. Disabled candidates share glyph meshes and one material.
    // The authoring tool saves every candidate disabled. A hidden cluster retains its selection.
    private const int GlyphStride = 13, DashGlyph = 12;
    private int[] _visibleGlyph = new int[18];
    private int _shownSeconds = -2, _shownSpeed = -1, _shownFuel = -1, _shownHull = -1, _shownG = -1;
    private int _rpmSegments = -1, _fuelSegments = -1, _hullSegments = -1;
    private int _levelsId;
    private MaterialPropertyBlock _levels;
    private const int ClusterHidden = 0, ClusterPrinted = 1, ClusterLive = 2;
    private int _clusterLOD = -1;
    private bool _hasCluster;
    private void InitialiseCluster()
    {
        _hasCluster = instrumentFace && distantInstrumentFace && speedDigits && accelerationDot && instrumentGlyphs != null &&
            instrumentGlyphs.Length == _visibleGlyph.Length * GlyphStride;
        if (!_hasCluster) return;
        for (int i = 0; i < _visibleGlyph.Length; i++) _visibleGlyph[i] = -1;
        _levels = new MaterialPropertyBlock();
        _levelsId = VRCShader.PropertyToID("_UdonKhepriLevels");
    }

    private void Digit(int slot, int glyph)
    {
        int previous = _visibleGlyph[slot];
        if (previous == glyph) return;
        int offset = slot * GlyphStride;
        if (previous >= 0) instrumentGlyphs[offset + previous].enabled = false;
        if (glyph >= 0) instrumentGlyphs[offset + glyph].enabled = true;
        _visibleGlyph[slot] = glyph;
    }
    private void ThreeDigits(int slot, int value)
    {
        Digit(slot, value >= 100 ? value / 100 : -1);
        Digit(slot + 1, value >= 10 ? (value / 10) % 10 : -1);
        Digit(slot + 2, value % 10);
    }
    private void ClockDigits(int seconds)
    {
        if (seconds == _shownSeconds) return;
        _shownSeconds = seconds;
        if (seconds < 0)
        {
            for (int i = 4; i < 10; i++) Digit(i, DashGlyph);
            return;
        }
        Digit(4, seconds / 36000); Digit(5, (seconds / 3600) % 10);
        Digit(6, (seconds / 600) % 6); Digit(7, (seconds / 60) % 10);
        Digit(8, (seconds / 10) % 6); Digit(9, seconds % 10);
    }

    private void PresentCluster()
    {
        if (!_hasCluster) { _nextHUD = Time.time + 1f; return; }
        int level = ClusterLive;
        if (!InVehicle && Utilities.IsValid(_me))
        {
            Vector3 head = _me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            float distanceSq = (instrumentFace.transform.position - head).sqrMagnitude;
            if (distanceSq > 15f * 15f) level = ClusterHidden;
            else if (distanceSq >= 10f * 10f) level = ClusterPrinted;
        }
        if (level != _clusterLOD)
        {
            instrumentFace.gameObject.SetActive(level == ClusterLive);
            distantInstrumentFace.enabled = level == ClusterPrinted;
            _clusterLOD = level;
        }
        // The middle tier is printed artwork. Only the close tier needs vehicle or timer readings.
        _nextHUD = Time.time + (level == ClusterHidden ? .4f : level == ClusterPrinted ? .25f :
            InVehicle ? .05f : (_parked && !Occupied ? .35f : .12f));
        if (level != ClusterLive) return;
        int ms = _runElapsed == Running ? Networking.GetServerTimeInMilliseconds() - _runStart : _runElapsed;
        ClockDigits(_driver < 0 || _runElapsed == NoRun ? -1 : Mathf.Clamp(ms / 1000, 0, 359999));
        Digit(0, _gear == 0 ? 10 : (_gear == 1 ? 11 : _gear - 1));
        int speed = Mathf.Clamp(Mathf.RoundToInt((IsOwner ? body.velocity : _handedVelocity).magnitude * 3.6f), 0, 999);
        if (speed != _shownSpeed)
        {
            // Keep one- and two-digit speeds optically centred in the same bay.
            int missing = speed < 10 ? 2 : (speed < 100 ? 1 : 0);
            speedDigits.localPosition = Vector3.left * (missing * 37f);
            ThreeDigits(1, speed); _shownSpeed = speed;
        }
        int fuel = Mathf.Clamp(Mathf.RoundToInt(_fuel / 18f), 0, 100);
        int hull = Mathf.Clamp(Mathf.RoundToInt(_health / 6f), 0, 100);
        if (fuel != _shownFuel) { ThreeDigits(10, fuel); _shownFuel = fuel; }
        if (hull != _shownHull) { ThreeDigits(13, hull); _shownHull = hull; }
        int tach = Mathf.RoundToInt(Mathf.Clamp01(_rpm) * 16f);
        int fuelBar = Mathf.RoundToInt(fuel * .10f), hullBar = Mathf.RoundToInt(hull * .10f);
        if (tach != _rpmSegments || fuelBar != _fuelSegments || hullBar != _hullSegments)
        {
            _levels.SetVector(_levelsId, new Vector4(tach / 16f, fuelBar / 10f, hullBar / 10f, 0f));
            instrumentFace.SetPropertyBlock(_levels);
            _rpmSegments = tach; _fuelSegments = fuelBar; _hullSegments = hullBar;
        }
        Vector3 g = _parked ? Vector3.zero : transform.InverseTransformDirection(_accel) / 9.81f;
        int tenths = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(g.x * g.x + g.z * g.z) * 10f), 0, 99);
        if (tenths != _shownG) { Digit(16, tenths / 10); Digit(17, tenths % 10); _shownG = tenths; }
        Vector3 dot = new Vector3(243f + 19f * Mathf.Clamp(g.x, -1f, 1f),
            -119f + 14f * Mathf.Clamp(g.z, -1f, 1f), -1.6f);
        if ((accelerationDot.localPosition - dot).sqrMagnitude > .15f) accelerationDot.localPosition = dot;
    }

    // Presentation. Cosmetic transforms never steer the chassis or participate in wheel casts.
    private Transform[] _upright = new Transform[4], _lowerArm = new Transform[4], _upperArm = new Transform[4];
    private Transform[] _shockCan = new Transform[4], _shockRod = new Transform[4];
    private Vector3[] _lowerEye = new Vector3[4], _towerFromPivot = new Vector3[4];
    private float[] _armSpan = new float[4], _bindHubY = new float[4], _drawnTravel = new float[4];
    private float[] _drawnSteer = new float[2];
    private bool _hasSuspensionArt;
    private Transform _handbrakeLever;
    private float _shownHandbrake = -1f;

    private void CacheSuspensionArtwork()
    {
        _handbrakeLever = transform.Find("Baron/Sand rail/Handbrake lever");
        _resetMount = transform.Find("Baron/Sand rail/Dashboard reset");
        if (_resetMount) _resetCap = _resetMount.Find("Cap");
        _modeMount = transform.Find("Baron/Sand rail/Transmission selector");
        if (_modeMount) _modeCap = _modeMount.Find("Cap");
        // The four existing wheel references are retained through prefab overrides and ownership changes.
        // The exchange model's bind pose supplies the link lengths and mounting points in chassis metres.
        if (wheelHubs[0].parent.name != "Knuckle") return;
        for (int i = 0; i < 4; i++)
        {
            _upright[i] = wheelHubs[i].parent;
            Transform corner = _upright[i].parent;
            _lowerArm[i] = corner.Find("Lower"); _upperArm[i] = corner.Find("Upper");
            _shockCan[i] = corner.Find("Barrel"); _shockRod[i] = _shockCan[i].Find("Piston");
            Vector3 hub = _upright[i].localPosition, pivot = _lowerArm[i].localPosition;
            Transform swivel = _upright[i].Find("Sand rail bind " + corner.name + "_Knuckle");
            _bindHubY[i] = hub.y; _armSpan[i] = hub.x + swivel.localPosition.x - pivot.x;
            _towerFromPivot[i] = _shockCan[i].localPosition - pivot;
            _lowerEye[i] = _towerFromPivot[i] + _shockCan[i].localRotation * _shockRod[i].localPosition;
            _drawnTravel[i] = -1f;
        }
        _hasSuspensionArt = true;
    }

    private void DrawSuspension(int i, float travel)
    {
        // Parallel wishbones rotate about their two longitudinal bushing lines. A short ball-pin
        // sleeve covers the small lateral arc relative to the simulation's straight hub travel.
        // Skip sub-millimetre changes to the linkage, while steering and tyre spin remain independent.
        if (Mathf.Abs(travel - _drawnTravel[i]) < .0006f) return;
        _drawnTravel[i] = travel;
        Vector3 hub = mounts[i] - Vector3.up * travel;
        _upright[i].localPosition = hub;
        float dy = hub.y - _bindHubY[i];
        float angle = Mathf.Asin(Mathf.Clamp(dy / _armSpan[i], -.99f, .99f)) * Mathf.Rad2Deg;
        Quaternion swing = Quaternion.AngleAxis(angle, Vector3.forward);
        _lowerArm[i].localRotation = swing;
        _upperArm[i].localRotation = swing;
        Vector3 shock = swing * _lowerEye[i] - _towerFromPivot[i];
        _shockCan[i].localRotation = Quaternion.LookRotation(shock, Vector3.forward);
        _shockRod[i].localPosition = Vector3.forward * shock.magnitude;
    }

    private bool _restDrawn;
    private float _enginePeakVolume;
    private bool[] _skidPlaying = new bool[4];
    private float[] _skidGain = new float[4];
    private int _revsId = Animator.StringToHash("revs"), _steerId = Animator.StringToHash("steering");
    private int _brakeId = Animator.StringToHash("brake");
    private int _healthId = Animator.StringToHash("health");
    private float _hullAnimationValue = -1f;

    // Health animates the engine leak. A wreck has its own effect, so it uses the
    // clear end of this curve. Parked cars can take damage and repair while asleep.
    private void PresentHullDamage(float remainingHull)
    {
        if (_hullAnimationValue == remainingHull) return;
        _hullAnimationValue = remainingHull;
        instruments.SetFloat(_healthId, remainingHull / 600f);
    }
    private void LateUpdate()
    {
        if (!_ready || _wreck) return;
        if (Time.time >= _nextHUD) PresentCluster();
        bool still = _parked && !InVehicle;
        if (still && _restDrawn) return;
        float now = Time.time;
        if (!InVehicle && now < _nextCosmetic) return;
        float elapsed = Mathf.Min(.25f, Mathf.Max(Time.deltaTime, now - _lastDraw));
        _lastDraw = now; _restDrawn = still && (IsOwner || _remoteSettled);
        bool distant = !InVehicle && Utilities.IsValid(_me) && (_me.GetPosition() - body.position).sqrMagnitude > 10000f;
        _nextCosmetic = now + (distant ? .12f : .026f);
        // The existing controls and remote brake flag also drive the centre-tunnel lever.
        if (_handbrakeLever && Mathf.Abs(_handbrake - _shownHandbrake) > .001f)
        {
            _handbrakeLever.localRotation = Quaternion.Euler(-27f * _handbrake, 0f, 0f);
            _shownHandbrake = _handbrake;
        }
        // Normalize the total loop gain as additional wheels join a slide.
        float strengthSum = 0f, strongest = 0f;
        for (int i = 0; i < 4; i++)
        {
            float strength = IsOwner ? _skid[i] : _remoteSkid[i];
            strengthSum += strength; strongest = Mathf.Max(strongest, strength);
        }
        float mix = .34f / Mathf.Sqrt(Mathf.Max(1f, strengthSum / Mathf.Max(.01f, strongest)));
        for (int i = 0; i < 4; i++)
        {
            float tread = IsOwner ? _treadSpeed[i] : _remoteTread[i];
            _roll[i] = Mathf.Repeat(_roll[i] + tread * elapsed * Mathf.Rad2Deg / radii[i], 360f);
            float travel = IsOwner || _history == 0 ? _hubTravel[i] : _remoteWheelTravel[i];
            Quaternion spin = Quaternion.Euler(_roll[i], 0f, 0f);
            if (_hasSuspensionArt)
            {
                if (i < 2 && Mathf.Abs(_roadAngle[i] - _drawnSteer[i]) > .01f)
                {
                    _drawnSteer[i] = _roadAngle[i];
                    _upright[i].localRotation = Quaternion.Euler(0f, _roadAngle[i], 0f);
                }
                wheelHubs[i].localRotation = spin;
                DrawSuspension(i, travel);
            }
            else
            {
                Vector3 hub = mounts[i] - Vector3.up * travel;
                Quaternion steer = Quaternion.Euler(0f, i < 2 ? _roadAngle[i] : 0f, 0f);
                wheelHubs[i].SetPositionAndRotation(transform.TransformPoint(hub), transform.rotation * steer * spin);
            }
            bool loaded = IsOwner ? _load[i] > 0f : (_remoteContactMask & (1 << i)) != 0;
            float slip = IsOwner ? _skid[i] : _remoteSkid[i];
            PresentSkid(i, loaded && !still && !distant, slip, mix, elapsed);
        }
        instruments.SetFloat(_steerId, .5f + .5f * _steer);
        instruments.SetFloat(_revsId, _rpm);
        instruments.SetFloat(_brakeId, _brake);
        if (engine)
        {
            bool running = Occupied && _fuel > 0f;
            if (engine.gameObject.activeSelf != running) engine.gameObject.SetActive(running);
            if (running)
            {
                // The Revs animation supplies pitch. The source volume sets the full-rev level.
                engine.pitch = Mathf.Max(.01f, engine.transform.localScale.x);
                float revs = Mathf.InverseLerp(IdleFraction, 1f, _rpm);
                engine.volume = _enginePeakVolume * Mathf.SmoothStep(.78f, 1f, revs) * Mathf.Clamp01(_rpm / IdleFraction);
                if (!engine.isPlaying) engine.Play();
            }
        }
        if (underwater && (_inWater && InVehicle) != underwater.isPlaying)
        { if (_inWater && InVehicle) underwater.Play(); else underwater.Stop(); }
    }
    private float _lastDraw;
    private void PresentSkid(int i, bool loaded, float slip, float mix, float elapsed)
    {
        bool play = loaded && slip >= (_skidPlaying[i] ? .18f : .38f);
        if (!play && !_skidPlaying[i]) return;
        AudioSource source = skidRoad[i];
        if (!source) return;
        if (play != _skidPlaying[i])
        {
            if (play && !source.clip) return;
            _skidPlaying[i] = play;
            _skidGain[i] = 0f;
            if (!play)
            {
                source.Stop();
                source.gameObject.SetActive(false);
                return;
            }
            source.gameObject.SetActive(true);
            source.volume = 0f;
            // Separate the loop phases when several tyres break loose together.
            source.time = i * .23f * source.clip.length;
            source.Play();
        }
        float scrub = Mathf.InverseLerp(.18f, 1f, slip);
        source.pitch = Mathf.Lerp(.90f, 1.09f, scrub);
        _skidGain[i] += (mix * scrub * scrub - _skidGain[i]) * elapsed / (.035f + elapsed);
        source.volume = _skidGain[i];
    }
    private void StopSkids()
    {
        for (int i = 0; i < 4; i++) { PresentSkid(i, false, 0f, 0f, 0f); _skid[i] = 0f; }
        _remoteContactMask = 0; _remoteSkid = Vector4.zero;
    }
}
