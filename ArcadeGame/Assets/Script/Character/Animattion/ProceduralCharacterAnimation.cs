using UnityEngine;

[DefaultExecutionOrder(300)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Character))]
[RequireComponent(typeof(CharacterController))]
public sealed class ProceduralCharacterAnimation : MonoBehaviour
{
    private const float Epsilon = 0.0001f;
    private const float MinimumStepDuration = 0.025f;
    private const float FullCycle = Mathf.PI * 2f;
    // 왼발과 오른발이 한 번씩 움직이면 한 보행 주기입니다.
    private const float StepsPerCycle = 2f;

    // 착지 후 반대쪽 발이 움직이는 시간을 고려한 전방 여유입니다.
    private const float SupportLeadRatio = 0.5f;

    [System.Serializable]
    private sealed class Foot
    {
        public Transform pivot;

        // 초기 배치: 캐릭터 루트 기준.
        [System.NonSerialized] public Vector3 homePosition;
        [System.NonSerialized] public Quaternion homeRotation;

        // 바닥에 고정하거나 이동 중인 월드 자세.
        [System.NonSerialized] public Vector3 position;
        [System.NonSerialized] public Quaternion rotation;

        [System.NonSerialized] public Vector3 fromPosition;
        [System.NonSerialized] public Vector3 toPosition;
        [System.NonSerialized] public Quaternion fromRotation;
        [System.NonSerialized] public Quaternion toRotation;
    }

    [Header("Visual References")]
    [SerializeField] private Transform bodyMotion;
    [SerializeField] private Foot left = new Foot();
    [SerializeField] private Foot right = new Foot();

    [Header("Ground")]
    [SerializeField] private LayerMask groundMask;
    [SerializeField, Min(0.01f)] private float probeUp = 0.6f;
    [SerializeField, Min(0.01f)] private float probeDown = 1.2f;
    [SerializeField, Min(0f)] private float soleOffset = 0.01f;

    [Header("Stride")]
    [SerializeField, Min(0.05f)] private float walkStride = 0.65f;
    [SerializeField, Min(0.05f)] private float runStride = 1f;
    [SerializeField, Range(0.2f, 1f)]
    private float backwardStrideMultiplier = 0.65f;

    [Header("Swing")]
    [SerializeField, Min(MinimumStepDuration)]
    private float walkStepDuration = 0.16f;
    [SerializeField, Min(MinimumStepDuration)]
    private float runStepDuration = 0.1f;
    [SerializeField, Min(0f)] private float walkStepHeight = 0.12f;
    [SerializeField, Min(0f)] private float runStepHeight = 0.2f;

    [Header("Turn / Stop")]
    [SerializeField, Min(0.01f)] private float movingThreshold = 0.08f;
    [SerializeField, Min(0.01f)] private float settleDistance = 0.1f;
    [SerializeField, Range(1f, 90f)] private float turnStepAngle = 25f;

    [Header("Body")]
    [SerializeField, Min(0f)] private float idleBob = 0.015f;
    [SerializeField, Min(0f)] private float idleFrequency = 0.8f;
    [SerializeField, Min(0f)] private float walkBob = 0.025f;
    [SerializeField, Min(0f)] private float runBob = 0.045f;
    [SerializeField, Range(0f, 30f)] private float walkLean = 4f;
    [SerializeField, Range(0f, 30f)] private float runLean = 10f;
    [SerializeField, Min(0.1f)] private float bodyResponse = 12f;

    [Header("Safety")]
    [SerializeField, Min(0.1f)] private float teleportDistance = 3f;

    private Character _character;
    private CharacterController _controller;

    private Vector3 _bodyHomePosition;
    private Quaternion _bodyHomeRotation;
    private Vector3 _lastPosition;

    private Foot _swingFoot;
    private bool _nextLeft = true;
    private bool _initialized;

    private float _stepProgress;
    private float _stepDuration;
    private float _stepHeight;
    private float _idlePhase;

    private void Awake()
    {
        TryGetComponent(out _character);
        TryGetComponent(out _controller);

        if (_character == null || _controller == null ||
            bodyMotion == null ||
            left == null || right == null ||
            left.pivot == null || right.pivot == null ||
            left.pivot == right.pivot ||
            bodyMotion.parent != transform ||
            left.pivot.parent != transform ||
            right.pivot.parent != transform ||
            groundMask.value == 0)
        {
            ReportConfigurationError();
            enabled = false;
            return;
        }

        CacheFoot(left);
        CacheFoot(right);

        _bodyHomePosition = bodyMotion.localPosition;
        _bodyHomeRotation = bodyMotion.localRotation;
    }

