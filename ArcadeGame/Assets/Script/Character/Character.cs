using System;
using System.Collections;
using System.Collections.Generic;
using Cinemachine;
using UnityEngine;
using Random = UnityEngine.Random;


[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerAimController))]
public class Character : MonoBehaviour
{
    private const string RunInputName = "Run";
    private const int AimMouseButton = 1;
    private const float MinimumLookDirectionSqrMagnitude = 0.01f;
    private const float SprintDirectionEpsilon = 0.0001f;
    private const float SprintReverseThreshold = -0.5f;

    [Header("CrossHair")]
    public Crosshair crosshair;
    
    [Header("Gravity")] 
    public float gravity = -15f;
    private float _velocityY;
    
    [Header("Character Stat")]
    public float normalspeed = 8f;
    public float runspeed = 12f;
    private float _currentSpeed = 8f;
    public float aimingSpeed = 4f;
    //조준시 카메라 설정
    [Header("Camera Aim")] 
    public Transform cameraTarget;
    public float aimCameraDistance = 4.0f;
    public float aimCameraSpeed = 5f;
    [Header("Aim Rotation")]

    [Tooltip("초당 캐릭터가 회전할 수 있는 최대 각도")]
    [SerializeField, Min(1f)]
    private float aimRotationSpeed = 1080f;
    [Header("Sprint Steering")]

    [Tooltip("달리기 방향이 입력 방향을 따라가는 반응 시간")]
    [SerializeField, Min(0.01f)] private float sprintDirectionResponse = 0.04f;

    [Tooltip("달리기 중 초당 최대 방향 전환 각도")]
    [SerializeField, Min(1f)] private float sprintTurnSpeed = 720f;
    
    [Header("Dodge Settings")]
    public float dodgeSpeed = 15f;
    public float dodgeDuration = 0.2f;
    public float dodgeCooldown = 1f;
    
    [Header("AI Noise")]
    [SerializeField, Min(0f)]
    private float gunshotNoiseRadius = 30f;

    [SerializeField, Min(0f)]
    private float walkNoiseRadius = 6f;

    [SerializeField, Min(0f)]
    private float runNoiseRadius = 12f;

    [SerializeField, Min(0.1f)]
    private float footstepDistance = 1.5f;
    [Header("Reload Movement")]
    [SerializeField, Range(0f, 1f)] private float reloadMoveSpeedMultiplier = 0.5f;
    private Vector3 _lastFootstepPosition;
    private float _accumulatedFootstepDistance;
    //Component
    private HealthSystem _health;
    private Camera mainCamera;
    private CharacterController _characterControllercc;
    private CinemachineImpulseSource _impulseSource;
    private PlayerWeapon _playerWeapon;
    private PlayerAimController _aimController;
    
    //Variable
    private bool _isAiming = false;
    private bool _sceneReferencesBound;
    private bool _isRunning = false;
    private bool _isDodging = false;
    private Vector3 _moveDirection;
    private Vector3 _sprintDirection;
    private float _rotateSpeed = 15f;
    private float _lastDodgeTime;
    private const float RunMotionThreshold = 0.05f;
    public bool CanUseWeapon => isActiveAndEnabled &&_sceneReferencesBound && !_isRunning && !_isDodging;
    private bool IsReloading => _playerWeapon != null && _playerWeapon.IsReloading;
    public bool IsDodging => _isDodging;
    public bool IsRunning => _isRunning;
     public Vector3 MoveDirection => _moveDirection;
    public bool IsRunningMotion
    {
        get
        {
            if (!isActiveAndEnabled ||
                !_isRunning ||
                _isDodging ||
                _characterControllercc == null ||
                !_characterControllercc.enabled)
            {
                return false;
            }

            Vector3 velocity = _characterControllercc.velocity;
            velocity.y = 0f;

            return velocity.sqrMagnitude >
                RunMotionThreshold * RunMotionThreshold;
        }
    }
    private void Awake()
    {
        _health = GetComponent<HealthSystem>();
        _characterControllercc = GetComponent<CharacterController>();
        _impulseSource = GetComponent<CinemachineImpulseSource>();
        _playerWeapon = GetComponent<PlayerWeapon>();
        TryGetComponent(out _aimController);
        if (_health is not null)
        {
            _health.onDied += HandleDeath;
        }
    }
    private void OnEnable()
    {
        if (_playerWeapon != null)
            _playerWeapon.Fired += HandleWeaponFired;
    }

