using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

public class MonsterCtrl : MonoBehaviour
{
    private const int MaxHp = 100;
    private const int BulletDamage = 50;
    private const int KillScore = 10;
    private const float StateCheckInterval = 0.3f;
    private const float ExplosionDeathDelay = 2.0f;
    private const float CorpseLifetime = 2.0f;

    private readonly int hashTrace = Animator.StringToHash("IsTrace");
    private readonly int hashAttack = Animator.StringToHash("IsAttack");
    private readonly int hashHit = Animator.StringToHash("Hit");
    private readonly int hashPlayerDie = Animator.StringToHash("PlayerDie");
    private readonly int hashSpeed = Animator.StringToHash("Speed");
    private readonly int hashDie = Animator.StringToHash("Die");

    public enum State { IDLE, TRACE, ATTACK, DIE }

    public State state = State.IDLE;
    public float traceDist = 10.0f;
    public float attackDist = 1.8f;
    public bool isDie = false;
    public Slider hpSlider;

    public bool IsDead => isDie || state == State.DIE;

    private NavMeshAgent agent;
    private Animator anim;
    private Rigidbody body;
    private Transform playerTr;
    private PlayerCtrl player;
    private GameObject bloodEffect;
    private Coroutine explosionDeath;
    private bool isPlayerDead;
    private int hp = MaxHp;

    private float originalSpeed;
    private float originalAngularSpeed;
    private float originalAcceleration;
    private float originalAnimatorSpeed;
    private float originalBodyMass;
    private bool originalBodyUsesGravity;
    private bool originalBodyIsKinematic;
    private RigidbodyConstraints originalBodyConstraints;

    private bool CanNavigate => agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        anim = GetComponent<Animator>();
        body = GetComponent<Rigidbody>();
        bloodEffect = Resources.Load<GameObject>("BloodSprayEffect");

        if (agent != null)
        {
            originalSpeed = agent.speed;
            originalAngularSpeed = agent.angularSpeed;
            originalAcceleration = agent.acceleration;
        }

        if (anim != null)
        {
            originalAnimatorSpeed = anim.speed;
        }