    private void OnEnable()
    {
        _lastPosition = transform.position;
        _swingFoot = null;
        _initialized = false;
        _nextLeft = true;
        _idlePhase = 0f;
    }

    private void CacheFoot(Foot foot)
    {
        foot.homePosition = foot.pivot.localPosition;
        foot.homeRotation = foot.pivot.localRotation;
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;

        if (dt <= Epsilon)
            return;

        if (bodyMotion == null || left.pivot == null || right.pivot == null || _character == null || _controller == null)
        {
            enabled = false;
            return;
        }

        Vector3 displacement = transform.position - _lastPosition;
        _lastPosition = transform.position;

        //순간이동·공중·회피 중에는 일반 보행을 중단
        bool suspend =!_character.isActiveAndEnabled || !_controller.enabled || !_controller.isGrounded || _character.IsDodging;

        if (suspend || displacement.sqrMagnitude > teleportDistance * teleportDistance)
        {
            _initialized = false;
            _swingFoot = null;

            RestoreFoot(left);
            RestoreFoot(right);
            UpdateBody(Vector3.zero, 0f, dt);
            return;
        }

        if (!_initialized)
        {
            if (!ResetFeet())
                return;

            _initialized = true;
        }

        displacement.y = 0f;

        // 입력값이 아니라 실제 이동량을 사용합니다.
        // 벽에 막혔을 때 제자리에서 걷는 현상을 줄입니다.
        Vector3 velocity = displacement / dt;
        float speed = velocity.magnitude;

        float runBlend = Mathf.InverseLerp( _character.normalspeed,Mathf.Max(_character.normalspeed + Epsilon,_character.runspeed), speed);

        if (_swingFoot != null)
            TickStep(dt);

        if (_swingFoot == null)
            TryBeginStep(velocity, speed, runBlend);

        ApplyFoot(left);
        ApplyFoot(right);

        UpdateBody(velocity, runBlend, dt);
    }

    private bool ResetFeet()
    {
        bool leftGrounded = PlaceFoot(left);
        bool rightGrounded = PlaceFoot(right);

        _swingFoot = null;
        return leftGrounded && rightGrounded;
    }

    private bool PlaceFoot(Foot foot)
    {
        Vector3 home = transform.TransformPoint(foot.homePosition);

        if (!TryGetGround(home, out Vector3 grounded))
        {
            RestoreFoot(foot);
            return false;
        }

        foot.position = grounded;
        foot.rotation = transform.rotation * foot.homeRotation;

        ApplyFoot(foot);
        return true;
    }

    private void TryBeginStep(Vector3 velocity, float speed, float runBlend)
    {
        bool moving = speed > movingThreshold;

        Foot preferred = _nextLeft ? left : right;
        Foot other = _nextLeft ? right : left;

        Foot selected;

        if (moving)
        {
            // 이동 중에는 거리 조건 때문에 기다리지 않고,
            // 이전에 움직인 발의 반대쪽 발을 선택합니다.
            selected = preferred;
        }
        else
        {
            // 정지 후 발 정렬과 제자리 회전에는
            // 기존 거리·각도 조건을 사용합니다.
            if (NeedsStep(preferred, settleDistance))
                selected = preferred;
            else if (NeedsStep(other, settleDistance))
                selected = other;
            else
                return;
        }

        float stride = Mathf.Lerp(walkStride, runStride, runBlend);

        Vector3 moveDirection = Vector3.zero;

        if (moving)
        {
            moveDirection = velocity / speed;

            float backwardAmount = Mathf.Max(0f, -Vector3.Dot(transform.forward, moveDirection));

            stride *= Mathf.Lerp(1f, backwardStrideMultiplier, backwardAmount);
        }

        float duration = Mathf.Lerp(walkStepDuration, runStepDuration, runBlend);

        if (moving)
        {
            // 한 발만 움직이는 시간 동안 반대쪽 발은 고정됩니다.
            // 좌우 두 걸음 동안의 몸 이동량이 보폭을 넘지 않게
            // 한 걸음의 최대 시간을 제한합니다.
            float maxDurationFromSpeed = stride / (speed * StepsPerCycle);

            duration = Mathf.Min(duration, maxDurationFromSpeed);
        }

        duration = Mathf.Max(MinimumStepDuration, duration);

        Vector3 destination = transform.TransformPoint(selected.homePosition);

        if (moving)
        {
            // 발이 실제로 착지할 때까지 몸이 이동할 거리.
            float predictedLandingTime = duration + Time.deltaTime;

            Vector3 predictedBodyMovement = velocity * predictedLandingTime;

            // 고정된 반 보폭 대신, 현재 속도와 걸음 시간에
            // 비례하는 작은 전방 여유를 사용합니다.
            Vector3 supportLead = velocity * (duration * SupportLeadRatio);

            destination += predictedBodyMovement + supportLead;
        }

        if (!TryGetGround(destination, out Vector3 grounded))
            return;

        selected.fromPosition = selected.position;
        selected.fromRotation = selected.rotation;

        selected.toPosition = grounded;
        selected.toRotation = transform.rotation * selected.homeRotation;

        _stepDuration = duration;
        _stepHeight = Mathf.Lerp(walkStepHeight, runStepHeight, runBlend);

        _stepProgress = 0f;
        _swingFoot = selected;

        // 실제로 걸음을 시작했을 때만 다음 발을 바꿉니다.
        _nextLeft = selected != left;
    }

