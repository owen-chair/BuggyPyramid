using UdonSharp;
using UnityEngine;

public class eyeofhorusd : UdonSharpBehaviour
{
    [Header("Puzzle references")]
    public GameObject m_Statue1;
    public GameObject m_Statue2;
    public GameObject m_Laser1;
    public GameObject m_Laser2;
    public GameObject m_Eye;
    public GameObject m_Bloom;
    public AfterimageSeats crossingSeats;

    [Header("Alignment in statue-local yaw")]
    public float m_Statue1AngleBase;
    public float m_Statue2AngleBase;
    public float m_AngleTolerance = 5f;

    [Header("Horus relief and guardian optics")]
    public Renderer[] m_Reliefs;
    [Tooltip("West pair first, then east pair. Each shaft is a child of its calibrated sight axis.")]
    public Transform[] m_Shafts;
    public Renderer[] m_EyeStones;
    [Tooltip("One receiver jewel and one loop per guardian, west first.")]
    public Transform[] m_Collectors;
    public AudioSource[] m_Notes;
    public AudioSource m_CompletionChime;

    [System.NonSerialized] public bool m_IsStatue1LookingAtEye;
    [System.NonSerialized] public bool m_IsStatue2LookingAtEye;
    private bool m_PuzzleComplete, _localAttempt;

    public void BeginLocalAttempt()
    {
        if (!m_PuzzleComplete) _localAttempt = true;
    }

    private MaterialPropertyBlock _inlay;
    private MaterialPropertyBlock _socket;
    private const int SegmentsPerSide = 13;
    private AnubisStatue[] _guardians = new AnubisStatue[2];
    private float[] _contactStarted = new float[2];
    private Vector4 _litSegments;
    private float _westCharge, _eastCharge, _openingTime;
    private float[] _noteLevels = new float[2];
    private float[] _freeLengths = new float[4];
    private float _nextSightCheck;
    private const int EnvironmentLayers = (1 << 0) | (1 << 11);
    private bool _settled, _drawIntoSeal;
    private bool[] _pairVisible = new bool[2];

    private void OnEnable()
    {
        if (_inlay == null) _inlay = new MaterialPropertyBlock();
        if (_socket == null) _socket = new MaterialPropertyBlock();
        // A previously revealed causeway remains accessible when room culling brings it back.
        m_PuzzleComplete = m_PuzzleComplete || (m_Eye != null && m_Bloom != null && m_Eye.activeSelf && m_Bloom.activeSelf);
        m_IsStatue1LookingAtEye = false;
        m_IsStatue2LookingAtEye = false;
        _settled = false;
        _drawIntoSeal = false;
        ShowPair(0,false);
        ShowPair(1,false);
        _openingTime = m_PuzzleComplete ? 2.4f : 0f;
        _westCharge = _eastCharge = m_PuzzleComplete ? 1f : 0f;
        if (m_Statue1 != null) _guardians[0] = m_Statue1.GetComponentInParent<AnubisStatue>(true);
        if (m_Statue2 != null) _guardians[1] = m_Statue2.GetComponentInParent<AnubisStatue>(true);
        _contactStarted[0] = _contactStarted[1] = -1f;
        _litSegments = m_PuzzleComplete ? new Vector4(SegmentsPerSide, SegmentsPerSide, 0f, 0f) : Vector4.zero;
        _nextSightCheck = 0f;
        SetOutputs(m_PuzzleComplete, m_PuzzleComplete);
        SetNoteAndLens(0, 0f);
        SetNoteAndLens(1, 0f);
        ApplyRelief();
    }

    private void OnDisable()
    {
        SetNoteAndLens(0, 0f);
        SetNoteAndLens(1, 0f);
    }