        if (body != null)
        {
            originalBodyMass = body.mass;
            originalBodyUsesGravity = body.useGravity;
            originalBodyIsKinematic = body.isKinematic;
            originalBodyConstraints = body.constraints;
        }
    }

    private void OnEnable()
    {
        PlayerCtrl.OnPlayerDie += OnPlayerDie;
        InitializeMonster();
    }

    private void OnDisable()
    {
        PlayerCtrl.OnPlayerDie -= OnPlayerDie;
        StopAllCoroutines();
        explosionDeath = null;
        SetSpeedMultiplier(1.0f);
    }

    public void InitializeMonster()
    {
        StopAllCoroutines();
        explosionDeath = null;
        isDie = false;
        isPlayerDead = false;
        hp = MaxHp;
        UpdateHealthBar();

        SetSpeedMultiplier(1.0f);
        if (anim != null)
        {
            anim.ResetTrigger(hashDie);
            anim.ResetTrigger(hashHit);
            anim.ResetTrigger(hashPlayerDie);
        }

        if (body != null)
        {
            body.mass = originalBodyMass;
            body.useGravity = originalBodyUsesGravity;
            body.constraints = originalBodyConstraints;

            bool shouldBeKinematic = agent != null || originalBodyIsKinematic;
            if (!shouldBeKinematic || !body.isKinematic)
            {
                body.isKinematic = false;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            body.isKinematic = shouldBeKinematic;
        }

        if (agent != null)
        {
            agent.enabled = true;
        }

        if (CanNavigate)
        {
            agent.ResetPath();
        }

        SetCombatState(State.IDLE);
        if (isActiveAndEnabled)
        {
            StartCoroutine(CheckMonsterState());
        }
    }

    public void SetSpeedMultiplier(float multiplier)
    {
        if (agent != null)
        {
            agent.speed = originalSpeed * multiplier;
            agent.angularSpeed = originalAngularSpeed * multiplier;
            agent.acceleration = originalAcceleration * multiplier;
        }

        if (anim != null)
        {
            anim.speed = originalAnimatorSpeed * multiplier;
        }
    }

    private IEnumerator CheckMonsterState()
    {
        var interval = new WaitForSeconds(StateCheckInterval);
        yield return interval;

        while (!isDie && !isPlayerDead && explosionDeath == null)
        {
            if (state == State.DIE)
            {
                ForceDie();
                yield break;
            }

            if (playerTr == null)
            {
                GameObject target = GameObject.FindWithTag("PLAYER");
                if (target != null)
                {
                    playerTr = target.transform;
                    player = target.GetComponent<PlayerCtrl>();
                }
            }

            GameManager manager = GameManager.instance;
            if ((manager != null && manager.IsGameOver) || (player != null && player.IsDead))
            {
                OnPlayerDie();
                yield break;
            }

            State nextState = State.IDLE;
            if (playerTr != null)
            {
                float distance = Vector3.Distance(playerTr.position, transform.position);
                if (distance <= attackDist)
                {
                    nextState = State.ATTACK;
                }
                else if (distance <= traceDist)
                {
                    nextState = State.TRACE;
                }
            }

            SetCombatState(nextState);
            yield return interval;
        }
    }

    private void SetCombatState(State nextState)
    {
        state = nextState;
        if (CanNavigate)
        {
            agent.isStopped = nextState != State.TRACE;
            if (nextState == State.TRACE)
            {
                agent.SetDestination(playerTr.position);
            }
        }

        if (anim != null)
        {
            anim.SetBool(hashTrace, nextState == State.TRACE);
            anim.SetBool(hashAttack, nextState == State.ATTACK);
        }
    }

    private void FixedUpdate()
    {
        if (!isDie && state == State.TRACE && CanNavigate && !agent.updatePosition && !agent.pathPending)
        {
            Vector3 nextPosition = agent.nextPosition;
            transform.position = Vector3.Lerp(transform.position, nextPosition, Time.deltaTime * agent.speed);
        }
    }

    private void OnCollisionEnter(Collision coll)
    {
        if (coll.collider.CompareTag("BULLET") || coll.gameObject.CompareTag("BULLET"))
        {
            Destroy(coll.gameObject);
        }
    }

    public void OnDamage(Vector3 pos, Vector3 normal)
    {
        if (IsDead)
        {
            return;
        }

        if (anim != null)
        {
            anim.SetTrigger(hashHit);
        }

        if (bloodEffect != null)
        {
            Quaternion rotation = normal.sqrMagnitude > 0f ? Quaternion.LookRotation(normal) : Quaternion.identity;
            GameObject blood = Instantiate(bloodEffect, pos, rotation, transform);
            Destroy(blood, 1.0f);
        }

        hp = Mathf.Max(0, hp - BulletDamage);
        if (hp == 0)
        {
            ForceDie();
            return;
        }

        UpdateHealthBar();
    }

    public void ForceDie()
    {
        if (isDie)
        {
            return;
        }

        isDie = true;
        hp = 0;
        SetCombatState(State.DIE);
        UpdateHealthBar();

        if (explosionDeath != null)
        {
            StopCoroutine(explosionDeath);
            explosionDeath = null;
        }

        if (anim != null)
        {
            anim.ResetTrigger(hashHit);
            anim.ResetTrigger(hashPlayerDie);
            anim.SetTrigger(hashDie);
        }

        if (isActiveAndEnabled)
        {
            StartCoroutine(RemoveCorpse());
        }

        GameManager manager = GameManager.instance;
        if (manager != null)
        {
            manager.DisplayScore(KillScore);
        }
    }

    public void ApplyExplosion(Vector3 position, float radius)
    {
        if (IsDead || explosionDeath != null || !isActiveAndEnabled)
        {
            return;
        }

        SetCombatState(State.IDLE);
        if (agent != null)
        {
            agent.enabled = false;
        }

        if (body != null)
        {
            body.isKinematic = false;
            body.mass = 1.0f;
            body.constraints = RigidbodyConstraints.None;
            body.AddExplosionForce(1500.0f, position, radius, 1200.0f);
        }

        explosionDeath = StartCoroutine(DieAfterExplosion());
    }

    private IEnumerator DieAfterExplosion()
    {
        yield return new WaitForSeconds(ExplosionDeathDelay);
        explosionDeath = null;
        ForceDie();
    }

    private IEnumerator RemoveCorpse()
    {
        yield return new WaitForSeconds(CorpseLifetime);
        Destroy(gameObject);
    }

    private void UpdateHealthBar()
    {
        if (hpSlider != null)
        {
            hpSlider.value = (float)hp / MaxHp;
        }
    }

    private void OnPlayerDie()
    {
        if (IsDead || isPlayerDead)
        {
            return;
        }

        isPlayerDead = true;
        SetCombatState(State.IDLE);
        if (anim != null && explosionDeath == null)
        {
            anim.SetFloat(hashSpeed, Random.Range(0.8f, 1.2f));
            anim.SetTrigger(hashPlayerDie);
        }
    }

    private void OnDrawGizmos()
    {
        if (state == State.TRACE)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(transform.position, traceDist);
        }

        if (state == State.ATTACK)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, attackDist);
        }
    }
}