    private bool NeedsStep(Foot foot, float distanceThreshold)
    {
        Vector3 home = transform.TransformPoint(foot.homePosition);
        Vector3 difference = home - foot.position;
        difference.y = 0f;

        if (difference.sqrMagnitude > distanceThreshold * distanceThreshold)
        {
            return true;
        }

        Quaternion desiredRotation = transform.rotation * foot.homeRotation;

        return Quaternion.Angle(foot.rotation, desiredRotation) > turnStepAngle;
    }

    private void TickStep(float dt)
    {
        _stepProgress = Mathf.Min(1f, _stepProgress + dt / _stepDuration);

        float t = _stepProgress;
        float eased = t * t * (3f - 2f * t);

        _swingFoot.position = Vector3.Lerp(_swingFoot.fromPosition, _swingFoot.toPosition, eased);

        _swingFoot.position +=
            Vector3.up * (Mathf.Sin(t * Mathf.PI) * _stepHeight);

        _swingFoot.rotation = Quaternion.Slerp(_swingFoot.fromRotation, _swingFoot.toRotation, eased);

        if (t >= 1f)
        {
            _swingFoot.position = _swingFoot.toPosition;
            _swingFoot.rotation = _swingFoot.toRotation;
            _swingFoot = null;
        }
    }

    private void UpdateBody(Vector3 velocity, float runBlend, float dt)
    {
        float speed = velocity.magnitude;

        float moveBlend = Mathf.Clamp01(speed / Mathf.Max(Epsilon, _character.normalspeed));

        _idlePhase = Mathf.Repeat(_idlePhase + dt * idleFrequency * FullCycle, FullCycle);

        float breathing = Mathf.Sin(_idlePhase) * idleBob;

        float stepWave = _swingFoot != null ? Mathf.Sin(_stepProgress * Mathf.PI) : 0f;

        float walking = stepWave * Mathf.Lerp(walkBob, runBob, runBlend);

        float height = Mathf.Lerp(breathing, walking, moveBlend);

        Vector3 localDirection = speed > movingThreshold ? transform.InverseTransformDirection(velocity / speed) : Vector3.zero;

        float lean = Mathf.Lerp(walkLean, runLean, runBlend) * moveBlend;

        Quaternion targetRotation =_bodyHomeRotation * Quaternion.Euler(localDirection.z * lean, 0f, -localDirection.x * lean);

        Vector3 targetPosition = _bodyHomePosition + Vector3.up * height;

        float blend = 1f - Mathf.Exp(-bodyResponse * dt);

        bodyMotion.localPosition = Vector3.Lerp(bodyMotion.localPosition, targetPosition, blend);

        bodyMotion.localRotation = Quaternion.Slerp(bodyMotion.localRotation, targetRotation, blend);
    }

    private bool TryGetGround(Vector3 position, out Vector3 result)
    {
        Vector3 origin = position + Vector3.up * probeUp;

        if (Physics.Raycast(
            origin,
            Vector3.down,
            out RaycastHit hit,
            probeUp + probeDown,
            groundMask,
            QueryTriggerInteraction.Ignore))
        {
            result = hit.point + Vector3.up * soleOffset;
            return true;
        }

        result = position;
        return false;
    }

    private static void ApplyFoot(Foot foot)
    {
        foot.pivot.SetPositionAndRotation(foot.position, foot.rotation);
    }

    private static void RestoreFoot(Foot foot)
    {
        foot.pivot.localPosition = foot.homePosition;
        foot.pivot.localRotation = foot.homeRotation;
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "절차적 애니메이션 설정을 확인하세요. " +
            "BodyMotion과 두 Foot은 Character의 직계 자식이어야 하며, " +
            "Ground Mask에 바닥 레이어가 필요합니다.",
            this);
    }
}