    private void OnDisable()
    {
        _sprintDirection = Vector3.zero;
        if (_playerWeapon != null)
            _playerWeapon.Fired -= HandleWeaponFired;
    }
    private void Start()
    {
        if (!_sceneReferencesBound)
        {
    #if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogError("플레이어의 씬 참조가 초기화되지 않았습니다. " + "PlayerSpawnManager를 통해 생성해 주세요.", this);
    #endif
            enabled = false;
            return;
        }
        _lastFootstepPosition = transform.position;
    }
    
    private void Update()
    {
        UpdateMovementState();
        if (crosshair is not null)
        {
            crosshair.SetAiming(_isAiming);
        }

        if (!_isDodging)
        {
            CharacterMovement();

            if (_aimController != null)
            {
                _aimController.UpdateAimPoint(Input.mousePosition);
            }

            HandleAimAndCamera();
        }
        Dodge();
        UpdateFootstepNoise();
    }


    public bool InitializeSceneReferences( Camera gameplayCamera,Crosshair sceneCrosshair, Transform sceneAimTarget)
    {
        if (gameplayCamera == null ||
            sceneCrosshair == null ||
            sceneAimTarget == null)
        {
    #if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogError("플레이어의 카메라, 크로스헤어, 조준 카메라 타깃 연결이 필요합니다.", this);
    #endif
            return false;
        }

        mainCamera = gameplayCamera;
        crosshair = sceneCrosshair;
        cameraTarget = sceneAimTarget;

        if (_aimController != null)
            _aimController.BindCamera(gameplayCamera);

        cameraTarget.position = transform.position;

        _lastFootstepPosition = transform.position;
        _accumulatedFootstepDistance = 0f;

        _sceneReferencesBound = true;
        return true;
    }
    private void OnDestroy()
    {
        if (_health != null)
            _health.onDied -= HandleDeath;

        if (GameManager.Instance != null)
            GameManager.Instance.UnregisterCharacter(this);
    }
    
    private Vector3 CalculateSprintDirection(Vector3 inputDirection, float deltaTime)
    {
        // 입력이 없으면 즉시 정지
        if (inputDirection.sqrMagnitude <= SprintDirectionEpsilon)
        {
            _sprintDirection = Vector3.zero;
            return Vector3.zero;
        }

        float inputMagnitude = inputDirection.magnitude;

        Vector3 targetDirection = inputDirection / inputMagnitude;

        // 달리기를 처음 시작하는 경우
        if (_sprintDirection.sqrMagnitude <= SprintDirectionEpsilon)
        {
            _sprintDirection = targetDirection;
            return inputDirection;
        }

        // 현재 진행 방향과 목표 방향의 내적
        float directionDot = Vector3.Dot(_sprintDirection, targetDirection);

        // 120도 이상의 급격한 방향 전환
        // 의도하지 않은 큰 U자 이동 방지
        if (directionDot <= SprintReverseThreshold)
        {
            _sprintDirection = targetDirection;
            return inputDirection;
        }

        // 현재 이동 방향에서 목표 방향까지의 각도
        float angle = Vector3.SignedAngle(_sprintDirection, targetDirection, Vector3.up);

        // 프레임 변화에 대응하는 지수 보간
        float response = Mathf.Max(SprintDirectionEpsilon, sprintDirectionResponse);

        float blend = 1f - Mathf.Exp(-deltaTime / response);

        // 이번 프레임에서 허용하는 최대 회전량
        float maximumStep = sprintTurnSpeed * deltaTime;

        float rotationStep = Mathf.Clamp(angle * blend, -maximumStep, maximumStep);

        // 수평 방향으로 부드럽게 회전
        _sprintDirection = Quaternion.AngleAxis(rotationStep, Vector3.up) * _sprintDirection;

        _sprintDirection.Normalize();

        return _sprintDirection * inputMagnitude;
    }
    private void CharacterMovement()
    {
        float deltaTime = Time.deltaTime;

        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");

        // 카메라 기준 이동 방향 계산
        Vector3 camForward = mainCamera.transform.forward;
        Vector3 camRight = mainCamera.transform.right;

        camForward.y = 0f;
        camRight.y = 0f;

        camForward.Normalize();
        camRight.Normalize();

        Vector3 inputDirection = Vector3.ClampMagnitude(camForward * v + camRight * h, 1f);

        // 달리기 방향 전환 보정
        if (_isRunning)
        {
            _moveDirection = CalculateSprintDirection(inputDirection, deltaTime);
        }
        else
        {
            // 일반 이동은 기존 조작감 유지
            _sprintDirection = Vector3.zero;
            _moveDirection = inputDirection;
        }

        if (_characterControllercc.isGrounded && _velocityY < 0f)
        {
            _velocityY = -2f;
        }

        _velocityY += gravity * deltaTime;

        // 최종 이동
        Vector3 finalMove =_moveDirection * _currentSpeed + Vector3.up * _velocityY;

        _characterControllercc.Move(finalMove * deltaTime);
    }

