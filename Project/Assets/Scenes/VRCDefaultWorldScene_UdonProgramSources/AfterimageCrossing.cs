using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Rendering;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AfterimageCrossing : UdonSharpBehaviour
{
    [Header("Boarding and playback")]
    public GameObject revealedBridge;
    public AfterimageSeats seats;
    public VRCStation[] floatStations;
    [System.NonSerialized] public bool arrivedLocally;
    public AudioSource score;
    public Material mineral;
    public Transform ferry;
    public Transform heron;
    [Tooltip("The old room's single black enclosure. Its exterior lies across the detour.")]
    public Renderer chamberShell;
    [Header("Baked route, sampled at equal distances")]
    public Vector3[] route;
    public Vector3[] tangents;
    public float routeLength;
    [Tooltip("The corridor tablet becomes visible locally when the rider can walk up to it.")]
    public GameObject finishTablet;
    public GameObject[] bays;
    public float[] firstMetres;
    public float[] lastMetres;
    [Tooltip("Continuous quarter-note grid used by the original chapter animation.")]
    public float[] beats;
    [Tooltip("Imported-score time in milliseconds (three little-endian bytes) and kick strength (one byte) per quarter note.")]
    public TextAsset kickScore;
    // Shared with world shaders as _UdonAfterimageBeat. X is -1 while the score is idle.
    // Otherwise the channels are beat index, beat phase, kick envelope, recorded strength.
    [System.NonSerialized] public Vector4 kickBeat = new Vector4(-1f, 0f, 0f, 0f);
    private float[] _kickTimes, _kickStrengths;
    private int _kickIndex, _kickShaderId, _vaultClockId;

    private bool _riding, _atStation, _musicStarted, _movingFloats, _hidShell, _previousShell, _seenOpen;
    private int[] _riders, _starts;
    private int _localLane = -1;
    private int _departure, _beat;
    private GameObject _weave, _billows;
    // An Android world export supplies one compact surface/material per live reach.
    private MeshRenderer[] _wovenReaches;
    private Material[] _wovenPigments;
    private Vector2[] _wovenStations;
    private float _windowFrom, _windowTo;
    private int _wovenPhase=-1;
    private Transform _anubisPair;
    private Animator[] _anubisDancers;
    // The recorded synth flutter runs from 47.500 to 49.000 in Weave paths.cginc.
    public const float AnubisFlutterStart = 47.500f;
    // Vocal onsets in seconds. Rebuild the duet clips and slipstream after editing the score.
    public const float BoatArrival = 66.15f, DuetStart = 66.80f;
    // Keep the two-metre pose space shared by both rigs, palm targets and baked trails.
    public const float DuetScale = 1.75f, ReedFerryScale = .75f;
    public const float UpperBlue = 69.305f, LowerBlue = 70.947f, OpenWord = 73.352f;
    public const float Takeoff = 74.82f, Landing = 76.58f, DuetEnd = 77.35f, BoatExit = 112.05f;
    public const float Summon = 78.266f, OarsReady = 84.70f;
    public const int FirstStroke = 144, LastStrokeEnd = 192;
    // Seconds relative to the recorded kick. A positive value delays the entire impulse.
    [Range(-.12f,.12f)] public float strokeAccentOffset = 0f;
    public const float DriveAttack = .09f, DriveCrest = .106f, DriveHold = .118f, DriveEnd = .225f;
    public const float FerryLift = 97f;
    [Header("Ferry departure on the full song clock (seconds)")]
    [Tooltip("Hull centre crosses the electrum pupil plane.")]
    public float ferryEyePassage = 100.28f;
    public float ferryTurn = 100.77f;
    public float ferryFadeStart = 102.18f;
    public float ferryFadeEnd = 102.97f;
    private const float FlightTrailLife = 1.64f;
    // Measured in ride space from the inner electrum band in Bay31 (station 2445.5).
    // Local +X passes through its plane, local -Z is the right of the approaching road.
    private Vector3 _pupil = new Vector3(-140.44055f,6.22956f,266f);
    private Vector3 _castOff, _launchForward;
    private float _launchStation, _riverSpeed, _approachAcceleration, _crossAge, _turnAge, _fadeAt, _goneAt;
    private Vector4 _departureCues;
    private float _launchPhase, _launchPeriod, _lastOffset = -10f;
    private int _lastWetBeat, _fadeId;
    private Transform _flightTrail;
    private Material _trailInk;
    private Transform[] _rowingJoints;
    private Quaternion[] _wetPose;
    private bool _glideHeld, _fadingSkin;
    private SkinnedMeshRenderer _passengerSkin;
    private Vector3 _scullSample;
    private float _driveForce;
    private Transform _rowHead;
    private int _figureId, _gripId;
    private int _previousImpulseId, _depositedBeat = -2;
    private float _depositedOffset;
    private const float ScullLane = -13.1f;
    private Transform[] _oars, _bladeSpray;
    private MeshRenderer[] _oarSkins;
    private Transform _prowLight;
    private Material _oarForm, _oarSolid;
    private int _oarStage = -1, _scullId, _impulseId, _firstDriveId;
    private AnimationClip[] _duetClips;
    private GameObject[] _duetRigs;
    private bool _duetWasVisible;
    private Transform[] _palmLights;
    private Transform _waterGlint;
    private int _benchId, _boatFlowId, _flightClockId;
    private Vector3 _benchInPair;
    private Quaternion _boatInPair;
    private bool _passengerSettled;
    private SkinnedMeshRenderer[] _anubisSkins;
    private Material[] _formingSkins, _solidSkins;
    private MeshRenderer _anubisWake;
    private MeshRenderer _anubisTrail;
    [Header("Standing Anubis")]
    [Range(0f,1f)] public float standingFieldIntensity = .56f;
    private const float StandingBurstEnd = .52f;
    private SkinnedMeshRenderer _standingSkin;
    private Material[] _heronSkins;
    private GameObject _standingSparks, _standingBurst, _standingField;
    private int _standingStage = -1, _standingRoadId;
    private float _firstLoadedDrive;
    private Vector4 _standingRoad;
    private int _arrivalStage = -1, _arrivalOriginId, _arrivalForwardId;
    private float _arrivalSpeed, _anubisPrerollMetres;
    private int _sceneryPhase = -1;
    private bool _ownsCloudDepth;
    private float _duration, _elapsed, _nextCheck, _nextBoard, _nextAudioCheck, _lastSample, _sampleAt, _artTime;
    private float _lastVisibleAt = -99999f;
    // Metres across and forward. A rotated triangular grid gives each rider a
    // distinct path and two-metre neighbours within the narrowest passage.
    private Vector2[] _formation = {
        new Vector2(0f, 0f), new Vector2(-1.932f, -.518f), new Vector2(1.932f, .518f),
        new Vector2(-.518f, -1.932f), new Vector2(1.414f, -1.414f),
        new Vector2(-1.414f, 1.414f), new Vector2(.518f, 1.932f), new Vector2(.897f, -3.346f)
    };

    // Road-relative offset (across, height, lead) and soundtrack time in seconds.
    // The close pass joins the route through the rings, the vault and the river.
    private Vector4[] _heronPath;
    private int _heronKey;
    private Transform[] _heronBones;

    private void LoadHeronPath()
    {
        _heronPath = new Vector4[] {
            new Vector4(-4.90f, 5.85f, -4.20f, 33.72f),
            new Vector4(-4.70f, 6.21f, 5.30f, 34.11f),
            new Vector4(-3.90f, 6.02f, 10.50f, 34.53f),
            new Vector4(0.35f, 5.93f, 12.50f, 35.10f),
            new Vector4(2.42f, 6.19f, 13.85f, 35.70f),
            new Vector4(0.48f, 6.75f, 16.1f, 36.95f),
            new Vector4(-0.48f, 6.85f, 18.0f, 39.8f),
            new Vector4(0.77f, 6.55f, 19.0f, 43.25f),
            new Vector4(-1.28f, 6.28f, 16.0f, 47.65f),
            new Vector4(0.68f, 5.48f, 13.8f, 51.7f),
            new Vector4(-1.42f, 6.36f, 18.2f, 56.2f),
            new Vector4(0.9f, 5.8f, 19.4f, 60.5f),
            new Vector4(1.25f, 5.15f, 12.5f, 64.15f),
            new Vector4(-0.65f, 4.88f, 13.9f, 67.5f),
            new Vector4(-1.32f, 6.35f, 20.7f, 71.7f),
            new Vector4(0.8f, 6.05f, 18.4f, 75.7f),
            new Vector4(-2.20f, 3.65f, 13.8f, 77.72f),
            new Vector4(-4.50f, 2.65f, 11.7f, 78.68f),
            new Vector4(-6.84f, 1.88f, 10.6f, 79.46f),
            new Vector4(-7.36f, 1.49f, 10.4f, 80.28f),
            new Vector4(-7.15f, 1.82f, 10.6f, 80.58f),
            new Vector4(-5.42f, 3.14f, 12.1f, 81.22f),
            new Vector4(-1.24f, 4.20f, 13.0f, 82.29f),
            new Vector4(2.35f, 4.95f, 14.1f, 83.55f),
            new Vector4(1.30f, 5.50f, 18.2f, 87.75f),
            new Vector4(2.60f, 6.50f, 18.4f, 89.65f),
            new Vector4(4.85f, 7.65f, 18.35f, 91.1f),
            new Vector4(9.25f, 9.40f, 19.2f, 92.3f),
            new Vector4(17.60f, 13.70f, 19.5f, 93.0f)
        };
    }

    private void Start()
    {
        _duration = score.clip.length;
        _kickShaderId = VRCShader.PropertyToID("_UdonAfterimageBeat");
        _vaultClockId = VRCShader.PropertyToID("_UdonAfterimageRide");
        _boatFlowId = VRCShader.PropertyToID("_UdonFerryFlow");
        ferry.localScale = Vector3.one * ReedFerryScale;
        Transform wovenRoot = transform.Find("Gemstone weave");
        if (wovenRoot)
        {
            _weave = wovenRoot.gameObject;
            MeshRenderer[] reaches = wovenRoot.GetComponentsInChildren<MeshRenderer>(true);
            if (reaches.Length > 0 && reaches[0].sharedMaterial && reaches[0].sharedMaterial.HasProperty("_Reach"))
            {
                _wovenReaches = reaches;
                _wovenPigments = new Material[reaches.Length];
                _wovenStations = new Vector2[reaches.Length];
                for (int i = 0; i < reaches.Length; i++)
                {
                    Material ink = reaches[i].sharedMaterial;
                    if (!ink) continue;
                    _wovenPigments[i] = ink;
                    Vector4 range = ink.GetVector("_Reach");
                    _wovenStations[i] = new Vector2(range.x, range.y);
                }
            }
        }
        Transform cloudRoot = transform.Find("Blue cloud currents");
        if (cloudRoot) _billows = cloudRoot.gameObject;
        _anubisPair = transform.Find("Anubis pair");
        if (_anubisPair)
        {
            _anubisPair.localScale = Vector3.one * DuetScale;
            _anubisDancers = new Animator[] { _anubisPair.Find("Anubis left").GetComponent<Animator>(), _anubisPair.Find("Anubis right").GetComponent<Animator>() };
            _duetRigs = new GameObject[] { _anubisDancers[0].transform.Find("Anubis rig").gameObject, _anubisDancers[1].transform.Find("Anubis rig").gameObject };
            _duetClips = new AnimationClip[6];
            AnimationClip[] clips = _anubisDancers[0].runtimeAnimatorController.animationClips;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i].name == "Duet - passage to the ferry") _duetClips[0] = clips[i];
                if (clips[i].name == "Duet - answering palms") _duetClips[1] = clips[i];
                if (clips[i].name == "Ferry - gather the reeds") _duetClips[2] = clips[i];
                if (clips[i].name == "Ferry - push scull") _duetClips[3] = clips[i];
                if (clips[i].name == "Ferry - fold the oars") _duetClips[5] = clips[i];
                if (clips[i].name == "Ferry - brace the catch") _duetClips[4] = clips[i];
            }
            _passengerSkin = _anubisDancers[0].GetComponentInChildren<SkinnedMeshRenderer>(true);
            _standingSkin = _anubisDancers[1].GetComponentInChildren<SkinnedMeshRenderer>(true);
            _heronSkins = _standingSkin.sharedMaterials;
            _standingSparks = _anubisPair.Find("Charged slipstream").gameObject;
            _standingBurst = _anubisPair.Find("First stroke eruption").gameObject;
            _standingField = _anubisPair.Find("Dancer pressure field").gameObject;
            BindSprint(clips);
            _standingRoadId = VRCShader.PropertyToID("_UdonStandingRoad");
            _rowingJoints = new Transform[20];
            _wetPose = new Quaternion[20];
            for (int j=0;j<_rowingJoints.Length;j++)
                _rowingJoints[j]=_anubisDancers[0].GetBoneTransform(j==19 ? HumanBodyBones.UpperChest : (HumanBodyBones)j);
            _flightTrail = _anubisPair.Find("Flight wake");
            _flightTrail.SetParent(transform,false);
            _trailInk = _flightTrail.GetComponent<MeshRenderer>().material;
            _fadeId = VRCShader.PropertyToID("_UdonFerryDissolve");
            _oars = new Transform[2];
            _bladeSpray = new Transform[2];
            _oarSkins = new MeshRenderer[2];
            _prowLight = _anubisPair.Find("Winged prow");
            _prowLight.SetParent(ferry,false);
            for (int i=0;i<2;i++)
            {
                Transform wrist = _anubisDancers[0].GetBoneTransform(i==0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                _oars[i] = wrist.Find("Lotus oar");
                _oarSkins[i] = _oars[i].GetComponent<MeshRenderer>();
                _bladeSpray[i] = _anubisPair.Find(i==0 ? "Port water fan" : "Starboard water fan");
                _bladeSpray[i].SetParent(ferry,false);
            }
            _oarForm = _oarSkins[0].sharedMaterial;
            _oarSolid = _oarSkins[0].material;
            _oarSolid.DisableKeyword("_REED_FORMING");
            _scullId = VRCShader.PropertyToID("_UdonScull");
            _impulseId = VRCShader.PropertyToID("_UdonReedWake");
            _firstDriveId = VRCShader.PropertyToID("_UdonFirstScullTime");
            _rowHead = _anubisDancers[0].GetBoneTransform(HumanBodyBones.Head);
            _figureId = VRCShader.PropertyToID("_UdonScullHead");
            _gripId = VRCShader.PropertyToID("_UdonScullGrip");
            _previousImpulseId = VRCShader.PropertyToID("_UdonPriorReedWake");
            Transform reaches = _anubisPair.Find("River to the gateway");
            for (int i=reaches.childCount-1;i>=0;i--)
            {
                Transform reach = reaches.GetChild(i);
                reach.SetParent(transform.Find(reach.name),false);
            }
            _palmLights = new Transform[] { _anubisPair.Find("Upper palm"), _anubisPair.Find("Lower palm") };
            _waterGlint = _anubisPair.Find("Ferry reflection");
            _benchId = VRCShader.PropertyToID("_UdonDuetBench");
            _waterGlint.SetParent(ferry,false);
            _waterGlint.localRotation = Quaternion.Euler(90,0,0);
            _flightClockId = VRCShader.PropertyToID("_UdonDuetFlight");
            // W converts route metres to the duet's authored pose and release coordinates.
            VRCShader.SetGlobalVector(_flightClockId,new Vector4(Takeoff,Landing,FerryLift,1f/_anubisPair.localScale.y));
        }
        LightAnubis();
        LoadKickScore();
        if (_flightTrail) PlotDeparture();
        LoadHeronPath();
        // One client-local copy drives all bays and both moving figures.
        // Material animation in Editor Play mode must not modify the authored asset.
        mineral = bays[0].GetComponent<Renderer>().material;
        for (int i = 1; i < bays.Length; i++) bays[i].GetComponent<Renderer>().sharedMaterial = mineral;
        ferry.GetComponent<Renderer>().sharedMaterial = mineral;
        SkinnedMeshRenderer plumage = heron.GetComponent<SkinnedMeshRenderer>();
        plumage.sharedMaterial = mineral;
        _heronBones = plumage.bones;
        ClearView();
    }

    private void Update()
    {
        VRCPlayerApi viewer = Networking.LocalPlayer;
        if (!Utilities.IsValid(viewer) || _duration <= 0f) return;

        int now = Networking.GetServerTimeInMilliseconds();
        if (_movingFloats) MoveFloats(now);
        if (_localLane < 0)
        {
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + .2f;
                Observe(transform.InverseTransformPoint(viewer.GetPosition()));
            }
            return;
        }

        if (_riders[_localLane] != viewer.playerId || _starts[_localLane] != _departure)
        {
            EndFloat(true, false);
            return;
        }
        float clock = (now - _departure) * .001f;
        if (!_riding)
        {
            if (clock >= -.75f) BoardFloat(viewer, clock);
            return;
        }
        if (clock < 0f) return;
        // A backward transport seek must also reset the audible-sample interpolator.
        // Normal playback keeps its monotonic interpolation between decoder updates.
        if (clock + .001f < _elapsed) _musicStarted = false;
        _elapsed = Mathf.Clamp(clock, 0f, _duration);
        if (_elapsed >= _duration)
        {
            // MoveFloats has already settled this station over the ending-room floor.
            arrivedLocally = true;
            EndFloat(true, true);
            return;
        }

        float t = ScoreTime(_elapsed);
        float distance = DistanceAt(t);
        Expose(distance);
        SetArt(t, distance, true);
    }

    // Transport follows the shared epoch. Wings, vocals and shader pulses follow
    // the local audible sample, interpolated between compressed-audio updates.
    private float ScoreTime(float rideTime)
    {
        float now = Time.unscaledTime;
        bool playing = score.isPlaying;
        float sample = playing ? score.timeSamples / (float)score.clip.frequency : 0f;
        if (!_musicStarted || now >= _nextAudioCheck)
        {
            _nextAudioCheck = now + 1f;
            if (!_musicStarted || !playing || Mathf.Abs(sample - rideTime) > .18f)
            {
                if (!playing) score.Play();
                score.timeSamples = Mathf.Clamp(Mathf.RoundToInt(rideTime * score.clip.frequency), 0, score.clip.samples - 1);
                _musicStarted = true;
                _lastSample = _artTime = rideTime;
                _sampleAt = now;
                return rideTime;
            }
        }
        if (!playing) return rideTime;
        if (sample > 0f && Mathf.Abs(sample - _lastSample) > .0001f)
        {
            _lastSample = sample;
            _sampleAt = now;
        }
        _artTime = Mathf.Clamp(_lastSample + (now - _sampleAt), _artTime, _duration);
        return _artTime;
    }

    public void SetFloatManifest(int[] riders, int[] starts)
    {
        _riders = riders;
        _starts = starts;
        _movingFloats = true;
    }

    public bool HasFloat() { return _localLane >= 0; }

    public void ScheduleFloat(int lane, int start)
    {
        if (_localLane >= 0 || lane < 0 || lane >= floatStations.Length) return;
        _localLane = lane;
        if (finishTablet) finishTablet.SetActive(false);
        _departure = start;
        _atStation = false;
        _nextBoard = 0f;
        _elapsed = 0f;
        _beat = 0;
        _seenOpen = true;
        _lastVisibleAt = -99999f;
    }

    private void MoveFloats(int now)
    {
        // Co-travellers share one spline sample and heading per frame. Each physical
        // station is evaluated on every client so remote avatars follow their lanes too.
        _movingFloats = false;
        bool sampled = false;
        int sampledStart = 0;
        float s = 0f;
        Vector3 centre = Vector3.zero;
        Quaternion heading = Quaternion.identity;
        for (int i = 0; i < _riders.Length; i++)
        {
            if (_riders[i] < 0) continue;
            float age = (now - _starts[i]) * .001f;
            if (age <= _duration + 1f) _movingFloats = true;
            if (!sampled || sampledStart != _starts[i])
            {
                float t = Mathf.Clamp(age, 0f, _duration);
                // Start the group fully on the first bay, then meet the original score path.
                s = DistanceAt(t) + 4f * (1f - Mathf.SmoothStep(0f, 1f, t / 3f));
                float hover = Mathf.Lerp(.32f, .035f, Mathf.SmoothStep(0f, 1f, (t - _duration + 4f) / 4f));
                centre = transform.TransformPoint(LocalPoint(s) + Vector3.up * hover);
                heading = transform.rotation * Quaternion.LookRotation(LocalForward(s), Vector3.up);
                sampled = true;
                sampledStart = _starts[i];
            }
            Vector2 offset = _formation[i];
            floatStations[i].transform.SetPositionAndRotation(centre + heading * new Vector3(offset.x, 0f, offset.y), heading);

        }
    }

    private void LightAnubis()
    {
        if (!_anubisPair) return;
        // The open track has no baked probe coverage. Give the two skins a
        // directional sky and warm fill through their existing statue materials.
        MaterialPropertyBlock sky = new MaterialPropertyBlock();
        sky.SetVector("unity_SHAr", new Vector4(-.24f, .36f, .21f, .66f));
        sky.SetVector("unity_SHAg", new Vector4(-.30f, .44f, .12f, .70f));
        sky.SetVector("unity_SHAb", new Vector4(-.43f, .52f, -.08f, .80f));
        _anubisSkins = _anubisPair.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < _anubisSkins.Length; i++)
        {
            sky.SetFloat("_SlipSeed", i);
            _anubisSkins[i].SetPropertyBlock(sky);
        }
        _anubisWake = _anubisPair.Find("Slipstream").GetComponent<MeshRenderer>();
        _anubisTrail = _anubisPair.Find("Continuing slipstream").GetComponent<MeshRenderer>();
        _formingSkins = _passengerSkin.sharedMaterials;
        // Three client-local copies shared by both dancers. Disabling the local
        // keyword selects the ordinary statue shader, including its original lighting.
        _solidSkins = _passengerSkin.materials;
        for (int j = 0; j < _solidSkins.Length; j++) _solidSkins[j].DisableKeyword("_ANUBIS_SLIPSTREAM");
        _arrivalOriginId = VRCShader.PropertyToID("_UdonAnubisOrigin");
        _arrivalForwardId = VRCShader.PropertyToID("_UdonAnubisForward");
        _anubisPrerollMetres = DistanceAt(AnubisFlutterStart - .38f);
        _arrivalSpeed = DistanceAt(AnubisFlutterStart + 1f) - DistanceAt(AnubisFlutterStart);
    }

    private void PlaceAnubis(float riderMetres, float side)
    {
        if (!_anubisPair) return;
        // Prepare the dance just before the flutter. Coverage and the first
        // visible frame are selected by audible song time in SetAnubisEntrance.
        bool visible = riderMetres >= _anubisPrerollMetres;
        if (visible)
        {
            float ahead = riderMetres + 5f;
            PlaceActor(_anubisPair, ahead, side, 0f);
            // The seats settle inside the ending room. Continue on the last tangent
            // for those final metres so the figures keep their lead until dismount.
            if (ahead > routeLength)
                _anubisPair.localPosition += tangents[tangents.Length - 1] * (ahead - routeLength);
        }
        if (_anubisPair.gameObject.activeSelf != visible) _anubisPair.gameObject.SetActive(visible);
    }

    private void SetAnubisEntrance(float songTime)
    {
        float age = songTime - AnubisFlutterStart;
        int stage = age < 0f ? 0 : age < 1.50f ? 1 : 2;
        if (stage != _arrivalStage)
        {
            _arrivalStage = stage;
            _standingStage = -1;
            _fadingSkin = false;
            for (int i = 0; i < _anubisSkins.Length; i++)
            {
                _anubisSkins[i].enabled = stage != 0;
                if (stage != 0) _anubisSkins[i].sharedMaterials = stage == 1 ? _formingSkins : _solidSkins;
            }
            _anubisWake.enabled = stage == 1;
            _anubisTrail.enabled = stage != 0;
            if (_anubisWake.enabled)
            {
                Vector3 f = _anubisPair.forward;
                VRCShader.SetGlobalVector(_arrivalForwardId, new Vector4(f.x, f.y, f.z, _arrivalSpeed));
            }
        }
        if (stage == 1)
        {
            Vector3 p = _anubisPair.position;
            VRCShader.SetGlobalVector(_arrivalOriginId, new Vector4(p.x, p.y, p.z, age));
        }
    }

    public static Vector3 AnubisPose(Vector4 beatSample, float previous)
    {
        // Five eight-count phrases, starting on the downbeat before the bronze ring.
        // The score selects both the clip and its pose on playback or seek.
        int beat = (int)beatSample.x;
        float cycle = 0f, figure = 0f, drive = 0f;
        if (beat >= 0)
        {
            float count = Mathf.Repeat(beat - 48 + beatSample.y, 40f);
            int phrase = (int)(count * .125f);
            float within = count - 8f * phrase;
            cycle = within * .125f;
            // The last three quarters of a beat bridge the grounded poses.
            // The controller repeats the opening clip at its final threshold.
            figure = phrase + Mathf.SmoothStep(0f, 1f, (within - 7.25f) / .75f);
            drive = Mathf.SmoothStep(previous, beatSample.w, beatSample.y / .24f);
        }
        return new Vector3(cycle, drive, figure);
    }

    public static float EaseCue(float t, float a, float b)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
    }

    public static Vector3 PalmPoint(bool upper)
    {
        return upper ? new Vector3(0f, 1.92f, .12f) : new Vector3(0f, 1.16f, -.16f);
    }

    public static float DuetSpacing(float t, int actor)
    {
        float gather = EaseCue(t, DuetStart, UpperBlue - .28f);
        float open = EaseCue(t, OpenWord, Takeoff - .08f);
        return Mathf.Lerp(1.05f, .65f, gather) + (actor == 0 ? .53f : .40f) * open;
    }

    public static float DuetYaw(float t, int actor)
    {
        float lean = EaseCue(t, DuetStart, UpperBlue - .25f) * (1f - EaseCue(t, OpenWord, Takeoff));
        return (actor == 0 ? 1f : -1f) * (90f + 12f * lean);
    }

    // The moving bench top is locally (0,-.26,-.85). Rotate about the pelvis
    // in flight, then carry the same pivot into the hull's frame at touchdown.
    public static void StageDancer(Transform actor, int index, float t, Vector3 bench, Quaternion boatRotation)
    {
        if (index == 0 && t >= Landing)
        {
            actor.localPosition = bench + boatRotation * (Vector3.down * .775f);
            actor.localRotation = boatRotation;
            return;
        }
        Vector3 floor = new Vector3((index == 0 ? -1f : 1f) * DuetSpacing(t, index), 0f, 0f);
        Quaternion facing = Quaternion.Euler(0,DuetYaw(t,index),0);
        if (index == 0 && t > Takeoff)
        {
            float u = Mathf.InverseLerp(Takeoff, Landing, t);
            float travel = u * (.70f + .30f * u * (3f - 2f*u));
            Quaternion turn = Quaternion.Slerp(facing, boatRotation, EaseCue(u,.46f,1f));
            facing = turn * Quaternion.AngleAxis(-360f * EaseCue(u,0f,1f),Vector3.right);
            Vector3 pivot = Vector3.up * .90f;
            Vector3 pelvis = Vector3.Lerp(floor + pivot, bench + boatRotation * (Vector3.up * .125f), travel);
            floor = pelvis + Vector3.up * (6.7f * u * (1f-u)) - facing * pivot;
        }
        actor.localPosition = floor;
        actor.localRotation = facing;
    }

    private static float FerryLead(float t)
    {
        float dock = EaseCue(t,BoatArrival,UpperBlue+.4f);
        float lead = Mathf.Lerp(39f,12.85f-1.45f*EaseCue(t,OpenWord,Takeoff),dock);

        return Mathf.Lerp(lead,17.8f,EaseCue(t,Landing+.48f,82.8f));
    }

    // Plot the wake from the same stern trajectory used by the visible boat. The GPU
    // reads this short table by birth time, including after a seek or the final fade.
    private void PlotDeparture()
    {
        _lastOffset=strokeAccentOffset;
        _departureCues=new Vector4(ferryEyePassage,ferryTurn,ferryFadeStart,ferryFadeEnd);
        _crossAge=Mathf.Max(2.5f,ferryEyePassage-FerryLift);
        _turnAge=Mathf.Max(_crossAge+.48f,ferryTurn-FerryLift);
        _fadeAt=Mathf.Max(FerryLift+_turnAge+.75f,ferryFadeStart);
        _goneAt=Mathf.Max(_fadeAt+.40f,ferryFadeEnd);
        _launchStation=DistanceAt(FerryLift)+FerryLead(FerryLift);
        _launchForward=LocalForward(_launchStation);
        _castOff=LocalPoint(_launchStation)+Vector3.Cross(Vector3.up,_launchForward)*ScullLane+Vector3.up*(-1.62f+ReedFerryScale*.67f);
        _riverSpeed=(DistanceAt(FerryLift+.125f)-DistanceAt(FerryLift-.125f))*4f;
        _approachAcceleration=2f*(_pupil.x-_castOff.x-_riverSpeed*_crossAge)/(_crossAge*_crossAge);
        int beat=FirstStroke;
        if (_kickTimes!=null && _kickTimes.Length>LastStrokeEnd+1)
        {
            while(beat<LastStrokeEnd-1 && _kickTimes[beat+1]+strokeAccentOffset<=FerryLift)beat++;
            Vector3 stroke=ScullScore(FerryLift,beat,_kickTimes,strokeAccentOffset);
            _lastWetBeat=(int)stroke.z;
            _launchPhase=stroke.y;
            _launchPeriod=_kickTimes[_lastWetBeat+1]-_kickTimes[_lastWetBeat];
        }
        else { _lastWetBeat=-1; _launchPeriod=.464f; _launchPhase=.65f; }
        // Role 14 in the original hull mesh consists of glints painted on the water.
        // Keep their last footprint in the river frame while their coverage expires.
        var hullPaint=new MaterialPropertyBlock();
        hullPaint.SetFloat("_FlyingHull",1f);
        hullPaint.SetFloat("_FerryLift",FerryLift);
        hullPaint.SetMatrix("_LastWaterFrame",transform.localToWorldMatrix*Matrix4x4.TRS(FlightPoint(0),
            Quaternion.LookRotation(_launchForward),Vector3.one*ReedFerryScale));
        ferry.GetComponent<Renderer>().SetPropertyBlock(hullPaint);
        Vector4[] knots=new Vector4[64];
        Vector3 lo=_castOff,hi=_castOff;
        for(int i=0;i<knots.Length;i++)
        {
            float age=(_goneAt-FerryLift)*i/(knots.Length-1);
            Vector3 center=FlightPoint(age);
            Vector3 stern=center+FlightRotation(age)*(new Vector3(0,-.32f,-8.8f)*ReedFerryScale);
            knots[i]=new Vector4(stern.x,stern.y,stern.z,0);
            lo=Vector3.Min(lo,stern);hi=Vector3.Max(hi,stern);
        }
        _trailInk.SetVectorArray("_Stern",knots);
        _trailInk.SetVector("_Passage",new Vector4(FerryLift,_fadeAt,_goneAt,FlightTrailLife));
        _flightTrail.GetComponent<MeshRenderer>().localBounds=new Bounds((lo+hi)*.5f,hi-lo+Vector3.one*12f);
    }

    private float CoastPhase(float age)
    {
        // Finish the release already in progress. Its recovered handles soften to a stop.
        return Mathf.Min(1f,_launchPhase + (.070f/_launchPeriod)*(1f-Mathf.Exp(-Mathf.Max(0f,age)/.070f)));
    }

    private Vector3 FlightPoint(float age)
    {
        float near=Mathf.Min(age,_crossAge), q=near/_crossAge, after=Mathf.Max(0f,age-_crossAge);
        float speed=_riverSpeed+_approachAcceleration*_crossAge;
        float along=_riverSpeed*near+.5f*_approachAcceleration*near*near + speed*after+.85f*after*after;
        float aim=q*q*q*(10f+q*(-15f+6f*q));
        float rise=_pupil.y-.65f-_castOff.y;
        float bend=Mathf.Max(0f,age-_turnAge);
        float curve=bend*bend*EaseCue(bend,0,.51f);
        // Carry the measured water bob and the remaining scull travel out of the water.
        float water=1f-EaseCue(age,0,.60f);
        Vector3 p=_castOff+new Vector3(along,rise*q*q+2f*rise*after/_crossAge+.12f*after*after+.74f*curve,
                    (_pupil.z-_castOff.z)*aim-5.30f*curve);
        p+=water*(_launchForward*(.34f*ScullTravel(CoastPhase(age)))+Vector3.up*(ReedFerryScale*.08f*Mathf.Sin((FerryLift+age)*1.42f)));
        return p;
    }

    private Quaternion FlightRotation(float age)
    {
        Vector3 velocity=FlightPoint(age+.012f)-FlightPoint(Mathf.Max(0,age-.012f));
        Quaternion heading=Quaternion.Slerp(Quaternion.LookRotation(_launchForward),Quaternion.LookRotation(velocity),
            EaseCue(age,0,.48f));
        return heading*Quaternion.AngleAxis(-11f*EaseCue(age,_turnAge,_turnAge+1.4f),Vector3.forward);
    }

    private void FlightPose(float age)
    {
        if (_glideHeld && age>=1.05f)return;
        _glideHeld=age>=1.05f;
        float weight=EaseCue(age,0,.54f);
        Vector3 hips=Vector3.zero;
        if(weight<1f)
        {
            _duetClips[3].SampleAnimation(_duetRigs[0],CoastPhase(age));
            hips=_rowingJoints[0].localPosition;
            for(int j=0;j<_rowingJoints.Length;j++)
                if(_rowingJoints[j]) _wetPose[j]=_rowingJoints[j].localRotation;
        }
        _duetClips[5].SampleAnimation(_duetRigs[0],Mathf.Clamp01(age/1.05f));
        if(weight<1f)
        {
            _rowingJoints[0].localPosition=Vector3.Lerp(hips,_rowingJoints[0].localPosition,weight);
            for(int j=0;j<_rowingJoints.Length;j++)
                if(_rowingJoints[j])_rowingJoints[j].localRotation=Quaternion.Slerp(_wetPose[j],_rowingJoints[j].localRotation,weight);
        }
    }

    private void FerryAt(float t, float s)
    {
        if (_flightTrail && (_lastOffset!=strokeAccentOffset ||
            _departureCues!=new Vector4(ferryEyePassage,ferryTurn,ferryFadeStart,ferryFadeEnd))) PlotDeparture();
        float age=t-FerryLift;
        bool aloft=age>=0f, visible=t>=BoatArrival && t<_goneAt;
        if (_flightTrail)
        {
            bool hasTrail=age>0f && t<_goneAt+FlightTrailLife;
            if (_flightTrail.gameObject.activeSelf!=hasTrail) _flightTrail.gameObject.SetActive(hasTrail);
            float fade=EaseCue(t,_fadeAt,_goneAt);
            VRCShader.SetGlobalFloat(_fadeId,fade);
        }
        if(!aloft)_glideHeld=false;
        if (ferry.gameObject.activeSelf != visible) ferry.gameObject.SetActive(visible);
        if (_waterGlint)
        {
            bool localWater = visible && t < 77.4f;
            if (_waterGlint.gameObject.activeSelf != localWater) _waterGlint.gameObject.SetActive(localWater);
            if (localWater) _waterGlint.localPosition = new Vector3(0,-.658f-.08f*Mathf.Sin(t*1.42f),0);
        }
        if (aloft)
        {
            if(visible){ferry.localPosition=FlightPoint(age);ferry.localRotation=FlightRotation(age);}
            // The last surface disturbance ages at its birth station. Flying has no water reflection.
            VRCShader.SetGlobalVector(_boatFlowId,new Vector4(ScullLane,_launchStation,
                1f-EaseCue(age,0,.63f),1f/ReedFerryScale));
            return;
        }
        if (!visible) return;
        float dock = EaseCue(t,BoatArrival,UpperBlue+.4f);
        float depart = EaseCue(t,Landing+.48f,81.8f);
        float lead = FerryLead(t);
        // Give the near blade a sightline over the raised causeway as well as physical clearance.
        float side = Mathf.Lerp(Mathf.Lerp(-76f,-8.15f,dock),ScullLane,depart);
        // Displace about the scored station. The recovery brings the same hull back to its path.
        if (_scullSample.x == 3f) lead += .34f*ScullTravel(_scullSample.y);
        float hullScale = ferry.localScale.y;
        float waterline = -1.62f + hullScale * (.67f + .08f*Mathf.Sin(t*1.42f));
        PlaceActor(ferry,s+lead,side,waterline);
        VRCShader.SetGlobalVector(_boatFlowId,new Vector4(side,s+lead,dock,1f/hullScale));
    }

    private void DuetAt(float t)
    {
        if (t < Summon || t >= _goneAt) SetOarStage(0);
        bool hasBoat = t >= BoatArrival && t < _goneAt;
        bool fading=hasBoat && t>_fadeAt;
        if(_fadingSkin!=fading)
        {
            _fadingSkin=fading;
            _passengerSkin.sharedMaterials=fading || _arrivalStage==1 ? _formingSkins : _solidSkins;
        }
        if (hasBoat)
        {
            _benchInPair = _anubisPair.InverseTransformPoint(ferry.TransformPoint(new Vector3(0f,-.26f,-.85f)));
            _boatInPair = Quaternion.Inverse(_anubisPair.rotation) * ferry.rotation;
            VRCShader.SetGlobalVector(_benchId,new Vector4(_benchInPair.x,_benchInPair.y,_benchInPair.z,_boatInPair.eulerAngles.y*Mathf.Deg2Rad));
        }
        for (int i=0;i<2;i++)
        {
            Transform light = _palmLights[i];
            float hit = i == 0 ? UpperBlue : LowerBlue;
            bool glint = t >= hit && t < OpenWord+.23f;
            if (light.gameObject.activeSelf != glint) light.gameObject.SetActive(glint);
            if (glint)
            {
                float burst = Mathf.Clamp01(1f-(t-hit)/.31f);
                float size = (.16f + .84f*burst*burst)*(1f-EaseCue(t,OpenWord,OpenWord+.23f));
                light.localScale = Vector3.one * size;
            }
            if(i==1 && _sprinting)continue;
            var dancer = _anubisDancers[i];
            bool posed = t >= DuetStart && (i==0 || t < DuetEnd);
            bool visible = i!=0 || t < _goneAt;
            if (dancer.gameObject.activeSelf!=visible) dancer.gameObject.SetActive(visible);
            if (!visible) { _passengerSettled=false; continue; }
            if (dancer.enabled == posed) dancer.enabled = !posed;
            if (!posed && t < DuetStart) _passengerSettled=false;
            StageDancer(dancer.transform,i,t,_benchInPair,_boatInPair);
            if (i==0 && t>=Summon) ScullAt(t);
            else if (posed && (i!=0 || !_passengerSettled || t < DuetEnd))
                _duetClips[i].SampleAnimation(_duetRigs[i],Mathf.Clamp(t-DuetStart,0f,DuetEnd-DuetStart));
            if (i==0) _passengerSettled = posed && t >= DuetEnd;
        }
    }

    private void SetOarStage(int stage)
    {
        if (stage == _oarStage) return;
        _oarStage = stage;
        _passengerSettled = false;
        for (int i=0;i<2;i++)
        {
            _oars[i].gameObject.SetActive(stage>0);
            _oars[i].GetChild(0).gameObject.SetActive(stage==1);
            _oarSkins[i].sharedMaterial = stage==1 ? _oarForm : _oarSolid;
            _bladeSpray[i].gameObject.SetActive(false);
        }
        _prowLight.gameObject.SetActive(stage==3);
    }

    public static float DriveForce(float phase)
    {
        return EaseCue(phase,0f,DriveAttack)*(1f-EaseCue(phase,DriveHold,DriveEnd));
    }

    // Integral of the cubic attack / plateau / release. Its derivative is the force
    // driving both submerged blades. The return stroke is separately feathered.
    private static float RampArea(float u) { return u*u*u*(1f-.5f*u); }
    public static float ScullTravel(float phase)
    {
        float fall = DriveEnd-DriveHold;
        float u = Mathf.Clamp01((phase-DriveHold)/fall);
        float area = DriveAttack*RampArea(Mathf.Clamp01(phase/DriveAttack))
            + Mathf.Clamp(phase-DriveAttack,0f,DriveHold-DriveAttack) + fall*(u-RampArea(u));
        float total = DriveHold-.5f*DriveAttack+.5f*fall;
        return area/total*(1f-EaseCue(phase,.38f,.86f));
    }

    private static float StrokeStart(float[] times,int beat,float offset)
    {
        return times[beat]+offset-DriveCrest*(times[beat+1]-times[beat]);
    }

    // Clip, sample within clip, most recent drive. Bracket against actual kick times
    // on both sides of the accent so playback and direct seeks choose the same event.
    public static Vector3 ScullScore(float t,int beat,float[] times,float offset)
    {
        float prep=Mathf.InverseLerp(Summon,OarsReady,t);
        if(times==null || times.Length<=LastStrokeEnd+1) return new Vector3(2,prep,-1);
        float first=StrokeStart(times,FirstStroke,offset), end=StrokeStart(times,LastStrokeEnd,offset);
        if(t<first-.83f) return new Vector3(2,prep,-1);
        if(t<first) return new Vector3(4,Mathf.InverseLerp(first-.83f,first,t),-1);
        if(t>=end)
        {
            if(t<end+.62f) return new Vector3(4,1f-Mathf.InverseLerp(end,end+.62f,t),LastStrokeEnd-1);
            return new Vector3(2,1f-.73f*EaseCue(t,end+.62f,110.20f),LastStrokeEnd-1);
        }
        int k=Mathf.Clamp(beat,FirstStroke,LastStrokeEnd-1);
        if(k>FirstStroke && t<StrokeStart(times,k,offset)) k--;
        else if(k+1<LastStrokeEnd && t>=StrokeStart(times,k+1,offset)) k++;
        float peak=times[k]+offset;
        float phase=t<peak ? DriveCrest*Mathf.InverseLerp(StrokeStart(times,k,offset),peak,t)
            : Mathf.Lerp(DriveCrest,1f,Mathf.InverseLerp(peak,StrokeStart(times,k+1,offset),t));
        return new Vector3(3,phase,k);
    }

    private Vector4 WaterDeposit(int beat)
    {
        if(beat<FirstStroke) return new Vector4(0,-100,0,0);
        float peak=_kickTimes[beat]+strokeAccentOffset;
        float station=DistanceAt(peak)+FerryLead(peak)+.34f*ScullTravel(DriveCrest);
        float speed=(DistanceAt(peak+.05f)+FerryLead(peak+.05f)-DistanceAt(peak-.05f)-FerryLead(peak-.05f))*10f;
        return new Vector4(station,peak,ScullLane,speed);
    }

    private void ScullAt(float t)
    {
        int clip=(int)_scullSample.x, beat=(int)_scullSample.z;
        float u=_scullSample.y;
        bool flying=t>=FerryLift;
        bool pulling=clip==3 && !flying;
        if(flying)beat=_lastWetBeat;
        // The stroke clip starts during the catch. The scored crest is the first
        // loaded, submerged drive and the common timestamp for air and water.
        bool fieldVisible=flying || (pulling && t>=_firstLoadedDrive);
        float prep=Mathf.InverseLerp(Summon,OarsReady,t);
        SetOarStage(fieldVisible ? 3 : (t<OarsReady ? 1 : 2));
        if(flying) FlightPose(t-FerryLift);
        else { _glideHeld=false; _duetClips[clip].SampleAnimation(_duetRigs[0],u); }
        float gather=pulling ? Mathf.Max(EaseCue(u,.69f,.94f),1f-EaseCue(u,0f,DriveAttack)) : 0f;
        float visibility=pulling && beat==LastStrokeEnd-1 ? 1f-EaseCue(u,.72f,.99f) : prep;
        if(flying)
        {
            u=CoastPhase(t-FerryLift);
            float leaving=1f-EaseCue(t,FerryLift,FerryLift+.45f);
            gather=EaseCue(u,.69f,.94f)*leaving;
            _driveForce=DriveForce(u)*leaving;
            visibility=1f-EaseCue(t,_fadeAt,_goneAt);
        }
        VRCShader.SetGlobalVector(_scullId,new Vector4(pulling || flying ? u : 0f,_driveForce,visibility,gather));
        if(beat!=_depositedBeat || strokeAccentOffset!=_depositedOffset)
        {
            _depositedBeat=beat;
            _depositedOffset=strokeAccentOffset;
            VRCShader.SetGlobalVector(_impulseId,WaterDeposit(beat));
            VRCShader.SetGlobalVector(_previousImpulseId,WaterDeposit(beat-1));
        }
        if(fieldVisible)
        {
            // Hull-local silhouette guides travel with the actual pose. Each eye opens its
            // own sightline through foreground energy without reducing the far-flank mantle.
            Vector3 head=ferry.InverseTransformPoint(_rowHead.position);
            Vector3 grip=ferry.InverseTransformPoint(_oars[1].position);
            VRCShader.SetGlobalVector(_figureId,new Vector4(head.x,head.y,head.z,1));
            VRCShader.SetGlobalVector(_gripId,new Vector4(grip.x,grip.y,grip.z,1));
        }
        for(int i=0;i<2;i++)
        {
            bool wet=false;
            if(fieldVisible && !flying && u>0f && u<.34f)
            {
                Vector3 blade=ferry.InverseTransformPoint(_oars[i].TransformPoint(new Vector3(0,0,1.77f)));
                float waterY=-.67f-.08f*Mathf.Sin(t*1.42f);
                wet=blade.y<waterY+.10f;
                if(wet) _bladeSpray[i].localPosition=new Vector3(blade.x,waterY+.035f,blade.z);
            }
            if(_bladeSpray[i].gameObject.activeSelf!=wet) _bladeSpray[i].gameObject.SetActive(wet);
        }
    }

    // The first lip of the paper eye is a plane across the road. Route metres refer to
    // the centre line. The runner's distance table also includes the radius of his lane.
    [Header("Ending passage")]
    [Tooltip("Full-song seconds at the /b/ in the final sung 'one thread of blue'.")]
    public float finalThreadBlue = 111.995f;
    public const float FinalRunout=7.20f, ArrivalSettle=1.68f, ArrivalClipSlot=2f;
    public const float LastBodyLife=1.86f, LastThreadLife=6.04f;
    private AnimationClip _roomPose;
    private Transform _lastThread;
    private int _threadMarkId, _threadAxisId;
    private bool _holdingStar;
    private float _armedBlue;

    // Integral of the braking velocity (1-u)^3. The first derivative at the
    // join is the sprint's full terminal speed; the final mark is common to all seats.
    public static float BrakeTravel(float age,float speed)
    {
        float left=1-Mathf.Clamp01(age*speed/(4*FinalRunout));
        return FinalRunout*(1-left*left*left*left);
    }
    public static float BrakeSide(float age,float side){return side*(1-EaseCue(age,.008f,.365f));}
    public static float TurnToDoor(float age){return -180f*EaseCue(age,.18f,1.05f);}
    public const float SprintBlend=.34f, StepSpacing=.128f, StrideLife=4f*StepSpacing;
    public const float StrideScale=50f, ContactLength=1.58f;
    private Transform _sprintMarker, _history, _threads, _runner, _mantle;
    private Transform[] _prints=new Transform[4], _liveJoints, _printJoints;
    private GameObject[] _printRigs=new GameObject[4];
    private SkinnedMeshRenderer[] _printSkins=new SkinnedMeshRenderer[4];
    private int[] _deposits=new int[]{-1,-1,-1,-1};
    private Vector4[] _jointsAtBirth=new Vector4[36], _knots=new Vector4[45];
    private AnimationClip _strideClip, _plantClip;
    private Material _threadInk;
    private MaterialPropertyBlock _inkBlock;
    private Transform _pushToe;
    private bool _pushPlaced;
    private float[] _laneArc;
    private int _sprintLane=-1, _sprintClockId, _figureCentreId;
    private float _eyeStation, _t0, _v0, _runLength, _runDuration, _runSide;
    private bool _sprinting;

    public Vector3 LanePoint(float s,float side)
    {
        return LocalPoint(s)+Vector3.Cross(Vector3.up,LocalForward(s))*side;
    }
    public float EyeStation(Vector3 point) {return NearestMetre(point);}
    public float RunSide(int lane){return _formation[lane].x+1.05f*DuetScale;}
    public float[] SprintArc(int lane,float marker)
    {
        const int segments=128;
        float[] arc=new float[segments+1];
        float side=RunSide(lane);
        Vector3 previous=LanePoint(marker,side);
        for(int i=1;i<=segments;i++){
            Vector3 here=LanePoint(Mathf.Lerp(marker,routeLength,i/(float)segments),side);
            arc[i]=arc[i-1]+Vector3.Distance(previous,here);previous=here;
        }
        return arc;
    }
    public Vector4 SprintMeasure(int lane,float marker,float duration,float length)
    {
        float ahead=5f+_formation[lane].y;
        float lo=0f,hi=duration;
        for(int i=0;i<24;i++){
            float t=(lo+hi)*.5f;
            if(ScoreDistance(t,duration,routeLength)+ahead<marker)lo=t;else hi=t;
        }
        float start=(lo+hi)*.5f,cruise=25f*routeLength/(25f*duration-300f);
        float v=cruise*Mathf.SmoothStep(0f,1f,Mathf.Clamp01((duration-start)/15f));
        return new Vector4(start,v,length,length/(2f*v));
    }
    public static float SprintMetres(float age,float duration,float v)
    {
        float u=Mathf.Clamp01(age/duration);
        return v*duration*(u+u*u);
    }
    // Integral of 1/stride length. Both the length and the number of steps per second grow.
    public static float StrideCount(float metres){return .032f+Mathf.Log(1f+.055f*metres/14.5f)/.055f;}
    public static float StrideMetres(float count){return 14.5f/.055f*(Mathf.Exp(.055f*(count-.032f))-1f);}
    public static float SprintYaw(float age){return -90f*(1f-EaseCue(age,0f,SprintBlend));}
    private float RunStation(float metres)
    {
        int lo=0,hi=_laneArc.Length-1;
        while(hi-lo>1){int mid=(lo+hi)/2;if(_laneArc[mid]<=metres)lo=mid;else hi=mid;}
        float f=Mathf.InverseLerp(_laneArc[lo],_laneArc[hi],metres);
        return Mathf.Lerp(_eyeStation,routeLength,(lo+f)/(_laneArc.Length-1));
    }
    private void BindSprint(AnimationClip[] clips)
    {
        _runner=_anubisDancers[1].transform;_mantle=_standingField.transform;
        _sprintMarker=_anubisPair.Find("Eye sprint marker");
        _sprintMarker.SetParent(transform,false);
        _eyeStation=EyeStation(_sprintMarker.localPosition);
        _history=_anubisPair.Find("Stride histories");
        _history.SetParent(transform,false);_history.localScale=Vector3.one*DuetScale;
        _lastThread=_anubisPair.Find("One thread of blue");
        _lastThread.SetParent(transform,false);
        _lastThread.localScale=Vector3.one*DuetScale;
        _threadMarkId=VRCShader.PropertyToID("_UdonLastMark");
        _threadAxisId=VRCShader.PropertyToID("_UdonLastRight");
        _threads=_history.Find("Trailing currents");
        _threadInk=_threads.GetComponent<MeshRenderer>().material;
        _inkBlock=new MaterialPropertyBlock();
        _sprintClockId=VRCShader.PropertyToID("_UdonSprintClock");
        _figureCentreId=VRCShader.PropertyToID("_UdonStrideFigure");
        for(int i=0;i<clips.Length;i++){
            if(clips[i].name=="Room - offer the last thread")_roomPose=clips[i];
            if(clips[i].name=="Eye - plant and turn")_plantClip=clips[i];
            if(clips[i].name=="Eye - running stride")_strideClip=clips[i];
        }
        Animator a=_anubisDancers[1];
        _liveJoints=new Transform[]{a.GetBoneTransform(HumanBodyBones.LeftUpperArm),a.GetBoneTransform(HumanBodyBones.RightUpperArm),
            a.GetBoneTransform(HumanBodyBones.LeftHand),a.GetBoneTransform(HumanBodyBones.RightHand),a.GetBoneTransform(HumanBodyBones.Hips),
            a.GetBoneTransform(HumanBodyBones.LeftLowerLeg),a.GetBoneTransform(HumanBodyBones.RightLowerLeg),
            a.GetBoneTransform(HumanBodyBones.LeftFoot),a.GetBoneTransform(HumanBodyBones.RightFoot)};
        _printJoints=new Transform[36];
        _pushToe=_anubisDancers[1].GetBoneTransform(HumanBodyBones.RightToes);
        for(int k=0;k<4;k++){
            Transform p=_history.Find("Impression "+k);
            _prints[k]=p;_printRigs[k]=p.Find("Anubis rig").gameObject;
            _printSkins[k]=p.GetComponentInChildren<SkinnedMeshRenderer>(true);
        }
        for(int j=0;j<9;j++){
            Transform b=_liveJoints[j];
            string path=b.name;
            while(b.parent!=_runner){b=b.parent;path=b.name+"/"+path;}
            for(int k=0;k<4;k++)_printJoints[k*9+j]=_prints[k].Find(path);
        }
    }
    private void PrepareSprint(int lane)
    {
        if(_sprintLane==lane)return;
        _sprintLane=lane;_laneArc=SprintArc(lane,_eyeStation);
        _pushPlaced=false;
        _threadInk.SetVector("_PushSite",new Vector4(0,0,0,-100));
        _runLength=_laneArc[_laneArc.Length-1];_runSide=RunSide(lane);
        Vector4 measure=SprintMeasure(lane,_eyeStation,_duration,_runLength);
        _t0=measure.x;_v0=measure.y;_runDuration=measure.w;
        VRCShader.SetGlobalVector(_sprintClockId,new Vector4(_t0,_t0+_runDuration,StrideLife,1f));
    }
    private void LeaveSprint()
    {
        _sprinting=false;
        _lastThread.gameObject.SetActive(false);_holdingStar=false;
        VRCShader.SetGlobalVector(_threadMarkId,Vector4.zero);
        if(_history.gameObject.activeSelf)_history.gameObject.SetActive(false);
        _runner.gameObject.SetActive(true);_anubisDancers[1].enabled=true;
        _runner.localPosition=Vector3.right*1.05f;_runner.localRotation=Quaternion.Euler(0,-90,0);
        _mantle.localPosition=Vector3.zero;_mantle.localRotation=Quaternion.identity;
        for(int k=0;k<4;k++)_deposits[k]=-1;
    }
    private void StridePose(Transform actor,GameObject rig,float age,float metres,float station)
    {
        Quaternion frame=Quaternion.LookRotation(LocalForward(station));
        actor.SetPositionAndRotation(transform.TransformPoint(LanePoint(station,_runSide)),
            transform.rotation*frame*Quaternion.Euler(0f,SprintYaw(age),0f));
        if(age<SprintBlend) _plantClip.SampleAnimation(rig,_sprintLane+age);
        else _strideClip.SampleAnimation(rig,metres/StrideScale);
    }
    private void Impression(int k,int id)
    {
        if(_deposits[k]==id)return;
        _deposits[k]=id;
        float age=id*StepSpacing,birth=_t0+age,metres=SprintMetres(age,_runDuration,_v0);
        float s=RunStation(metres);Transform actor=_prints[k];
        StridePose(actor,_printRigs[k],age,metres,s);
        Vector3 dir=transform.TransformDirection(LocalForward(s));
        _inkBlock.SetVector("_Print",new Vector4(birth,age/_runDuration,Mathf.Repeat(StrideCount(metres),1f),id));
        _inkBlock.SetVector("_RunForward",new Vector4(dir.x,dir.y,dir.z,0));
        _printSkins[k].SetPropertyBlock(_inkBlock);
        for(int j=0;j<9;j++){
            Vector3 p=_printJoints[9*k+j].position;_jointsAtBirth[9*k+j]=new Vector4(p.x,p.y,p.z,birth);
        }
    }
    private void SetThreadMark()
    {
        _armedBlue=finalThreadBlue; Vector3 centre=_lastThread.position;
        VRCShader.SetGlobalVector(_threadMarkId,new Vector4(centre.x,centre.y,centre.z,finalThreadBlue));
        Vector3 axis=_lastThread.right/DuetScale;
        VRCShader.SetGlobalVector(_threadAxisId,new Vector4(axis.x,axis.y,axis.z,1f/DuetScale));
    }
    private void ArrivalAt(float t,float age)
    {
        if(_armedBlue!=finalThreadBlue)SetThreadMark();
        bool ink=t>=finalThreadBlue && t<finalThreadBlue+LastThreadLife;
        if(_lastThread.gameObject.activeSelf!=ink)_lastThread.gameObject.SetActive(ink);
        bool visible=t<finalThreadBlue+LastBodyLife;
        if(_runner.gameObject.activeSelf!=visible)_runner.gameObject.SetActive(visible);
        if(!visible){_holdingStar=false;return;}

        if(age<ArrivalSettle){
            Vector3 f=tangents[tangents.Length-1];
            Vector3 p=LanePoint(routeLength,BrakeSide(age,_runSide))+f*BrakeTravel(age,3*_v0);
            p.y=Mathf.Lerp(p.y,_lastThread.localPosition.y,EaseCue(age,0,.4f));
            Quaternion direction=transform.rotation*Quaternion.LookRotation(f);
            _runner.SetPositionAndRotation(transform.TransformPoint(p),direction*Quaternion.Euler(0,TurnToDoor(age),0));
        }else _runner.SetPositionAndRotation(_lastThread.position,_lastThread.rotation);
        if(!_holdingStar || age<ArrivalSettle)
            _roomPose.SampleAnimation(_duetRigs[1],_sprintLane*ArrivalClipSlot+Mathf.Min(age,ArrivalSettle));
        _holdingStar=age>=ArrivalSettle;
    }
    private void RunAt(float t)
    {
        float age=Mathf.Max(0,t-_t0),headAge=Mathf.Min(age,_runDuration);
        float arrivalAge=age-_runDuration;
        if(arrivalAge>=StrideLife){
            if(_history.gameObject.activeSelf)_history.gameObject.SetActive(false);
            ArrivalAt(t,arrivalAge);
            return;
        }
        if(!_history.gameObject.activeSelf)_history.gameObject.SetActive(true);
        if(!_runner.gameObject.activeSelf)_runner.gameObject.SetActive(true);
        if(_lastThread.gameObject.activeSelf)_lastThread.gameObject.SetActive(false);
        _holdingStar=false;
        float metres=SprintMetres(headAge,_runDuration,_v0),s=RunStation(metres);
        if(!_pushPlaced){
            // Deposit the first fully loaded toe-off at its actual contact with the road.
            float push=StrideMetres(.5f)+ContactLength;
            float release=.5f*_runDuration*(Mathf.Sqrt(1f+4f*push/(_v0*_runDuration))-1f);
            float floor=RunStation(push);
            StridePose(_runner,_duetRigs[1],release,push,floor);
            Vector3 toe=transform.InverseTransformPoint(_pushToe.position);
            toe.y=LocalPoint(floor).y+.028f;toe=transform.TransformPoint(toe);
            _threadInk.SetVector("_PushSite",new Vector4(toe.x,toe.y,toe.z,_t0+release));
            _threadInk.SetVector("_PushAhead",transform.TransformDirection(LocalForward(floor)));
            _pushPlaced=true;
        }
        // Keep the last pose available even on a direct seek into the fading train.
        StridePose(_runner,_duetRigs[1],headAge,metres,s);
        Vector3 centre=_liveJoints[4].position+Vector3.up*.20f;
        VRCShader.SetGlobalVector(_figureCentreId,new Vector4(centre.x,centre.y,centre.z,1));
        Quaternion road=transform.rotation*Quaternion.LookRotation(LocalForward(s));
        _mantle.SetPositionAndRotation(_runner.position-road*(Vector3.right*(DuetScale*1.05f)),road);
        int last=Mathf.FloorToInt(headAge/StepSpacing);
        for(int j=0;j<9;j++){
            Vector3 p=_liveJoints[j].position;_knots[j]=new Vector4(p.x,p.y,p.z,_t0+headAge);
        }
        for(int n=0;n<4;n++){
            int id=last-n,k=(id+4)%4;
            bool show=id>=0 && age-id*StepSpacing<StrideLife;
            if(_prints[k].gameObject.activeSelf!=show)_prints[k].gameObject.SetActive(show);
            if(id>=0)Impression(k,id);
            for(int j=0;j<9;j++)_knots[9*(n+1)+j]=id>=0?_jointsAtBirth[9*k+j]:_knots[9*n+j];
        }
        _threads.position=.5f*((Vector3)_knots[4]+(Vector3)_knots[40]);
        _threadInk.SetVectorArray("_StrideJoints",_knots);
        if(arrivalAge>=0)ArrivalAt(t,arrivalAge);
    }

    private void StandingPower(float t)
    {
        // The first drive fires once on the song clock. Later packets use the recorded
        // beat, including the final section when the ferry is no longer being updated.
        int stage=t<_firstLoadedDrive || _firstLoadedDrive<=0f ? 0 : t<_firstLoadedDrive+StandingBurstEnd ? 1 : 2;
        if(stage!=_standingStage)
        {
            _standingStage=stage;
            if(stage>0 || _arrivalStage==2)
                _standingSkin.sharedMaterials=stage>0 ? _heronSkins : _solidSkins;
            _standingBurst.SetActive(stage==1);
        }
        bool sparks=stage>0 && (!_sprinting || t<_t0+.36f);
        if(_standingSparks.activeSelf!=sparks)_standingSparks.SetActive(sparks);
        bool field=stage>0 && standingFieldIntensity>0f && (!_sprinting || t<_t0+_runDuration);
        if(_standingField.activeSelf!=field)_standingField.SetActive(field);
        // The older two-actor draw still carries the boat passenger's last wet releases.
        bool oldTrail=_arrivalStage>0 && (stage==0 || t<FerryLift+.15f);
        if(_anubisTrail.enabled!=oldTrail)_anubisTrail.enabled=oldTrail;
        if(stage==0)return;
        Vector2 lane=_localLane>=0 ? _formation[_localLane] : Vector2.zero;
        float beatTime=kickBeat.x>=0 ? _kickTimes[_kickIndex] : -100f;
        Vector4 road=new Vector4(lane.x,lane.y,beatTime,standingFieldIntensity);
        if(road!=_standingRoad)
        {
            _standingRoad=road;
            VRCShader.SetGlobalVector(_standingRoadId,road);
        }
    }

    private void DanceAnubis()
    {
        int beat = (int)kickBeat.x;
        Vector3 pose = AnubisPose(kickBeat, beat > 0 ? _kickStrengths[beat - 1] : 0f);
        for (int i = 0; i < _anubisDancers.Length; i++)
        {
            // The facing partner answers four counts across the same phrase.
            if (!_anubisDancers[i].isActiveAndEnabled) continue;
            _anubisDancers[i].SetFloat("BeatCycle", Mathf.Repeat(pose.x + .5f * i, 1f));
            _anubisDancers[i].SetFloat("KickStrength", pose.y);
            _anubisDancers[i].SetFloat("DanceFigure", pose.z);
        }
    }

    private void BoardFloat(VRCPlayerApi viewer, float clock)
    {
        // Exit, teleport, then enter the standing station on separate frames. In VRChat
        // a station can reject a teleport, and the buggy runs its own station-exit events.
        if (clock > 10f)
        {
            EndFloat(false, false);
            return;
        }
        if (Time.time < _nextBoard) return;
        if (seats.ExitLocalVehicle())
        {
            _nextBoard = Time.time + .12f;
            return;
        }
        VRCStation station = floatStations[_localLane];
        if (!_atStation)
        {
            _atStation = true;
            Expose(0f);
            viewer.SetVelocity(Vector3.zero);
            viewer.TeleportTo(station.transform.position, station.transform.rotation, VRC_SceneDescriptor.SpawnOrientation.AlignPlayerWithSpawnPoint, false);
            return;
        }
        _nextBoard = Time.time + .25f;
        station.UseStation(viewer);
    }

    public void EnterFloat(int lane)
    {
        if (_localLane != lane || _riding) return;
        _riding = true;
        Networking.LocalPlayer.Immobilize(true);
    }

    public void ExitFloat(int lane)
    {
        if (_localLane == lane && _riding) EndFloat(false, false);
    }

    private void EndFloat(bool exitStation, bool arrived)
    {
        int lane = _localLane;
        if (lane < 0) return;
        bool wasRiding = _riding;
        _localLane = -1;
        _riding = false;
        _atStation = false;
        _musicStarted = false;
        VRCPlayerApi viewer = Networking.LocalPlayer;
        if (wasRiding && Utilities.IsValid(viewer))
        {
            if (exitStation) floatStations[lane].ExitStation(viewer);
            viewer.Immobilize(false);
            viewer.SetVelocity(Vector3.zero);
        }
        // Completed reservations expire just after arrival; each peer gets to settle
        // its station before any manifest update can recycle it.
        if (!arrived) seats.CancelReservation(_departure);
        if (finishTablet) finishTablet.SetActive(true);
        if (score) score.Stop();
        RestoreShell();
        ClearView();
    }

    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal) EndFloat(true, false);
    }

    private void OnDisable()
    {
        EndFloat(true, false);
        RestoreShell();
        ClearView();
    }

    private void Observe(Vector3 local)
    {
        if (!_seenOpen && revealedBridge && revealedBridge.activeInHierarchy) _seenOpen = true;
        if (!_seenOpen || Mathf.Abs(local.y) > 32f || local.z < -80f || local.z > route[route.Length-1].z + 85f ||
            local.x < -1500f || local.x > 85f)
        {
            if (_lastVisibleAt > -9000f) ClearView();
            return;
        }
        float along = NearestMetre(local);
        if (along < 0f) { if (_lastVisibleAt > -9000f) ClearView(); return; }
        Expose(along);
        SetArt(TimeAt(along), along, false);
    }

    private void RestoreShell()
    {
        if (_hidShell && chamberShell) chamberShell.enabled = _previousShell;
        _hidShell = false;
    }

    private float DistanceAt(float t)
    {
        return ScoreDistance(t,_duration,routeLength);
    }

    public static float ScoreDistance(float t,float duration,float routeLength)
    {
        const float ramp = 15f;
        float total = 25f * duration - 300f;
        if (t < ramp)
        {
            float u = Mathf.Clamp01(t/ramp);
            return (10f*t + 15f*ramp*u*u*u*(1f-.5f*u)) * routeLength/total;
        }
        if (t <= duration-ramp) return (25f*t-112.5f) * routeLength/total;
        float v = Mathf.Clamp01((duration-t)/ramp);
        return routeLength - (25f*ramp*v*v*v*(1f-.5f*v)) * routeLength/total;
    }

    private float TimeAt(float s)
    {
        float a=0f, b=_duration;
        for (int i=0;i<13;i++) { float m=(a+b)*.5f; if (DistanceAt(m)<s) a=m; else b=m; }
        return (a+b)*.5f;
    }

    private Vector3 LocalPoint(float s)
    {
        float k = Mathf.Clamp01(s/routeLength)*(route.Length-1);
        int i = Mathf.Min((int)k,route.Length-2);
        float f=k-i, step=routeLength/(route.Length-1);
        return Vector3.LerpUnclamped(route[i],route[i+1],f*f*(3f-2f*f))+
            (tangents[i]*(1f-f)-tangents[i+1]*f)*(f*(1f-f)*step);
    }
    private Vector3 LocalForward(float s)
    {
        float k=Mathf.Clamp01(s/routeLength)*(route.Length-1);
        int i=Mathf.Min((int)k,route.Length-2);
        return Vector3.Lerp(tangents[i],tangents[i+1],k-i).normalized;
    }
    private float NearestMetre(Vector3 local)
    {
        float best=6400f; int index=-1;
        // Coarse then refine. This is only needed by spectators on foot.
        for(int k=0;k<route.Length;k+=4)
        {
            float d=(route[k]-local).sqrMagnitude;
            if(d<best){best=d;index=k;}
        }
        if(index<0)return -1f;
        best=99999f;float along=0f;
        int stop=Mathf.Min(route.Length-2,index+4);
        for(int j=Mathf.Max(0,index-4);j<=stop;j++)
        {
            Vector3 delta=route[j+1]-route[j];
            float f=Mathf.Clamp01(Vector3.Dot(local-route[j],delta)/delta.sqrMagnitude);
            float d=(route[j]+f*delta-local).sqrMagnitude;
            if(d<best){best=d;along=(j+f)*routeLength/(route.Length-1);}
        }
        return along;
    }

    private void Expose(float s)
    {
        if (Mathf.Abs(s-_lastVisibleAt)<3f) return;
        _lastVisibleAt=s;
        for(int i=0;i<bays.Length;i++)
        {
            bool visible = firstMetres[i]<s+230f && lastMetres[i]>s-175f;
            if(bays[i].activeSelf!=visible)bays[i].SetActive(visible);
        }
        if (_riding && s>32 && s<routeLength-45 && !_hidShell && chamberShell)
        {
            _previousShell=chamberShell.enabled; chamberShell.enabled=false; _hidShell=true;
        }
        if(s>=routeLength-45) RestoreShell();
    }

    private void LoadKickScore()
    {
        if (kickScore == null) return;
        byte[] data = kickScore.bytes;
        if (data.Length < 8 || data.Length % 4 != 0) return;
        int count = data.Length / 4;
        _kickTimes = new float[count];
        _kickStrengths = new float[count];
        for (int i = 0; i < count; i++)
        {
            int offset = i * 4;
            int ms = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
            _kickTimes[i] = ms * .001f;
            _kickStrengths[i] = data[offset + 3] / 255f;
        }
    }

    private void SilenceKick()
    {
        kickBeat = new Vector4(-1f, 0f, 0f, 0f);
        if (_kickShaderId != 0) VRCShader.SetGlobalVector(_kickShaderId, kickBeat);
    }

    private void SampleKick(float seconds, bool playing)
    {
        if (!playing || _kickTimes == null || seconds < _kickTimes[0] ||
            seconds >= _kickTimes[_kickTimes.Length - 1])
        {
            if (kickBeat.x >= 0f) SilenceKick();
            return;
        }
        // Keep the current interval between ticks. On a new beat or a seek, find
        // the two score anchors that surround the playback time.
        if (seconds < _kickTimes[_kickIndex] || seconds >= _kickTimes[_kickIndex + 1])
        {
            int lo = 0, hi = _kickTimes.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (_kickTimes[mid] <= seconds) lo = mid;
                else hi = mid;
            }
            _kickIndex = lo;
        }
        float phase = (seconds - _kickTimes[_kickIndex]) / (_kickTimes[_kickIndex + 1] - _kickTimes[_kickIndex]);
        float gain = _kickStrengths[_kickIndex];
        float attack = Mathf.Clamp01(phase / .043f);
        float release = 1f - Mathf.Clamp01((phase - .043f) / .61f);
        kickBeat = new Vector4(_kickIndex, phase, gain * attack * release * release, gain);
        VRCShader.SetGlobalVector(_kickShaderId, kickBeat);
    }

    private void SetArt(float t,float s,bool playing)
    {
        SetSceneryPhase(t,s);
        SampleKick(t, playing);
        if(playing && _kickTimes!=null && _kickTimes.Length>FirstStroke)
        {
            float trigger=_kickTimes[FirstStroke]+strokeAccentOffset;
            if(trigger!=_firstLoadedDrive)
            {
                _firstLoadedDrive=trigger;
                VRCShader.SetGlobalFloat(_firstDriveId,trigger);
            }
        }
        if (t>=Summon && t<FerryLift && playing)
            _scullSample = ScullScore(t,(int)kickBeat.x,_kickTimes,strokeAccentOffset);
        else _scullSample = Vector3.zero;
        _driveForce = _scullSample.x==3f ? DriveForce(_scullSample.y) : 0f;
        FerryAt(t,s);
        if (playing && _anubisPair && _localLane >= 0)
        {
            PrepareSprint(_localLane);
            Vector2 lane = _formation[_localLane];
            bool beyondEye=s+lane.y+5f>=_eyeStation;
            if(_sprinting && !beyondEye)LeaveSprint();
            if(!_sprinting && beyondEye){
                _sprinting=true;_anubisDancers[1].enabled=false;SetThreadMark();
            }
            float stage = EaseCue(t,DuetStart,UpperBlue-.3f) * (1f-EaseCue(t,Landing+.5f,80.4f));
            float advance = 6.8f * EaseCue(t,OpenWord-.05f,Takeoff);
            PlaceAnubis(s + Mathf.Lerp(lane.y,advance,stage),lane.x*(1f-stage));
        }
        if (playing && _anubisDancers != null && _anubisPair.gameObject.activeSelf)
        {
            if (_arrivalStage != 2 || t < AnubisFlutterStart + 1.50f) SetAnubisEntrance(t);
            bool duetVisible = t >= BoatArrival && t < _goneAt;
            if (duetVisible || _duetWasVisible || _anubisDancers[0].gameObject.activeSelf != (t < _goneAt)) DuetAt(t);
            _duetWasVisible = duetVisible;
            DanceAnubis();
            StandingPower(t);
            if(_sprinting)RunAt(t);
        }
        while(_beat<beats.Length-2 && beats[_beat+1]<=t) _beat++;
        if(t<beats[_beat]){_beat=0;while(_beat<beats.Length-2 && beats[_beat+1]<=t)_beat++;}
        float phase=Mathf.Clamp01((t-beats[_beat])/(beats[_beat+1]-beats[_beat]));
        float strength=playing ? (1f-phase)*(1f-phase) : 0f;
        Vector4 clock = new Vector4(t,s,strength,playing?1f:0f);
        mineral.SetVector("_Ride", clock);
        VRCShader.SetGlobalVector(_vaultClockId, clock);
        bool showHeron = playing && t >= _heronPath[0].w && t < _heronPath[_heronPath.Length - 1].w;
        if (heron.gameObject.activeSelf != showHeron) heron.gameObject.SetActive(showHeron);
        if (showHeron) FlyHeron(t, s);
    }

    // Each pair is elevation and backsweep in the joint's own frame, in degrees.
    // The wrist travels with its shoulder and follows the stroke slightly later.
    private Vector4 HeronWingAngles()
    {
        Vector4 glide = new Vector4(10f, 22f, -17f, 38f);
        Vector4 raised = new Vector4(46f, 9f, -26f, 32f);
        int index = (int)kickBeat.x;
        if (index < 0 || _kickStrengths == null || index >= _kickStrengths.Length) return glide;
        float phase = kickBeat.y;
        bool comingFromStroke = index > 0 && _kickStrengths[index - 1] > 0f;
        if (kickBeat.w <= 0f)
            return comingFromStroke ? Vector4.Lerp(raised, glide, Mathf.SmoothStep(0f, 1f, phase / .32f)) : glide;

        float arm = Mathf.SmoothStep(0f, 1f, phase / .205f)
                  * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.27f, .83f, phase)));
        float hand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.055f, .34f, phase))
                   * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.40f, .91f, phase)));
        float fold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.42f, .68f, phase))
                   * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.76f, 1f, phase)));
        float force = .77f + .23f * kickBeat.w;
        Vector4 stroke = new Vector4(
            raised.x - 84f * force * arm,
            raised.y - 13f * arm + 3f * fold,
            raised.z + force * (38f * arm + 34f * (arm - hand) - 14f * fold),
            raised.w - 29f * hand + 17f * fold);
        return comingFromStroke ? stroke : Vector4.Lerp(glide, stroke, Mathf.SmoothStep(0f, 1f, phase / .16f));
    }

    private void PoseHeronWings(Vector4 angles)
    {
        // Mesh bind order is body, left shoulder and wrist, then right shoulder and wrist.
        float twist = .16f * (angles.w - 5f);
        _heronBones[1].localRotation = Quaternion.Euler(0f, -angles.y, -angles.x);
        _heronBones[2].localRotation = Quaternion.Euler(twist, -angles.w, -angles.z);
        _heronBones[3].localRotation = Quaternion.Euler(0f, angles.y, angles.x);
        _heronBones[4].localRotation = Quaternion.Euler(twist, angles.w, angles.z);
    }

    private void FlyHeron(float time, float distance)
    {
        int last = _heronPath.Length - 1;
        if (time < _heronPath[_heronKey].w) _heronKey = 0;
        while (_heronKey < last - 1 && time >= _heronPath[_heronKey + 1].w) _heronKey++;
        Vector4 a = _heronPath[_heronKey], b = _heronPath[_heronKey + 1];
        Vector4 before = _heronPath[Mathf.Max(0, _heronKey - 1)];
        Vector4 after = _heronPath[Mathf.Min(last, _heronKey + 2)];
        float duration = b.w - a.w;
        float u = Mathf.Clamp01((time - a.w) / duration);
        Vector3 first = a, next = b;
        Vector3 tangentA = (b - before) * (duration / (b.w - before.w));
        Vector3 tangentB = (after - a) * (duration / (after.w - a.w));
        // Cubic Hermite in soundtrack time keeps both position and heading continuous.
        Vector3 offset = Vector3.LerpUnclamped(first, next, u*u*(3f - 2f*u))
                       + u*(1f-u)*((1f-u)*tangentA - u*tangentB);
        Vector3 velocity = (6f*u*(1f-u)*(next-first) + (1f-u)*(1f-3f*u)*tangentA
                           + u*(3f*u-2f)*tangentB) / duration;

        Vector4 wingAngles = HeronWingAngles();
        PoseHeronWings(wingAngles);
        float heave = .055f * Mathf.Clamp01((10f - wingAngles.x) / 44f);
        PlaceActor(heron, distance + offset.z, offset.x, offset.y + heave);

        float entryBank = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(34.55f, 36.35f, time));
        float forwardSpeed = Mathf.Max(8f, 25f + velocity.z);
        // The bird banks into the long, quiet turn under the folding vault.
        float glideTurn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(61f, 64f, time))
                        * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(67.5f, 70f, time)));
        float yaw = Mathf.Atan2(velocity.x, forwardSpeed) * Mathf.Rad2Deg + 33f*entryBank - 16f*glideTurn;
        float pitch = -Mathf.Atan2(velocity.y, forwardSpeed) * Mathf.Rad2Deg;
        float bank = Mathf.Clamp(-2f*velocity.x - 9f*entryBank + 10f*glideTurn, -30f, 25f);
        heron.localRotation *= Quaternion.Euler(pitch, yaw, bank);
    }
    private void PlaceActor(Transform actor,float s,float side,float y)
    {
        Vector3 f=LocalForward(s);
        actor.localPosition=LocalPoint(s)+Vector3.Cross(Vector3.up,f)*side+Vector3.up*y;
        actor.localRotation=Quaternion.LookRotation(f);
    }
    private void SetSceneryPhase(float t,float metres)
    {
        // Fold overlaps the two materials. The first blue retires the loom.
        // The river carries the painted motion from the onset of "stays".
        int phase = 0;
        if (t >= 42.119f && t < 78.266f)
            phase = t < 65.460f ? 1 : (t < 69.305f ? 2 : 3);
        if (_wovenReaches!=null && (phase==1 || phase==2))
            ShowMobileWeave(phase,metres);
        if (phase == _sceneryPhase) return;
        _sceneryPhase = phase;
        if (_weave) _weave.SetActive(phase == 1 || phase == 2);
        if (_billows) _billows.SetActive(phase >= 2);
        SetCloudDepth(phase >= 2);
    }

    private void ShowMobileWeave(int phase,float metres)
    {
        // Between two boundaries both submission and shader variants are constant.
        if (phase==_wovenPhase && metres>=_windowFrom && metres<_windowTo) return;
        _windowFrom=-100000f;_windowTo=100000f;
        for (int i=0;i<_wovenReaches.Length;i++)
        {
            Material ink=_wovenPigments[i];
            if (!ink) continue;
            Vector2 range=_wovenStations[i];
            // Enter, become entirely visible, start leaving, leave.
            Vector4 crossings=new Vector4(range.x-225f,range.y-225f,range.x+173f,range.y+173f);
            for (int j=0;j<4;j++)
            {
                float boundary=crossings[j];
                if(boundary<=metres)_windowFrom=Mathf.Max(_windowFrom,boundary);
                else _windowTo=Mathf.Min(_windowTo,boundary);
            }
            bool visible=metres>=crossings.x && metres<crossings.w;
            if(_wovenReaches[i].enabled!=visible)_wovenReaches[i].enabled=visible;
            if(phase!=_wovenPhase)
            {
                if(phase==2)ink.EnableKeyword("WOVEN_HANDOFF");
                else ink.DisableKeyword("WOVEN_HANDOFF");
            }
            if(!visible)continue;
            if(metres<crossings.y || metres>=crossings.z)ink.EnableKeyword("WOVEN_WINDOW");
            else ink.DisableKeyword("WOVEN_WINDOW");
        }
        _wovenPhase=phase;
    }

    private void SetCloudDepth(bool needed)
    {
        if (!Utilities.IsValid(Networking.LocalPlayer)) return;
        var cameraSettings = VRCCameraSettings.ScreenCamera;
        if (cameraSettings == null) return;
        int mode = (int)cameraSettings.DepthTextureMode;
        int depthBit = (int)DepthTextureMode.Depth;
        if (needed && (mode & depthBit) == 0)
        {
            cameraSettings.DepthTextureMode = (DepthTextureMode)(mode | depthBit);
            _ownsCloudDepth = true;
        }
        else if (!needed && _ownsCloudDepth)
        {
            cameraSettings.DepthTextureMode = (DepthTextureMode)(mode & ~depthBit);
            _ownsCloudDepth = false;
        }
    }

    private void ClearView()
    {
        SetSceneryPhase(0f,0f);
        SilenceKick();
        _lastVisibleAt=-99999f;
        if(bays!=null)for(int i=0;i<bays.Length;i++)if(bays[i]&&bays[i].activeSelf)bays[i].SetActive(false);
        if(ferry)ferry.gameObject.SetActive(false);
        if(_flightTrail)_flightTrail.gameObject.SetActive(false);
        _glideHeld=false;
        if(heron)heron.gameObject.SetActive(false);
        if (_anubisPair && _anubisPair.gameObject.activeSelf) _anubisPair.gameObject.SetActive(false);
        if (_oars!=null) SetOarStage(0);
        if (_sprinting)LeaveSprint();
        // The rigs warm up before the flutter. Suppress their draw calls before
        // activating the hierarchy on both the first ride and subsequent rides.
        if (_anubisWake) SetAnubisEntrance(0f);
        if (_standingSparks) StandingPower(-1f);
        _sprintLane=-1;
        _depositedBeat = -2;
        _passengerSettled = false;
        if (mineral) mineral.SetVector("_Ride", Vector4.zero);
        if (_vaultClockId != 0) VRCShader.SetGlobalVector(_vaultClockId, Vector4.zero);
    }
}