    private void Update()
    {
        if (_settled) return;
        bool westFiring = m_Laser1 != null && m_Laser1.activeInHierarchy;
        bool eastFiring = m_Laser2 != null && m_Laser2.activeInHierarchy;
        bool westHit = false, eastHit = false;
        Vector4 ring = new Vector4(SegmentsPerSide, SegmentsPerSide, 0f, 0f);
        float dt = Time.deltaTime;

        if (!m_PuzzleComplete)
        {
            float westOffset = YawFromAim(m_Statue1, m_Statue1AngleBase);
            float eastOffset = YawFromAim(m_Statue2, m_Statue2AngleBase);
            float westError = Mathf.Abs(westOffset), eastError = Mathf.Abs(eastOffset);
            float tolerance = Mathf.Max(0f, m_AngleTolerance);
            m_IsStatue1LookingAtEye = westError <= tolerance;
            m_IsStatue2LookingAtEye = eastError <= tolerance;
            westHit = westFiring && m_IsStatue1LookingAtEye;
            eastHit = eastFiring && m_IsStatue2LookingAtEye;

            bool resample = Time.time >= _nextSightCheck;
            ShowPair(0,westFiring);
            ShowPair(1,eastFiring);
            if (westFiring) AimPair(0, westError, tolerance, resample || _noteLevels[0] == 0f);
            if (eastFiring) AimPair(1, eastError, tolerance, resample || _noteLevels[1] == 0f);
            if (resample) _nextSightCheck = Time.time + .085f;

            bool reveal = (westHit && eastHit) || (m_Eye != null && m_Bloom != null && m_Eye.activeSelf && m_Bloom.activeSelf);
            SetOutputs(westHit || eastHit || reveal, reveal);
            if (reveal)
            {
                _drawIntoSeal = westHit && eastHit && m_Shafts != null && m_Shafts.Length == 4 && m_Collectors != null && m_Collectors.Length == 2;
                _RevealForCrossing();
                if (crossingSeats != null) crossingSeats._SignalOpening();
            }
            else
            {
                // One failed attempt ends only when both guardians have actually
                // returned home. Observers and room visibility changes add nothing.
                if (_localAttempt && _guardians[0] && _guardians[1] && _guardians[0].IsAtRest() && _guardians[1].IsAtRest())
                {
                    _localAttempt = false;
                    if (crossingSeats && crossingSeats.finishClock)
                        crossingSeats.finishClock.CountIncident(FINISHED.StatueReset);
                }
                Vector2 westRing = SegmentState(0, westHit, westOffset, tolerance);
                Vector2 eastRing = SegmentState(1, eastHit, eastOffset, tolerance);
                ring = new Vector4(westRing.x, eastRing.x, westRing.y, eastRing.y);
            }
        }

        float west = Mathf.MoveTowards(_westCharge, westHit || m_PuzzleComplete ? 1f : 0f, dt * 5f);
        float east = Mathf.MoveTowards(_eastCharge, eastHit || m_PuzzleComplete ? 1f : 0f, dt * 5f);
        float age = m_PuzzleComplete ? Mathf.Min(2.4f, _openingTime + dt) : 0f;
        if (west != _westCharge || east != _eastCharge || age != _openingTime || ring != _litSegments)
        {
            _litSegments = ring;
            _westCharge = west;
            _eastCharge = east;
            _openingTime = age;
            ApplyRelief();
        }

        if (_drawIntoSeal)
        {
            float retreat = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.10f, .80f, age));
            if (retreat < .999f)
            {
                for (int i = 0; i < m_Shafts.Length; i++)
                {
                    Transform shaft = m_Shafts[i];
                    Transform jewel = m_Collectors[i / 2];
                    if (shaft == null || jewel == null) continue;
                    Vector3 start = shaft.parent.position;
                    Vector3 end = jewel.position + jewel.up * (i % 2 == 0 ? -.10f : .10f);
                    shaft.position = Vector3.Lerp(start,end,retreat);
                    shaft.rotation = Quaternion.LookRotation(end-start,shaft.parent.up);
                    shaft.localScale = new Vector3(1f,1f,Vector3.Distance(start,end)*(1f-retreat));
                }
            }
            else
            {
                ShowPair(0,false);
                ShowPair(1,false);
                _drawIntoSeal = false;
            }
        }

        FadeNote(0, westFiring && !m_PuzzleComplete, dt);
        FadeNote(1, eastFiring && !m_PuzzleComplete, dt);
        _settled = m_PuzzleComplete && _openingTime >= 2.4f && _noteLevels[0] == 0f && _noteLevels[1] == 0f;
    }

    public void _RevealForCrossing()
    {
        if (!m_PuzzleComplete) _PlayOpening();
    }

    public void _PlayOpening()
    {
        m_PuzzleComplete = true;
        _localAttempt = false;
        _settled = false;
        _openingTime = 0f;
        SetOutputs(true, true);
        if (m_CompletionChime != null) m_CompletionChime.Play();
    }

    private float YawFromAim(GameObject statue, float angle)
    {
        if (statue == null) return 360f;
        return Mathf.DeltaAngle(angle, statue.transform.localEulerAngles.y);
    }

    private Vector2 SegmentState(int side, bool hit, float yawFromAim, float tolerance)
    {
        if (!hit)
        {
            _contactStarted[side] = -1f;
            return Vector2.zero;
        }

        // Briefly light the whole half-ring on contact, even if the plate was released inside the window.
        if (_contactStarted[side] < 0f) _contactStarted[side] = Time.time;
        float contact = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.10f, .28f, Time.time - _contactStarted[side]));

        AnubisStatue guardian = _guardians[side];
        if (guardian == null || tolerance <= 0f) return new Vector2(SegmentsPerSide, contact);
        float sweep = guardian.m_LaserYawToCutoff;
        float remaining = Mathf.Abs(sweep);
        if (tolerance < 180f)
            remaining = Mathf.Clamp(tolerance - Mathf.Sign(sweep) * yawFromAim, 0f, remaining);

        // Each inlay represents a fixed angle. Only the last fifth of its interval fades.
        float count = SegmentsPerSide * Mathf.Clamp01(remaining / (2f * tolerance));
        float whole = Mathf.Floor(count);
        return new Vector2(whole + Mathf.SmoothStep(0f, 1f, (count - whole) * 5f), contact);
    }

    private void SetOutputs(bool eye, bool bloom)
    {
        if (m_Eye != null && m_Eye.activeSelf != eye) m_Eye.SetActive(eye);
        if (m_Bloom != null && m_Bloom.activeSelf != bloom) m_Bloom.SetActive(bloom);
    }

    private void AimPair(int side, float error, float tolerance, bool resample)
    {
        if (m_Shafts == null || m_Shafts.Length < 4 || m_Collectors == null || m_Collectors.Length <= side) return;
        Transform jewel = m_Collectors[side];
        if (jewel == null) return;
        float focus = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tolerance + 5.5f, tolerance, error));
        for (int k = 0; k < 2; k++)
        {
            int i = side * 2 + k;
            Transform shaft = m_Shafts[i];
            if (shaft == null) continue;
            Transform sight = shaft.parent;
            Vector3 start = sight.position;
            Vector3 toJewel = jewel.position + jewel.up * (k == 0 ? -.10f : .10f) - start;
            Vector3 dir = Vector3.Slerp(sight.forward, toJewel.normalized, focus);
            if (resample || _freeLengths[i] <= 0f)
            {
                // Step clear of the guardian's original head collider before probing the far architecture.
                RaycastHit hit;
                _freeLengths[i] = Physics.Raycast(start + dir * 5f, dir, out hit, 175f, EnvironmentLayers, QueryTriggerInteraction.Ignore) ? hit.distance + 5f : 180f;
            }
            float length = Mathf.Lerp(_freeLengths[i], Mathf.Min(_freeLengths[i], toJewel.magnitude), focus);
            shaft.rotation = Quaternion.LookRotation(dir, sight.up);
            shaft.localScale = new Vector3(1f, 1f, length);
        }
    }

    private void ShowPair(int side, bool visible)
    {
        if (_pairVisible[side] == visible || m_Shafts == null || m_Shafts.Length < 4) return;
        _pairVisible[side] = visible;
        for (int k = 0; k < 2; k++)
        {
            Transform shaft = m_Shafts[side*2+k];
            if (shaft == null) continue;
            shaft.localPosition = Vector3.zero;
            shaft.gameObject.SetActive(visible);
        }
    }

    private void ApplyRelief()
    {
        if (m_Reliefs == null || _inlay == null) return;
        _inlay.SetVector("_LitSegments", _litSegments);
        _inlay.SetVector("_HorusState", new Vector4(_westCharge, _eastCharge, _openingTime, m_PuzzleComplete ? 1f : 0f));
        for (int i = 0; i < m_Reliefs.Length; i++)
            if (m_Reliefs[i] != null) m_Reliefs[i].SetPropertyBlock(_inlay);
    }

    private void FadeNote(int side, bool firing, float dt)
    {
        float level = Mathf.MoveTowards(_noteLevels[side], firing ? 1f : 0f, dt * (firing ? 3.4f : 2.2f));
        if (level != _noteLevels[side]) SetNoteAndLens(side, level);
    }

    private void SetNoteAndLens(int side, float level)
    {
        _noteLevels[side] = level;
        if (m_Notes != null && m_Notes.Length > side && m_Notes[side] != null)
        {
            AudioSource source = m_Notes[side];
            source.volume = .55f * Mathf.SmoothStep(0f, 1f, level);
            if (level > 0f && !source.isPlaying) source.Play();
            else if (level == 0f && source.isPlaying) source.Stop();
        }
        if (_socket == null || m_EyeStones == null || m_EyeStones.Length < 4) return;
        _socket.SetFloat("_SocketLight", level);
        _socket.SetVector("_SocketTint", side == 0 ? new Vector4(.28f,.90f,.84f,1f) : new Vector4(1f,.68f,.31f,1f));
        for (int k = 0; k < 2; k++)
        {
            Renderer stone = m_EyeStones[side * 2 + k];
            if (stone != null) stone.SetPropertyBlock(_socket);
        }
    }
}