    private void HandleAimAndCamera()
    {
        Vector3 targetLookDirection = Vector3.zero;
        Vector3 targetCameraPosition = transform.position;

        // 마우스 조준 방향 및 총구 보정 방향 계산
        if (_aimController != null && _aimController.TryGetAimDirections(out Vector3 toAimPoint, out Vector3 facingDirection))
        {
            // 총구 위치를 고려한 캐릭터 회전 방향
            targetLookDirection = facingDirection;

            // 카메라는 보정하지 않은 마우스 방향을 사용
            if (!IsReloading)
            {
                targetCameraPosition += Vector3.ClampMagnitude(toAimPoint, aimCameraDistance);
            }
        }

        // 달리기 중에는 이동 방향을 바라봄
        if (_isRunning)
        {
            targetLookDirection = _moveDirection;
        }

        // 캐릭터 회전
        if (targetLookDirection.sqrMagnitude > MinimumLookDirectionSqrMagnitude)
        {
            Quaternion targetRotation = Quaternion.LookRotation(targetLookDirection, Vector3.up);

            float rotationSpeed = _isRunning ? sprintTurnSpeed : aimRotationSpeed;

            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
        }

        // 카메라 이동
        if (cameraTarget != null)
        {
            cameraTarget.position = Vector3.Lerp(cameraTarget.position, targetCameraPosition, aimCameraSpeed * Time.deltaTime);
        }
    }
  
    //Dodge
    #region Dodge

    private void Dodge()
    {
        if (Input.GetKeyDown(KeyCode.Space) && Time.time > _lastDodgeTime + dodgeCooldown && !_isDodging)
        {
            var dashDirection = (_moveDirection.sqrMagnitude > 0) ?  _moveDirection : transform.forward;
            StartCoroutine(DodgeRoutine(dashDirection));
        }
        
    }
    private IEnumerator DodgeRoutine(Vector3 directrion)
    {
        _isDodging = true;
        _sprintDirection = Vector3.zero;
        _health.isInvincible = true;
        float startTime = Time.time;
        while (Time.time < startTime + dodgeDuration)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(directrion), _rotateSpeed * Time.deltaTime);
            _characterControllercc.Move(directrion * (dodgeSpeed * Time.deltaTime));
            yield return null;
        }
        _isDodging = false;
        _health.isInvincible = true;
        _lastDodgeTime = Time.time;
    }

    #endregion

    private void UpdateMovementState()
    {
        if (_isDodging)
        {
            _isAiming = false;
            _isRunning = false;
            _currentSpeed = normalspeed;
            return;
        }

        if (IsReloading)
        {
            _isAiming = false;
            _isRunning = false;

            _currentSpeed = normalspeed * reloadMoveSpeedMultiplier;
            return;
        }

        _isAiming = Input.GetMouseButton(AimMouseButton);

        // 조준 중에는 달리지 않습니다.
        _isRunning = !_isAiming && Input.GetButton(RunInputName);
        _currentSpeed = _isAiming ? aimingSpeed : _isRunning ? runspeed : normalspeed;
    }
    
    private void UpdateFootstepNoise()
    {
        Vector3 currentPosition = transform.position;
        Vector3 displacement = currentPosition - _lastFootstepPosition;
        _lastFootstepPosition = currentPosition;

        if (!_characterControllercc.isGrounded || _isDodging)
        {
            _accumulatedFootstepDistance = 0f;
            return;
        }

        displacement.y = 0f;

        _accumulatedFootstepDistance += displacement.magnitude;

        if (_accumulatedFootstepDistance < footstepDistance)
        {
            return;
        }

        _accumulatedFootstepDistance %= footstepDistance;

        float radius = _isRunning
            ? runNoiseRadius
            : walkNoiseRadius;

        PlayerNoise.Emit(this, currentPosition, radius, PlayerNoiseType.Footstep);
    }
    private void HandleWeaponFired(Vector3 shotPosition, float shotSpread)
    {
        PlayerNoise.Emit(
            this,
            shotPosition,
            gunshotNoiseRadius,
            PlayerNoiseType.Gunshot);

        if (crosshair != null)
            crosshair.AddSpread(shotSpread);

        if (_impulseSource != null)
            _impulseSource.GenerateImpulse();
    }
    private void HandleDeath()
    {
        Debug.Log("죽음");
    }
}
