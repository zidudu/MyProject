using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class PlayerCtrl : MonoBehaviour
{
    private const float MinGroundNormalY = 0.5f;
    private const float DashRecoveryPerSecond = 15f;
    private const float PlayerSlowMultiplier = 0.5f;
    private const string JumpClip = "Jump_Rifle";
    private const string ShootClip = "Fire_SniperRifle";
    // 씬 로드·커서 잠금 직후 튀는 마우스 이동량을 버리는 프레임 수입니다.
    private const int MouseWarmupFrames = 3;

    [SerializeField]
    private Transform tr;

    public float moveSpeed = 1.0f;
    public float runSpeed = 20.0f;
    public float turnSpeed = 300.0f;
    public float jumpForce = 10.0f;
    public float currHp;
    public float currDash;
    public float SlidingSpeed = 5.0f;
    public float consume_Dash = 10.0f;
    public float consume_Sliding = 35.0f;
    public float h, v, r;

    public float slowRadius = 500.0f;
    public LayerMask monsterLayer;
    public float slowMultiplier = 0.5f;
    public float slowDuration = 5.0f;
    public float slowCooldown = 10.0f;

    public delegate void PlayerDieHandler();
    public static event PlayerDieHandler OnPlayerDie;
    public bool IsDead { get; private set; }

    private readonly float initHp = 100.0f;
    private readonly float initDash = 100.0f;
    private Image hpBar;
    private Image DashBar;
    private Rigidbody rb;
    private Animation anim;
    private CapsuleCollider playerCollider;
    private Vector3 originalColliderCenter;
    private float originalColliderHeight;
    private float originalColliderRadius;

    private readonly HashSet<Collider> groundContacts = new HashSet<Collider>();
    private Vector3 localMovement;
    private bool jumpRequested;
    private bool isSliding;
    private bool reloadAnimationStarted;
    private bool isSlowMotion;
    private int mouseWarmupFramesLeft = MouseWarmupFrames;
    private readonly HashSet<MonsterCtrl> slowedMonsters = new HashSet<MonsterCtrl>();
    private readonly Dictionary<AnimationState, float> originalAnimationSpeeds =
        new Dictionary<AnimationState, float>();

    private void Awake()
    {
        tr = transform;
        anim = GetComponent<Animation>();
        rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.constraints |= RigidbodyConstraints.FreezeRotation;
            // 이동을 FixedUpdate에서 처리하므로 카메라 떨림을 막기 위해 보간합니다.
            if (rb.interpolation == RigidbodyInterpolation.None)
                rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        playerCollider = GetComponent<CapsuleCollider>();
        if (playerCollider != null)
        {
            originalColliderCenter = playerCollider.center;
            originalColliderHeight = playerCollider.height;
            originalColliderRadius = playerCollider.radius;
        }

        currHp = initHp;
        currDash = initDash;
    }

    private void Start()
    {
        hpBar = GameObject.FindGameObjectWithTag("HP_BAR")?.GetComponent<Image>();
        DashBar = GameObject.FindGameObjectWithTag("DASH_BAR")?.GetComponent<Image>();
        DisplayHealth();
        DisplayDash();
        PlayerAnim(0f, 0f, "IDLE");
    }

    private void Update()
    {
        if (IsDead)
            return;

        if (currHp <= 0f)
        {
            PlayerDie();
            return;
        }

        GameManager manager = GameManager.instance;
        if (manager != null && manager.IsGameOver)
        {
            ResetMovement();
            SetSlowMotion(false);
            return;
        }

        if (manager != null && Input.GetKeyDown(KeyCode.R))
            manager.TryStartReload();

        bool isReloading = manager != null && manager.IsReloading;
        if (manager == null || !manager.IsTimeManipulationActive)
            SetSlowMotion(false);

        if (!isReloading && manager != null && Input.GetKeyDown(KeyCode.T))
            manager.TryActivateTimeManipulation(slowDuration, slowCooldown);

        if (manager != null && manager.IsTimeManipulationActive)
            SetSlowMotion(true);

        if (isReloading)
        {
            ResetMovement();
            if (!reloadAnimationStarted)
                PlayerAnim(0f, 0f, "RELOAD");

            reloadAnimationStarted = true;
            return;
        }

        reloadAnimationStarted = false;
        bool isAiming = Input.GetKey(KeyCode.Tab);
        // Raw 입력으로 원본처럼 키를 누르는 즉시 최고 속도로 반응합니다.
        h = isAiming ? 0f : Input.GetAxisRaw("Horizontal");
        v = isAiming ? 0f : Input.GetAxisRaw("Vertical");
        r = Input.GetAxis("Mouse X");
        if (mouseWarmupFramesLeft > 0)
        {
            mouseWarmupFramesLeft--;
            r = 0f;
        }

        groundContacts.RemoveWhere(IsUnavailableGround);
        bool isGrounded = groundContacts.Count > 0;
        bool isMoving = HasMovementInput(h, v);
        bool wantsDash = isMoving && Input.GetKey(KeyCode.LeftShift);
        bool wantsSlide = isMoving && !wantsDash && isGrounded && Input.GetKey(KeyCode.LeftControl);
        bool canDash = wantsDash && currDash > 0f;
        bool canSlide = wantsSlide && currDash > 0f;
        SetSliding(canSlide);

        float speed = moveSpeed;
        string movementAnimation = "WALK";
        if (canDash)
        {
            speed = runSpeed;
            movementAnimation = "DASH";
            currDash = Mathf.Max(0f, currDash - consume_Dash * Time.deltaTime);
        }
        else if (canSlide)
        {
            speed = runSpeed + SlidingSpeed;
            movementAnimation = "SLIDE";
            currDash = Mathf.Max(0f, currDash - consume_Sliding * Time.deltaTime);
        }
        else if (!wantsDash && !wantsSlide)
        {
            currDash = Mathf.Min(initDash, currDash + DashRecoveryPerSecond * Time.deltaTime);
        }

        DisplayDash();
        float speedMultiplier = isSlowMotion ? PlayerSlowMultiplier : 1f;
        localMovement = Vector3.ClampMagnitude(new Vector3(h, 0f, v), 1f) * (speed * speedMultiplier);
        tr.Rotate(Vector3.up * (turnSpeed * speedMultiplier * Time.deltaTime * r));

        if (Input.GetKeyDown(KeyCode.Space))
            jumpRequested = true;

        if ((!isGrounded && IsPlayingOneShot(JumpClip)) || (isAiming && IsPlayingOneShot(ShootClip)))
            return;

        string animation = isAiming || Input.GetMouseButtonDown(1) ? "AIMING" : movementAnimation;
        PlayerAnim(h, v, animation);
    }

    private void FixedUpdate()
    {
        if (rb == null || rb.isKinematic)
        {
            jumpRequested = false;
            return;
        }

        Vector3 movement = tr.TransformDirection(localMovement);
        rb.velocity = new Vector3(movement.x, rb.velocity.y, movement.z);

        if (!jumpRequested)
            return;

        jumpRequested = false;
        groundContacts.RemoveWhere(IsUnavailableGround);
        if (groundContacts.Count == 0)
            return;

        groundContacts.Clear();
        SetSliding(false);
        rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
        PlayerAnim(h, v, "JUMP");
    }

    private void ResetMovement()
    {
        h = 0f;
        v = 0f;
        r = 0f;
        localMovement = Vector3.zero;
        jumpRequested = false;
        SetSliding(false);
    }

    private void StopMovement()
    {
        ResetMovement();
        if (rb != null && !rb.isKinematic)
            rb.velocity = new Vector3(0f, rb.velocity.y, 0f);
    }

    private void SetSliding(bool sliding)
    {
        if (playerCollider == null || isSliding == sliding)
            return;

        isSliding = sliding;
        if (!sliding)
        {
            playerCollider.radius = originalColliderRadius;
            playerCollider.height = originalColliderHeight;
            playerCollider.center = originalColliderCenter;
            return;
        }

        float radius = Mathf.Min(originalColliderRadius, 0.4f);
        float height = Mathf.Min(originalColliderHeight, Mathf.Max(0.5f, 2f * radius));
        Vector3 center = originalColliderCenter;
        // 캡슐 하단을 유지한 채 위쪽을 낮춥니다.
        center[playerCollider.direction] -= (originalColliderHeight - height) * 0.5f;
        playerCollider.radius = radius;
        playerCollider.height = height;
        playerCollider.center = center;
    }

    private void OnCollisionEnter(Collision collision)
    {
        UpdateGroundContact(collision);
    }

    private void OnCollisionStay(Collision collision)
    {
        UpdateGroundContact(collision);
    }

    private void OnCollisionExit(Collision collision)
    {
        groundContacts.Remove(collision.collider);
    }

    private void UpdateGroundContact(Collision collision)
    {
        if (!isActiveAndEnabled || IsDead)
            return;

        for (int i = 0; i < collision.contactCount; i++)
        {
            if (collision.GetContact(i).normal.y >= MinGroundNormalY)
            {
                groundContacts.Add(collision.collider);
                return;
            }
        }

        groundContacts.Remove(collision.collider);
    }

    private static bool IsUnavailableGround(Collider ground)
    {
        return ground == null || !ground.enabled || !ground.gameObject.activeInHierarchy;
    }

    private void SetSlowMotion(bool active)
    {
        if (isSlowMotion == active)
            return;

        isSlowMotion = active;
        if (active)
        {
            if (anim != null)
            {
                foreach (AnimationState state in anim)
                {
                    originalAnimationSpeeds[state] = state.speed;
                    state.speed *= PlayerSlowMultiplier;
                }
            }

            float multiplier = Mathf.Clamp01(slowMultiplier);
            Collider[] hits = Physics.OverlapSphere(tr.position, Mathf.Max(0f, slowRadius), monsterLayer);
            foreach (Collider hit in hits)
            {
                MonsterCtrl monster = hit.GetComponentInParent<MonsterCtrl>();
                if (monster != null && monster.isActiveAndEnabled && !monster.IsDead && slowedMonsters.Add(monster))
                    monster.SetSpeedMultiplier(multiplier);
            }
        }
        else
        {
            foreach (MonsterCtrl monster in slowedMonsters)
            {
                if (monster != null)
                    monster.SetSpeedMultiplier(1f);
            }
            slowedMonsters.Clear();

            foreach (var entry in originalAnimationSpeeds)
            {
                if (entry.Key != null)
                    entry.Key.speed = entry.Value;
            }
            originalAnimationSpeeds.Clear();
        }
    }

    private void OnDisable()
    {
        StopMovement();
        SetSlowMotion(false);
        groundContacts.Clear();
        reloadAnimationStarted = false;
    }

    private void OnTriggerEnter(Collider coll)
    {
        if (IsDead || !isActiveAndEnabled)
            return;

        if (currHp <= 0f)
        {
            PlayerDie();
            return;
        }

        if (coll.CompareTag("PUNCH"))
        {
            MonsterCtrl attacker = coll.GetComponentInParent<MonsterCtrl>();
            if (attacker != null && (attacker.IsDead || attacker.state != MonsterCtrl.State.ATTACK))
                return;

            currHp = Mathf.Max(0f, currHp - 10f);
            if (currHp <= 0f)
                PlayerDie();
            else
                DisplayHealth();
        }
        else if (coll.CompareTag("HEALTH"))
        {
            Destroy(coll.gameObject);
            currHp = Mathf.Min(initHp, currHp + 20f);
            DisplayHealth();
        }
    }

    private void PlayerDie()
    {
        if (IsDead)
            return;

        IsDead = true;
        currHp = 0f;
        StopMovement();
        SetSlowMotion(false);
        DisplayHealth();
        PlayerAnim(0f, 0f, "DIE");

        if (GameManager.instance != null)
            GameManager.instance.IsGameOver = true;

        OnPlayerDie?.Invoke();
    }

    private static bool HasMovementInput(float horizontal, float vertical)
    {
        return Mathf.Abs(horizontal) >= 0.1f || Mathf.Abs(vertical) >= 0.1f;
    }

    private bool IsPlayingOneShot(string clip)
    {
        if (anim == null || !anim.IsPlaying(clip))
            return false;

        AnimationState state = anim[clip];
        return state != null && state.normalizedTime < 1f;
    }

    public void PlayerAnim(float h, float v, string KEY_STATE)
    {
        if (anim == null || (IsDead && KEY_STATE != "DIE"))
            return;

        bool isMoving = HasMovementInput(h, v);
        switch (KEY_STATE)
        {
            case "DASH":
                anim.CrossFade(isMoving ? "Run_Rifle" : "Idle Rifle", isMoving ? 0.25f : 0.18f);
                break;
            case "WALK":
                anim.CrossFade(isMoving ? "Walk_Rifle" : "Idle Rifle", 0.25f);
                break;
            case "RELOAD":
                anim.CrossFade("Reloading", 0.25f);
                break;
            case "SHOOT":
                AnimationState shot = anim[ShootClip];
                if (shot != null)
                {
                    shot.time = 0f;
                    anim.CrossFade(ShootClip, 0.15f);
                }
                break;
            case "AIMING":
                anim.CrossFade("Aiming_Rifle", 0.25f);
                break;
            case "IDLE":
                anim.CrossFade("Idle Rifle", 0.25f);
                break;
            case "SLIDE":
                anim.CrossFade("Slide", 0.25f);
                break;
            case "JUMP":
                if (anim[JumpClip] != null)
                    anim.CrossFade(JumpClip, 0.25f);
                break;
            case "DIE":
                anim.CrossFade("Death_Rifle", 0.25f);
                break;
        }
    }

    private void DisplayHealth()
    {
        if (hpBar != null)
            hpBar.fillAmount = currHp / initHp;
    }

    private void DisplayDash()
    {
        if (DashBar != null)
            DashBar.fillAmount = currDash / initDash;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.blue;
        Gizmos.DrawWireSphere(transform.position, slowRadius);
    }
}
