using System.Collections;
using UnityEngine;

public class Bullet : PoolAble , IUpdateable
{
    [Header("Bullet Settings")]
    public float speed = 30.0f;
    public LayerMask hitMask;
    public BulletData bulletData;
    
    private TrailRenderer _trail;
    private MeshRenderer _meshRenderer;
    private Vector3 _previousPosition;
    private bool _isDead = false;
    [SerializeField, Min(0.01f)]
    private float fallbackLifetime = 5f;

    private float _remainingLifetime;
    private float _remainingReturnDelay;
    private GameManager _registeredManager;

    private void Awake()
    {
        _trail = GetComponent<TrailRenderer>();
        _meshRenderer = GetComponentInChildren<MeshRenderer>();

    }

    private void OnEnable()
    {
        _isDead = true;
        _remainingReturnDelay = float.PositiveInfinity;
    }
    private void OnDisable()
    {
        if(_trail != null)
        {
            _trail.emitting = false;
        }
        if(_registeredManager != null)
        {
            _registeredManager.RemoveBullet(this);
            _registeredManager = null;
        }
    }
    
    public void OnTick(float deltaTime)
    {
        if(_isDead)
        {
            _remainingReturnDelay -= deltaTime;
            if(_remainingReturnDelay <= 0f)
            {
                ReleaseObject();
            }
            return;
        }
        
        _remainingLifetime -= deltaTime;
        if(_remainingLifetime <= 0f)
        {
            ReleaseObject();
            return;
        }
        HitCheck(deltaTime);
        if (!_isDead)
        {
            BulletMove(deltaTime);
        }
    }

    private void BulletMove(float deltaTime)
    {
        transform.position += transform.forward * (speed * deltaTime);
        _previousPosition = transform.position;
    }

    public void Init()
    { 
        GameManager manager = GameManager.Instance;
        if(manager == null || bulletData == null)
        {
            ReleaseObject();
            return;
        }
        _previousPosition = transform.position;

        _remainingLifetime = bulletData.lifetime > 0f ? bulletData.lifetime : fallbackLifetime;
        _remainingReturnDelay = 0f;
        _isDead = false;
        if(_trail != null)
        {
            _trail.Clear();
            _trail.emitting = true;
        }
        if(_meshRenderer != null)
        {
            _meshRenderer.enabled = true;
        }
        _registeredManager = manager;
        _registeredManager.AddBullet(this);

    }

    private void HitCheck(float deltaTime)
    {
        float distanceThisFrame = speed * deltaTime;

        if (!Physics.Raycast(_previousPosition, transform.forward, out RaycastHit hit, distanceThisFrame, hitMask))
        {
            return;
        }

        // 실제 피해 및 충돌 이펙트 처리
        if (!TryApplyImpact(hit))
            return;

        // 총알 이동 종료
        _isDead = true;

        transform.position = hit.point;

        // 궤적 방출 중지
        if (_trail != null)
            _trail.emitting = false;

        // 총알 모델 숨기기
        if (_meshRenderer != null)
            _meshRenderer.enabled = false;

        // 남아 있는 궤적이 사라진 후 풀 반환
        _remainingReturnDelay =
            _trail != null ? _trail.time : 0f;
    }

    private bool TryApplyImpact(RaycastHit hit)
    {
        Collider hitCollider = hit.collider;

        if (hitCollider == null || bulletData == null)
            return false;

        // 피해를 받을 수 있는 대상인지 확인
        if (hitCollider.TryGetComponent(out HealthSystem healthSystem))
        {
            // 무적 대상은 기존 피해 처리 규칙 유지
            if (healthSystem.isInvincible)
                return false;

            DamageInfo damageInfo = new DamageInfo
            {
                damage = bulletData.damage,
                hitPoint = hit.point,
                hitNormal = hit.normal
            };

            healthSystem.TakeDamage(damageInfo);
        }

        // 충돌한 표면에 맞는 이펙트 생성
        Spawn_VFX(hit);

        return true;
    }
    public void ResolveMuzzleHit(RaycastHit hit)
    {
        // 실제 투사체를 발사하지 않고 충돌 결과만 처리
        TryApplyImpact(hit);

        // 이전에 사용한 궤적이 남지 않도록 초기화
        if (_trail != null)
        {
            _trail.emitting = false;
            _trail.Clear();
        }

        // 총알 모델 숨기기
        if (_meshRenderer != null)
            _meshRenderer.enabled = false;

        // 비행하지 않으므로 즉시 풀 반환
        ReturnToPool();
    }
    private void Spawn_VFX(RaycastHit hit)
    {
        if (hit.collider.TryGetComponent(out SurfaceProp hitSurface))
        {
            var vfxName = hitSurface.surfaceType switch
            {
                SurfaceType.Metal => "MetalVFX",
                SurfaceType.Flesh => "BloodVFX",
                SurfaceType.Wood => "WoodVFX",
                SurfaceType.Dirt => "DirtVFX",
                _ => "DefaultVFX"
            };
            var hitVFX = ObjectPoolManager.instance.GetGo(vfxName);
            if (!hitVFX) return;
            hitVFX.transform.position = hit.point;
            hitVFX.transform.rotation = Quaternion.LookRotation(hit.normal);
        }
    }
    IEnumerator DelayDisable(float delay)
    {
        yield return new WaitForSeconds(delay);
        ReleaseObject();
    }
}
 